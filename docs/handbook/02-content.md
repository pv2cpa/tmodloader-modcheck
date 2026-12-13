# 02. Pick the right API and build a playable slice

[Handbook home](../ai-modding-playbook.md) · Next: [State and multiplayer](03-state-and-multiplayer.md)

## Choose the smallest owner for the behavior

A hook is a method tModLoader invokes at a specific moment. Find the owner and moment first. An AI can write valid C# in a hook that never runs for your scenario.

| Goal | Start with | First playable check |
| --- | --- | --- |
| Add an item, accessory, or consumable | `ModItem`; `SetDefaults` for item stats, `UpdateAccessory` for an equipped effect | Get it, equip or use it, and verify removal or consumption. [Basic item](https://github.com/tModLoader/tModLoader/wiki/Basic-Item) |
| Change selected existing items | `GlobalItem`; filter which entities you affect and avoid applying bonuses twice | A targeted vanilla item changes; a nearby control item doesn't. [1.4.4 GlobalItem source](https://github.com/tModLoader/tModLoader/blob/1.4.4/patches/tModLoader/Terraria/ModLoader/GlobalItem.cs) |
| Craft an item or gate progression | `ModItem.AddRecipes` or `ModSystem.AddRecipes`, recipe groups and conditions as needed | Exact ingredients, correct station, intended progression gate. [Recipe guide](https://github.com/tModLoader/tModLoader/wiki/Basic-Recipes) |
| Add a moving hitbox, summon, or special attack | `ModProjectile`; verify the item hook that creates it, the source, and ownership | One spawn per use, correct distance/collision/expiry, and no second spawn on the other peer. [Projectile guide](https://github.com/tModLoader/tModLoader/wiki/Basic-Projectile) |
| Add a buff/debuff or timed status | `ModBuff` for the status; `ModPlayer` for your player's custom effect state if needed | Status applies, expires, and doesn't leak to the next tick or player. [ExampleMod content](https://github.com/tModLoader/tModLoader/tree/1.4.4/ExampleMod/Content) |
| Add an enemy, boss, summon item, or loot | `ModNPC` for new enemies, `GlobalNPC` for vanilla ones, loot rules for drops | Spawn once, survive a clean phase change, and verify drop/respawn behavior. [NPC guide](https://github.com/tModLoader/tModLoader/wiki/Basic-NPC), [loot rules](https://github.com/tModLoader/tModLoader/wiki/Basic-NPC-Drops-and-Loot-1.4) |
| Add placeable furniture or a machine | `ModTile` plus a placing item; `ModTileEntity` only if each placed instance owns additional state | Place, interact, break, confirm drops, then save/reload and test two distinct instances. [Tiles](https://github.com/tModLoader/tModLoader/wiki/Basic-Tile), [tile entities](https://github.com/tModLoader/tModLoader/wiki/Basic-Tile-Entity) |
| Add a feature to newly generated worlds | `ModSystem.ModifyWorldGenTasks` and a scoped generation pass | Test controlled seeds and world sizes; existing worlds remain unchanged unless migration is an explicit feature. [World generation](https://github.com/tModLoader/tModLoader/wiki/World-Generation) |
| Add a HUD, screen, or keybind | Client-side UI; `ModKeybind` registered by the mod and an appropriate input hook; keep rendering separate from game rules | Toggle, resize, change UI scale, and check pause/menu/world exit. [UI elements](https://github.com/tModLoader/tModLoader/wiki/Basic-UI-Element), [1.4.4 ModKeybind source](https://github.com/tModLoader/tModLoader/blob/1.4.4/patches/tModLoader/Terraria/ModLoader/ModKeybind.cs) |
| Let players tune options | `ModConfig`; choose client preference versus server-authoritative config | Change a setting, reconnect or reload as required, and compare client and host. [ModConfig guide](https://github.com/tModLoader/tModLoader/wiki/Basic-JSON-%26-ModConfigs) |

## Recognize the different kinds of defaults

- `SetStaticDefaults` is the place for applicable **type-wide** setup, such as entries in ID sets. Prefer built-in sets and public hooks over reflection, detouring, or editing global arrays in unrelated code.
- `SetDefaults` configures applicable **instance** defaults, such as dimensions or item stats. It can run many times. It isn't a reliable one-time trigger for giving items, changing the world, or registering recipes.
- `UpdateAccessory` and many AI, draw, and update hooks run repeatedly. Reapply a transient bonus where appropriate, but don't repeatedly subscribe to events, send packets, load assets, write files, or allocate expensive objects. Tie expensive work to actual state changes and measure before optimizing.
- `AddRecipes` defines crafting, not item defaults. Use named IDs and typed helpers. Don't invent numeric IDs or call recipe registration from a per-tick hook.

If you need to adapt vanilla behavior, identify the closest official example and decide what you intend to inherit. Cloning defaults doesn't prove a custom item or NPC behaves exactly like vanilla; inspect the relevant hooks and test a control.

## Read enough C# to catch a bad patch

| If the assistant says… | What to check |
| --- | --- |
| “Override the hook” | The base class offers that exact name, return type and parameter list in the installed API. Adding a new same-named method is not the same thing. |
| “Use a static field” | All players, worlds or item instances in the process share it. Is that really the scope you want? |
| “Pass by ref” | The hook lets your code modify the caller's variable. Be deliberate about changing it and don't drop the modifier from the override signature. |
| “Use the entity's ID” | Distinguish a content type (what kind of item), an entity slot (which instance right now), and a persistent identity. Do not treat runtime slots as save keys. |
| “Only once” | Say once per use, per entity, per player, per world, or per session. Per-update code without an explicit gate can run repeatedly. |
| “It compiles” | Ask whether the hook actually fired in the intended game situation, whether the patch handled null/invalid entities, and whether control behavior stayed unchanged. |
## Sprites, names, and sound are part of the feature

- A simple `ModItem`'s default texture comes from the namespace and class. With `LanternTrail.Content.Items.LanternCharm`, the default points to `Content/Items/LanternCharm.png` relative to the mod. If you put art elsewhere, deliberately override `Texture` or request an extensionless asset key. Preserve exact casing, including on Windows.
- During prototyping you can reference suitable vanilla art via an API path without copying or redistributing game assets. Use your own or appropriately licensed art for distributable assets; note its origin and license.
- Check sprite dimensions, frame layout, origin, and draw behavior in-game. An image can exist and load but still animate incorrectly. For tiles, test dimensions and placement/framing, not just the file name.
- Keep user-facing text in [HJSON localization](https://github.com/tModLoader/tModLoader/wiki/Localization). Start with the generated keys; add display name and tooltip there. Avoid legacy `DisplayName.SetDefault` snippets from older branches. If an item class is renamed, review generated keys and save compatibility, not just C# references.
- [Assets](https://github.com/tModLoader/tModLoader/wiki/Assets) and [sounds](https://github.com/tModLoader/tModLoader/wiki/Basic-Sounds) have load-time and client-only considerations. Request assets once at a suitable lifetime. A dedicated server shouldn't require a texture, UI, audio device, or local mouse input.

## Try a feature small enough to finish

Use the [Lantern Charm example](../../examples/LanternTrail/README.md). It is one item, one recipe, one localized tooltip, and one cosmetic effect. First test its unchanged behavior. Then change a single input, such as ingredient count or light amount, and rerun the same checks. This separates a working toolchain from an AI-generated feature.

For larger mods, use vertical slices rather than building a framework first. A boss slice might be: summon item → one attack → clean despawn → one testable drop. Add phases, balance, sprites, and progression only once that loop works. A skill system slice might be: one unlock → one saved field → one client-visible effect → reload test, then expand.
