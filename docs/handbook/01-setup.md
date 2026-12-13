# 01. Set up a reproducible mod project

[Handbook home](../ai-modding-playbook.md) · Next: [Build content](02-content.md)

## Identify what you're actually targeting

The Terraria game version, tModLoader release string, Steam branch, and your mod version are different things. Record the installed tModLoader version shown in the game, whether you use stable or preview, your OS, and the .NET SDK used to build. Record required mods and their versions separately. If you can't see a version, say it's unknown; don't guess from when the project was created.

| What you found online | What to do |
| --- | --- |
| tModLoader 1.3 / legacy code | Treat it as migration input. Old item fields, hooks, recipes, and localization examples may not compile. |
| tModLoader 1.4.4 | Start with [1.4.4 ExampleMod](https://github.com/tModLoader/tModLoader/tree/1.4.4/ExampleMod) and the [1.4.4 loader source](https://github.com/tModLoader/tModLoader/tree/1.4.4/patches/tModLoader/Terraria/ModLoader). Check against your installed assembly if a signature differs. |
| A newer branch, preview, or a post without a version | Look up the same feature on your installed branch. Consult the [migration guide](https://github.com/tModLoader/tModLoader/wiki/Update-Migration-Guide). Don't assume an API exists on stable just because a search result shows it. |

Keep a small developer note with the branch, official reference link, exact build command and known blockers. The agent reads it before editing. When upgrading, make the upgrade a separate change: back up saves, update your reference links, build, and test existing behavior before adding features.

## Create and build the baseline

1. Launch **tModLoader**, not vanilla Terraria. Open **Workshop → Develop Mods → Create Mod**. Choose a distinct internal identifier such as `LanternTrail`. The friendly display name can have spaces; don't casually rename the internal identifier later.
2. Use the in-game open-source-folder action to find `ModSources`. On Windows it is normally under the tModLoader data folder within Documents; the in-game action avoids guessing paths or picking a different Documents folder. Open the **mod's root folder** in your editor, not the Terraria install or the full saves directory.
3. Follow the [.NET SDK setup in the official guide](https://github.com/tModLoader/tModLoader/wiki/Basic-tModLoader-Modding-Guide) for your branch. For 1.4.4 development this guide uses .NET 8. Running the prebuilt ModCheck ZIP and compiling a mod are separate tasks: the ZIP needs the runtime; the mod toolchain needs the appropriate SDK.
4. **Build + Reload** the unmodified skeleton. Enable it in your test setup, load a throwaway world, and reproduce the baseline. If it fails, capture the earliest meaningful build or load error before modifying the project. A fresh skeleton failing usually points to setup or references, not your gameplay code.
5. Commit the baseline in Git. Work on a branch for each testable change; read `git diff` before accepting an agent's edits. Keep build outputs, saves, private logs, and credentials out of commits. Don't give the agent a workspace rooted above the files it needs.

## Files to recognize

| File or folder | What it means |
| --- | --- |
| `build.txt` | Mod metadata including version, side, and dependencies. This isn't where you install NuGet packages. Use the documented key spelling. |
| `*.csproj` and `tModLoader.targets` | Build configuration and tModLoader references. Keep the generated imports. If a fresh skeleton builds but a cloned project can't resolve the import, compare project placement and the generated import before editing. Avoid committing machine-specific absolute paths. |
| `Content/` or feature folders | C# and assets. Project layout is flexible; namespace-based default textures still have to resolve. A file name by itself is not the texture key. |
| `Localization/*.hjson` | Player-facing strings. Let a successful build produce keys, then fill the correct leaf entries. Don't overwrite existing translations. |
| `description.txt`, Workshop description, icons | What people see when browsing the mod. Review visibility, attribution, compatibility and metadata before publishing. |
| `bin/`, `obj/`, `*.tmod` and logs | Outputs, not the source of truth. Preserve useful logs privately, not inside the public source tree. |

[Official skeleton and build workflow](https://github.com/tModLoader/tModLoader/wiki/Basic-tModLoader-Modding-Guide) · [Build metadata](https://github.com/tModLoader/tModLoader/wiki/build.txt) · [Git and mod management](https://github.com/tModLoader/tModLoader/wiki/Intermediate-Git-%26-mod-management)

## Make the agent's build claims precise

From an extracted ModCheck release folder (replace paths with yours):

~~~sh
dotnet modcheck.dll context "/path/to/YourMod"
dotnet modcheck.dll scan "/path/to/YourMod" --json
dotnet modcheck.dll log "/path/to/saved-build.log" --json
~~~

- Give the agent the installed branch, a task brief, and one analogous file. This is usually better than pasting your whole repository or letting it scan your saves.
- Use your normal tModLoader build method as the reference. A plain C# compilation against correctly referenced assemblies can prove that a method exists; it doesn't prove a .tmod was packaged, loaded, or played.
- Inspect a project file before running someone else's build. MSBuild can execute tasks; don't run arbitrary code or installers simply because an AI suggested them. Never add a random DLL to get rid of a red squiggle without checking what it is.
- Keep role and dependency assumptions in the task brief. Tell the agent whether a feature must support single-player, host-and-play, a dedicated server, or only the local client.

If a build works in-game but not in your editor, fix the editor/SDK/project reference problem separately. If neither builds, start at the [failure-stage table](04-debug-test-release.md#find-the-failure-stage).
