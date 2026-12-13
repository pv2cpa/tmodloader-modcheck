# 04. Debug the actual failure, then release deliberately

[Handbook home](../ai-modding-playbook.md) · Next: [Prompts and review](05-ai-workflow.md)

## Find the failure stage

Keep the last known working commit. Change one variable at a time. Identify the **first error in the relevant stage**, not a random error at the end of the log.

| Symptom | First check | What proves the fix |
| --- | --- | --- |
| Editor can't resolve Terraria or `tModLoader.targets` | Build a fresh skeleton and compare the project location/import and SDK with the real mod. Don't hardcode shared repository paths to one PC. | The unchanged project builds with the intended tModLoader references. |
| `CS0115` override doesn't exist | Compare your branch's base type, hook name, parameters, and return type. Dropping `override` can leave a dead method that compiles. | Hook matches installed API and the expected behavior actually runs. |
| `CS0234` / `CS0246` namespace or symbol missing | Decide whether it's a wrong branch, missing import, or real missing dependency. Search actual local code and versioned upstream. | Correct symbol resolves without unrelated package additions. |
| `CS1061` member missing or `CS0619` obsolete | Inspect the receiver type and migration note. Check an official example of the replacement. | Real build works and behavior matches; removing the call isn't automatically a fix. |
| Build succeeds but load fails or sprite is invisible | Check first load exception, exact asset key/case, included asset file, and required mods. For animating assets, check frame layout separately. | The packaged mod loads and draws in a test world. |
| Item name/tooltip is blank or wrong language | Confirm generated localization key, filename/culture, and HJSON nesting. Locate the same key in the default locale. | The expected text appears in-game in the intended locale. |
| Recipe, drop, or effect never triggers | Verify registration hook, enable state, conditions and exact spawn/use path. Add temporary logs at the event boundary rather than asserting the hook ran. | Feature triggers once under the intended conditions and not under the control condition. |
| Works solo, duplicates or desyncs online | Compare host/client roles, who originally spawned it, join snapshots and repeated inputs. | Host + second player agree; check reconnect and dedicated server where applicable. |
| Slow or stuttering | Reproduce with a fixed scene and limited mods; measure for a fixed duration before changing code. Inspect per-tick allocation, asset requests, world scans, packets and log spam. | Same scene, same measurement method, better timing and unchanged behavior. |

Use [official logging guidance](https://github.com/tModLoader/tModLoader/wiki/Logging) and [the usage FAQ](https://github.com/tModLoader/tModLoader/wiki/Basic-tModLoader-Usage-FAQ) to find client/server logs. `modcheck log` maps supported compiler errors from a saved file; it does not diagnose all exceptions. Record whether the build command exited, loading began, and the feature ran. Redact machine paths, account names, world/character names and personal data before sharing a log excerpt.

### A usable bug report

~~~text
tModLoader version/branch and OS:
Mod commit or version; other mods and versions enabled:
Expected vs observed:
Exact reproduction starting from a scratch world:
First relevant error and file:line (redacted):
What I already tried, and a similar case that still works:
Solo / host / remote client / dedicated:
~~~

To bisect a regression, keep the same version, test world, mods and repro across commits. Verify the previous known good snapshot first. If you compare many commits, test a copy of saves rather than opening one valuable world under incompatible versions.

## A practical acceptance matrix

| Claim | Minimum check |
| --- | --- |
| “The code compiles” | Record branch, command, exit result and warnings. If you used a reference-only build, say so. |
| “The mod loads” | Build/package the intended mod and load it in tModLoader with the advertised dependencies. Check a real asset and an in-game action. |
| “It plays correctly” | Verify initial use, repeat use, a negative/control case, limits and removal or expiry. Try it with the mod enabled after a reload. |
| “Progress is saved” | Test fresh state, save/reopen, and a backup copy from the previous release. Check missing optional fields and two different worlds/players where relevant. |
| “Multiplayer works” | Test host and remote player initiating the action, a late joiner, reconnect and dedicated mode if promised. |
| “Performance improved” | Compare the same workload and hardware with measurements, then check that function and state are unchanged. |

Use tiny unit tests for pure formulas, parsing, transitions and rules where you can. Test game hooks at the integration or in-game level. CI shouldn't require user save files, a logged-in Steam profile, or a public deployment just to validate a patch. A green checkmark proves the checks that actually ran, not all rows in this matrix.

## Release checklist

1. **Version and baseline.** Bump the numeric `version` in `build.txt` for the intended update. Document supported tModLoader branches, required mods versus optional integrations, and any migration or compatibility warnings. Compare the exact release commit with the last tested one.
2. **Verify what ships.** Build the final artifact, inspect included content, and test it in a cleaner setup instead of only the developer's usual mod pack. Check names, tooltips, icons, credits, licensing, recipe and asset paths. Verify no private project data, test logs, copied game art, or unrelated assets are bundled.
3. **Protect saves.** If you change data format or content identities, test old-to-new on copies and include clear backup or rollback guidance. An older build may not read a save upgraded by a newer build.
4. **Prepare Workshop metadata separately.** Use the publish workflow for the installed branch in the [official modding guide](https://github.com/tModLoader/tModLoader/wiki/Basic-tModLoader-Modding-Guide). Read the actual visibility, ownership, preview, icon, and version requirements before submitting. GitHub source and Steam Workshop publication are separate actions. Review which listing you are updating.
5. **Check the delivery.** Confirm the intended listing and displayed version, install as a different player or clean profile where practical, and record what was verified. Give testers one concrete scenario and a redacted-report template rather than “tell me if it works.”

Look for the simplest safe fix first, but don't hide runtime bugs with empty catches, fake assets, removed hooks, or disabling the failing checks. These usually turn an actionable error into a harder-to-debug game behavior.
