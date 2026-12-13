using System.Text.Json;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

record BuildInfo(
    Version Version, string? Side, int RequiredMods, int OptionalMods, bool NoCompile,
    bool HasBuildIgnores, List<Finding> Findings);

static partial class Program
{
    const string MetadataGuide = Wiki + "build.txt#available-properties";
    const string ItemGuide = Wiki + "Basic-Item";
    static readonly JsonSerializerOptions JsonOptions =
        new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, WriteIndented = true };

    static BuildInfo ReadBuildFile(string path)
    {
        Version version = new(1, 0);
        string? side = "Both";
        bool noCompile = false, hasBuildIgnores = false;
        var required = new List<(string Name, int Line)>();
        var optional = new List<(string Name, int Line)>();
        var findings = new List<Finding>();
        int count = 0;
        foreach (var line in File.ReadLines(path))
        {
            count++;
            var equals = line.IndexOf('=');
            if (equals < 0) continue;
            var property = line[..equals].Trim();
            var raw = line[(equals + 1)..].Trim();
            if (raw.Length == 0) continue; // Matches the loader's empty-value behavior.

            switch (property)
            {
                case "version":
                    if (Version.TryParse(raw, out var parsed)) version = parsed;
                    else findings.Add(new("TML005", "build.txt", count,
                        "This mod version is not numeric; tModLoader can fall back to its default.",
                        "Use two to four numeric components, such as 1.2.0. Do not include a v prefix or a prerelease suffix.",
                        MetadataGuide));
                    break;
                case "side":
                    side = new[] { "Both", "Client", "Server", "NoSync" }
                        .FirstOrDefault(role => role.Equals(raw, StringComparison.OrdinalIgnoreCase));
                    if (side is null)
                        findings.Add(new("TML006", "build.txt", count,
                            "This side value is not a documented tModLoader side.",
                            "Use Both, Client, Server or NoSync as appropriate. Verify multiplayer behavior in a two-client test.",
                            MetadataGuide));
                    break;
                case "modReferences":
                case "weakReferences":
                    var list = property == "modReferences" ? required : optional;
                    list.Clear(); // The loader replaces, rather than concatenates, repeated keys.
                    foreach (var entry in raw.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                    {
                        var parts = entry.Split('@');
                        if (parts[0].Length == 0 || parts.Length > 2 ||
                            (parts.Length == 2 && !Version.TryParse(parts[1], out _)))
                        {
                            findings.Add(new("TML007", "build.txt", count,
                                $"Malformed dependency in {property}.",
                                "Use the dependency's internal mod name and, optionally, @ followed by a numeric version.",
                                MetadataGuide));
                        }
                        else list.Add((parts[0], count));
                    }
                    break;
                case "noCompile":
                    noCompile = raw.Equals("true", StringComparison.OrdinalIgnoreCase);
                    break;
                case "buildIgnore":
                    hasBuildIgnores = true;
                    break;
            }
        }

        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (name, line) in required.Concat(optional))
            if (!seen.Add(name)) findings.Add(new("TML009", "build.txt", line,
                "A dependency appears more than once across required and optional references.",
                "Keep one reference for this mod. Choose modReferences if required, weakReferences if optional.",
                MetadataGuide));

        return new(version, side, required.Count, optional.Count, noCompile, hasBuildIgnores, findings);
    }

    static void CheckConventionalItemTexture(ClassDeclarationSyntax item, string name, ILookup<string, string> assets,
        List<Finding> findings, string file)
    {
        if (item.Parent is not (CompilationUnitSyntax or BaseNamespaceDeclarationSyntax) ||
            item.TypeParameterList is not null || item.AttributeLists.Count != 0 ||
            item.Modifiers.Any(SyntaxKind.AbstractKeyword) || item.Modifiers.Any(SyntaxKind.PartialKeyword) ||
            item.BaseList?.Types.FirstOrDefault()?.Type is not { } baseType ||
            baseType.ToString() is not ("ModItem" or "Terraria.ModLoader.ModItem" or "global::Terraria.ModLoader.ModItem") ||
            item.Members.Any(m => m is PropertyDeclarationSyntax { Identifier.ValueText: "Name" or "Texture" } or
                MethodDeclarationSyntax { Identifier.ValueText: "IsLoadingEnabled" })) return;

        var names = item.Ancestors().OfType<BaseNamespaceDeclarationSyntax>()
            .Reverse().Select(n => n.Name.ToString());
        var ns = string.Join('.', names);
        if (ns != name && !ns.StartsWith(name + ".", StringComparison.Ordinal)) return;
        var local = ns == name ? "" : ns[(name.Length + 1)..].Replace('.', '/') + "/";
        local += item.Identifier.ValueText;
        if (!AssetPattern().IsMatch(local)) return;
        var existing = assets[local].ToArray();
        if (existing.Any(p => p[..p.LastIndexOf('.')].Equals(local, StringComparison.Ordinal))) return;
        var line = item.Identifier.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
        if (existing.Length != 0)
        {
            findings.Add(new("TML004", file, line, $"Default item sprite casing differs from disk: {local}.",
                $"Match the asset's exact path: {SafeLabel(existing[0][..existing[0].LastIndexOf('.')])}.", ItemGuide));
        }
        else
        {
            findings.Add(new("TML008", file, line, $"No default item sprite found for {local}.",
                $"The default is based on the namespace and class name. Put the sprite at {local}.png or override Texture deliberately.",
                ItemGuide));
        }
    }

    static int WriteContext(string[] files, BuildInfo build, List<Finding> findings, Version? target, bool json)
    {
        int source = files.Count(p => p.EndsWith(".cs", StringComparison.OrdinalIgnoreCase));
        int textures = files.Count(p => TextureExtensions.Contains(Path.GetExtension(p), StringComparer.OrdinalIgnoreCase));
        int localization = files.Count(p => p.EndsWith(".hjson", StringComparison.OrdinalIgnoreCase));
        var codes = findings.Distinct().GroupBy(x => x.Code, StringComparer.Ordinal)
            .OrderBy(g => g.Key, StringComparer.Ordinal).Select(g => new { code = g.Key, count = g.Count() }).ToArray();
        string[] guardrails = [
            "Use the installed branch's ExampleMod and API; never invent hook signatures.",
            "Keep the patch small. Match sprite keys and generated HJSON localization.",
            "Do not add dependencies or change saves without checking with me first.",
            "Verify a real build; test the feature in a throwaway world, including multiplayer if relevant."
        ];
        if (json)
        {
            Console.WriteLine(JsonSerializer.Serialize(new {
                schemaVersion = 1, mode = "context", scanRules = "1.4.4",
                userSuppliedTmlVersion = target?.ToString(), modVersion = build.Version.ToString(),
                side = build.Side, requiredDependencies = build.RequiredMods, optionalDependencies = build.OptionalMods,
                build.NoCompile, build.HasBuildIgnores,
                inventory = new { csharpFiles = source, textureFiles = textures, hjsonFiles = localization },
                findingCounts = codes, guardrails
            }, JsonOptions));
        }
        else
        {
            Console.WriteLine("# Terraria mod task brief\n");
            Console.WriteLine("- Goal: [one feature or bug]");
            Console.WriteLine("- Done when: [observable in-game result]");
            Console.WriteLine($"- Installed tModLoader version: {target?.ToString() ?? "[copy the version from your game menu]"}; ModCheck scan rules target 1.4.4.");
            Console.WriteLine($"- Mod version: {build.Version}; side: {build.Side ?? "invalid; check build.txt"}; required/optional references: {build.RequiredMods}/{build.OptionalMods}.");
            Console.WriteLine($"- Inventory: {source} C# files, {textures} textures, {localization} HJSON files.");
            Console.WriteLine("- Findings: " + (codes.Length == 0 ? "no supported findings" :
                string.Join(", ", codes.Select(x => $"{x.code} ({x.count})"))));
            if (build.HasBuildIgnores) Console.WriteLine("- buildIgnore is set; inventory is on disk, not a package manifest.");
            if (build.NoCompile) Console.WriteLine("- noCompile is set; the preflight skipped source checks.");
            Console.WriteLine("\n## Guardrails");
            foreach (var line in guardrails) Console.WriteLine("- " + line);
            Console.WriteLine("- Say what still needs an in-game test. Do not upload source or logs.");
        }
        return 0; // A successful handoff is useful even when it reports findings.
    }
}
