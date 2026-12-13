# Ground AI edits in the installed tModLoader version

Copy this into your own project's agent instructions, and replace the two paths:

~~~text
When starting a task, generate a short brief with:
  dotnet <path-to-modcheck.dll> context <mod-folder>
Fill in the installed branch, one goal and an observable in-game result.

After changing Terraria mod C# or assets, run the installed ModCheck CLI:
  dotnet <path-to-modcheck.dll> scan <mod-folder> --json

If a real build failed, use its saved output:
  dotnet <path-to-modcheck.dll> log <saved-build-log> --json

Inspect each finding and its official source. Verify the mod's installed
tModLoader branch before suggesting a replacement hook. For a missing sprite,
distinguish a stale reference from an asset that has not been created yet.
Do not invent hooks, asset paths, dependencies, or stub sprites just to make
checks pass. Keep edits within the requested task.

Do not upload the source or logs. Report what the checks cover, what the actual
build did, and what still needs an in-game test. A clean scan is not a build pass.
~~~
