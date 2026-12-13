using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;

if (args.Length != 3) throw new ArgumentException("Pass CLI DLL, HTTP API DLL, and a test mod root.");
string cli = Path.GetFullPath(args[0]), api = Path.GetFullPath(args[1]), demo = Path.GetFullPath(args[2]);
const string legacy = "2025-11-25";
const string modern = "2026-07-28";
int passed = 0;

var standardStart = NewProcess(cli, "mcp", "--root", demo);
using (var mcp = Process.Start(standardStart) ?? throw new Exception("Cannot start MCP process."))
{
    _ = mcp.StandardError.ReadToEndAsync();
    try
    {
        var init = await Rpc(mcp, 1, "initialize", new
        {
            protocolVersion = legacy, capabilities = new { }, clientInfo = new { name = "modcheck-smoke", version = "1.0.0" }
        });
        Check(init.GetProperty("result").GetProperty("protocolVersion").GetString() == legacy, "MCP legacy version negotiation");
        await Send(mcp, new { jsonrpc = "2.0", method = "notifications/initialized" });
        var listing = await Rpc(mcp, 2, "tools/list");
        var tools = listing.GetProperty("result").GetProperty("tools").EnumerateArray()
            .Select(x => x.GetProperty("name").GetString()).Order(StringComparer.Ordinal).ToArray();
        Check(tools.SequenceEqual(new[] { "explain_build_log", "project_brief", "scan_mod" }), "MCP exposes exactly three tools");
        var scan = await Rpc(mcp, 3, "tools/call", new { name = "scan_mod", arguments = new { } });
        var findings = ToolData(scan).GetProperty("findings");
        Check(HasCode(findings, "TML002") && HasCode(findings, "TML008"), "MCP scans the project with the real engine");
        var brief = await Rpc(mcp, 4, "tools/call", new { name = "project_brief", arguments = new { tmlVersion = "1.4.4.9" } });
        Check(ToolData(brief).GetProperty("userSuppliedTmlVersion").GetString() == "1.4.4.9", "MCP returns a structured project brief");
        var explain = await Rpc(mcp, 5, "tools/call", new { name = "explain_build_log", arguments = new
        {
            text = "/home/tester/Private.cs(5,2): error CS0115: sample override failure"
        }});
        var log = ToolData(explain);
        Check(HasCode(log.GetProperty("findings"), "CS0115") && !log.GetRawText().Contains("/home/tester", StringComparison.Ordinal),
            "MCP interprets supplied log text without repeating absolute paths");
        var bad = await Rpc(mcp, 6, "tools/call", new { name = "scan_mod", arguments = new { path = "Elsewhere" } });
        Check(IsRejected(bad), "MCP refuses a caller-selected project path");
        var longLog = await Rpc(mcp, 7, "tools/call", new { name = "explain_build_log", arguments = new { text = new string('a', 65537) } });
        Check(IsRejected(longLog), "MCP rejects an oversized pasted log");
        mcp.StandardInput.Close();
        await mcp.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(10));
        Check(mcp.ExitCode == 0, "MCP shuts down cleanly on stdin EOF");
    }
    finally { Stop(mcp); }
}

using (var mcp = Process.Start(NewProcess(cli, "mcp", "--root", demo)) ?? throw new Exception("Cannot start MCP process."))
{
    _ = mcp.StandardError.ReadToEndAsync();
    try
    {
        var discover = await Rpc(mcp, 1, "server/discover", new { _meta = new Dictionary<string, object>
        {
            ["io.modelcontextprotocol/protocolVersion"] = modern,
            ["io.modelcontextprotocol/clientInfo"] = new { name = "modcheck-smoke", version = "1.0.0" },
            ["io.modelcontextprotocol/clientCapabilities"] = new { }
        } });
        Check(discover.GetProperty("result").GetProperty("_meta").GetProperty("io.modelcontextprotocol/serverInfo").GetProperty("name").GetString() is { Length: > 0 },
            "MCP answers modern server discovery without legacy initialize");
        mcp.StandardInput.Close();
        await mcp.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(10));
    }
    finally { Stop(mcp); }
}

int port = ReservePort();
var apiStart = NewProcess(api, "--root", demo, "--port", port.ToString(System.Globalization.CultureInfo.InvariantCulture));
// A fixture secret, only used for a test process that is stopped below.
const string testToken = "modcheck-integration-fixture-121212121212";
apiStart.Environment["MODCHECK_API_TOKEN"] = testToken;
using (var srv = Process.Start(apiStart) ?? throw new Exception("Cannot start HTTP API process."))
{
    var errors = srv.StandardError.ReadToEndAsync();
    _ = srv.StandardOutput.ReadToEndAsync();
    using var client = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{port}"), Timeout = TimeSpan.FromSeconds(5) };
    try
    {
        bool ready = false;
        for (var i = 0; i < 80 && !srv.HasExited; i++)
        {
            try
            {
                using var probe = await Http(client, HttpMethod.Get, "/healthz", testToken);
                if (probe.IsSuccessStatusCode) { ready = true; break; }
            }
            catch (HttpRequestException) { }
            await Task.Delay(100);
        }
        if (!ready)
            throw new Exception("HTTP health endpoint unavailable." + (srv.HasExited ? " " + await errors : ""));

        Check(ready, "HTTP API accepts authenticated loopback requests");
        using var noAuth = await Http(client, HttpMethod.Get, "/healthz", null);
        Check(noAuth.StatusCode == HttpStatusCode.Unauthorized, "HTTP requires a bearer token");
        using var wrong = await Http(client, HttpMethod.Get, "/healthz", "ordinary-invalid-test-value");
        Check(wrong.StatusCode == HttpStatusCode.Unauthorized, "HTTP rejects a wrong bearer token");
        using var web = await Http(client, HttpMethod.Get, "/healthz", testToken, origin: "https://example.test");
        Check(web.StatusCode == HttpStatusCode.Forbidden, "HTTP does not grant browser-origin access");
        using var scan = await Http(client, HttpMethod.Post, "/v1/scan", testToken, "{}");
        using var scanData = JsonDocument.Parse(await scan.Content.ReadAsStringAsync());
        Check(scan.IsSuccessStatusCode && HasCode(scanData.RootElement.GetProperty("findings"), "TML008"), "HTTP uses the same scan engine");
        using var context = await Http(client, HttpMethod.Post, "/v1/context", testToken, """{"tmlVersion":"1.4.4.9"}""");
        using var contextData = JsonDocument.Parse(await context.Content.ReadAsStringAsync());
        Check(context.IsSuccessStatusCode && contextData.RootElement.GetProperty("userSuppliedTmlVersion").GetString() == "1.4.4.9",
            "HTTP returns a structured project brief");
        using var log = await Http(client, HttpMethod.Post, "/v1/explain-log", testToken,
            """{"text":"C:\\Users\\Fixture\\Probe.cs(6,2): error CS0115: sample"}""");
        var raw = await log.Content.ReadAsStringAsync();
        using var logData = JsonDocument.Parse(raw);
        Check(log.IsSuccessStatusCode && !raw.Contains("Fixture", StringComparison.Ordinal) &&
            HasCode(logData.RootElement.GetProperty("findings"), "CS0115"), "HTTP log response redacts absolute paths");
        using var bad = await Http(client, HttpMethod.Post, "/v1/scan", testToken, """{"path":"NoOtherProject"}""");
        Check(bad.StatusCode == HttpStatusCode.BadRequest, "HTTP refuses a caller-selected project path");
        using var wrongMethod = await Http(client, HttpMethod.Get, "/v1/scan", testToken);
        Check(wrongMethod.StatusCode == HttpStatusCode.MethodNotAllowed, "HTTP uses explicit methods");
        using var invalidBody = await Http(client, HttpMethod.Post, "/v1/scan", testToken, "not-json");
        Check(invalidBody.StatusCode == HttpStatusCode.BadRequest, "HTTP returns a client error for malformed JSON");
    }
    finally { Stop(srv); }
}
Console.WriteLine($"Passed {passed} transport checks.");

void Check(bool ok, string label)
{
    if (!ok) throw new Exception("Failed: " + label);
    passed++;
    Console.WriteLine("PASS " + label);
}
static void Stop(Process p)
{
    if (!p.HasExited) { p.Kill(entireProcessTree: true); p.WaitForExit(); }
}
static ProcessStartInfo NewProcess(params string[] command)
{
    var start = new ProcessStartInfo("dotnet")
    {
        RedirectStandardOutput = true, RedirectStandardError = true,
        RedirectStandardInput = true, UseShellExecute = false,
        StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8
    };
    foreach (var part in command) start.ArgumentList.Add(part);
    return start;
}
static int ReservePort()
{
    var listener = new TcpListener(IPAddress.Loopback, 0);
    listener.Start();
    try { return ((IPEndPoint)listener.LocalEndpoint).Port; }
    finally { listener.Stop(); }
}
static async Task Send(Process p, object message)
{
    await p.StandardInput.WriteLineAsync(JsonSerializer.Serialize(message));
    await p.StandardInput.FlushAsync();
}
static async Task<JsonElement> Rpc(Process p, int id, string method, object? arguments = null)
{
    if (arguments is null) await Send(p, new { jsonrpc = "2.0", id, method });
    else await Send(p, new { jsonrpc = "2.0", id, method, @params = arguments });
    string? line = await p.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(10));
    if (line is null) throw new Exception("MCP closed stdout.");
    using var document = JsonDocument.Parse(line);
    var r = document.RootElement;
    if (r.GetProperty("jsonrpc").GetString() != "2.0" || r.GetProperty("id").GetInt32() != id)
        throw new Exception("Unexpected MCP frame or notification response: " + line);
    return r.Clone();
}
static JsonElement ToolData(JsonElement rpc) => rpc.GetProperty("result").GetProperty("structuredContent");
static bool IsRejected(JsonElement rpc) => rpc.TryGetProperty("error", out _) ||
    rpc.GetProperty("result").TryGetProperty("isError", out var error) && error.ValueKind == JsonValueKind.True;
static bool HasCode(JsonElement findings, string code) =>
    findings.EnumerateArray().Any(f => f.GetProperty("code").GetString() == code);
static async Task<HttpResponseMessage> Http(HttpClient client, HttpMethod method, string path,
    string? token, string? body = null, string? origin = null)
{
    using var req = new HttpRequestMessage(method, path);
    if (token is not null) req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
    if (origin is not null) req.Headers.Add("Origin", origin);
    if (body is not null) req.Content = new StringContent(body, Encoding.UTF8, "application/json");
    return await client.SendAsync(req);
}
