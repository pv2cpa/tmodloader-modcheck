using System.Diagnostics;
using System.Text.Json;

if (args.Length != 1) throw new ArgumentException("Pass the path to modcheck.dll.");
var cli = Path.GetFullPath(args[0]);
var temp = Path.Combine(Path.GetTempPath(), "modcheck-smoke-" + Guid.NewGuid().ToString("N"));
var mod = Path.Combine(temp, "DemoMod");
Directory.CreateDirectory(Path.Combine(mod, "Content"));
var checks = 0;
try
{
    File.WriteAllText(Path.Combine(mod, "build.txt"), "displayName = Demo\nversion = 0.1\n");
    File.WriteAllBytes(Path.Combine(mod, "Content", "Sprite.png"), Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+jT/oAAAAASUVORK5CYII="));
    var code = Path.Combine(mod, "Content", "Probe.cs");
    var valid = """"
        using Microsoft.Xna.Framework.Graphics;
        using Terraria.ModLoader;
        public class Probe : ModItem
        {
            public override string Texture => "DemoMod/Content/Sprite";
            public override void SetStaticDefaults()
            {
                // ModContent.Request<Texture2D>("DemoMod/Comment");
                var description = """ModContent.Request<Texture2D>("DemoMod/Quoted")""";
                _ = Terraria.ModLoader.ModContent.Request<Texture2D>(@"DemoMod\Content\Sprite");
                _ = Mod.Assets.Request<Texture2D>("Content/Sprite");
                _ = ModContent.Request<Texture2D>("Terraria/Images/Item_1");
                _ = ModContent.Request<Texture2D>("SomeDependency/External");
                _ = ModContent.Request<Texture2D>($"DemoMod/Content/{nameof(Probe)}");
                #if UNDEFINED
                _ = ModContent.Request<Texture2D>("DemoMod/Inactive");
                #endif
            }
        }
        public class LocalUtility
        {
            public void SetStaticDefaults() => DisplayName.SetDefault("not a tModLoader class");
        }
        """";
    File.WriteAllText(code, valid);
    Directory.CreateDirectory(Path.Combine(mod, "obj"));
    File.WriteAllText(Path.Combine(mod, "obj", "Generated.cs"),
        """class Generated { void M() => ModContent.Request<Texture2D>("DemoMod/Ignore"); }""");
    Check(Run("scan", mod, "--json").Exit == 0, "clean project: valid, dynamic, comments, unrelated and external assets");
    var broken = valid.Replace("DemoMod/Content/Sprite", "DemoMod/Content/NotCheckedIn", StringComparison.Ordinal)
        .Replace("Content/Sprite", "Content/sprite", StringComparison.Ordinal)
        .Replace("// ModContent.Request", """Tooltip.SetDefault("legacy"); // ModContent.Request""", StringComparison.Ordinal)
        .Replace("SomeDependency/External", "DemoMod/Content/Sprite.png", StringComparison.Ordinal);
    File.WriteAllText(code, broken);
    var fail = Run("scan", mod, "--json");
    Check(fail.Exit == 1, "broken project exits 1");
    using var doc = JsonDocument.Parse(fail.Out);
    var findings = doc.RootElement.GetProperty("findings").EnumerateArray().ToArray();
    Check(doc.RootElement.GetProperty("schemaVersion").GetInt32() == 1, "stable JSON schema");
    Check(findings.Length == 4, "only four supported findings, no false positives");
    foreach (var expected in new[] { "TML001", "TML002", "TML003", "TML004" })
    {
        var hit = findings.Single(x => x.GetProperty("code").GetString() == expected);
        Check(hit.GetProperty("file").GetString() == "Content/Probe.cs" &&
            hit.GetProperty("line").GetInt32() > 0 && hit.GetProperty("source").GetString()!.StartsWith("https://"),
            expected + " has file, line and official reference");
    }

    Check(File.ReadAllText(code) == broken, "scan did not edit code");
    Check(Run("scan", temp).Exit == 2, "wrong project path exits 2");
    Check(Run("scan", mod, "--mod-name", "OtherMod", "--json").Exit == 1, "explicit internal name");
    Check(Run("scan", mod, "--json", "--json").Exit == 2, "repeated option exits 2");
    Check(Run("scan", mod, "--json").Out == fail.Out, "JSON output order is deterministic");
    Check(!fail.Out.Contains(temp, StringComparison.Ordinal), "JSON omits absolute project path");

    var log = Path.Combine(temp, "saved.log");
    const string error = """C:\Users\ExampleAccount\DemoMod\Probe.cs(12,4): error CS0115: 'Probe.NewHook()': no suitable method found to override [C:\Users\ExampleAccount\DemoMod\DemoMod.csproj]""";
    File.WriteAllLines(log, [
        error, error,
        "/home/private/Build File.cs(7,11): error CS0246: unknown namespace",
        "error MSB4019: missing project import",
        "[INFO] copied output text; no C# error here",
        "[tML] Terraria.ModLoader.Exceptions.MissingResourceException: private details"
    ]);
    var parsed = Run("log", log, "--json");
    Check(parsed.Exit == 1, "recognized log errors exit 1");
    using var logDoc = JsonDocument.Parse(parsed.Out);
    var entries = logDoc.RootElement.GetProperty("findings").EnumerateArray().ToArray();
    Check(entries.Select(x => x.GetProperty("code").GetString()).Order().SequenceEqual(
        new[] { "CS0115", "CS0246", "MSB4019", "TML101" }), "common errors recognized, repeats deduped");
    var compiled = entries.Single(x => x.GetProperty("code").GetString() == "CS0115");
    Check(compiled.GetProperty("file").GetString() == "Probe.cs" && compiled.GetProperty("line").GetInt32() == 12,
        "preserves Windows filename and source line");
    var linux = entries.Single(x => x.GetProperty("code").GetString() == "CS0246");
    Check(linux.GetProperty("file").GetString() == "Build File.cs" && linux.GetProperty("line").GetInt32() == 7,
        "preserves Unix filename and source line");
    Check(!parsed.Out.Contains("ExampleAccount") && !parsed.Out.Contains("private"),
        "raw log text and absolute paths not repeated");
    File.WriteAllText(log, "info: built successfully\nwarning CS0619: not an error\n");
    Check(Run("log", log).Exit == 0, "unmatched log does not imply a failure");
    Check(Run("--help").Exit == 0 && Run("--version").Out.Trim() == "0.2.0", "help and version");
    var metadata = Path.Combine(mod, "build.txt");
    File.WriteAllLines(metadata, [
        "version = v1.2-alpha", "side = Everyone",
        "modReferences = Duplicate@1.2, WrongVersion@beta",
        "weakReferences = Duplicate",
        "buildIgnore = foo*", "author = DO_NOT_ECHO", "version = 2.4.0"
    ]);
    var defaultItem = Path.Combine(mod, "Content", "DefaultItem.cs");
    const string direct = """
        namespace DemoMod
        {
            namespace Content
            {
                public class DefaultItem : Terraria.ModLoader.ModItem { }
                public class VanillaLook : Terraria.ModLoader.ModItem
                {
                    public override string Texture => "Terraria/Images/Item_1";
                }
                public abstract class BaseItem : Terraria.ModLoader.ModItem { }
                public partial class IncompleteItem : Terraria.ModLoader.ModItem { }
                public class DisabledItem : Terraria.ModLoader.ModItem
                {
                    public override bool IsLoadingEnabled(Terraria.ModLoader.Mod mod) => false;
                }
            }
        }
        """;
    File.WriteAllText(defaultItem, direct);
    var scan2 = Run("scan", mod, "--json");
    using var projectDoc = JsonDocument.Parse(scan2.Out);
    var newFindings = projectDoc.RootElement.GetProperty("findings").EnumerateArray().ToArray();
    foreach (var expected in new[] { "TML005", "TML006", "TML007", "TML009" })
        Check(newFindings.Any(x => x.GetProperty("code").GetString() == expected &&
            x.GetProperty("file").GetString() == "build.txt"), expected + " shows config line");
    Check(newFindings.Count(x => x.GetProperty("code").GetString() == "TML008") == 1 &&
        scan2.Out.Contains("Content/DefaultItem"), "default-item check skips overrides, abstract, partial and disabled classes");
    File.Copy(Path.Combine(mod, "Content", "Sprite.png"), Path.Combine(mod, "Content", "DefaultItem.png"));
    Check(!Run("scan", mod, "--json").Out.Contains("TML008"), "matching namespace-based item sprite clears finding");

    var brief = Run("context", mod, "--tml-version", "1.4.4.9", "--json");
    Check(brief.Exit == 0, "context succeeds even with findings");
    using var contextDoc = JsonDocument.Parse(brief.Out);
    var context = contextDoc.RootElement;
    Check(context.GetProperty("userSuppliedTmlVersion").GetString() == "1.4.4.9" &&
        context.GetProperty("modVersion").GetString() == "2.4.0", "installed version kept separate from mod version");
    Check(context.GetProperty("inventory").GetProperty("csharpFiles").GetInt32() == 2 &&
        context.GetProperty("inventory").GetProperty("textureFiles").GetInt32() == 2,
        "context inventory skips generated files");
    Check(!brief.Out.Contains("DO_NOT_ECHO") && !brief.Out.Contains("Duplicate") &&
        !brief.Out.Contains("Probe.cs") && !brief.Out.Contains(temp),
        "context avoids source names, dependency names, author and private paths");
    Check(Run("context", mod).Out.Contains("[copy the version from your game menu]") &&
        Run("context", mod, "--tml-version", "preview custom text").Exit == 2,
        "context leaves version unknown unless provided and validates version syntax");
    File.AppendAllText(metadata, "noCompile = true\n");
    Check(!Run("scan", mod, "--json").Out.Contains("TML002"), "noCompile skips source checks");

    Console.WriteLine($"Passed {checks} CLI checks.");
}
finally { Directory.Delete(temp, recursive: true); }

void Check(bool ok, string label)
{
    if (!ok) throw new Exception("Failed: " + label);
    checks++;
    Console.WriteLine("PASS " + label);
}

(int Exit, string Out) Run(params string[] arguments)
{
    var start = new ProcessStartInfo("dotnet") { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
    start.ArgumentList.Add(cli);
    foreach (var value in arguments) start.ArgumentList.Add(value);
    using var process = Process.Start(start) ?? throw new Exception("Could not start ModCheck.");
    var stdout = process.StandardOutput.ReadToEndAsync();
    var stderr = process.StandardError.ReadToEndAsync();
    if (!process.WaitForExit(20000)) { process.Kill(entireProcessTree: true); throw new Exception("CLI timed out."); }
    if (process.ExitCode > 2) throw new Exception("CLI crashed: " + stderr.GetAwaiter().GetResult());
    return (process.ExitCode, stdout.GetAwaiter().GetResult());
}
