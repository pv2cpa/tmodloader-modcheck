# 03. Decide who owns state, then save and sync it

[Handbook home](../ai-modding-playbook.md) · Next: [Debug, test, and release](04-debug-test-release.md)

## Pick a lifetime before picking a hook

For every field ask: **who owns it, when does it reset, should it survive a restart, and who else needs to see it?** Don't put all four concepts in one global static class.

| Example | Typical owner | Reset and persistence |
| --- | --- | --- |
| Equipped charm bonus or current buff flag | `ModPlayer` if a player-specific flag is needed | Reset transient flags in the relevant reset hook, reapply in the active effect. Don't save or transmit values that can be derived reliably from already-synced inputs. |
| Player talent unlock or skill level | `ModPlayer` | Load/save intentional progression with tags. If other peers need it, design a separate sync path and check join/respawn behavior. |
| World boss flag, event progress, or custom seed data | `ModSystem` instance holding world data | Initialize/reset on world boundaries; save world-specific data; sync when required. Do not store per-world flags in a process-wide setting. |
| A machine's inventory or energy at a tile position | `ModTileEntity` | Persist per placed instance, update on the owning side, and test breaking, replacing, save/load and join. |
| Cosmetic preference or balance setting | Client-side or server-side `ModConfig`, depending on real authority | Choose the side that decides the setting. Avoid using it as another save system for player progress. |
| A custom projectile's phase or moving entity behavior | Its entity instance; supported AI state or extra AI sync if needed | Track lifetime and owner. Don't assume a field on one client appears on another. |

Verify hooks in [ModPlayer 1.4.4](https://github.com/tModLoader/tModLoader/blob/1.4.4/patches/tModLoader/Terraria/ModLoader/ModPlayer.cs), [ModSystem 1.4.4](https://github.com/tModLoader/tModLoader/blob/1.4.4/patches/tModLoader/Terraria/ModLoader/ModSystem.cs), [saving with TagCompound](https://github.com/tModLoader/tModLoader/wiki/Saving-and-loading-using-TagCompound), and [config](https://github.com/tModLoader/tModLoader/wiki/Basic-JSON-%26-ModConfigs).

## Save deliberately

- Use the appropriate save/load pair for the owner. Save only data that can't be recomputed. Namespace unrelated state; don't persist every object, static field, or cached reference.
- Use stable tag keys and a version when the format will evolve. Read absent values safely and assign sensible defaults on fresh saves. Handle the previous known format explicitly before assuming the new one. A bad load should not silently wipe a character or world progression.
- Avoid storing numeric content IDs as durable identities unless a supported API documents the mapping. Internal type names are also important: before renaming an item or namespace, verify how you will handle old saves.
- Migration checklist: back up the original save files; test new-world/new-character behavior; load a **copy** from the old version; play briefly; save; reopen; and compare old/new state. Test the same character with another world and vice versa to catch mixed ownership.
- Persistence and synchronization are separate. A tag round-trip on a host proves neither a late joiner sees the state nor a client can legitimately change it.

Example design, **one unlock**: persist an unlocked flag with the player, derive the active bonus each tick from that flag and current equipment, and only add multiplayer messages if other peers need a value they cannot derive. Test a new character, an old save without the tag, the unlocked save, unequip/re-equip, death, and reconnect.

## Multiplayer: decide authority per action

Read [Basic Netcode](https://github.com/tModLoader/tModLoader/wiki/Basic-Netcode) and the specific hook's 1.4.4 source before using a networking guard. “Put it on the server” is right for many world mutations but not a universal fix: some vanilla-compatible player actions and projectile spawns are designed around the owning client.

| Action | Good review question |
| --- | --- |
| Local screen shake, light, tooltip, interface or sound | Does this need to happen at all on a dedicated server? Is the effect cosmetic only? Keep local visual code separate from gameplay state. |
| World event, tile mutation, shared reward, boss progression | Which one authoritative side applies the state change? What does each client need to see after it happens? |
| Player-fired projectile or a new NPC | What do the API docs say about which side calls this hook or owns the spawn? Are you creating the same entity twice? Preserve the correct entity source for the event. |
| Ongoing AI fields or flags | Can existing synchronization carry this, or is extra state needed? Sync at meaningful changes, not blindly each tick. Test an initial snapshot for a late joiner, not just deltas for already-connected clients. |
| A custom message with player input | Is the receiver validating the sender, expected state, range and requested action? Do not accept an arbitrary client instruction to grant rewards or mutate the world. Use matching read/write types and field order on both sides. |

`Main.netMode` can distinguish single-player, multiplayer client and server; `Main.dedServ` is for dedicated-server considerations. Those answer different questions from “does this peer own the entity?” Don't sprinkle a broad guard over every hook: write down the sender, authority, observer and sync trigger first.

### Minimum multiplayer acceptance test

1. Run one local host and one second player on the same version and mod list. Do the action on the host, then on the remote player. Record what the host, owner and observer each see.
2. Repeat immediately or concurrently. Verify one entity spawn or reward per intended action and the same outcome on both peers.
3. Have a player join after the state changed, disconnect, then reconnect. Check spawn ownership, cooldowns, UI and saved state.
4. If you claim dedicated support, repeat on a dedicated server. No graphics, cursor, controller, or local session should be required on that server.
5. If it fails, use a short debug log identifying role, event, and count. Avoid per-tick prints. Remove or throttle diagnostics before shipping.

## World generation: test fresh worlds, not your only world

- Start from [official world-generation examples](https://github.com/tModLoader/tModLoader/wiki/World-Generation). Give the pass a stable name and define when it should run. If you depend on another pass, handle a missing anchor instead of assuming an index exists.
- Keep the modification bounded. Choose coordinates with explicit limits, define failure when no safe location exists, and avoid unbounded placement retries. Test that terrain or structures outside the intended region do not change.
- Don't quietly run new-world generation on an existing world. If a feature needs existing-world support, treat it as a separate migration with backups, a version flag and a way to test safely.
- Verify a fixed seed and sweep several representative seeds, sizes and difficulties. Compare a modded and unmodified control when useful. Once the structure exists, test play, save and reload; a screenshot from generation alone is not proof of persistence.
