using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

internal static class ModCheckApi
{
    private const int MaxRequestBytes = 512 * 1024;
    private const string TokenEnvironmentVariable = "MODCHECK_API_TOKEN";
    private const string Help =
        "Usage: dotnet modcheck-api.dll --root <mod-folder> [--mod-name <internal-name>] [--port <1-65535>]\n" +
        "Set MODCHECK_API_TOKEN to a random secret of 32-256 non-space printable ASCII characters.\n" +
        "The API listens only on 127.0.0.1 (default port: 47621).";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static async Task<int> Main(string[] args)
    {
        if (args is ["--help"] or ["-h"])
        {
            Console.WriteLine(Help);
            return 0;
        }

        if (!TryParse(args, out var root, out var name, out int port))
        {
            Console.Error.WriteLine(Help);
            return 2;
        }

        var token = Environment.GetEnvironmentVariable(TokenEnvironmentVariable);
        if (token is null || token.Length is < 32 or > 256 || token.Any(c => c is < '!' or > '~'))
        {
            Console.Error.WriteLine("Set MODCHECK_API_TOKEN to a random 32-256 character printable ASCII secret (no spaces).");
            return 2;
        }

        ServerWorkspace workspace;
        try
        {
            workspace = new ServerWorkspace(root, name);
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine("Could not open the specified tModLoader mod folder.");
            return 2;
        }

        try
        {
            var builder = WebApplication.CreateSlimBuilder(new WebApplicationOptions
            {
                Args = [],
                EnvironmentName = Environments.Production,
                ApplicationName = typeof(ModCheckApi).Assembly.GetName().Name
            });

            // Do not introduce extra listeners or logging providers via ambient host settings.
            builder.Configuration.Sources.Clear();
            builder.Logging.ClearProviders();
            builder.WebHost.ConfigureKestrel(options =>
            {
                options.Configure(new ConfigurationBuilder().Build());
                options.AddServerHeader = false;
                options.Limits.MaxRequestBodySize = MaxRequestBytes;
                options.Limits.MaxConcurrentConnections = 16;
                options.Limits.MaxRequestHeadersTotalSize = 16 * 1024;
                options.Limits.RequestHeadersTimeout = TimeSpan.FromSeconds(10);
                options.Listen(IPAddress.Loopback, port);
            });

            using var scanGate = new SemaphoreSlim(1, 1);
            var tokenHash = SHA256.HashData(Encoding.UTF8.GetBytes(token));
            var expectedHost = "127.0.0.1:" + port.ToString(CultureInfo.InvariantCulture);
            await using var app = builder.Build();
            app.Run(context => HandleAsync(context, workspace, scanGate, expectedHost, tokenHash));
            app.Lifetime.ApplicationStarted.Register(() =>
                Console.Error.WriteLine("ModCheck API listening on http://" + expectedHost));
            await app.RunAsync();
            return 0;
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine("ModCheck API could not start. Check that the selected loopback port is free.");
            return 2;
        }
    }

    private static bool TryParse(string[] args, out string root, out string? name, out int port)
    {
        root = "";
        name = null;
        port = 47621;
        bool portSeen = false;
        if (args.Length is < 2 or > 6 || args.Length % 2 != 0) return false;
        for (int i = 0; i < args.Length; i += 2)
        {
            var value = args[i + 1];
            if (string.IsNullOrWhiteSpace(value) || value.StartsWith("--", StringComparison.Ordinal)) return false;
            switch (args[i])
            {
                case "--root" when root.Length == 0:
                    root = value;
                    break;
                case "--mod-name" when name is null:
                    name = value;
                    break;
                case "--port" when !portSeen:
                    if (!int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out port) ||
                        port is < 1 or > 65535) return false;
                    portSeen = true;
                    break;
                default:
                    return false;
            }
        }
        return root.Length != 0;
    }
    private static async Task HandleAsync(HttpContext context, ServerWorkspace workspace, SemaphoreSlim scanGate,
        string host, byte[] tokenHash)
    {
        var request = context.Request;
        var response = context.Response;
        response.Headers["Cache-Control"] = "no-store";
        response.Headers["X-Content-Type-Options"] = "nosniff";

        if (!IPAddress.Loopback.Equals(context.Connection.RemoteIpAddress) ||
            !host.Equals(request.Host.Value, StringComparison.Ordinal) ||
            request.Headers.ContainsKey("Origin"))
        {
            await ErrorAsync(context, 403, "local_only", "Only direct loopback requests without Origin are accepted.");
            return;
        }

        if (!MatchesToken(request, tokenHash))
        {
            response.Headers["WWW-Authenticate"] = "Bearer";
            await ErrorAsync(context, 401, "unauthorized", "A valid bearer token is required.");
            return;
        }

        if (request.QueryString.HasValue)
        {
            await ErrorAsync(context, 400, "invalid_request", "Query parameters are not supported.");
            return;
        }

        string? tool = request.Path.Value switch
        {
            "/v1/scan" => "scan_mod",
            "/v1/context" => "project_brief",
            "/v1/explain-log" => "explain_build_log",
            _ => null
        };

        if (request.Path.Value == "/healthz")
        {
            if (HttpMethods.IsGet(request.Method))
                await response.WriteAsJsonAsync(new { status = "ok", apiVersion = 1 }, Json, context.RequestAborted);
            else
                await WrongMethodAsync(context, "GET");
            return;
        }

        if (tool is null)
        {
            await ErrorAsync(context, 404, "not_found", "This route does not exist.");
            return;
        }

        if (!HttpMethods.IsPost(request.Method))
        {
            await WrongMethodAsync(context, "POST");
            return;
        }

        if (!request.HasJsonContentType())
        {
            await ErrorAsync(context, 415, "unsupported_media_type", "Use an application/json request body.");
            return;
        }

        if (request.ContentLength > MaxRequestBytes)
        {
            await ErrorAsync(context, 413, "body_too_large", "The request body exceeds 512 KiB.");
            return;
        }

        try
        {
            using var doc = await JsonDocument.ParseAsync(request.Body, new JsonDocumentOptions { MaxDepth = 12 },
                context.RequestAborted);
            if (doc.RootElement.ValueKind != JsonValueKind.Object)
            {
                await ErrorAsync(context, 400, "invalid_request", "The request body must be a JSON object.");
                return;
            }

            if (!await scanGate.WaitAsync(TimeSpan.Zero, context.RequestAborted))
            {
                response.Headers["Retry-After"] = "1";
                await ErrorAsync(context, 429, "busy", "ModCheck is processing another request. Try again shortly.");
                return;
            }

            object result;
            try { result = workspace.Invoke(tool, doc.RootElement); }
            finally { scanGate.Release(); }
            await response.WriteAsJsonAsync(result, Json, context.RequestAborted);
        }
        catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested) { }
        catch (BadHttpRequestException ex) when (ex.StatusCode == 413)
        {
            await ErrorIfWritableAsync(context, 413, "body_too_large", "The request body exceeds 512 KiB.");
        }
        catch (JsonException)
        {
            await ErrorIfWritableAsync(context, 400, "invalid_json", "Send a valid UTF-8 JSON object.");
        }
        catch (ArgumentException)
        {
            await ErrorIfWritableAsync(context, 400, "invalid_argument", "The arguments are not valid for this route.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            await ErrorIfWritableAsync(context, 422, "workspace_unavailable", "Could not read the approved mod folder.");
        }
        catch (Exception)
        {
            if (!response.HasStarted)
                await ErrorIfWritableAsync(context, 500, "internal_error", "ModCheck could not complete the request.");
            else
                context.Abort();
        }
    }

    private static bool MatchesToken(HttpRequest request, byte[] tokenHash)
    {
        const string Prefix = "Bearer ";
        var headers = request.Headers["Authorization"];
        if (headers.Count != 1) return false;
        var value = headers[0];
        if (value is null || !value.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase) ||
            value.Length is < (7 + 32) or > (7 + 256)) return false;
        var actualHash = SHA256.HashData(Encoding.UTF8.GetBytes(value[Prefix.Length..]));
        return CryptographicOperations.FixedTimeEquals(tokenHash, actualHash);
    }

    private static Task WrongMethodAsync(HttpContext context, string allowed)
    {
        context.Response.Headers["Allow"] = allowed;
        return ErrorAsync(context, 405, "method_not_allowed", "Use the method shown in the Allow header.");
    }

    private static Task ErrorIfWritableAsync(HttpContext context, int status, string code, string message) =>
        context.Response.HasStarted || context.RequestAborted.IsCancellationRequested
            ? Task.CompletedTask : ErrorAsync(context, status, code, message);

    private static Task ErrorAsync(HttpContext context, int status, string code, string message)
    {
        context.Response.StatusCode = status;
        return context.Response.WriteAsJsonAsync(new { error = new { code, message } }, Json, context.RequestAborted);
    }
}
