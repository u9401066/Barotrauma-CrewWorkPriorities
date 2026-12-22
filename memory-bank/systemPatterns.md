# System Patterns

> 中文摘要：CWP 反覆使用的做法：程式規則（工作板發布、租約、日誌、一個狀態一個寫入者、純 Domain）、版本號與提交格式、以及驗證方式（pre-commit 只跑選到的檢查、不跑 CI、遊戲內自檢）。

The binding rules are in `CONSTITUTION.md`, `.github/bylaws/`, `AGENTS.md` and `CONTRIBUTING.md`; this file is the
short memory of the patterns behind them.

## Code patterns

- **Register, don't wire by hand.** A feature registers its patches, hook, round reset and settings in `Register()` and
  is listed in `App/ModuleList.cs`; the order there is the run order, never sorted.
- **Patches through `p.Patch` only**, the third argument the class holding the patch methods. Patch methods catch their
  own exceptions. `tools/patchlist.txt` and `docs/MODULES.md` are generated (`inspect.ps1 update`), never hand-edited.
- **Work is published, not assigned.** `WorkFeed.Publish` an idempotent `WorkKey`; a bot gets it as a watched lease.
  "Is this bot free?" is `Roster.Free` / `Roster.WhyNot`, never a private test. Players are hands, never leased.
- **CWP decides, vanilla executes.** The board picks who; vanilla's own objective (fix leak, repair, extinguish, move
  item) does the work through the executor.
- **Decide, then apply.** Compute only queues; objectives change in `WorkBoard.Apply`. No `SortObjectives()` call.
- **Decisions take records.** Every grant, pause, refusal, draft or fallback goes through `Journal` (zh-TW, area tag),
  so `cwp_board why` can explain it. Monitors only read and name the mechanism (`Audit.Mechanism`, `Audit.Watched`).
- **One writer per contested state** (lint R15, R16), one owner per shared thing (`CarryLedger`, `Storage.HomeFor`,
  `Empties.Stow`, the gunnery planner, `Patients`).
- **One device, one writer (2.22.8).** Doors change only through `DoorGate` (features state a `DoorIntent`, the
  arbiter picks one, `DoorTouch` finds the real source); the reactor's controls only through its owner. The inspect
  rule CWP120 lists each contested member and its allowed writers (relays: none); lint A4 allows `TrySetState` only in
  `Navigation/Doorways/DoorGate*.cs`.
- **Our team is `OnOurTeam()`** (lint R14): vanilla's `IsOnPlayerTeam` includes Team2 enemies.
- **Vanilla drift goes through `Compat`.** Signature-drifting calls by reflection; facts about vanilla are checked in
  the decompiled or official source and written to `docs/VANILLA-NOTES*.md`.
- **Other mods only in `Integrations/`** (lint R26): one adapter per mod; in-memory fixes only for clear defects against
  the mod's declared intent, logged and switchable; never balance changes.
- **`Domain` is pure:** plain values, the time as a parameter, no mutable static state (`inspect structure`, lint R13).
- **Numbers are named:** priority bands in `Foundation/Priorities/Bands.cs` (CWP100), cost-model numbers in
  `Domain/Scheduling/Weights.cs` (CWP102); estimates are marked APPROX with an id (A1...) and listed in ARCHITECTURE.
- **Files:** `Type.cs` or `Type.Part.cs`, at most 400 lines, one folder per class, a `/// <summary>` on each.
- **Languages:** code comments English; bot, console and journal lines are written in Traditional Chinese and read by each player in his own
  language (G51). A new bot line goes through `Lines.Get` with a text for every language of `Texts/Languages.xml`; a literal gets its texts
  through `inspect.ps1 texts` and `tools/texts.py`. A `[CWP …]` tag is never translated.
- **Ask, don't assign (G54).** What the crew wants from a player is a request to him alone (`Speech.Tell`), once, and silence is an answer.
  A player's patient, post and tools are his; a player at work counts as a hand.
- **Several players:** never "the first player": ask `Players` and `Party`. One event is one line with the names in it.
- **Forecast instead of fixed shares:** where two needs compete for hands (guns and leaks, a bed and the patient's time) a pure rule in
  `Domain` plays the choices ahead (`FightRepair`, `LifeLine`); its numbers are on the A-list and its cases in `tools/samples`.
- **Read the definition, not the mod:** weapon tiers, treatments and storage kinds come from the item's own data; a correction is data too.
- **Switches:** every new behaviour has a switch and "off" means vanilla (D1, since 2.22.9); for a refinement of CWP's own rule it means
  the rule before it. A plain bug fix gets no switch. Superseded code is removed in the same change,
  with its callers and docs; history stays in the CHANGELOG and tags.
- **References:** every external source is a row in `docs/REFERENCES.md` and a `// Ref Rn` comment at the use site.

## Versions

- `MAJOR.MINOR.PATCH` in the spirit of SemVer: 2.22 is one design line, each `2.22.Z` a planned step of it (a step may
  add features; settings stay compatible, retired keys are noted once and ignored).
- A fourth part is a **hotfix on a released version**: `2.21.2.1`, `2.22.0.1`, `2.22.0.2`. It is merged into the next
  step (2.22.1 contains 2.22.0.1 and 2.22.0.2).
- Each version: `CrewWorkPriorities/filelist.xml` `modversion`, both CHANGELOGs (Keep a Changelog), the notes in
  `priorities.xml`, `workshop/changenote.txt`; a `release-X` branch, a push to `main`, an annotated tag `vX` and a
  GitHub Release (from 2.22.6). The Steam Workshop upload is done by the owner in game.

## Commits

Conventional Commits from 2026-12-18: `<type>(<scope>): <subject>`; scope = area or version (`feat(medical): ...`,
`fix(2.22.7): ...`, `docs(governance): ...`); a body that says what changes for the player and what was not tested;
a `Co-Authored-By` trailer when an AI co-authored. Older commits use `2.22.6: ...`.

## Verification

- **No CI, ever.** There is no `.github/workflows` and none is added.
- **The pre-commit hook selects checks from the staged files only** and never runs everything; its report names the
  checks it selected and never claims a full pass.
- **Release gate:** the same hook in range mode over the version's changed files,
  `sh .githooks/pre-commit --range <previous release tag>..HEAD`.
- **`tools/check-all.ps1` is a manual full run,** only after a game or LuaCs update (every binding may break; run
  `publicize.ps1` first) or when the owner asks.
- **No logic-mirroring unit tests; no test-server suites by default.** Checks compare two independent paths or read
  what happened in a real round. In-game read-only self-checks: `cwp_board check` (about 60 s into each round). The
  owner tests in play; every report says what was not tested.
- **Reproducible cases are kept,** never thrown away: a de-identified log cut in `tools/samples/` (players `Player1...`,
  bots `Bot1...`, no paths with user names), a `tools/replay` fixture, or an in-game self-check group.
- **A refactoring is proven** with `inspect.ps1 compare old.dll new.dll [renames.txt]`, every difference explained.

## Docs

- English + `.zh-TW.md` pairs, updated together. README is the face and stays current.
- Docs first: the spec or doc changes before the code.
- Every README and key doc, in every language: at least two different Mermaid diagrams (components and data
  boundaries; operation order with failure and stop conditions), a one-line question before each, names a reader finds
  in the game, F3 or the config; updated in the same commit as the behaviour. Demos (`<!-- demo -->`) only with real
  screenshots; docs registered in `.githooks/visual-docs.tsv`.
- Public repository: no personal names, emails, user paths, Steam IDs or save names.
