# NOTES-K1: 2.22.9 board core (for the integrator)

K1 adds no switch, no line id and no LogArea. Everything below is either a request for a file the integrator owns or
the list of deletions that must wait until K2–K4 are merged.

```mermaid
flowchart LR
  G[WorkBoard.Guard kind, board] -->|exception| S[Strike]
  M[Actuator.Miss x3] --> I
  S -->|strikes limit| I[WorkBoard.Isolate kind, why]
  I --> J[red line board.isolated]
  I --> R[Leases.ReleaseWhere ... EndCause.Isolated]
  I --> O[IsOn false, IsShadow false: not solved]
  O --> V[vanilla autonomous objectives do the work]
  I --> C[IsolatedSummary round part, IsolationCheck self-check]
```

```mermaid
flowchart TD
  P[ClearingHouse.SolveLayered] --> B[WorkBoard.BudgetPass]
  B -->|KindSpec.Budget per grant| T[GrantBudget.Trim]
  L[live leases of the group not re-granted] -->|rank above every grant| T
  T -->|dropped new grants| D[not granted; offer stays open; dead letter reason]
  T -->|kept| GR[Grant]
  B --> K[BudgetCheck self-check, BudgetCuts counters]
```

## 1. Unavoidable edits outside K1's folders (already in this branch)

| File | Edit | Why |
|---|---|---|
| `App/Outcomes/Outcomes.Economy.cs` | `WorkBoard.ShadowSummary()` → `WorkBoard.IsolatedSummary()` | `WorkBoard.Shadow.cs` is deleted (spec §3.1). |
| `App/Outcomes/Outcomes.cs` | removed `Audit.Report(Audit.Mechanism.Roster, Roster.VerdictReport)` | `Roster.Verdicts.cs` is deleted (spec K1 task 3). |
| `App/ModuleList.cs` | removed `BoardKinds.Register()` | `App/BoardKinds.Legacy.cs` is deleted (it held the module). |
| `App/Wiring.cs` | removed `BoardKinds.SettingsReloaded()` and its comment | same file deleted. |
| `Dev/DevTest.FixesSmoke.cs` | removed `FixesLegacyCheck` and its call | it read `Minds.LegacyRound` (deleted). |
| `Dev/DevTest.RosterSmoke.cs` | removed `RosterDisagreementSmoke` and its call | it read `Roster.Disagreements`/`Verdicts` (deleted). |
| `Dev/DevTest.SweepSmoke.cs` | `SweepVerdicts` drops the old-vs-new comparison (keeps the managed and far-tether checks); two log texts lose `2.20.7`/`<Board claims>` | `RosterSweep.Verdict.Old` is deleted. |

## 2. Wiring requests (integrator)

### 2.1 Self-checks (Dev/DevTest.LiveCheck.cs)

Each returns null when fine, else one zh-TW failure line.

- New group **舊路徑**: `WorkBoard.IsolationCheck()` (§10.3 舊路徑 a). The (b) and (c) parts are about `Fixes.Retired.cs`
  and the settings reader (integrator's).
- Group **派工** (extend): `Leases.OriginCheck()` (§10.3 派工 a). It fails only for a live lease of a kind whose spec is
  board-solved that an owner's Request/Draft made (`BoardLease.Solved` is set only in `Leases.Award`). Owner-solved kinds
  (the kept Tier B paths) are not counted, so it does not fail while those are kept.
- New group **留船** part (a): `WorkBoard.BudgetCheck()`. Part (b), "at least keepaboard bots aboard", needs
  `<Escort keepaboard>` and the aboard count, which only K3's feature knows; K3 or the integrator adds it.

### 2.2 Round line and RESULT (App/Outcomes)

- 工作板: `WorkBoard.IsolatedSummary()` is already used in the economy line. It is "" in a normal round. Text:
  `交給原版：<kind> 1 次（<n> 次，<Exception> <message>）、…`; the whole board reads `整個工作板`.
- RESULT `board_vanilla=WorkBoard.IsolatedCount`.
- RESULT `keepaboard_cut=WorkBoard.BudgetCutsOf(BudgetGroup.WaterFromAboard)`; the 留船 round line
  `留船：出水預算削掉 n 次（留 k 人）` uses the same count with K3's keepaboard number.
- `WorkBoard.BudgetCuts` (all groups) and `WorkBoard.BudgetOver` (must stay 0) are there for the 效能/經濟 lines if wanted.

### 2.3 Texts

No new id. `cwpline.board.backlog` (the 2.21.0 "nearest speaker" radio line) has no caller any more (backlogspeaker is
retired, `SayTruly` is the only path); the integrator may drop it from the three Board.* files at settle.
`board.isolated` and `board.legacy.retired` are used as written by C0.

### 2.4 docs/REFERENCES.md

Row R-9.1 already exists. Please extend its "Use site" with `Board/Execution/Actuator.cs` (`Miss` → `Isolate`) and add
`:148-183` (`CreateAutonomousObjectives`: the job's autonomous objectives, what does the work once a kind is isolated).
Verified in the official v1.15.40.0 source: `AddObjective` :108-131 (a same-type objective is replaced),
`CreateAutonomousObjectives` :148-183.

### 2.5 priorities.xml `<Board>` note (D-9.4: no attribute change)

- `strikes`: "連續出錯幾次就把那種工作交給原版（本回合）" instead of any 2.20.7 wording.
- `mode`: `off` = 原版, `shadow` = 工作板只算和記錄、原版在做.

### 2.6 Fixes fields left for settle

`Fixes.LegacyRound` and `KeepInLegacy` are never set now (BoardKinds.Legacy.cs is gone); the integrator deletes them with
the retired constant fields. `ReactorFuel.Legacy` (K4) is never set either. `Outcomes.Round.cs:68,114` and
`Outcomes.Machines.cs:23` still read `Fixes.LegacyRound` / `Fixes.MachineShipMode.On` (integrator files).

## 3. Deletions that wait for the K1 merge (after K2–K4)

Each is a transitional forward in this branch, documented as such at its definition; delete it when LINT R36 shows no
caller in the merged tree:

- `WorkBoard.Guard(kind, board, legacy)` (forwards to the two-argument form; the legacy delegate never runs).
- `Actuator.FellBackFor(kind)` (= `WorkBoard.StruckOut`). Readers: Dispatch.Board :70/:83, DoorIntents :59,
  FireFighting.Board :59 (K4), Patients.Appraise :115, Teamwork.Board :34 (K2).
- `Roster.Free(bot, need, site, legacyFree)` and `RosterSweep.Free(bot, need, site, legacyFree)` (legacyFree ignored).
- `FreeNeed.Legacy(...)` (also `Dev/DevTest.BoardSmoke.cs:228`, integrator).
- `RosterSweep.PickWithFloor` (Surgery.Roster, K2).

Kept for Tier B (tagged `// R36 kept … 2.22.10`): `Board/Roster/ClaimBook.cs` (fireboard, doorboard),
`Board/Jobs/BoardJobs.Legacy.cs` `LegacyClaim` (jobswave2), the RosterSweep claim registry and its R23 site
(`RosterSweep.Errands.cs`, jobswave2).

## 4. Ratchet deltas (LINT on CrewWorkPriorities/CSharp/Shared at this commit)

- R36: 562 → 411 (−151).
- R23: 8 → 8 (0; the Errand site is Tier B, kept).
- Others unchanged.

## 5. For 2.22.10

- `MindContext.StateScale` (Domain) is now always passed `true` (statescale retired); drop the parameter.
- `WorkBoard.Cells` `Pending.Neutral` is no longer read (BaseCell is gone with lives off); drop it.
