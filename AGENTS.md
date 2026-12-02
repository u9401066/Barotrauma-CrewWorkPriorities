# Notes for coding agents

Crew Work Priorities (CWP) is a Barotrauma mod: C# compiled by LuaCs when the game starts, plus XML and a little Lua.
Read [ARCHITECTURE](docs/ARCHITECTURE.md) before changing code, and [CONTRIBUTING](CONTRIBUTING.md) before adding
anything. To find your way around, use the generated [module index](docs/MODULES.md), which also lists who uses what.

## Commands

Run in `tools/` (PowerShell):

| Command | When |
| --- | --- |
| `.\inspect.ps1 check` | After every change (one build) |
| `.\inspect.ps1 update` | When you changed classes or patches on purpose. It rewrites `docs/MODULES.md` and `tools/patchlist.txt`; look at the diff. |
| `.\check-all.ps1` | Before saying you're done. Must end with `CHECK OK`. |
| `.\inspect.ps1 compare <old.dll> <new.dll> [renames.txt]` | After a refactoring. Explain every difference ([how](docs/TESTING.md#checking-a-refactoring)). |

There are no unit tests. Use the checks above and the [scenarios on a test server](docs/TESTING.md#live-tests).

## Rules

- **Layers:** `Foundation` < `Crew` < features < `App`/`Dev`. Never call upwards. If you really have to, connect a delegate
  in `App/Wiring.cs`. Don't add exceptions to `tools/structure.txt` just to make the check pass.
- **Features** register themselves in `Register()` and are listed in `App/ModuleList.cs`. The order matters, so don't
  sort it.
- **Patches** go through `p.Patch` only. The third argument must be the class that contains the patch methods.
- **Don't edit generated files by hand:** `docs/MODULES.md` and `tools/patchlist.txt`.
- **Files:** `Type.cs` or `Type.Part.cs`, at most 400 lines. All parts of a class are in one folder, and every class and
  part has a `/// <summary>`.
- **Languages:** comments and summaries are in English, all in-game text is in Traditional Chinese. Documentation with a
  `.zh-TW.md` version has to be updated in both languages.
- **Bot behaviour:** player orders always win (automatic work stays below 60), bots only act on what the crew knows
  (`Awareness`), and items are recognised by what they do, not by name.

## Safety

- **The repository is the source.** `sync-from-game.ps1` mirrors the game's copy over it and refuses if that would
  overwrite work. Don't use `-Force` without asking.
- `install-to-game.ps1` replaces the mod the user plays with. Ask first, and make sure the game is closed.
- **Live tests:** only with the game closed. Back up the settings and saves first, use sandbox mode, never load or
  continue a campaign, and restore everything afterwards. The steps are in [TESTING](docs/TESTING.md#live-tests).
- **Don't commit, push or publish** unless asked to. Only the user can upload to the Steam Workshop, from inside the
  game ([steps](workshop/README.md)).

## Things that are easy to get wrong

- **A build with 0 errors isn't proof.** Patches mostly find their targets by name, and LuaCs compiles against its
  own copy of the game.
- **Check vanilla behaviour in the decompiled code** before building on it. Known surprises are in
  [VANILLA-NOTES](docs/VANILLA-NOTES.md). Correct them there when one turns out to be wrong.
- **On a server without players, bots use simple physics** unless the test harness turns that off. Always check its
  `簡化物理 N 個` line.
- **One run proves little.** Compare with an `off` control in the same round, and repeat runs when comparing versions.
- **Report honestly:** what you tested, how often, and what you didn't test.
- **Scripts with backslashes:** don't write them through a shell heredoc. Escape sequences such as `\b` can end up as control
  characters. Write the file directly.
