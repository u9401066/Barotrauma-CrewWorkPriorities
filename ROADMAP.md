# Roadmap

What comes after 2.22.6, in order, and what each step changes for the crew. What has shipped is in the
[CHANGELOG](CHANGELOG.md); the reasoning behind the 2.22 line is the [2.22 design](docs/design/2.22-DESIGN.zh-TW.md)
(Traditional Chinese). [繁體中文](ROADMAP.zh-TW.md)

**Status (2026-12-18):** 2.22.6 and its hotfix 2.22.6.1 are released (tags `v2.22.6`, `v2.22.6.1`). 2.22.7 is built
and reviewed on `dev-2.22` (version 2.22.7, not released yet; it includes 2.22.6.1 and the 12-18 fixes). 2.22.10 closes the 2.22 line.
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

## 2.22.7: logistics wave 2, the stock ledger, salvage

**Built and reviewed (2026-12-18), not released yet.** What changed is in the [CHANGELOG](CHANGELOG.md). The items
below that did not make it moved to 2.22.8, 2.22.9 and 2.22.10 (marked "from 2.22.7"). The outside rescue is on by
default (decision G15: the review's 3 issues fixed in the settle, none in recheck rounds 2-5). 2.22.7 also includes
the 2.22.6.1 hotfix and the fixes from the 12-18 games (FIXPLAN-1218 section 2: storage, canisters and the outpost,
full-width chat, docked origins; 12 new switches, decision G16).

- **Stock ledger** (design B1, B13, C2): every stock (suits, oxygen, welding fuel, extinguishers, ammo, fuel rods,
  medicine) has a target and a reorder point; a shortage becomes work in time (move, craft, deconstruct) or an "advise
  to buy" line when nothing aboard can fix it. Turret ammo has a target per turret. The 2.22.1 docked targets become
  the docked view of the same ledger.
- **Consumption history** (D8, C3): use per hour at sea and one line per trip, kept in a file on the host, never in the
  save. A missing or unreadable file means the default rates.
- **Logistics on the board:** storage moves, floor sweep, tidying, empties, refuelling, recharging, upkeep, extinguishers,
  turret ammo, sidearms and the quartermaster become board jobs with one executor; their private job lists go.
  Storage lines in F3 only when something changes.
- **Salvage of wrecks and ruins:** only with no known able hostile on the way or in the room; never outposts, stations,
  friendly subs or players' bodies; mission items skipped. Heavy suits across water; one trip takes what fits.
- **Home & Harbor names out of the home code:** moved into `Integrations/HomeAndHarbor` (lint R26).
- **From 2.22.6:** the fracture, bleeding and organ tests read the adapters' aliases; surgery and triage guards ask
  `Capabilities`.
- **Settle the outside rescue** (off since 2.22.6): review against its decision table until a round has no important
  finding; only then `<CareFixes outsideretry="true">` by default. Done (G15): on by default from 2.22.7.

## 2.22.8: fire team, doors, the reactor's single owner

- **FireTeam:** the fire incident publishes the fire-team offers; vanilla's extinguish objective does the work; foam
  grenades are another way to answer the same offer.
- **DoorJob:** one kind of door work (fire containment, pressure doors, door patrol, recovery reopening) and one writer
  for doors, with the player-touch rule.
- **The reactor has one owner:** the warden's lease decides who operates it; the damage-control take-over, refuelling
  and meltdown become rules of that owner; vanilla's operate-reactor only on a player's order.
- **Outside welding and foam** become alternatives of the same seal job; `ClaimBook` goes (the lease is the only record).
- **Starved loads get a response:** for a broken link or an open relay an engineer goes to the item; other causes stay
  reported (2.22.3 only names the cause).
- Check in the owner's round: the invariants I1 and I7 at 0.
- **From 2.22.7 (review):**
  - W4: the armory hand-out and the husk dose read the bot state (`BotStates.Blocks`) instead of the legacy free test;
  - W5: the remaining per-item back-offs (refuel's bad spares, turret ammo retries, sidearm marks, empties' scrap holds,
    upkeep and extinguisher skips, floor sweep, tidy) become `FailMemory` causes (`Taken`, `BadSpare`, `RetryAmmo`,
    `TurretRun`, `CraftRetry`), same seconds;
  - the I6 monitor reads the ledger's rows at sea too;
  - an Announce ledger row posts a quiet board dead letter (I1) as well as its F3 line;
  - salvage: a carrier stopped by a hostile finishes the stow in a return-only haul; a low tank is swapped before
    leaving instead of the bot just not being sent.
- **From 2.22.7 (12-18 games, power-2, G16):** a stopped power source is handed to refuelling or the reactor's keeper
  (a new dispatch, not a small fix).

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
