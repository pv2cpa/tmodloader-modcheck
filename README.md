# ModCheck for tModLoader

**Catch bad Terraria mod suggestions before launching the game.** ModCheck is a small, read-only command-line tool for tModLoader **1.4.4** projects. It prints a file, line, suggested next step and official reference. The same report is available as JSON for an AI coding assistant or CI.

**Why not just build?** Missing sprite paths are strings; they can compile and still fail when tModLoader loads the asset. ModCheck compares supported local requests to what's actually on disk. For problems the compiler *does* catch, it turns a saved log into a short, shareable set of hints without repeating raw log lines or absolute machine paths.

## Quick start

Download `ModCheck-v0.3.0.zip` from [Releases](https://github.com/pv2cpa/tmodloader-modcheck/releases), extract it, and run this in the extracted directory with the [.NET 8 runtime](https://dotnet.microsoft.com/download/dotnet/8.0) installed. No SDK or administrator access is needed for the release ZIP.

~~~sh
dotnet modcheck.dll context "/path/to/YourMod"
dotnet modcheck.dll scan "/path/to/YourMod"
~~~

Use `dotnet modcheck.dll log "path/to/build.log"` to read supported build errors.

## Try the demo

Install the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0), then run from the root of this repo:

~~~sh
dotnet restore src/ModCheck.csproj --locked-mode
dotnet build src/ModCheck.csproj -c Release --no-restore
dotnet src/bin/Release/net8.0/modcheck.dll scan examples/DemoMod --json
dotnet src/bin/Release/net8.0/modcheck.dll log examples/build.log.txt
~~~

The demo deliberately reports an old localization call, missing sprites and an imaginary override. For your own mod, replace `examples/DemoMod` with the directory containing `build.txt`. If the checkout folder differs from the mod's internal name, add `--mod-name MyMod`.

## Coding assistant and editor integrations

- **MCP:** give a stdio-capable assistant three read-only tools for a single mod folder.
- **HTTP API:** connect custom local editors or scripts to the same engine with a bearer token.

[Setup instructions, MCP tools, and HTTP endpoints](docs/integrations.md)

## Use it with an AI coding assistant

1. Run `modcheck context <mod-folder>` for a copyable task brief. Add `--tml-version 1.4.4.9` (replace with your installed version) and `--json` for structured output. The brief includes counts, version and side metadata, and guidance, not code, filenames, author fields, dependency names or log excerpts.
2. Use the [AI-assisted tModLoader handbook](docs/ai-modding-playbook.md) for versioned setup, API selection, assets, saves, multiplayer, debugging and release. Try the [Lantern Charm example](examples/LanternTrail/README.md) for one complete feature.

Start with the [copyable agent instructions](examples/agent-instructions.md). After editing code, have the assistant run `scan --json` with the mod path. If a regular build fails, run `log --json` with the saved build output. Review the proposed patch, then run your real build and test in tModLoader.

ModCheck itself works offline after dependency restore. It doesn't run any of the scanned project's build tasks, launch the game, edit code, send data or need an AI subscription.

## What it checks

| Code | What it reports |
| --- | --- |
| TML001 | A local literal sprite request or supported `Texture` override points to a texture not found on disk. |
| TML002 | A direct `DisplayName.SetDefault` or `Tooltip.SetDefault` call inside `SetStaticDefaults` on supported tModLoader types; use [HJSON localization](https://github.com/tModLoader/tModLoader/wiki/Localization#migrating-from-143-to-144). |
| TML003 | A local sprite request includes a file extension instead of an [asset key](https://github.com/tModLoader/tModLoader/wiki/Assets#retrievingrequesting-assets). |
| TML004 | The casing of a local sprite request differs from the file on disk. |
| TML005–TML007, TML009 | Invalid mod version or side, malformed dependency version, or duplicate dependency. |
| TML008 | A straightforward `ModItem` appears to be missing its namespace-based default sprite. |
| TML101 | A saved log contains tModLoader's missing-resource exception. |
| CS0115, CS0234, CS0246, CS1061, CS0619, MSB4019 | A saved log contains a supported compiler or MSBuild error. |

Scope is deliberately narrow: explicit local `ModContent.Request<Texture2D>(...)`, `Mod.Assets.Request<Texture2D>(...)` and literal expression-bodied `Texture` overrides on supported content types. It skips computed paths, another mod's assets, generated code folders and symlinks/junctions. Default sprite checks are limited to simple, top-level ModItem classes with no custom name, texture, or loading override. It does not resolve C# symbols, evaluate project defines, apply build exclusions, decode sprite files or validate the game at runtime. Unknown log errors are not diagnosed. Treat a clean result as “no supported findings,” not “the mod works.”

JSON output is `{"schemaVersion":1,"mode":"scan","findings":[...]}`. Locations are mod-relative for scans, and basename-only from compiler logs when available. For scan and log, exit codes are `0` no supported findings, `1` findings, and `2` invalid input or read error. A successful context export exits `0` even if it summarizes findings.

## Contribute

Run the integration checks with:

~~~sh
dotnet run --project tests/Smoke.csproj -c Release -- src/bin/Release/net8.0/modcheck.dll
~~~

For a suggested rule, bring a small failing example, the tModLoader version tested and a nearby working example that should stay quiet. Please remove private paths, full logs and unpublished mod files from public reports. ModCheck is independent and not affiliated with Terraria or the tModLoader team.

MIT licensed.
