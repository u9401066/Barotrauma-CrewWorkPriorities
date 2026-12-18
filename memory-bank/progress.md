# Progress

> 中文摘要：CWP 的進度表：已完成的版本（每版一行）、2.22.7（已做好並審查，等發布）、接下來的 2.22.8–2.22.10。

Updated on every important operation, first of all the Memory Bank files (order: progress > activeContext > decisionLog).
The full notes per version are in [CHANGELOG](../CHANGELOG.md); the plan is in [ROADMAP](../ROADMAP.md).

## Done

Dates are release dates from the CHANGELOG, with the release or hotfix branch where one exists. "Static checks only" means nothing in that version ran in the game before it
shipped; the owner tests in play.

### 2.22 line: the whole ship as one closed system

- [x] **2.22.6.1** (2026-12-18, `hotfix/2.22.6.1` from `dfe0b71` = `v2.22.6` code + governance) Hotfix from the 12-18
  games, three packages merged: player surgery runs, table prep keeps to its place, cold storage, player patients at the
  outpost, station carry hand-over (A/C); muzzle lanes, boarding cover in the water, the board's own sortie, escort
  aside (B); power diagnosis, fuel generators, refill tags, self-check false positives and the round report (C).
  15 switches (false = 2.22.6), all in the `cwp_board legacy` off-list. Patches 89 → 90 (server). Version, changelogs
  and docs committed (`chore(2.22.6.1)`). Static checks only. Tagged `v2.22.6.1` and merged forward into `dev-2.22`
  (`merge(2.22.7): carry hotfix 2.22.6.1 forward`).
- [x] **2.22.6** (2026-12-18, release-2.22.6) Medical care on the work board: one care plan per casualty, treat/carry/seek care solved
  by the board (every life = 1), buddy aid, ward round, blood draws as board jobs, crisis craft of the one missing
  life-saver, evacuation keeps its casualty; the outside-rescue run machine shipped **off** (`<CareFixes outsideretry="false">`).
  Patches 98 → 89 (server). First release with a tag (`v2.22.6`) and a GitHub Release. Static checks only.
- [x] **2.22.5** (2026-12-18, release-2.22.5) Back to readiness: armed backup in open water through the board, a recovery checklist after
  every breach, fire and enemy-sub fight, clue survey through the board, suit stow deadline, departure check names worn
  engines, pumps and sonar. Static checks only.
- [x] **2.22.4** (2026-12-18, release-2.22.4) The machines go live: ship state `ShipMode` (L0), bot states `BotStates` (L3), lease mirror
  (L2), breaches and fires as incidents, `FrameDriver` (8 phases, 6 ms frame cap); 2.17.1's base-first damage path (P0)
  deleted, P1/P2 kept behind switches and counted. Static checks only.
- [x] **2.22.3** (2026-12-18, release-2.22.3) In-game settings window (pause menu, client build only, host writes), pressure evacuation,
  closing doors to keep dry rooms dry (never on a player), a cause for every starved device. Static checks only.
- [x] **2.22.2** (2026-12-18, release-2.22.2) Core and board as broker: damage-control work given out by the board and run by vanilla
  objectives, cost model in expected lives (Life > Ship > rest, each solved exactly), tiered console log, speech caps,
  typed settings with `ModConfigs` overrides, mod safety, `Integrations/`, enemy-sub incident, `docs/REFERENCES.md`.
  Patches 124 → 98. Static checks only.
- [x] **2.22.1** (2026-12-17, release-2.22.1) Home port autonomy at your own Home & Harbor outpost: stock targets, craft at home (D5),
  surplus to the outpost (D6), deconstruct bin, chat requests (`!拿`/`!bring`, `!做`/`!craft`, `!缺`/`!need`). Includes
  2.22.0.1 and 2.22.0.2.
- [x] **2.22.0.2** (2026-12-17, release-2.22.0.2) Hotfix: firing lanes and player guard for turrets, no rescue into a muzzle lane.
- [x] **2.22.0.1** (2026-12-17, release-2.22.0.1) Hotfix: enemy-submarine missions (enemy crew no longer counted as ours), no EVA under
  enemy-sub fire, outfit yield never downgrades the giver, a suit brought to a suitless player.
- [x] **2.22.0** (2026-12-17, release-2.22.0) The 2.22 skeleton (14 ship domains x 5 stages, ledger of countdowns and stocks, read-only
  invariant monitors) plus sinking and air: ballast breaches not deferred while sinking, autopilot ascent (D2), air and
  pressure on the sub alert.

### 2.21 line: the crew work board

- [x] **2.21.3** (2026-12-17, release-2.21.3) Fixes for the board, a fire clock and real clocks for repairs and doors, the round report
  and audit (`[CWP 回合]`, `[CWP RESULT]`, `[CWP 稽核]`), fire coordination, combat-gear harness.
- [x] **2.21.2.1** (2026-12-17, release-2.21.2.1) Compatibility hotfix for game 1.15.40.0 / LuaCs 1.0.125 (2.21.2 no longer compiled).
- [x] **2.21.2** (2026-12-10, hotfix-2.21.2) Team2 fix (`OnOurTeam`), death report names the attacker, surgery for players, operating
  table prep.
- [x] **2.21.1** (2026-12-09, release-2.21.1) Medical hotfix: type-based treatment rows (burns from other mods became treatable), health
  scanners kept charged, outfit rating.
- [x] **2.21.0** (2026-12-09, release-2.21.0) The crew work board (publish, lease, journal, `cwp_board`), NPC minds by personality,
  reactor warden; `cwp_board check` runs about 60 s into each round.

### 2.20 line: medical core and shared owners

- [x] **2.20.7** (2026-12-09, release-2.20.7) Carry ledger, item homes, empties and recycling routine, one gunnery seat planner,
  resuscitation (CPR, life-savers), escort site return, home upkeep.
- [x] **2.20.6** (2026-12-08, release-2.20.6) One "home" scope for the sub and your own outpost; item ownership; refuel replaces
  the separate outpost life support.
- [x] **2.20.5** (2026-12-08, release-2.20.5) Medic keeps medicine in stock (deconstruct and fabricate), ward rounds, learning which
  treatments work, derived treatments for mod medicine, turret watch rotation, own-outpost oxygen and fuel.
- [x] **2.20.4** (2026-12-07, release-2.20.4) Downed crew in water dragged home, first aid while a player holds the patient, fire
  discipline, level dangers avoided.
- [x] **2.20.3** (2026-12-07, release-2.20.3) Guards step ahead of a charge, drainage for pneumothorax, docked outposts not counted as
  the crew sub, performance (one scan per item kind).
- [x] **2.20.2** (2026-12-07, release-2.20.2) Shot gate: no shot with a player in the cone or within 3 m; escort evacuation under fire;
  armed sortie.
- [x] **2.20.1** (2026-12-07, release-2.20.1) Radiation sources aboard, medical report (`cwp_medreport`), medic standby, weld reach.
- [x] **2.20.0** (2026-12-04, release-2.20.0) Medical core part 1 (Neurotrauma vital-sign triage, antibiotics one dose at a time,
  scanner choice, injury log) and dispatch limits.

### Earlier

- [x] **2.19.1** (2026-12-03, release-2.19.1) Bots operate at treatment beds (Neurotrauma surgery). **2.19.0** (2026-12-03) treatment beds
  phase 1.
- [x] **2.18.2** (2026-12-03, hotfix-2.18.2) Mining-order hotfix (cover), fields of fire. **2.18.1** (2026-12-03, hotfix-2.18.1) AutoPulse hotfix.
- [x] **2.18.0** (2026-12-03, release-2.18.0) Emergency repair core (damage control), Neurotrauma treatment trees, blood bank aboard.
- [x] **2.17.1** (2026-12-03, hotfix-2.17.1) `<RescueGate>`: no first aid that goes nowhere (bots walking into walls).
- [x] **2.17.0** (2026-12-03) Passenger care, patient transport, fabrication fixes, donor-card blood types.
- [x] **2.16.0** (2026-12-02) Senses (bots act on what they perceive), Neurotrauma first aid, supplies, ammo and fuel.
- [x] **2.15.0** (2026-12-01) Source split into submodules, developer docs; the repository becomes the source.
- [x] **2.14.0** (2026-12-01) Exploring wrecks, ruins and beacon stations with several escorts (order `cwpsite`).
- [x] **2.13.0** (2026-12-01) Kill cheers, lending, guard formation, lights.
- [x] **2.12.0** (2026-11-30, GitHub only) Go-mining order `cwpmine`.
- [x] **2.11.1** (2026-11-30) Fixes the reactor fires caused by 2.11.0's refuel ahead. **2.11.0** (2026-11-28, GitHub
  only, withdrawn) refuel ahead.
- [x] **2.10.0** (2026-11-28, GitHub only) Compatibility report (`cwp_compat`), casualty care.
- [x] **2.1.0–2.9.0** (2026-11-25 to 2026-11-28) Escort order (`cwpescort`), husk boarding fixes, move to game 1.15 and
  the LuaCs plugin (2.6.0).

## Doing

- [ ] **2.22.7: logistics wave 2, the stock ledger, salvage, Home & Harbor names out of the home code.** Built on
  `dev-2.22` from `v2.22.6`.
  - Stock ledger: every shortage becomes work in time (target, reorder point), turret ammo per turret, "advise to buy"
    when nothing aboard can fix it; D8 persistence in a host-side file (never in the save).
  - Logistics jobs onto the board (`BoardJobs` wave 2) and one executor; their private job lifecycles go.
  - Salvage of wrecks and ruins (property risk cap, never outposts, stations, friendly subs or players' bodies),
    heavy suits across water, bundles per trip.
  - Home & Harbor names move from the home code into `Integrations/HomeAndHarbor` (lint R26).
  - Carried over from 2.22.6: fracture, bleeding and organ tests read the adapters' aliases; surgery and triage guards
    ask `Capabilities`.
  - **Settle the outside-rescue run machine** that shipped off in 2.22.6: review against its decision table until a
    round has no important finding, and only then switch `outsideretry` on by default.
  - [x] C0 (integrator, 2026-12-18): contracts and stubs frozen (stock ledger, purchase list, consumption file, trip
    ledger, salvage sites, salvage haul, storage room rows, wave-2 `Publish` stubs, `BoardJobs.Pinned`/`Legacy`,
    `ItemScan.Candidates`, `HomeFacts` and `Compat.StoreOffer` complete, the H&H adapter unregistered); `Managed` renamed to
    `Executor.Trips`; switches `<StockFixes ledger persist advisebuy storage triphours keeptrips>`,
    `<BoardFixes jobswave2>`, `<IncidentFixes salvagewrecks>` with labels and the legacy line; new ratchet **R34**
    (logistics owner picks, 18; the spec's "R33" was taken by 2.22.6). No behaviour change.
  - [x] Packages merged into `dev-2.22` (2026-12-18, order K2 72ed850, K1 42c5a92, K4 92cc467, K3 654dddc) and the seam
    fix 237219e; R34 18 → 0, R26 1 → 0, `ItemIndex` deleted.
  - [x] Review round (2026-12-18): 72 verified findings; fixed or recorded in the settle commit
    `fix(2.22.7): review fixes, version and docs` (version 2.22.7, CHANGELOG, REFERENCES R80-R99, docs, NOTES files
    removed). Static checks only (the pre-commit hook's selected checks); never run in game.
  - [x] Outside rescue: kept off at the settle (G12): this review found rescue-1 (important), fixed with rescue-2/3;
    recheck rounds 2-5 found no outside-rescue issue, so `outsideretry` is **on by default** from 2.22.7 (G15).
  - [x] Second recheck (2026-12-19, `fix(2.22.7): recheck 2: ...`): 10 findings fixed (actuator stops keep the
    features' back-offs, sidearm interruptions unpenalised, Life/Ship chores never capped, salvage air stop not Done,
    partly used welding fuel counted, role-less salvage tallied, salvage jobs cached, legacy lapses as 2.22.6, round
    length at round end). Same switches; one new line id. Static checks only.
  - [x] Hotfix 2.22.6.1 carried forward (`merge(2.22.7): carry hotfix 2.22.6.1 forward`, 4430f1f): its 15 switches
    sit beside the 2.22.7 ones in the `cwp_board legacy` line; 2.22.7 includes it (CHANGELOG [2.22.7] intro).
  - [x] 12-18 items folded in (2026-12-19, FIXPLAN-1218 section 2): packages F2 60a7b31 (canisters and harbor), F1
    c48e0a7 (storage), F3 31388ba (chat width, docked round-end origins, executor words) merged in that order
    (d956f4a, 565292e, 84ee7ac). 12 new switches, all default true, false = 2.22.7 before these rounds, all in the
    `cwp_board legacy` line: `<StockFixes noplace mainrepick emptybin shelfswap cellsuse>`, `<HomeFixes cleanupcrates
    stationcap stationspares stationfuel stationadvice widthfold endtags>`; the rest under `storage` and `jobswave2`.
    Settings 781/781/781; patches unchanged (90 server). power-2 moved to 2.22.8. Static checks only.
  - [ ] Release gate `sh .githooks/pre-commit --range v2.22.6..HEAD` on a clean tree, tag `v2.22.7`, GitHub Release.
- [ ] **2.22.8: FireTeam, DoorJob, the reactor's single owner, the seal job, starved loads, combat assistance and the
  medication order** (`dev-2.22` from `v2.22.7` df0a6d2; SPEC-2.22.8, FIXPLAN-1218 §3.1-§3.3).
  - [x] C0 (e27769c): contracts, stubs, 25 switches (default true, in the `cwp_board legacy` line), R35 (12), CWP120, I7.
  - [x] Packages merged (2026-12-19, order K4, K1, K2, K3, K5, K6; conflicts only in the generated `docs/MODULES.md`)
    and wired (`feat(2.22.8): wire the merged packages ...`): PriorityRules (non-owner reactor operate 0, keep-watch
    re-bind), self-check groups 火場, 門, 反應爐, 焊補, 認領, 戰鬥協助 and the 電力/醫藥 additions, round lines and
    RESULT fields, `ErrandSource.PowerRepair = 41`, the rod errand's board path, board foam drops in FoamGrenades'
    memory, I6 at sea, the Announce rows as quiet dead letters, dock-hull keys in DomainSmoke and CombatGear, REFERENCES
    R102-R125 (package ids renumbered), ratchets R35 12 → 0, R23 9 → 8, R22 397 → 396. Static checks only (the hook's
    selected checks; client build by hand); never run in game.
  - [ ] Settle: CHANGELOG pair, README, ARCHITECTURE A-8.x, design doc, VANILLA-NOTES, ROADMAP, version 2.22.8, the
    NOTES-K*.md files removed, decisionLog D-8.x; review round; release gate `--range v2.22.7..HEAD`.
- [x] **Governance adoption** (dfe0b71, on `dev-2.22` since 2.22.6): CONSTITUTION, bylaws, this Memory Bank, ROADMAP,
  two diagrams per key doc, Conventional Commits, hook-first verification (G1).

## Next

- [ ] **2.22.8** (now in Doing) FireTeam (fire incident publishes offers, vanilla extinguishes), DoorJob (one kind and one writer for
  doors), the reactor's single owner, the starved-load response (an engineer for a broken link or an open relay).
  From 2.22.7: W4 free tests, W5 failure-memory causes, I6 at sea, the Announce
  dead letter, the salvage return-only haul and tank swap. From the 12-18 rounds: power-2 (a stopped power source
  handed to refuelling with the sub's surplus fuel, a shut-down reactor to its keeper, station batteries counted).
- [ ] **2.22.9** Remove the old paths and the restore switches (D1): `cwp_board legacy`, `WorkBoard.Guard` fallbacks,
  `legacyFree`, every Restore switch; feature switches stay and "off" means vanilla. From 2.22.7: the wave-2 private
  trip tables (D-7.2).
- [ ] **2.22.10** Consolidation: cross-version invariants, duplicate and dead code, docs and localisation consistency,
  CHANGELOG roll-up, README, Workshop description and changenote refresh. From 2.22.7: the ledger recount without
  LINQ, the departure machine (B7, D-7.18).
- [ ] **2.23** Missions, sonar watch, rest rotation, the outpost away from home, economy advice, big-ship scheduler,
  localisation (see ROADMAP).

## Blocked

- [ ] Deleting the old damage paths P1/P2 needs log evidence from a played round of 2.22.2 or later (none yet).
  Otherwise it happens with D1 in 2.22.9.
