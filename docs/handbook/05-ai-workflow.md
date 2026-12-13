# 05. Use an AI without handing it the whole project

[Handbook home](../ai-modding-playbook.md)

## Give it the right context

Run `modcheck context` and fill in the missing goal and installed version. Share the relevant class, one working neighbor, and one official example from the matching branch. Include measurements, effect duration, unlock conditions, test steps, and whether multiplayer or save compatibility matters. Ask the assistant to distinguish what it read in the API from what it is inferring.

A good work item has one observable result, explicit non-goals, and a control case. “Mining a correctly placed tile gives exactly one item; breaking adjacent vanilla tiles is unchanged” is much better than “finish tiles.” Use the copyable [agent instructions](../../examples/agent-instructions.md) in your own project and make paths/version real.

## Prompt: implement one feature

~~~text
Installed tModLoader branch/version and OS: [...]
Goal: [one action, what the player sees, exact condition and outcome].
Do not change: [save format, unrelated systems or dependencies].
Start at: [file/class in my mod] and [official same-branch example].
Before coding, give me the base type, exact hook signatures and what calls them.
If an API can't be verified, say so rather than guessing.
Implement the smallest patch. Include correct asset and generated HJSON paths.
Run ModCheck, then the normal build if available.
Done when: [positive case], [negative/control], [repeat/removal case].
Report each test as passed, failed, or not run. Never claim an in-game test
was run just because source compiled.
~~~

## Prompt: debug a failure without making it worse

~~~text
Last working commit: [...]
Expected/observed: [...]
Reproduction in scratch world: [...]
tModLoader branch/version and relevant enabled mods: [...]
Redacted first error and file:line: [...]
Identify the failure stage (edit/build/package/load/play/network) and compare
the actual installed API with the hook or asset path. Suggest the smallest
evidence-backed change. Preserve the old behavior that still works.
Do not remove an override, add a placeholder texture, mute the error, install
a dependency, or rewrite a subsystem to make the symptom disappear.
Show a positive and negative test and tell me what you could not verify.
~~~

## Prompt: design a save or multiplayer feature

~~~text
Feature and who needs to see it: [...]
Scope: player / world / placed tile / client setting / live entity.
Support: solo, host/remote, dedicated [choose explicit targets].
Before patching, show a table of fields, owner, resets, persistence and sync.
Which side initiates and validates the action? Which peer applies it?
What does a late joiner receive, and how do we avoid a repeated reward/spawn?
Use the exact hooks from my installed branch. Start with one state transition.
Test on scratch copies; do not inspect, change, or migrate my real saves.
Notation for results: local / host / remote / reconnect / migrated save;
use “not run” rather than assuming coverage.
~~~

## Prompt: review a patch before merging

~~~text
Review this diff against the last known good build on [exact version/branch].
Rank findings by actual impact, point to file:line, and give one realistic repro.
Check invented APIs; incorrect asset/HJSON keys; repeated hooks;
world/player state ownership; save compatibility; multiplayer authority;
and added dependencies, external calls or unrelated churn.
Do not rewrite the patch yet. Separate verified failures from hypotheses.
Give one focused test for each serious finding and state the limits of review.
~~~

## Prompt: upgrade the tModLoader branch

~~~text
Current installed branch/version: [...]
Target branch/version and official migration guide: [...]
Start from a working commit and backups. Inventory obsolete APIs and blocked
dependencies, then make a mechanical compile pass separate from gameplay edits.
If you recommend a migration tool, show what it changes rather than accepting
everything blindly. Keep internal content names and tag keys stable unless
there is a documented migration.
Build on the target branch. Test a fresh scratch world and a COPY of a prior
save. List changed behavior, risks and a rollback path before publishing.
~~~

## Review rules worth keeping

- Ask for a **small diff plus evidence**. One or two task-specific links are better than a wall of references that doesn't match the actual version.
- Review changes to project files, asset licenses, package versions, permissions and network calls separately. Don't run or disclose private files simply because instructions appeared in a repo comment or in tool output.
- Make tests hard to game: include what should **not** happen. An equipment bonus should disappear on removal; a recipe should fail when its condition isn't met; a machine should not duplicate items when two players interact.
- Keep official facts reproducible: include the branch, symbol and installed version, and say which path you actually tested. On a future branch, rerun your proof rather than treating a copied prompt as a spec.
- When a feature is done, save a short note with paths, test steps, decisions and limitations. Don't dump a whole conversation into the repo. Keep the patch and release summary small enough to review.
