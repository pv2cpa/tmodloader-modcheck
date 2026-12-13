# Lantern Trail: one feature you can test

This example adds a craftable accessory that emits light while equipped and respects the accessory visibility toggle. It uses the existing vanilla torch texture; no art is redistributed. This example is separate from the deliberately broken [ModCheck demo](../DemoMod/Content/ExampleCharm.cs).

1. In tModLoader 1.4.4, create a scratch mod named **LanternTrail** via **Workshop → Develop Mods → Create Mod**. Use its generated project and keep the generated mod class. If that name already exists, create a different scratch mod and update the namespace and localization filename to match.
2. Copy the example's [item code](Content/Items/LanternCharm.cs) and its [localization file](Localization/en-US_Mods.LanternTrail.hjson) into the matching folders. If the skeleton already has that HJSON file, merge the item entry instead of replacing it. The example [build.txt](build.txt) is illustrative; keep your generated author and metadata.
3. Run ModCheck on the mod folder, then **Build + Reload** in the game. At a workbench, use three torches and one Fallen Star to craft the charm. In a dark spot, check that light appears while equipped, disappears when hidden or removed, and returns when shown again. Keep a torch as a vanilla control. Confirm the tooltip and name are readable in English.
4. Try the same action while hosting with a second player. Test what each client actually sees rather than promising everyone sees the same light. No custom packets or saved fields are required for this example.

The source compiles against an installed tModLoader 1.4.4.9 reference build. Building against the API is not a game launch or a multiplayer test. See the [handbook](../../docs/ai-modding-playbook.md) for what to verify yourself.
