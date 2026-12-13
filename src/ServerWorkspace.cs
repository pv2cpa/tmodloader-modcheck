using System.Text.Json;

record BriefInventory(int CsharpFiles, int TextureFiles, int HjsonFiles);
record FindingCount(string Code, int Count);
record Brief(int SchemaVersion, string Mode, string ScanRules, string? UserSuppliedTmlVersion,
    string ModVersion, string? Side, int RequiredDependencies, int OptionalDependencies,
    bool NoCompile, bool HasBuildIgnores, BriefInventory Inventory, FindingCount[] FindingCounts, string[] Guardrails);

/// <summary>One operator-selected tModLoader project; tool calls cannot change the project or read log files.</summary>
public sealed class ServerWorkspace
{
    public const int MaxLogCharacters = 65_536;
    private readonly string root;
    private readonly string modName;

    public ServerWorkspace(string root, string? modName = null) =>
        (this.root, this.modName) = Program.ResolveServerRoot(root, modName);

    public object Invoke(string name, JsonElement arguments)
    {
        string? argument = null;
        bool sawArgument = false;
        if (name is not ("scan_mod" or "project_brief" or "explain_build_log"))
            throw new ArgumentException("Unknown ModCheck operation.");
        if (arguments.ValueKind is not (JsonValueKind.Object or JsonValueKind.Undefined))
            throw new ArgumentException("Arguments must be a JSON object.");
        if (arguments.ValueKind == JsonValueKind.Object)
        {
            foreach (var p in arguments.EnumerateObject())
            {
                bool expected = name == "project_brief" && p.NameEquals("tmlVersion") ||
                    name == "explain_build_log" && p.NameEquals("text");
                if (!expected || sawArgument || p.Value.ValueKind != JsonValueKind.String)
                    throw new ArgumentException("Unexpected or invalid argument.");
                sawArgument = true;
                argument = p.Value.GetString();
            }
        }

        if (name == "explain_build_log" && (argument is null || argument.Length == 0 || argument.Length > MaxLogCharacters))
            throw new ArgumentException("Supply nonempty log text, up to 65,536 characters.");
        Version? version = null;
        if (name == "project_brief" && argument is not null &&
            (argument.Length > 32 || !Version.TryParse(argument, out version)))
            throw new ArgumentException("tmlVersion must be a numeric version, for example 1.4.4.9.");
        return Program.ServerReport(root, modName, name, argument, version);
    }
}

static partial class Program
{
    static int RunMcp(string[] args)
    {
        string? root = null, name = null;
        for (int i = 0; i < args.Length; i += 2)
        {
            if (i + 1 >= args.Length || args[i + 1].StartsWith("--", StringComparison.Ordinal))
                return Usage("mcp requires --root <mod-folder>.");
            if (args[i] == "--root" && root is null) root = args[i + 1];
            else if (args[i] == "--mod-name" && name is null) name = args[i + 1];
            else return Usage("Invalid or repeated MCP option.");
        }
        if (root is null) return Usage("mcp requires --root <mod-folder>.");
        try { return McpServer.RunAsync(new ServerWorkspace(root, name)).GetAwaiter().GetResult(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return Usage("Could not open the selected project or start MCP.");
        }
    }

    internal static (string Root, string ModName) ResolveServerRoot(string root, string? name)
    {
        if (string.IsNullOrWhiteSpace(root)) throw new ArgumentException("Select a mod folder.");
        var path = Path.GetFullPath(root);
        ValidateBuildFile(path);
        name ??= new DirectoryInfo(path).Name;
        if (name.Length > 128 || !NamePattern().IsMatch(name))
            throw new ArgumentException("Select the internal mod name with --mod-name.");
        return (path, name);
    }

    static string ValidateBuildFile(string root)
    {
        string build = Path.Combine(root, "build.txt");
        if (!Directory.Exists(root) || IsLink(root) || !File.Exists(build) || IsLink(build))
            throw new ArgumentException("Select a regular mod folder containing build.txt.");
        return build;
    }

    internal static object ServerReport(string root, string name, string operation, string? text, Version? target)
    {
        if (operation == "explain_build_log")
            return FindingsReport("log", ParseLog(Lines(text!)));
        var build = ValidateBuildFile(root);
        var files = Files(root, 20_000).ToArray();
        var metadata = ParseBuildFile(Lines(ReadProjectText(build, 64 * 1024)));
        var findings = Scan(root, name, files, metadata, bounded: true);
        return operation == "project_brief"
            ? JsonSerializer.SerializeToElement(MakeBrief(files, metadata, findings, target), JsonOptions)
            : FindingsReport("scan", findings);
    }

    static Finding[] SortFindings(IEnumerable<Finding> findings) => findings.Distinct()
        .OrderBy(f => f.File, StringComparer.Ordinal).ThenBy(f => f.Line)
        .ThenBy(f => f.Code, StringComparer.Ordinal).ThenBy(f => f.Message, StringComparer.Ordinal).ToArray();

    static JsonElement FindingsReport(string mode, IEnumerable<Finding> source)
    {
        const int maxFindings = 200;
        var ordered = SortFindings(source);
        static string Limit(string s) => s.Length <= 512 ? s : s[..512] + "…";
        var capped = ordered.Take(maxFindings).Select(f => f with
        {
            File = Limit(f.File), Message = Limit(f.Message), Next = Limit(f.Next)
        }).ToArray();
        return JsonSerializer.SerializeToElement(new
        {
            schemaVersion = 1, mode, totalFindings = ordered.Length, truncated = ordered.Length > maxFindings,
            findings = capped
        }, JsonOptions);
    }

    static IEnumerable<string> Lines(string text)
    {
        using var reader = new StringReader(text);
        while (reader.ReadLine() is { } line) yield return line;
    }

    static string ReadProjectText(string file, int characters)
    {
        if (IsLink(file) || characters <= 0) throw new IOException("Project text limit exceeded.");
        using var stream = File.OpenRead(file);
        if (stream.Length > 4L * characters) throw new IOException("Project text limit exceeded.");
        using var reader = new StreamReader(stream);
        var result = new System.Text.StringBuilder();
        var buffer = new char[4096];
        int n;
        while ((n = reader.ReadBlock(buffer, 0, Math.Min(buffer.Length, characters + 1 - result.Length))) != 0)
        {
            result.Append(buffer, 0, n);
            if (result.Length > characters) throw new IOException("Project text limit exceeded.");
        }
        return result.ToString();
    }
}
