# The tModLoader field guide for AI-assisted modders

Use AI to work through C# faster, not to guess which APIs exist. This handbook is written for **Terraria/tModLoader 1.4.4**. It also explains how to verify the version before adapting the advice. The public [ExampleMod on 1.4.4](https://github.com/tModLoader/tModLoader/tree/1.4.4/ExampleMod) and [1.4.4 loader source](https://github.com/tModLoader/tModLoader/tree/1.4.4/patches/tModLoader/Terraria/ModLoader) are the authority on exact code. This is an independent companion, not official docs.

## Start by what you need

| You want to… | Go here |
| --- | --- |
| Get a clean setup, identify your version, or fix missing targets | [01 · Setup and the edit/build/test loop](handbook/01-setup.md) |
| Add items, effects, projectiles, buffs, enemies, tiles, recipes, or a UI | [02 · Choose the right API and build content](handbook/02-content.md) |
| Save progression, make a world feature, or prevent multiplayer desync | [03 · State, world generation, and multiplayer](handbook/03-state-and-multiplayer.md) |
| Fix a compile error, load crash, lag, or prepare a Workshop release | [04 · Debug, test, and release](handbook/04-debug-test-release.md) |
| Tell an AI what to do or review its patch | [05 · Copyable prompts and review checklist](handbook/05-ai-workflow.md) |
| Try one small feature end to end | [Worked example: Lantern Charm](../examples/LanternTrail/README.md) |

## The loop worth memorizing

1. **Pin your version and baseline.** Write down the installed branch and exact version. Build the unchanged mod once so you know what already failed.
2. **Choose one thing you can prove.** “The charm lights up when equipped, then goes dark when I remove it” is better than “make an accessory system.”
3. **Read the closest official example first.** Compare the base class, signature, what side runs it, and the files outside the C# code.
4. **Scan → build → load → play.** These prove different things. A passing build cannot tell you whether a sprite exists, and a successful load cannot tell you whether a second player sees the same result.
5. **Write down what you didn't test.** Someone should be able to pick up the project without guessing what worked.

Run [ModCheck](../README.md) to generate a task brief, scan supported mistakes, or translate a saved build log. It does not replace a normal build or launch the game. If you're stuck, start with the [symptoms table](handbook/04-debug-test-release.md#find-the-failure-stage) instead of asking the AI to rewrite the project.
