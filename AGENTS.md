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

There are no unit tests. Use the checks above, the read-only checks in a real round
([`cwp_board check`](docs/TESTING.md#in-your-own-round-cwp_board-check-2210)) and the
[scenarios on a test server](docs/TESTING.md#live-tests). Never write a test that restates the code's own logic: a check
compares two independent paths or reads what really happened in the round, and a check that can't fail is removed.
Since 2.21.3 a round also reports its outcome (`[CWP 回合]`, `[CWP RESULT]`, `[CWP 稽核]`;
[how to read them](docs/TESTING.md#the-round-report-and-the-audit-2213)); `tools/digest.py <log>` summarises a pasted log.

## Rules

- **Layers:** `Domain` < `Foundation` < `Crew` < `Board` < features < `App`/`Dev`. Never call upwards. If you really have
  to, connect a delegate in `App/Wiring.cs` (for the board: `App/BoardKinds.cs`, `App/RosterClaims.cs`). Don't add
  exceptions to `tools/structure.txt` just to make the check pass.
- **`Domain` is pure:** plain values only, no game type, no clock or chance (the time is a parameter), no mutable static
  state. `inspect structure` and lint R13 check it.
- **Our team is `OnOurTeam()`:** vanilla's `IsOnPlayerTeam` is also true for Team2, the crew of Home & Harbor's attack
  subs. Only `Foundation/Configuration/OurTeam.cs` reads it; lint R14 fails anywhere else (2.21.2/2.21.3). Ask
  `c.OnOurTeam()` for "crew", "friend" and "not a threat" alike, also in code merged from a branch older than 2.21.2
  (the 2.21.3 merge found two such places); a Team2 human aboard is a hostile, and a dev scenario that needs an enemy
  human spawns it on `CharacterTeamType.Team2`.
- **One writer per contested state (2.21.3):** `AIObjectiveCombat.Mode` is written only by `CloseCombat.StandAside.cs` and
  `Casualty.cs` (lint R15); `Outfit.PutOn`/`Outfit.TakeOffInto` are called only by `AIObjectiveChangeClothes.cs` and
  `CombatGear.Restore.cs` (lint R16).
- **Work is published, not assigned.** A feature publishes its work on the board (`WorkFeed.Publish`) and gets a bot
  through a lease (the clearing, or its own solver followed by `Leases.Request`). Ask `Roster.Free`/`Roster.WhyNot`
  whether a bot is free, passing the old expression as `legacyFree`; never write a new private "is this bot free" test.
  Players are counted as hands (`PlayerWatch`) and never get a lease.
- **Decisions take records.** Every grant, pause, end, refusal, draft or fallback goes through `Journal` (zh-TW, with an
  area tag such as `[CWP 交班]`), so `cwp_board why` can explain it.
- **An NPC is never made to do something silently.** A refusal, a draft, a volunteer, a hand-over or a fallback to 2.20.7
  is said (a line through `Speech.Say` with `Lines.Get`, or at least the journal), and a player's order is always obeyed
  and always answered. The mind can't refuse a running life or ship clock, a player as the one who gains, a chore, or
  work nobody else can do; floors are enforced where grants happen, not inside the mind.
- **Off means the previous version.** Every new behaviour sits behind `WorkBoard.IsOn(kind)` or its own setting, with the
  old path kept; board code in an owner runs inside `WorkBoard.Guard(kind, board, legacy)`. Every new switch is a field
  that `App/BoardKinds.Legacy.cs` sets for `cwp_board legacy`. A fix to existing behaviour (since 2.21.3) is a switch in
  `Foundation/Configuration/Fixes.<Area>.cs` (`Fixes.X.On`, false in a legacy round by itself), written with its zh-TW
  note on its element in `priorities.xml` (the live check fails otherwise) and listed in the round-start line.
- **Monitors only read and always name the mechanism.** Report anomalies, counts and samples through `Audit`
  (`Foundation/Diagnostics`), never through a private console line; every audit or monitor line names the mechanism that
  acted (`Audit.Mechanism`), so a problem can be attributed, and a monitor reports what it looked at and its inputs
  (`Audit.Watched`). When a monitor fires wrongly, fix its threshold or its input; don't remove it.
- **No `SortObjectives()` call anywhere,** and never change an objective list from code `WorldState.Refresh` can reach.
  Queue the change for `WorkBoard.Apply` (a kind spec's callbacks), and set `HumanAIController.SortTimer = 0` to re-rank.
- **Features** register themselves in `Register()` and are listed in `App/ModuleList.cs`. The order matters, so don't
  sort it.
- **Patches** go through `p.Patch` only. The third argument must be the class that contains the patch methods.
- **Don't edit generated files by hand:** `docs/MODULES.md` and `tools/patchlist.txt`.
- **Files:** `Type.cs` or `Type.Part.cs`, at most 400 lines. All parts of a class are in one folder, and every class and
  part has a `/// <summary>`.
- **Languages:** comments and summaries are in English. Console and journal lines are in Traditional Chinese with an
  area tag (`[CWP 燃料]`…). New bot lines go through `Lines.Get(id, zhTw, …)` with the tag in all three
  `Texts/Lines/<Pkg>.{English,TraditionalChinese,SimplifiedChinese}.xml`; older lines are Traditional Chinese literals.
  Documentation with a `.zh-TW.md` version has to be updated in both languages.
- **Bot behaviour:** player orders always win (automatic work stays below 60), bots only act on what the crew knows
  (`Awareness`), and items are recognised by what they do, not by name.

## Safety

- **The repository is the source.** `sync-from-game.ps1` mirrors the game's copy over it and refuses if that would
  overwrite work. Don't use `-Force` without asking.
- `install-to-game.ps1` replaces the mod the user plays with. Ask first, and make sure the game is closed.
- **Live tests:** only with the game closed. Back up the settings and saves first, use sandbox mode, never load or
  continue a campaign, and restore everything afterwards. The steps are in [TESTING](docs/TESTING.md#live-tests).
- **The repository is public.** A log cut committed as a sample (`tools/samples/`) is de-identified first: players
  `Player1…`, bots and NPCs `Bot1…`; no paths with user names.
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
  2.21.3's one test-server run is `cwp:scenario tangle gear` then `cwp:scenario tangle off`
  ([commands and pass rules](docs/TESTING.md#the-tangle-scenario-2213)).
- **Report honestly:** what you tested, how often, and what you didn't test.
- **Scripts with backslashes:** don't write them through a shell heredoc. Escape sequences such as `\b` can end up as control
  characters. Write the file directly.
