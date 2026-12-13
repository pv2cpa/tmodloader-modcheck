# Make a Terraria mod with an AI without getting stuck

## Start with one playable slice

1. Use **Workshop → Develop Mods** to create a skeleton for the installed tModLoader branch. Build it once before adding custom code. If you are adding to an existing mod, commit a working baseline and note how you built it.
2. Choose one thing you can see or test in-game: e.g. one accessory, its recipe, name, tooltip, and an effect you can measure. Do not ask for a system, ten items, and a boss in one pass.
3. Generate a task brief with `modcheck context "path/to/YourMod"`. Add your installed version, the behavior you want, allowed dependencies, and two acceptance checks. Review the brief before sharing. Give the agent the smallest example files it needs, not an entire private project or a full log.
4. Ask it to locate a matching implementation in the **same branch** of [ExampleMod](https://github.com/tModLoader/tModLoader/tree/1.4.4/ExampleMod) or the [official source](https://github.com/tModLoader/tModLoader/tree/1.4.4/patches/tModLoader/Terraria/ModLoader). This guide targets **1.4.4**; for another branch, verify the corresponding files before copying signatures.

## A prompt you can paste

~~~text
Goal: Add one accessory, Lantern Charm. It provides light while equipped.
Done when: It has a visible sprite, name and tooltip; the effect stops when
unequipped; there is one craftable recipe and no new dependencies.
Installed tModLoader: [paste exact version and branch].
Before editing, link a close ExampleMod reference and name the exact hooks.
Use an intentional vanilla sprite or the real asset I provide. Do not invent
IDs, sprite files, hooks or dependencies. Leave unrelated files alone.
Run ModCheck and the normal build. Report what passed and what I still need
to check in the game. Do not modify saves or upload files.
~~~

## Verify the change in this order

| Gate | What to check |
| --- | --- |
| Source scan | Run ModCheck. For a normal `ModItem`, the namespace and class determine the default sprite path. For a custom path, check its exact case. Use [HJSON localization](https://github.com/tModLoader/tModLoader/wiki/Localization) and check the generated keys after building. |
| Real build | Build with the normal tModLoader workflow from your trusted checkout. Investigate the first actionable compiler error, not every cascade. Use `modcheck log` on saved output. Read any unsupported errors yourself. |
| Load | Start with a throwaway character and world. Check that the mod loads and the asset appears. If it fails, find the first relevant exception in [client.log](https://github.com/tModLoader/tModLoader/wiki/Basic-tModLoader-Usage-FAQ#reading-clientlog). Share a redacted excerpt, not the whole file. |
| Play | Verify activation, removal/reset, crafting and a vanilla control case. For persisted state, save and reload. Back up important saves before testing migrations. |
| Multiplayer | For shared world state or new entities, identify which side owns each mutation using [Basic Netcode](https://github.com/tModLoader/tModLoader/wiki/Basic-Netcode). Test host and a second client; if supported, separately test a dedicated server. Ensure rendering/audio is not required on the dedicated server. Check for double spawns and reconnect behavior. |

A passing scan is not a build, a passing build is not an in-game test, and single-player success is not multiplayer proof.

## Which docs to hand to the AI

- [Basic item](https://github.com/tModLoader/tModLoader/wiki/Basic-Item) and [recipes](https://github.com/tModLoader/tModLoader/wiki/Basic-Recipes)
- [Assets](https://github.com/tModLoader/tModLoader/wiki/Assets) and [localization](https://github.com/tModLoader/tModLoader/wiki/Localization)
- [Build metadata and required/optional dependencies](https://github.com/tModLoader/tModLoader/wiki/build.txt)
- [Migration guide](https://github.com/tModLoader/tModLoader/wiki/Update-Migration-Guide) for obsolete calls, not old forum snippets
