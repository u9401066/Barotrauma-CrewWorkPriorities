# Roadmap

What comes after 2.22.7, in order, and what each step changes for the crew. What has shipped is in the
[CHANGELOG](CHANGELOG.md); the reasoning behind the 2.22 line is the [2.22 design](docs/design/2.22-DESIGN.zh-TW.md)
(Traditional Chinese). [繁體中文](ROADMAP.zh-TW.md)

**Status (2026-12-19):** 2.22.7 is released (tag `v2.22.7`; it includes 2.22.6.1 and the 12-18 fixes). 2.22.8 is built
and reviewed on `dev-2.22` (version 2.22.8, not released yet). 2.22.10 closes the 2.22 line.
Every 2.22.x release so far had static checks only; the owner tests in play. Version numbers and dates below are plans,
not promises: an item moves when a review or a played round says it is not ready, and the move is written here.

## At a glance

**Which parts of the game, of CWP and of your files do the next versions touch?**

```mermaid
flowchart LR
  subgraph Files["Host's files"]
    PX["priorities.xml (defaults)<br/>ModConfigs/CrewWorkPriorities/settings.xml (yours)"]
    CF["consumption.xml + trips.jsonl<br/>2.22.7, D8: host only, never in the save"]
  end
  subgraph Board["Work board (cwp_board)"]
    WF["WorkFeed: offers"]
    LS["Leases + journal<br/>cwp_board why"]
  end
  SL["Stock ledger (2.22.7)<br/>F3: [CWP 庫存]"] --> WF
  SV["Salvage of wrecks and ruins (2.22.7)"] --> WF
  HH["Integrations/HomeAndHarbor (2.22.7)"] --> SL
  FT["FireTeam, DoorJob (2.22.8)"] --> WF
  RO["Reactor: one owner (2.22.8)"] --> WF
  SL -->|"written at round end"| CF
  CF -->|"read at load"| SL
  PX --> Board
  WF --> LS
  LS --> VO["vanilla objectives:<br/>extinguish, repair, move item"]
  PL["Players: counted, never assigned"] -.-> LS
  LG["cwp_board legacy + restore switches"] -.->|"removed in 2.22.9 (D1)"| LS
```

**How does each version get from plan to your game, and what stops it?**

```mermaid
flowchart TD
  S["Spec and docs first:<br/>ROADMAP, design, CHANGELOG draft"] --> B["Build on dev-2.22, merge"]
  B --> R["Review round"]
  R --> Q{"Important finding?"}
  Q -->|yes| FX["Fix"] --> R
  Q -->|no| OR{"2.22.7 only: outside rescue<br/>without an important finding?"}
  OR -->|no| OFF["Ship with outsideretry=false,<br/>stays on this page"]
  OR -->|"yes, or another version"| C
  OFF --> C["Commit chore(X.Y.Z):<br/>version, CHANGELOG, memory bank"]
  C --> H["sh .githooks/pre-commit --range<br/>previous tag..HEAD"]
  H --> HQ{"Tree not clean, or a selected<br/>check failed or skipped?"}
  HQ -->|yes| STOP["Stop: no release; fix, run again"]
  HQ -->|no| T["Push, tag vX, GitHub Release"]
  T --> G{"Game closed?"}
  G -->|no| W["Wait, install later"] --> I
  G -->|yes| I["install-to-game.ps1"]
  I --> P["Owner plays: cwp_board check ~60 s in,<br/>[CWP 回合] at the end"]
  U["Game or LuaCs update"] --> CA["Manual full run:<br/>publicize.ps1, then check-all.ps1"]
```

## Released in the 2.22 line

| Version | Date | Theme |
| --- | --- | --- |
| 2.22.0 (+ .0.1, .0.2) | 2026-12-17 | The skeleton (14 ship domains, ledger, monitors), sinking and air; hotfixes for enemy-sub fights and firing lanes |
| 2.22.1 | 2026-12-17 | Home port autonomy, chat requests |
| 2.22.2 | 2026-12-18 | The board as the one broker, priced in lives; typed settings, mod safety, enemy-sub incident |
| 2.22.3 | 2026-12-18 | In-game settings window, pressure evacuation, dry rooms, causes for starved devices |
| 2.22.4 | 2026-12-18 | Ship and bot states, breach and fire incidents, frame driver; 2.17.1's damage path deleted |
| 2.22.5 | 2026-12-18 | Back to readiness: armed backup outside, recovery checklists |
| 2.22.6 | 2026-12-18 | Medical care on the board: one care plan per casualty |
| 2.22.6.1 | 2026-12-18 | Hotfix from the 12-18 games: player surgery, table prep, cold storage, turret lanes, outpost carries (15 switches) |
| 2.22.7 | 2026-12-19 | Logistics wave 2: the stock ledger, one executor, salvage of wrecks and ruins; outside rescue on by default (G15); the 12-18 storage and canister fixes |

## 2.22.8: fire team, doors, the reactor's single owner

**Built and reviewed (2026-12-19), not released yet.** What changed is in the [CHANGELOG](CHANGELOG.md). Everything
planned here was built (packages K1-K6, decisions D-8.1 to D-8.41), with these deliberate cuts: `AIObjectiveSwapRod`
stays the owner's rod executor (D-8.32), `ClaimBook` stays for the legacy switches (D-8.17), and foam is not a fire
method (D-8.34). The review's leftovers moved to 2.22.9 (marked "from 2.22.8").

- **FireTeam** (`<BoardFixes fireboard>`): up to three hands per burning room, priced by who is at risk; vanilla's
  extinguish objective does the work. Done.
- **DoorJob** (`doorboard`): one decision per door from flood, fire, pressure, reopening, patrol, rescue and battle;
  `DoorGate` is the only writer (inspect rule CWP120); the player-touch rule. Done.
- **The reactor has one owner** (`reactorowner`): cool, power up, swap, back to automatic and the fuel watch are one
  lease; non-owners are zeroed only while the owner holds the controls (D-8.31). Done.
- **Outside welding and foam** are methods of one seal job per breach (`weldboard`). Done; `ClaimBook` kept (D-8.17).
- **Starved loads get a response** (`<ShipFixes powerfeed>`, needs `starvedwhy`): a broken link gets a repair job, an
  open relay is asked about, a stopped source goes to the reactor's owner or refuelling, batteries are charged. Done.
- **From 2.22.7 (review):** W4, W5, I6 at sea, the Announce dead letter, the salvage return-only haul and tank swap. Done.
- **From the 12-18 games:** combat assistance (FIXPLAN 3.2: 8C-1 to 8C-10), medication order, surgery checks and station
  care (3.1, 3.3). Done.
- Check in the owner's round: the invariants I1 and I7 at 0, `door_writers2` and `door_src_unknown` at 0, no red
  `[CWP 給藥]` line.

## 2.22.9: remove the old paths and the restore switches (D1)

- `cwp_board legacy`, the `WorkBoard.Guard` fallbacks to 2.20.7 and the old "is this bot free" expressions go; a
  failing stage returns its work to **vanilla**.
- Every restore switch goes and its fix stays on; the retired keys are noted once and ignored, so old settings files
  still load. Feature switches stay, and "off" means vanilla.
- The old damage paths P1/P2 go here at the latest (earlier only with log evidence from a played round).
- No lease requests outside the board (lint R23 at 0) and no mod names outside `Integrations/` (R26 at 0).
- `tools/lint_cwp.py` stays (decision G10): the design's planned retirement waits for Roslyn analyzers that give the
  same findings, and the pre-commit hook's LINT check keeps running the linter until then.
- The settings window's old-path tab and the docs' "two paths" sections disappear.
- Surgery's own surgeon pick may move onto the board (D-6.16: not before 2.22.9).
- **From 2.22.7 (review):** the wave-2 features' private trip tables (refuel, sidearm, turret ammo, empties, overhaul,
  quartermaster) fold into the board job's lifecycle and are deleted (D-7.2).

- **From 2.22.8 (review):** the crew sortie's ammo top-up runs during the sortie, not after the escort; live checks for
  `armedwindow`, `escortgap`, `escortammo` and `stableline` (round-line counts only in 2.22.8); seal and reactor radio
  lines keyed by their incident (D-8.37); line ids for reasons other modules give as free text (care plans, surgery);
  `ClaimBook` deleted with the legacy switches; the owner's rod swap folded into `AIObjectiveSwap` (D-8.32).

## 2.22.10: consolidation

- Cross-version invariants, each with a check: the board is the only broker, every work kind has a board spec, and so on.
- Duplicate logic and dead code left by eight versions built in parallel packages.
- **From 2.22.7:** the departure machine (B7, D-7.18); the ledger's recount without LINQ or allocations.
- Left for this step: staggering the raw module timers, `Recovery.Tick` into `App/Wiring.cs`, line ids for the water
  party's reasons, `Modules.Patched` for owners without patches, one binding record per old body.
- Docs and localisation made consistent; CHANGELOG roll-up; README, Workshop description and preview refreshed; the
  Steam changenote kept under the Workshop's length limit.

## 2.23 and later

From the design's gap list, not yet ordered:

- A mission status line and gear chosen by mission (C5).
- A sonar watch when nobody sits at the sonar (C6).
- Rest and shifts, fatigue across rounds (C8).
- The outpost's stock estimated while away from home (C9).
- Economy: read money and the shop, advice only (no trading for you).
- Bigger crews: a scheduler beyond 6 bots, measured first (B14).
- Older bot lines through `Lines` in three languages (C7).
- To revisit: real vanilla orders for posts, one priority table.

## Not planned

- Trading or upgrades for the player; Home & Harbor's machinery (read only); sailing to a destination on its own.
- Bots that know more than the crew could know.
- A big-bang rewrite: every step wraps or replaces a known part and removes what it replaces.
- Logic-mirroring unit tests, test-server suites by default, or CI.

## How this page is kept current

This page changes in the same commit as the plan: when a version is released (move it to the table above), when an item
moves to another version (say why), and when a decision changes the plan (record it in
[memory-bank/decisionLog.md](memory-bank/decisionLog.md)). Progress is tracked in
[memory-bank/progress.md](memory-bank/progress.md).
