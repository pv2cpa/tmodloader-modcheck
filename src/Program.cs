using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

record Finding(string Code, string File, int Line, string Message, string Next, string Source);

static partial class Program
{
    const string Wiki = "https://github.com/tModLoader/tModLoader/wiki/";
    const string StableSource = "https://github.com/tModLoader/tModLoader/tree/1.4.4/patches/tModLoader/Terraria/ModLoader";
    const string Assets = Wiki + "Assets#retrievingrequesting-assets";
    const string Help = """
        ModCheck 0.3.0 - read-only preflight for tModLoader 1.4.4
          modcheck scan <mod-folder> [--mod-name <internal-name>] [--json]
          modcheck log <saved-log> [--json]
          modcheck context <mod-folder> [--tml-version <version>] [--json]
          modcheck mcp --root <mod-folder> [--mod-name <internal-name>]
        scan/log: 0 no supported findings, 1 findings. context: 0 on export. 2: invalid input/read error.
        """;
    static readonly HashSet<string> Skip = new(StringComparer.OrdinalIgnoreCase)
        { ".git", ".vs", "bin", "obj", ".idea", ".github", "node_modules" };
    static readonly HashSet<string> TexturedTypes = new(StringComparer.Ordinal)
        { "ModItem", "ModNPC", "ModProjectile", "ModBuff", "ModTile", "ModWall" };
    static readonly string[] TextureExtensions = [".png", ".rawimg", ".xnb"];
    static readonly Dictionary<string, (string Message, string Next, string Source)> CompilerHelp =
        new(StringComparer.Ordinal)
        {
            ["CS0115"] = ("No matching override in the target API.",
                "Compare the override's name, return type and parameters to ExampleMod for your installed tModLoader branch. Do not delete override just to make it compile.",
                "https://github.com/tModLoader/tModLoader/tree/1.4.4/ExampleMod"),
            ["CS0234"] = ("The compiler could not find a member of this namespace.",
                "Check the installed branch's namespace and assembly references. Confirm the actual version before changing imports.",
                StableSource),
            ["CS0246"] = ("The compiler could not resolve a type or namespace.",
                "Check the exact symbol in the versioned API. If it exists, check its using directive and whether the mod dependency is referenced.",
                "https://docs.tmodloader.net/docs/1.4-stable/namespace_terraria_1_1_mod_loader.html"),
            ["CS1061"] = ("The receiver does not expose that member.",
                "Confirm the receiver type and compare the member against your installed version's docs or source before renaming it.",
                StableSource),
            ["CS0619"] = ("The compiler rejected an obsolete API.",
                "Read the compiler's replacement hint privately, then match the migration guide to your installed version.",
                Wiki + "Update-Migration-Guide"),
            ["MSB4019"] = ("MSBuild could not import a project or targets file.",
                "Check the exact file named in the build output. If it is tModLoader.targets, compare the project layout to a fresh in-game mod skeleton.",
                Wiki + "Basic-tModLoader-Modding-Guide")
        };

    public static int Main(string[] args)
    {
        if (args.Length == 1 && args[0] is "-h" or "--help") { Console.WriteLine(Help); return 0; }
        if (args.Length == 1 && args[0] == "--version") { Console.WriteLine("0.3.0"); return 0; }
        if (args.FirstOrDefault() == "mcp") return RunMcp(args[1..]);
        if (args.Length < 2 || args[0] is not ("scan" or "log" or "context") || args[1].StartsWith("--", StringComparison.Ordinal))
            return Usage("Specify a command and input path.");

        string? name = null;
        Version? targetVersion = null;
        bool json = false;
        for (var i = 2; i < args.Length; i++)
        {
            if (args[i] == "--json" && !json) json = true;
            else if (args[0] is ("scan" or "context") && args[i] == "--mod-name" && name is null &&
                     i + 1 < args.Length && NamePattern().IsMatch(args[i + 1])) name = args[++i];
            else if (args[0] == "context" && args[i] == "--tml-version" && targetVersion is null &&
                     i + 1 < args.Length && Version.TryParse(args[i + 1], out targetVersion)) i++;
            else return Usage("Invalid or repeated option.");
        }

        try
        {
            var path = Path.GetFullPath(args[1]);
            List<Finding> findings;
            if (args[0] is "scan" or "context")
            {
                var buildFile = Path.Combine(path, "build.txt");
                if (!Directory.Exists(path) || IsLink(path) || !File.Exists(buildFile) || IsLink(buildFile))
                    return Usage("Point at the mod source folder containing a regular build.txt.");
                var rootName = new DirectoryInfo(path).Name;
                name ??= rootName;
                if (!NamePattern().IsMatch(name)) return Usage("Pass the internal mod name via --mod-name.");
                var inventory = Files(path).ToArray();
                var metadata = ReadBuildFile(buildFile);
                findings = Scan(path, name, inventory, metadata);
                if (args[0] == "context") return WriteContext(inventory, metadata, findings, targetVersion, json);
            }
            else
            {
                if (!File.Exists(path) || IsLink(path))
                    return Usage("Point log at a saved text build or tModLoader log.");
                findings = ReadLog(path);
            }

            var output = SortFindings(findings);
            if (json)
            {
                Console.WriteLine(JsonSerializer.Serialize(
                    new { schemaVersion = 1, mode = args[0], findings = output },
                    JsonOptions));
            }
            else if (output.Length == 0)
            {
                Console.WriteLine("No supported issues found. This does not prove the mod builds or runs.");
            }
            else
            {
                foreach (var f in output)
                    Console.WriteLine($"{f.File}:{f.Line}  {f.Code}  {f.Message}\n  Next: {f.Next}\n  Source: {f.Source}");
                Console.WriteLine($"{output.Length} finding(s). Nothing changed.");
            }
            return output.Length == 0 ? 0 : 1;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return Usage("Could not read the input or one of its files.");
        }
    }

    static int Usage(string text) { Console.Error.WriteLine(text + "\n" + Help); return 2; }

    static bool IsLink(string path) => (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0;
    static string Relative(string root, string path) => Path.GetRelativePath(root, path).Replace('\\', '/');
    static string SafeLabel(string value) => string.Concat(value.Select(c => char.IsControl(c) ? ' ' : c));

    static IEnumerable<string> Files(string root, int? entryLimit = null)
    {
        var directories = new Stack<string>();
        directories.Push(root);
        int entries = 0;
        while (directories.TryPop(out var dir))
        {
            foreach (var entry in Directory.EnumerateFileSystemEntries(dir))
            {
                if (entryLimit is { } max && ++entries > max) throw new IOException("Project entry limit exceeded.");
                var attrs = File.GetAttributes(entry);
                if ((attrs & FileAttributes.ReparsePoint) != 0) continue;
                if ((attrs & FileAttributes.Directory) == 0) yield return entry;
                else if (!Skip.Contains(Path.GetFileName(entry))) directories.Push(entry);
            }
        }
    }

    static List<Finding> Scan(string root, string name, string[] files, BuildInfo metadata, bool bounded = false)
    {
        var assets = files.Where(p => TextureExtensions.Contains(Path.GetExtension(p), StringComparer.OrdinalIgnoreCase))
            .Select(p => Relative(root, p)).Order(StringComparer.Ordinal)
            .ToLookup(p => p[..p.LastIndexOf('.')], StringComparer.OrdinalIgnoreCase);
        var findings = new List<Finding>(metadata.Findings);
        if (metadata.NoCompile) return findings;
        int remaining = 24 * 1024 * 1024;
        foreach (var file in files.Where(p => p.EndsWith(".cs", StringComparison.OrdinalIgnoreCase)))
        {
            var path = SafeLabel(Relative(root, file));
            string code = bounded ? ReadProjectText(file, Math.Min(remaining, 1024 * 1024)) : File.ReadAllText(file);
            remaining -= bounded ? code.Length : 0;
            var syntax = CSharpSyntaxTree.ParseText(code).GetRoot();
            foreach (var item in syntax.DescendantNodes().OfType<ClassDeclarationSyntax>())
                CheckConventionalItemTexture(item, name, assets, findings, path);
            foreach (var property in syntax.DescendantNodes().OfType<PropertyDeclarationSyntax>())
            {
                if (property.Identifier.ValueText != "Texture" || !property.Modifiers.Any(SyntaxKind.OverrideKeyword) ||
                    property.FirstAncestorOrSelf<ClassDeclarationSyntax>()?.BaseList?.Types
                        .Any(x => TexturedTypes.Contains(SimpleName(x.Type))) != true) continue;
                var expression = property.ExpressionBody?.Expression ??
                    property.AccessorList?.Accessors.FirstOrDefault(x => x.IsKind(SyntaxKind.GetAccessorDeclaration))
                        ?.ExpressionBody?.Expression;
                if (expression is LiteralExpressionSyntax literal && literal.IsKind(SyntaxKind.StringLiteralExpression))
                {
                    var key = ModTextureKey(literal.Token.ValueText.Replace('\\', '/'), name);
                    if (key is not null)
                        CheckTexture(assets, findings, path, literal.GetLocation().GetLineSpan().StartLinePosition.Line + 1, key);
                }
            }

            foreach (var call in syntax.DescendantNodes().OfType<InvocationExpressionSyntax>())
            {
                var line = call.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
                if (call.Expression is not MemberAccessExpressionSyntax member) continue;
                if (member.Name is GenericNameSyntax generic &&
                    generic.Identifier.ValueText == "Request" &&
                    generic.TypeArgumentList.Arguments.Count == 1 &&
                    SimpleName(generic.TypeArgumentList.Arguments[0]) == "Texture2D" &&
                    call.ArgumentList.Arguments.FirstOrDefault()?.Expression is LiteralExpressionSyntax literal &&
                    literal.IsKind(SyntaxKind.StringLiteralExpression))
                {
                    var key = literal.Token.ValueText.Replace('\\', '/');
                    var receiver = member.Expression.ToString().Replace("global::", "", StringComparison.Ordinal);
                    if (receiver is "ModContent" or "Terraria.ModLoader.ModContent")
                    {
                        var localKey = ModTextureKey(key, name);
                        if (localKey is null) continue;
                        key = localKey;
                    }
                    else if (receiver != "Mod.Assets") continue;
                    CheckTexture(assets, findings, path, line, key);
                }
                else if (member.Name.Identifier.ValueText == "SetDefault" &&
                         (member.Expression is IdentifierNameSyntax { Identifier.ValueText: "DisplayName" or "Tooltip" } ||
                         member.Expression is MemberAccessExpressionSyntax { Expression: ThisExpressionSyntax, Name.Identifier.ValueText: "DisplayName" or "Tooltip" }) &&
                         call.FirstAncestorOrSelf<MethodDeclarationSyntax>() is { Identifier.ValueText: "SetStaticDefaults" } &&
                         call.FirstAncestorOrSelf<ClassDeclarationSyntax>() is { } type &&
                         type.BaseList?.Types.Any(x => TexturedTypes.Contains(SimpleName(x.Type))) == true)
                {
                    findings.Add(new("TML002", path, line, "Legacy DisplayName/Tooltip.SetDefault call.",
                        "For tModLoader 1.4.4, use the generated key in Localization/*.hjson. Keep unrelated SetStaticDefaults code.",
                        Wiki + "Localization#migrating-from-143-to-144"));
                }
            }
        }
        return findings;
    }

    static string? ModTextureKey(string key, string name)
    {
        var separator = key.IndexOf('/');
        return separator > 0 && key[..separator].Equals(name, StringComparison.Ordinal) ? key[(separator + 1)..] : null;
    }

    static string SimpleName(TypeSyntax type) => type switch
    {
        IdentifierNameSyntax id => id.Identifier.ValueText,
        QualifiedNameSyntax qualified => qualified.Right.Identifier.ValueText,
        AliasQualifiedNameSyntax alias => alias.Name.Identifier.ValueText,
        _ => ""
    };

    static void CheckTexture(ILookup<string, string> assets, List<Finding> output, string file, int line, string key)
    {
        if (!AssetPattern().IsMatch(key) || key.Split('/').Any(s => s is "." or "..")) return;
        var suffix = Path.GetExtension(key);
        if (TextureExtensions.Contains(suffix, StringComparer.OrdinalIgnoreCase))
        {
            output.Add(new("TML003", file, line, $"Texture request includes a file extension: {key}.",
                $"Try the extensionless asset key ending in {key[..^suffix.Length]}.", Assets));
            return;
        }

        var matching = assets[key].ToArray();
        if (matching.Any(p => p[..p.LastIndexOf('.')].Equals(key, StringComparison.Ordinal))) return;
        if (matching.Length > 0)
            output.Add(new("TML004", file, line, $"Texture request casing differs from disk: {key}.",
                $"Match the asset's exact path: {SafeLabel(matching[0][..matching[0].LastIndexOf('.')])}.", Assets));
        else
            output.Add(new("TML001", file, line, $"No local texture found for {key}.",
                "Check the sprite path, or add the missing texture. Generated or deliberately optional assets need a manual check.", Assets));
    }

    static List<Finding> ReadLog(string path) => ParseLog(File.ReadLines(path));

    static List<Finding> ParseLog(IEnumerable<string> lines)
    {
        var findings = new List<Finding>();
        var count = 0;
        foreach (var entry in lines)
        {
            count++;
            if (entry.Length > 65536) continue;
            var error = ErrorPattern().Match(entry);
            if (error.Success && CompilerHelp.TryGetValue(error.Groups["code"].Value, out var help))
            {
                var location = LocationPattern().Match(entry[..error.Index]);
                var file = location.Success
                    ? SafeLabel(location.Groups["file"].Value.Replace('\\', '/').Split('/')[^1])
                    : "build-log";
                var line = location.Success && int.TryParse(location.Groups["line"].Value, out int n) && n > 0 ? n : count;
                findings.Add(new(error.Groups["code"].Value, file, line, help.Message, help.Next, help.Source));
            }
            else if (entry.Contains("MissingResourceException:", StringComparison.OrdinalIgnoreCase))
            {
                findings.Add(new("TML101", "build-log", count, "tModLoader reported a missing resource.",
                    "Find the first missing asset in the original log. Check the mod prefix, path, case and whether the asset was included in the build.",
                    Assets));
            }
        }
        return findings;
    }

    [GeneratedRegex(@"\A[A-Za-z_][A-Za-z0-9_]*\z", RegexOptions.CultureInvariant | RegexOptions.NonBacktracking)]
    private static partial Regex NamePattern();
    [GeneratedRegex(@"\A[\p{L}\p{N}_ .'/\-]+\z", RegexOptions.CultureInvariant | RegexOptions.NonBacktracking)]
    private static partial Regex AssetPattern();
    [GeneratedRegex(@"\berror[ \t]+(?<code>(?:CS|MSB)\d{4})[ \t]*:", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking)]
    private static partial Regex ErrorPattern();
    [GeneratedRegex(@"(?<file>[^()\\/:\[\]\r\n]+\.cs)\((?<line>\d+)(?:,\d+){0,3}\)\s*:\s*\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking)]
    private static partial Regex LocationPattern();
}
