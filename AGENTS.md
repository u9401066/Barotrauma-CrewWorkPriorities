# Notes for coding agents

Crew Work Priorities (CWP) is a Barotrauma mod: C# compiled by LuaCs when the game starts, plus XML and a little Lua.

**Read first:** the [CONSTITUTION](CONSTITUTION.md) (the highest rules), then the bylaw for what you are doing in
[.github/bylaws](.github/bylaws/): [architecture](.github/bylaws/architecture.md),
[git workflow](.github/bylaws/git-workflow.md), [memory bank](.github/bylaws/memory-bank.md),
[verification](.github/bylaws/verification.md), [visual docs](.github/bylaws/docs-visual.md). Where this file and
those disagree, they win. Then read [ARCHITECTURE](docs/ARCHITECTURE.md) before changing code, and
[CONTRIBUTING](CONTRIBUTING.md) before adding anything. To find your way around, use the generated
[module index](docs/MODULES.md), which also lists who uses what. What the hook selects for which files is in
[tools/README](tools/README.md#the-pre-commit-hook). Where work stands is in `memory-bank/`
(`activeContext.md`, `progress.md`).

**Where do the rules live, and what does each part of the repository check?**

```mermaid
flowchart LR
    C["CONSTITUTION.md"] --> B[".github/bylaws/*.md"]
    B --> T["tools/structure.txt, lint_cwp.py,<br/>inspect.ps1 rules, .githooks/pre-commit"]
    T --> S["CrewWorkPriorities/CSharp/Shared<br/>Domain, Foundation, Crew, Board,<br/>features, App and Dev"]
    S --> G["In the round: cwp_board check,<br/>F3 console, journal lines"]
    MB["memory-bank/<br/>progress, activeContext, decisionLog"] -.->|where work stands| S
```

**What do I do between a change and "done", and where must I stop?**

```mermaid
flowchart TD
    A["Docs first: design doc, ARCHITECTURE,<br/>TESTING, priorities.xml notes"] --> B["Change the code,<br/>inspect.ps1 check while working"]
    B --> C["Memory bank, README pair, CHANGELOG pair,<br/>ROADMAP pair, docs and diagrams"]
    C --> D["git add the change"]
    D --> E["Pre-commit hook: checks selected<br/>from the staged files"]
    E -->|a check fails| X["Stop: fix it, stage again"]
    E -->|passes| F{"Asked to commit?"}
    F -->|no| R["Report: selected checks, files,<br/>what was not checked"]
    F -->|yes| G["git commit: type(scope): subject"]
    G --> R
```

## Commands

Set up once per clone: `git config core.hooksPath .githooks`. The scripts run in `tools/` (PowerShell); the hook runs
from the repository root (Git Bash).

| Command | When |
| --- | --- |
| `.\inspect.ps1 check` | While you work (one build, a few seconds) |
| `.\inspect.ps1 update` | When you changed classes or patches on purpose. It rewrites `docs/MODULES.md` and `tools/patchlist.txt`; look at the diff. |
| `.\inspect.ps1 docs` | When settings, state machines, console tags or `Ref Rn` cites changed. It writes `docs/generated/SETTINGS.md`, `MACHINES.md` and `F3-TAGS.md`, and the main menu's settings (`Config/MainMenu.xml`, `Texts/MainMenu/`) (`docs -Check` is the hook's DOCGEN); look at the diff. |
| `.\inspect.ps1 deadcode [out.md]` | When cleaning up: members with no reference in the server or the client build (a report; a text search cannot prove a shared name unused). |
| `git add …`, then `sh .githooks/pre-commit` (or `git commit`, which runs it) | **Before saying you're done.** The hook selects its checks from the staged files only and ends with a `PRECOMMIT selected=… results=… ok=… failed=… skipped=…` line; every selected check must pass, and a `skipped` one is reported as skipped. `--dry-run` shows the selection. |
| `sh .githooks/pre-commit --range <previous tag>..HEAD` | The release gate, after the release commit: the same hook over the version's changed files, e.g. `v2.22.6..HEAD`. It stops when the working tree is not clean and needs `failed=0` and `skipped=0` (in range mode a skipped check counts as failed). |
| `.\inspect.ps1 crews fields \| rounds \| convert <Class> \| prove` | 2.26.0, one engine and several crews: whose every static field is, what a new round makes of it, and moving a class's state into its `CrewState` with the proof that nothing else changed ([how](tools/README.md#the-crews-tool-crews-2260)). |
| `.\inspect.ps1 compare <old.dll> <new.dll> [renames.txt]` | After a refactoring. Explain every difference ([how](docs/TESTING.md#checking-a-refactoring)). |
| `.\inspect.ps1 sim compare <Key=value>` | To see what another value of a weight would do over many simulated evenings ([the crew simulator](tools/README.md#the-crew-simulator-replaysim-226)). A tool for tuning: never a check, and its answer is a reason to try it in play, not a proof. |
| `.\publicize.ps1`, then `.\check-all.ps1` | **Only** after a game or LuaCs update (every binding may break), or when the owner asks. Must end with `CHECK OK`. Not routine, not the release gate. |

There is no CI and none is ever added (no `.github/workflows`). There are no unit tests. Use the hook, the read-only
checks in a real round ([`cwp_board check`](docs/TESTING.md#in-your-own-round-cwp_board-check-2210)) and the owner's
play; [scenarios on a test server](docs/TESTING.md#live-tests) run only when the owner asks. Never write a test that
restates the code's own logic: a check compares two independent paths or reads what really happened in the round, and a
check that can't fail is removed. A case worth checking goes into `tools/samples/`, a `tools/replay/` recording or a part
of `cwp_board check`, never a throwaway console session.
Since 2.21.3 a round also reports its outcome (`[CWP 回合]`, `[CWP RESULT]`, `[CWP 稽核]`;
[how to read them](docs/TESTING.md#the-round-report-and-the-audit-2213)); `tools/digest.py <log>` summarises a pasted log.

**Report the scope.** Say which checks the hook selected, on which files or range, and what was not checked. Never call
a selected run a full pass.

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
- **CWP's clock is `GameClock.Now` (2.25.1)**, which stands still while a single-player game is paused; vanilla's
  `Timing.TotalTime` runs on. Lint R41 fails on `Timing.TotalTime` and `TotalTimeUnpaused` outside
  `Foundation/Modules/GameClock.cs`. `GameClock.Since(x)` asks a vanilla field kept in `TotalTime` (`Item.SpawnTime`,
  `Character.LastDamageTime`; check the decompile for a new one); `GameClock.Real` is only for what goes on in a pause (the
  console's line budget). Files and the network use the wall clock.
- **A crew's state is never a static field (2.26.0).** It stands in the job, lease or objective it belongs to, or in the class's
  `CrewState` (for a round) or `SessionState` (load to unload), reached by a property of its name
  ([how, and which one](CONTRIBUTING.md#where-do-i-put-a-new-field-2260)): write a static field, `git add`, `inspect.ps1 crews
  convert <Class>`. The world's and the prefabs' stay static, with a `shared` line and the reason in `tools/crews/crews.txt` when
  the check asks. **A new round makes a new `CrewState`** (`Crews.NewRound`): never write a line that sets one back; what a field
  must be at a round's start is its first value, and a field that has to outlive the round needs a `session` line with the reason
  in `tools/crews/rounds.txt`. A module's `Release` (old state), `Reset` (what is there once) and `Begin` (new state) are for what
  a new object can't do. `inspect.ps1 check`'s `CREWS` line (CWP130, now 0, to CWP138) and lint R42 (`Submarine.MainSub`, which
  only falls) hold all this.
- **One writer per contested state (2.21.3):** `AIObjectiveCombat.Mode` is written only by `CloseCombat.StandAside.cs` and
  `Casualty.cs` (lint R15); `Outfit.PutOn`/`Outfit.TakeOffInto` are called only by `AIObjectiveChangeClothes.cs` and
  `CombatGear.Restore.cs` (lint R16).
- **Work is published, not assigned.** A feature publishes its work on the board (`WorkFeed.Publish`) and gets a bot
  through a lease (the clearing, or its own solver followed by `Leases.Request`). Ask `Roster.Free`/`Roster.WhyNot`
  whether a bot is free; never write a new private "is this bot free" test.
  Players are counted as hands (`PlayerWatch`) and never get a lease.
- **Decisions take records.** Every grant, pause, end, refusal, draft or fallback goes through `Journal` (zh-TW, with an
  area tag such as `[CWP 交班]`), so `cwp_board why` can explain it.
- **An NPC is never made to do something silently.** A refusal, a draft, a volunteer, a hand-over or a hand-off to vanilla
  is said (a line through `Speech.Say` with `Lines.Get`, or at least the journal), and a player's order is always obeyed
  and always answered. The mind can't refuse a running life or ship clock, a player as the one who gains, a chore, or
  work nobody else can do; floors are enforced where grants happen, not inside the mind.
- **Off means vanilla** (decision D1, done in 2.22.9). A feature has a Feature switch (its element in `priorities.xml`
  with its zh-TW note, a SchemaLayout entry and labels in every language); off runs no CWP code for that behaviour and
  vanilla acts. Board code in an owner runs inside `WorkBoard.Guard(kind, board)`: repeated exceptions hand that kind
  to vanilla for the round (`WorkBoard.Isolate`, said in red). A fix to existing behaviour replaces the old code
  directly, with no restore switch, removing superseded APIs, aliases and legacy branches and updating callers and docs
  in the same change ([Constitution Article 14](CONSTITUTION.md#article-14-rewrite-directly)). The restore switches
  still kept (`Fixes.KeptRestore`, tagged `// R36 kept <key> 2.22.10`) run their old pick only when their own switch
  is false; 2.22.10 kept them to 2.23 (D-10.1), which decides them.
- **Monitors only read and always name the mechanism.** Report anomalies, counts and samples through `Audit`
  (`Foundation/Diagnostics`), never through a private console line; every audit or monitor line names the mechanism that
  acted (`Audit.Mechanism`), so a problem can be attributed, and a monitor reports what it looked at and its inputs
  (`Audit.Watched`). When a monitor fires wrongly, fix its threshold or its input; don't remove it.
- **No `SortObjectives()` call anywhere,** and never change an objective list from code `WorldState.Refresh` can reach.
  Queue the change for `WorkBoard.Apply` (a kind spec's callbacks), and set `HumanAIController.SortTimer = 0` to re-rank.
- **Features** register themselves in `Register()` and are listed in `App/ModuleList.cs`. The order matters, so don't
  sort it.
- **Patches** go through `p.Patch` only. The third argument must be the class that contains the patch methods.
- **Don't edit generated files by hand:** `docs/MODULES.md`, `tools/patchlist.txt` (`inspect.ps1 update`) and
  `docs/generated/**`, `CrewWorkPriorities/Config/MainMenu.xml` and `Texts/MainMenu/**` (`inspect.ps1 docs`).
- **`CrewWorkPriorities/ModConfig.xml` names every folder with code** (2.25.0): with that file LuaCs runs only what it names,
  so a new code folder without its line there never runs (DOCGEN checks it).
- **Files:** `Type.cs` or `Type.Part.cs`, at most 400 lines. All parts of a class are in one folder, and every class and
  part has a `/// <summary>`.
- **Languages:** comments and summaries are in English. Console and journal lines are written in Traditional Chinese with an
  area tag (`[CWP 燃料]`…); each player reads them, and the bots, in his own language (2.24.0). New bot lines go through
  `Lines.Get(id, zhTw, …)` with the tag in `Texts/Lines/<Pkg>.<Language>.xml` of every language of `Texts/Languages.xml`;
  literals have their texts in `Texts/Lines/Said.*.xml` and `Texts/Log/*.xml` by a key of their own words: after changing one,
  run `inspect.ps1 texts`, then `python tools/texts.py missing English`, translate, `fill` ([tools](tools/README.md#the-lines-written-as-literals-2231-2240)).
  Documentation with a `.zh-TW.md` version has to be updated in both languages.
- **Docs first, diagrams with them:** the design doc, ARCHITECTURE, TESTING or the `priorities.xml` notes say what
  changes before the code does, and the README pair stays current. Every README and key doc, in both languages, has two
  different Mermaid diagrams (components and data boundaries; order with failure or stop conditions), each after a
  one-line question, updated in the same commit as the behaviour. No invented demos: a demo (HTML comment `demo`) only
  with a real screenshot. Key docs are listed in `.githooks/visual-docs.tsv` ([bylaw](.github/bylaws/docs-visual.md)).
- **Memory bank:** update `memory-bank/` with every important operation, in the order `progress` > `activeContext` >
  `decisionLog` ([bylaw](.github/bylaws/memory-bank.md)). A note you want to keep goes there, not into a new file.
- **Before each commit, in order:** memory bank, README pair, CHANGELOG pair (Keep a Changelog), ROADMAP pair (`ROADMAP.md`, `ROADMAP.zh-TW.md`), docs and
  diagrams; then stage and let the hook run ([bylaw](.github/bylaws/git-workflow.md)).
- **Commit messages** (since the constitution): `<type>(<scope>): <subject>`, scope an area or a version (`feat(medical): …`,
  `fix(2.22.7): …`), a body saying why and which checks were selected, and a `Co-Authored-By:` trailer when you
  co-authored it. Versions are `X.Y.Z`, hotfixes `X.Y.Z.N`; from 2.22.6 on, every release gets a `release-X` branch, an annotated tag
  `vX` and a GitHub Release (zh-TW notes first).
- **Bot behaviour:** player orders always win (automatic work stays below 60), bots only act on what the crew knows
  (`Awareness`), and items are recognised by what they do, not by name.

## Safety

- **The repository is the source.** `sync-from-game.ps1` mirrors the game's copy over it and refuses if that would
  overwrite work. Don't use `-Force` without asking.
- `install-to-game.ps1` replaces the mod the user plays with. Ask first, and make sure the game is closed.
- **Live tests:** only when the owner asks, and only with the game closed. Back up the settings and saves first, use
  sandbox mode, never load or continue a campaign, and restore everything afterwards. The steps are in
  [TESTING](docs/TESTING.md#live-tests).
- **The repository is public.** A log cut committed as a sample (`tools/samples/`) is de-identified first: players
  `Player1…`, bots and NPCs `Bot1…`; no paths with user names. The same goes for docs, the memory bank and commit
  messages: no personal names, e-mail addresses, Windows user paths, Steam IDs, server or save names.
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
  Test-server runs happen only when the owner asks; 2.21.3's one test-server run was `cwp:scenario tangle gear` then
  `cwp:scenario tangle off` ([commands and pass rules](docs/TESTING.md#the-tangle-scenario-2213)).
- **Report honestly:** what you tested, how often, which checks the hook selected, and what you didn't test.
- **Scripts with backslashes:** don't write them through a shell heredoc. Escape sequences such as `\b` can end up as control
  characters. Write the file directly.
