# Roadmap

What comes after 2.22.9, in order, and what each step changes for the crew. What has shipped is in the
[CHANGELOG](CHANGELOG.md); the reasoning behind the 2.22 line is the [2.22 design](docs/design/2.22-DESIGN.zh-TW.md)
(Traditional Chinese). [繁體中文](ROADMAP.zh-TW.md)

**Status (2026-12-21):** 2.22.8 is released (tag `v2.22.8`, 2026-12-21). 2.22.9 is released (2026-12-21); the owner has not
played a round on 2.22.8 or 2.22.9 yet. 2.22.10 is being built on `dev-2.22` (C0 contracts frozen). 2.22.10 closes the 2.22 line.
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
  LG["cwp_board legacy + evidenced restore switches"] -.->|"removed in 2.22.9 (D1)"| LS
  KB["53 kept restore switches"] -.->|"decided in 2.22.10"| LS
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
| 2.22.8 | 2026-12-21 | Fire team, doors, the reactor's single owner, starved loads, seal per gap; the 12-18 combat, medication and station fixes |

## 2.22.8: fire team, doors, the reactor's single owner

**Released (2026-12-21).** What changed is in the [CHANGELOG](CHANGELOG.md). Everything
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

**Released 2026-12-21.** What changed is in the [CHANGELOG](CHANGELOG.md). D2 was met by
the 12-18 rounds on 2.22.6 (P1 0 s, P2 0, executor fallbacks 0; the 2.22.7 and 2.22.8 entries were wrong to say no round
had been played). The owner has not played 2.22.8, so the spec's fallback applied: only the restore switches with round
evidence were retired.

- `cwp_board legacy`, the `WorkBoard.Guard` fallbacks and the old "is this bot free" expressions are gone; a failing or
  switched-off kind hands its work to **vanilla** (isolation, one red line). Done.
- 97 restore switches and `<Board claims>` retired (always on; old settings files load, noted once, backed up per
  version). 53 without evidence are kept until 2.22.10 (below). Done.
- P1/P2 deleted; the shared judgement and the A2 seal safety stay. Done.
- R23 at 2 (Gunnery's Ask, cut below; the jobswave2 errand registry, kept), R26 at 0, R36 at 0; R33-R35 tag exemptions
  removed. `tools/lint_cwp.py` stays (G10). Done.
- The docs' "two paths" sections are gone; the kept switches sit on the settings window's Advanced tab. Done.
- Surgery's surgeon and closer are on the board (D-6.16). Done.
- keepaboard is a budget on the board's solve; the suit trip waits for a carry in time; the helm has no old fallback. Done.
- From 2.22.7: the refuel, sidearm, turret-ammo and empties trip tables folded (K4); overhaul and quartermaster moved
  to 2.22.10. From 2.22.8: the seal lines keyed by the breach incident. The rest moved to 2.22.10 with reasons.

## 2.22.10: consolidation

### Left for later (2.22.9, with reasons)

- **Gun and Watch solved by the board** (cut item 1): the seat planner is a joint plan over posts, the second gunner and
  the sub watch, the F-4 rows need a played 2.22.8 round, and DivingGear still asks through `Gunnery.Ask` (lint R23 2).
  `gun.none`, the 砲位 round line and the RESULT fields `gun_board`/`gun_none` wait with it, and so does A-9.1.
- **The Overhaul and Quartermaster trip tables** (cut item 5): many readers each, no round on the folded tables yet.
- **The rod swap folded into `AIObjectiveSwap` (D-8.32) and `ClaimBook` deleted (D-8.17):** both serve `reactorowner`,
  `fireboard` and `doorboard`, which are kept switches.
- **The crew sortie's ammo top-up during the sortie:** it races the escort kit, and `armoryammo` is a kept switch with no
  round evidence.
- **Live checks for `armedwindow`, `escortgap`, `escortammo` and `stableline`:** each needs a fight to observe; the round
  line counts stay meanwhile.
- **Reason ids for `medical.xml`'s `<Bed reason>` rows and other modules' free-text reasons:** a data-format change;
  2.22.9 added `care.need.surgery` only, and a non-Chinese host still sees `care.why.busy` for a free-text reason.
- **A reactor incident kind (D-8.37, second half):** the reactor has no incident machine; decide first whether it is one.
- **`MindContext.StateScale` and `Pending.Neutral`:** dead after the legacy round went; removing them touches the minds'
  tests of record.
- **`<ReactorFuel warden="false">` or the fuel kind off still runs `<ReactorFuel>`'s own early swap:** decide whether that
  becomes vanilla.
- **The 53 kept restore switches** (`Fixes.KeptRestore`: jobswave2, fireboard, doorboard, reactorowner, weldboard,
  helpboard, dockhulls, outsideretry, the 2.22.6.1 and 2.22.7 switches, the rest of 2.22.8's): each is retired when an
  owner round on a version that contains it shows it on with no fallback or failure line (A-9.5), otherwise kept with a
  reason.
- **The optional `evac.carry.suitlater` line** (the carrier says it will suit up after the carry).
- **board-2 (2.22.9 review, uncertain):** a dive trip added before the evacuation kept the carry is not held; whether
  it drops the patient is unproven (vanilla deselects only the top-level objective, VANILLA-NOTES 2.22.9).
- **D10 note:** the enemy vessel's states stay Watched (2.22.4 r2a-6); the Held list is a player's order, downed and docked.

### Where each item went (2.22.10 C0)

Packages of SPEC-2.22.10: K1 board core, K2 medical/combat stations/navigation, K3 damage control and logistics, K4 docs.

- Gun and Watch on the board, `gun.none`, the 砲位 line, A-9.1: **K2** (cut order: first to go to 2.23).
- Overhaul and Quartermaster trip tables: **K3**.
- Rod swap into `AIObjectiveSwap` and `ClaimBook` deleted: **2.23** (they serve `reactorowner`, `fireboard`,
  `doorboard`, kept below).
- Sortie ammo top-up during the sortie: **K3** (`armoryammo` is now a Feature, D-10.2).
- Live checks for `armedwindow`, `escortgap`, `escortammo`, `stableline`: **K2** (a NOTES request; the integrator adds them to `Dev/`).
- Reason ids for `<Bed reason>` and the water party: **K2** (C0 added `WhyId`, `why.*` and `water.why.*`).
- A reactor incident kind: **K3** decides; no machine → **2.23** with the reason.
- `MindContext.StateScale` and `Pending.Neutral`: **K1** (dead-code list).
- `<ReactorFuel warden="false">` early swap: **K3** decides (the note stays "暫留，2.22.10 決定" until it does).
- The 53 kept restore switches: **C0** decided (D-10.1, below): none retired, 5 became Features, 48 kept to 2.23.
- `evac.carry.suitlater` and board-2: **K3** (DivingGear) or 2.23 with the reason.
- D10 note (enemy vessel states stay Watched): **K4** (docs).
- `Modules.Patched`, one binding record per old body: **K1** + **K2**; `Recovery.Tick` into `App/Wiring.cs`: **K3** + the
  integrator; the departure machine and the ledger recount: **K3**.

### Planned
## 2.22.10: consolidation

- Cross-version invariants, each with a check: the board is the only broker, every work kind has a board spec, and so on.
- Duplicate logic and dead code left by eight versions built in parallel packages.
- **From 2.22.7:** the departure machine (B7, D-7.18); the ledger's recount without LINQ or allocations.
- Left for this step: staggering the raw module timers, `Recovery.Tick` into `App/Wiring.cs`, line ids for the water
  party's reasons, `Modules.Patched` for owners without patches, one binding record per old body.
- Docs and localisation made consistent; CHANGELOG roll-up; README, Workshop description and preview refreshed; the
  Steam changenote kept under the Workshop's length limit.

## 2.23 and later

**The kept restore switches (2.22.10, D-10.1).** No owner round on 2.22.8 or 2.22.9, so none was retired; each is kept
with its reason in `Fixes.KeptRows` ("kept: no owner round on 2.22.8/2.22.9" and what its false branch still runs) and
sits on the settings window's tab 進階（暫留，2.23 決定）. 2.23 retires each one that an owner round shows on with no
fallback or failure line (A-9.5); four of them failed the reclassification rule (keepwatch, stableline, surgerycall,
cleanupcrates: their false runs an older rule). The 48: jobswave2, fireboard, doorboard, reactorowner, weldboard, helpboard, dockhulls; outsideretry; from 2.22.6.1 playergates, surgerycall, prepsafe, coldstore, muzzlefrom, lanewall, laneshoo, combataside, handover, playercare, boardwater, ownsortie, switchrelay, fuelgens, refilltag; from 2.22.7 cleanupcrates, stationcap, stationspares, stationfuel, noplace, mainrepick, emptybin, shelfswap, cellsuse; from 2.22.8 armedwindow, covertenure, escortgap, escortammo, gunnergrace, stableline, keepwatch, opiateguard, lifefirst, needlerenew, deusizine, castbandage, bloodfit, missingnow, memokey, arrestfirst. With them wait the rod swap into
`AIObjectiveSwap` and deleting `ClaimBook`.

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
