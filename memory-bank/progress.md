# Progress

- 2027-01-02 • Added mode-specific checks for lost last-dose requests, panel eligibility, clothing reservations at receipt and confirmed placement of hand-only cargo. The test matrix lives in TESTING.

- 2027-01-02 • 2.28.6 brings interrupted jobs, handovers, gear requests, escorts, boarding defence and medical standby together. The isolated inventory run verified two deliveries and a return. A separate NTCS run covered standby through closure.

- 2027-01-02 • Added inventory and gear request regression cases. The Logistics tab includes `Outfit.keepgifts` and `HomeFixes.gearwishdelay`. Pending requests appear under supply goals.

Reproduced the NTCS standby case in an isolated server with one medic and active physics. A standing weapon trip held the first reserve until 107 s. After releasing the medic's personal trip, the next run obtained standby at 3 s, transferred to surgery at 10 s, and finished at 45 s. Both runs consumed one bag of saline and cleared infection before closure.

Reviewed 21 rounds on two versions. Two consecutive 2.28.5 rounds had 57 eligible surgery bids for one patient blocked by medical standby. A detached beacon left a conscious critical teammate without a local responder. Fixed both dispatch paths, two stale diagnostics and critical self-aid delay. Added boarding, medical standby and field care regression cases.

Investigated a water call with travel estimates of 17.8 and 22.6 seconds and an end about 13 seconds later. The original log does not distinguish clearance from timeout. Added departure, equipment, order and hatch checks to the water self-test. Live pathing and multiplayer checks remain open.

Corrected the campaign-only Medical Records warning and Matriarch gene description. Checked named item definitions and treatment exclusions against active XML. Split the Barotraumatic parasite notes and left EK cautery to players.

2.28.5 adds a host-side impact report. An isolated EK 3.3 to 3.4 replay identified the six changed wire duct IDs and flagged wiring and fabrication. The Workshop support graphic separates medical rules, equipment, station work and limited coordination.

Reported a live conflict between boss precautions and a running reload. Added a bounded safe-room allowance to the existing suit check and coverage for the deadline and hazard overrides.

2.28.4 links urgent medicine production and collection to the individual patient. Outpost fuel pickup rechecks the reserve. A client comparison yields to visible decision buttons. Added focused checks for patient grouping, stock changes, speech timing and prompt clearance.

Added a client-only item comparison for the shop and fabricator with a local switch, seven sets of labels and a small row test.

The 2.28.3 reservation sweep now drops lapsed entries individually. Supply runs keep their item when the table grows beyond 128 entries.

> 中文摘要：2.28.3 增加急救交接、軍械請製和外勤撤離檢查。

## 2027-01-01 · Turret resupply

The same one-witness rule now covers a change of caregiver during an active resuscitation delivery and a welder cancelling an unneeded fuel tank. Handovers retain the original item and the original helper. The shared check uses the game's sent message, the actual listening channel and the live recipient before calling the task owner.

An officer out of direct contact can ask a witness to pass the order on. Only the active trip's box search may restart. The gunrelay scenario checks the officer, witness, runner and loaded item.

On the private Humpback drill a mechanic delivered the specified box after a relay. Removing the threat before the meeting kept the plain box. In the late-contact case an engineer relayed the order to the same assistant who had already selected a plain box. The original objective then delivered the marked physicorium box. A separate run showed that suiting up can legitimately preempt this trip.

Added officer selection to the existing turret supply path. A fresh contact in the gun's arc or a reachable firing mount can justify priority. The runner reports a good round on pickup. The sandbox exercises the officer roster and the in-round check observes actual reports.

## 2027-01-01 · 2.28.3 continuity

Added separate checks for offer state, response authority, input ownership, actual delivery and continuing readiness. Multiplayer and campaign checks remain open.

## 2027-01-01 · 2.28.2 equipment and supplies

Built on v2.28.1. Shared tool facts with mining, routed production and pickups through the same workload score,
and paired refill and handoff checks with actual inventory transactions. The initial pocket refusal was an active carry claim. In the third mixed sandbox, a bandage from each
of two different field kits and an advanced scalpel from a surgical kit reached a second bot. Reservation prevented
lending and release restored it. One production batch was approved once, crafted by another bot and collected by
the requester. Mixed live checks passed 365 with 4 groups without targets, base 329 with 5 without targets.
The isolated server ran no campaign. A real multiplayer prompt and long-session performance remain unverified.

## 2027-01-01 · 2.28.1

The first mixed-content check found a conflict between a raw medical exclusion and the filtered treatment list.
Read the original exclusion and separately check both treatment lists. On a repeat in an isolated eight-bot
sandbox the self-check passed 1,258 checks, with 47 more in the medical dispatch scenario. A second-level kit
received the dressing and the mixed 12-slot bag reported three ordinary slots. No player campaign was loaded.
After a cross-review of swaps, the ledger and helper duties, the mixed server with the repository harness passed
1,267 checks and 47 dispatch checks. The cabinet scenario verified that a simulated yes equipped the stocked belt
on its intended wearer with its contents intact and no outstanding reservation. On a separate server without
third-party gear, 1,095 checks passed. A controlled helper shortage moved one real dressing only after a full
recipient gained space. The 36 focused careplan tool tests passed. Both server tests used eight bots.
The first staged hook identified an out-of-date module index and a Workshop description over the byte budget.
Regenerate the index and trim the new copy. Human responses, actual campaign equipment and long sessions need play.

## Candidate work

### Production follow-up (2.28.1)

Separate the answer, assignment, machine and medical pickup. Recheck the 10:24 modded blood loss report, delivery of a multi-item batch, reassignment and a missing recipient in an isolated server.

### Crew production requests (2.28.1)

Test the path from a personal loadout gap or a pre-departure medicine count through consent, assignment, machine output and collection. Keep treatment independent.

### Shared work on the board (2027-01-01)

Tie repeated offers, leases, field orders and patient handoffs to the crew's own target. Keep work keys distinct. Record the reason when a dependent task waits, and distinguish withdrawal from completion. Check the battle runner's non-combat orders, the former reactor operator and a metal crate picked up in transit.

### A party of four at the dock (2027-01-01)

In an isolated sandbox with a full outpost connected to a Dugong, three guards and a medic entered, approached the leader, fought and returned. The medic gave three doses but the board still requested a hand. Track the active rescue under the escort, check for contact again at radio delivery and keep another patient's requests independent. The test records the party at the same time and checks actual home positions. A second run exposed a gap between the last dose and bleeding subsiding. The medic can watch an improving leader briefly, releasing the case on deterioration or loss of contact.

### Escort through the station door (2027-01-01)

The mining outpost round showed four escort orders followed by four return decisions about thirteen seconds after follow began. The next three vanilla follow orders led to combat. Added an explicit-order exception for the actual mission station, a dry crossing check, a distinction between setting off and entering, and visibility checks at flooded bends. Hostages take precedence over misleading rescue tags. A run on the original terrain is still outstanding. Crew injuries in foreign rooms can now be observed through the normal perception and reporting paths.

### Security briefing (2027-01-01)

Added optional pre-departure reports for a known hostile vessel or hostile station, with a human leader, distinct suggested and confirmed escorts, a home watch, public stock matching and short-lived visual advice. The command tracks a target without issuing orders. Thirty isolated policy checks passed. Still to test in game are station allegiance and sightings, real public cabinets, delivery to the right person and cancellation during the approach.

### 2.28.0 playtest and follow-up (2027-01-01)

The installed candidate was compared with the packed snapshot after backing up 2.27.1. Keep that build fixed for the playtest. Later work in dev-2.28 rechecks doors, oxygen supply and spare tank deliveries. The Crew Initiative adapter retries each failed query separately. The isolated checks passed with the API absent (2) and simulated (36). In-game co-existence remains unverified.

### Move Up and the 2.27.2 fixes (2026-12-31)

- Five 2.27.1 rounds, eight audits, one round with three failed checks. Port the 2.27.2 fixes without mixing the separate release candidates. The station job was taken one sampling interval after I9. Two damage-control handoffs described lower raw bids as the maximum.
- Exercise interrupted requests, role-specific care, departure and contact, then compare turret and expedition reports with actual attendance. Keep the campaign, its original settings and the published package intact.

## Done

### 2.27.1 (2026-12-31)

- [x] **Emergency care (G76).** In three NT CS 2.1.2 sandbox rounds before the last shock and bedside changes, the mixed-injury patient was awake and breathing through 300 s. First stable samples at 134, 131 and 137 s. Checked delivery ownership, the transfer timeout, compression timing, bag inserts and overlapping treatment limits. Partial mod set, normal battery, no player, no campaign load. Residual organ injuries still require care.
- [x] **Handoffs.** Count active bedside treatment for the same patient. Guard against a second shock while the first takes effect. Nine shock checks passed on a live server with both skill levels, including an empty device and delayed AED response.
- [x] **Final 2.27.1 rescue.** In a fresh isolated round the patient was awake and breathing from the 141 s sample through 300 s. Brain damage reached zero by 230 s. Kidney and heart damage remained. The EA NTCS patch also overrides surgerykit, so the dispatch test compares the same injector against its winning package and other enabled packages.
- [x] **Bed arrival.** A patient waking beside the station could time out trying to walk there. Before the fix two isolated kit trials stalled after the needle, with and without the EA override. With arrival recorded at the station the medic opened, clamped, retracted, drained and sutured in 15 s. The diagnostic now samples position, job and holder.
- [x] **NT CS integrations.** Trace the incision stun to its source and the concentrated injector to the EA NTCS override. Cover a change of actor, a real hit, a closed incision and the dose thresholds in the dispatch scenario.
- [x] **Player interface.** Settings tabs, long labels, private crew questions and gene treatment rules. Keep the existing Workshop introduction and carry the 2.26.2 changes into the combined update for readers coming from 2.26.1.

### 2.27.0 (2026-12-31)

Search and descriptions, cargo protection, crew questions, emergency board, care reports by the actual helper, targeted NT checks, optional Real Sonar handling, both Spanish locales and performance comparisons. The NT scenario follows the actual caregiver and checks the drug marker when helpers split the work. See [TESTING](../docs/TESTING.md) for what needs a human client.

Dates are release dates from the CHANGELOG, with the release or hotfix branch where one exists. "Static checks only" means nothing in that version ran in the game before it
shipped; the owner tests in play.

### 2.26.2 (hotfix, 2026-12-24, `release-2.26.2`)

- [x] **Seven packages merged and read together** (2026-12-24, branch `int-2.26.2`, G70). Built apart: one everyday gun and rounds that fit (hf2); the
  station's alarm only for an enemy who gets in, residents beside the crew, used-up things taken apart, the manager's report (hf3); crates and small
  craft as storage (hf4); swaps and gear from the own station (hf5); welders, blood, outside rescue (hf6); the balance (hf7). Three readers found 26
  things between them; repaired: the player's hold (`Armory.LeftBe`) asked by every one who fetches, swaps or hands over gear; the first table made
  the moment the stay counts, before the docking report; loads offered only to who can carry and store them; products put ashore by the balance's own
  carry; what somebody fetches for the other side is his; the armory shut while the station is only being cleared; old advice gone. Read once more: an order given
  after a gift still fetches the kit; a full output nobody empties no longer holds the survey back. Built on both sides,
  the hook's selected checks. Started in the test copy (K-01, Dugong, Neurotrauma, short rounds, exc=0); **nothing about the station has run in a game**.
- [x] **The sub and our station in balance** (2026-12-24, branch `hotfix-2.26.2-hf7`, owner's decision of that day): one table and one carry both ways
  (`Logistics/Harbor`, rule `Domain/Home/BalanceRules.cs`, switch `<HomeFixes balance>`) in place of the spares, the surplus and the stock targets'
  draws. The rule was run offline over a real save and made-up homes: stable after one round, the next moves nothing. Not run in the game.
  Reviewed the same day: the sub's stack of a material comes before the station's (crafts take from the sub alone), a broken fabricator still counts, what
  no pocket takes goes one at a time without dropping what is worn, medicine never leaves for want of room, spares go a quarter at a time.
  Open: whether a thing a player once put into the right cabinet still counts as put aside by him (it holds back most materials aboard).

### 2.25 line: one crew with its players

- [x] **2.25.2** (2026-12-23, tag `v2.25.2` = 9444350e) One release for everything since 2.23.0 (2.23.1, 2.24.0, 2.25.0, 2.25.1 and 2.25.2;
  G50-G54): fighting back while repairing, the crew as the players' teammates, the downed carried to a bed, each player's own language, pistols
  in peace, joined waypoints. Static checks before the release. **Played on 12-23** in two rounds (hosted, one player with ten bots; 9 min at sea, 23 min
  docked): no death, no exception; 3.6 and 3.8 % of the server's time. 53 items to repair, all in 2.26.0.

### 2.23 line: the station is home

- [x] **2.23.0.1** (2026-12-23, tag `v2.23.0.1` = facb4974) Hotfix: the published copy, named after the Workshop title, finds its own package
  (by name, Workshop id or a title starting with the name). Static checks only.
- [x] **2.23.0** (2026-12-22, tag `v2.23.0` = 7bf0095a) The station is home: household list and station power advice, the station's
  defence with the order of answers (I13), cleaning and vent nests, hauls by crate with the residents' help, the player's choices (purchase,
  consent to surgery, wiring); review round 1 and recheck 1 (G49). Static checks before the release; **played on 12-22** (five rounds,
  hosted, one player with bots), which drove the fixes in 2.25.2.

### 2.22 line: the whole ship as one closed system

- [x] **2.22.10.2** (2026-12-22, tag `v2.22.10.2` = 7951e0f4) The life-critical medic: one supply rule, Neurotrauma's data as the source,
  assistants fetch while the medic operates, surgical stock rows, clinic advice (G44-G48). Static checks only.

- [x] **2.22.10.1** (2026-12-21, tag `v2.22.10.1`) Hotfix from the first 2.22.10 round: life-savers, tools
  and sutures brought over the dock as that one item (`<CareFixes bringacross>`), the wearing-off chest needle as Life
  work with a lapse clock and a deadline call (`<CareFixes wearoff>`, needlerenew from 30), the 120 s round clock when
  every player is down and its hold (`<CareFixes roundclock>`, `<CareFixes holdround>`). Static checks only. Review
  round 1 (G35, three `fix(2.22.10.1)` commits): the errand asks for the best life-saver even beside a minor remedy,
  carries the gate's chosen item to a rescuer that may go; the deadline is said without the surgery call; Life from
  the renewal threshold; the hold says its start once per fall, keeps a CPR rescue, ends with Triage off. Review
  round 2 (G36, four commits): D1 for the CPR errand's item, the rescuer fetches an across remedy itself when no runner
  takes it (no abandon pause meanwhile), crisis craft from the renewal threshold, restartable hold end lines held back.
  Review round 3 (G37, four commits): the renewal passes the station gate and the leash (`LifeWork`), the errand follows
  the Treat lease and stops with bringacross off, the renewal line from the threshold with one deadline per interval,
  hold end lines never contradicted with two players, the master switch ends a hold.
  Review round 4 (G38, four commits): at CPR the rescuer fetches an across life-saver itself (the rescue's get-item),
  a failed one feeds the crisis craft; the errand ends when the dock does; the deadline in minutes, no CJK space, a
  more urgent need kept; a held pneumothorax from 15; a held-back hold end becomes the death's line.
  Review round 5 (G39, three fixes and a docs commit): the CPR rescuer's failed own fetch is noted at once (the retry
  wait and the crisis craft work), a needle to renew makes a full-vitality patient a first-aid target (so the errand
  over the dock starts), a held sign at its renewal strength is latched (no flapping), R152's branch order corrected.
  Review round 6 (G40, five fixes and a docs commit): an errand's patient at CPR starts the CPR wait fresh (no second
  copy fetched at once); the renewal is offered on Neurotrauma's low step (`FromOn`, 2 below the row while the marker is
  in) and a rescue carrying the needle is kept and retried; the surgery plan keeps the latched drain; a lapsed renewal
  in one sentence; any said hold end re-arms every start, "up" debounced 30 s.
  Review round 7 (G41, three fixes and a docs commit): the 2 lower start only for the needle's marker and with
  needlerenew and wearoff on (saline, Ringer's, morphine, opium from 30 again); the crisis craft sees the renewal's
  needle before the old one runs out; a hold's end line waits out a bounce up and down and is said after it.
  Review round 8 (G42, four fixes and a docs commit): an errand that turns into CPR prices the runner's trip; a copy
  by a hazard is brought for a last-resort patient or counted stuck for the crisis craft, nothing across for an away
  treatment; the needle renewal is offered while the old needle is in (Neurotrauma's needlec -100 lifted) and its
  selftest no longer skips behind the gate; a held player's leaving is said, another player's bounce stays silent.
  Review round 9 (G43, one fix and a docs commit): a held-back end line that turns into a death or a leave keeps its
  wait, a "gone" whose player is back and down is said with the live reason; the changelogs' needle penalty corrected.
- [x] **2.22.10** (2026-12-21, tag `v2.22.10` = d0dbdfd) Consolidation, the last 2.22 release: the departure machine
  at any outpost (recall, missing and left-behind lines, reason ids), cross-version invariants and timer checks, the
  ledger recount without LINQ, dead code, reports under `ModConfigs/CrewWorkPriorities/reports/`, generated docs and
  the changelog history folder, constitution v1.0.2 (G24). Batch B kept (48) and five Features (G27); review round
  (53 findings) fixed in the settle commit (G25, G26); recheck 2 (8 findings, G28); recheck 3 (5 findings, G29); recheck 4 (7 findings, G30); recheck 5 (3 findings, G31); release audit 1 (23 findings, G32); release audit 2 (4 findings, G33). Static checks only; never run in game.
- [x] **2.22.9** (2026-12-21, tag `v2.22.9` = 7186a72) Off means vanilla (D1): P1/P2, cwp_board legacy and the owner
  picks deleted, 97 restore switches and `<Board claims>` retired, 53 kept (G20-G22); constitution v1.0.1 (G21); review
  round (67 findings). Static checks only.
- [x] **2.22.8** (2026-12-21, tag `v2.22.8` = 1e47ce2 on `dev-2.22`) One owner per device: FireTeam, DoorJob with one
  door gate, the reactor's single owner, PowerFeed's starved-load response, a seal job per gap, help and sortie board
  jobs, the 12-18 combat assistance, medication order and station fixes (25 switches). Review round and three rechecks.
  Static checks only.
- [x] **2.22.7** (2026-12-19, tag `v2.22.7` = df0a6d2 on `dev-2.22`, branch `release-2.22.7`) Logistics wave 2: one
  stock ledger at sea and in port (D5 targets, D8 host-side consumption file, purchase list), BoardJobs wave 2 with one
  executor and `AIObjectiveSwap`, salvage of wrecks and ruins (off by default), H&H names out of the home code (R26 0),
  outside rescue on by default (G15), the 12-18 storage and canister fixes (12 switches), hotfix 2.22.6.1 carried
  forward. Review round and two rechecks fixed in `fix(2.22.7)` commits. Static checks only.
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

- [ ] 2.28 integration review. Based on 2.27.1. Verify the emergency board during handoffs, filter NT diagnostic rows like the remedy table, and keep passive treatment recognition inside its adapter. The alternate tamponade operation is still gated.

- 2.28 NT care review in `tools/careplan` covers the drain recipe, package checks, XML drift, candidate output and a narrow replay of the dedicated server's surgery fixture. The only live priority change it can propose is drain rank 3–5. No game-side JSON loader or automatic install.

- [ ] **2.28.0, battle stations** (2026-12-31, `dev-2.28`). Track the prerequisites of each station independently. Check a dry gun beside a working gun, a missing runner and cancellation.
- [ ] **2.28.0, Move Up.** Added escort and gun reports, temporary battle stations, field supply checks, blocked causes and optional external job reservations. Next verify two leaders, a dry gun beside a working gun and a real add-on handoff in play.
  Both builds and structure checks passed, including crew state and the registered patches. The focused lint covered 31 changed C# files. The two new console lines have translations. Verification in a round, the full lint and the release gate are pending.

- [ ] **2.27 follow-up.** Verify routine speech before the decision panel, cargo unloading and the last settings tabs. Repeat the port check in a campaign. Check genetic effects with and without NT Gene Adaptation.

- [ ] **2.27.0, sonar pings** (2026-12-31, `fix/sonar-pings`). Real Sonar 2.1.1 uses six explosion effects for
  the two ping modes on three terminals. Its data-only adapter lists the pulse effects. Detection tests include
  missing, switched-off and renamed packages. All 16 mod-list samples matched. Checked the six pulses against
  six terminal faults and compiled the changed detection methods against both LuaCs targets in isolation.
  The full checks, module index refresh and a round with the mod enabled are still open.


- [ ] Cargo space on the main sub. Separate the two storage choices, ask one player at a safe stop and use the board to put away loose equipment after an explicit reply. Verify against the selected settings and the live cargo tags.

- [ ] **2.26.0: one engine for several crews, and the repairs of 12-23** (`dev-2.26`; G56-G59, G61-G67). Compared and measured offline; nothing of it
  has run in a game.
  - [x] Step 1, the crews tool (E1): whose every static field is (`tools/crews`, `inspect.ps1 crews`), the ratchet CWP130, lint R42 for
    `Submarine.MainSub`.
  - [x] Step 2, speed (E2): the stock count, the item walk, the gathering look, the power scan, the spare parts and the husk counts no longer
    ask the same question again and again (an item's kind, a cabinet's labels); the old and the new build give the same answers on made-up
    worlds. The leftover stretcher jobs of the last round.
  - [x] An offline crew simulator and a talk meter (E3): `inspect.ps1 sim`, `tools/talk.py`; the result is G61.
  - [x] A meter that names the cause, the self-check at the round's end, CWP compiled before the round (H1 to H3; G57).
  - [x] Step 3, the conversion (`w2260-conv`): 3,041 fields of 200 classes into 226 state objects, `PROVE the same`; CWP130 is 0.
  - [x] Step 4, new objects each round (`w2260-conv`): the hand-written resets are gone (33 steps stay of 134 resets); `crews rounds`
    spoils 3,014 values and finds only those left over that are meant to outlive a round (G58); CWP131 to CWP138 keep it so.
  - [x] Release documents (`w2260-docs`): constitution v1.0.3, version, changelog, ROADMAP, design page 2.26-CREWS, Workshop texts, cards, memory
    bank; reviewed against the code. Those of the code itself (ARCHITECTURE, CONTRIBUTING, TESTING, AGENTS, bylaw architecture
    Article 9) are on `w2260-conv`.
  - [x] The conversion reviewed: 12 findings and two more, fixed on `w2260-conv`; `crews rounds` again 3,014 spoiled, none left; merged.
  - [x] The two played rounds of 2.25.2 evaluated (12-23): 53 items, by the owner's word all into 2.26.0. Built and read again as packages A (board, ship:
    14), B (guns, fight: 16), C (medicine: 6), D (stores: 10), E (broken bones, dressings: 2), G (the fabricator: 5); merged.
  - [x] The good turret rounds kept for bosses and enemy vessels (`<PreciousRounds>`, the owner's report; G64, G65); merged.
  - [x] Picture stories for the Workshop page and the README (`tools/make-scenes.py`); merged.
  - [x] Release documents, second time (`w2260-docs2`): the changelog with the repairs, 2.22.9 to 2.23.0.1 moved to `docs/history/`, change note, README,
    ROADMAP, TESTING's fifteen rows, design page, memory bank. Read again by a second reader against the code and the logs of 12-22 and 12-23.
  - [x] The final review of everything together: 19 findings, all true of the code, and two more from a last look; 21 commits on `dev-2.26`
    (5032dde4..024faf18), mostly where one package got in another's way. Three were in 2.25.2 too: the mission's cargo taken as a recipe
    part, a batch begun at a fabricator somebody has open, a gunner who says he comes before the board gave him the watch. They are not in the 53,
    which are what the two rounds showed.
  - [x] The documents corrected after it; the counts against the generated files (101 patches on 98 methods, 127 modules on a server, 32 of them
    with a round step, 777 settings).
  - [ ] Release: the range gate from `v2.25.2`; push, tag, GitHub Release, install with the game closed; the owner's first evening (two rounds).

- [x] **2.25.2: one release for everything since 2.23.0** (`dev-2.25`; G50-G54). Static checks before the release.
  - [x] Fixes of the 12-22 session (N1-N3): waypoints of sites joined, our sub's bad stretches remembered, idle crew spread; miners deliver
    first, jobs stay with their holder, no empty chores; the surgery swap loop, implants made aboard, wrong self-checks.
  - [x] Languages (L1-L3): each player's own, five languages, the crew's 214 literal lines and their reasons as texts, F3's problem and key
    lines in English.
  - [x] Weapon tiers, cabinets set by players, idle time counted and used, the full settings in the game's Mod Settings tab, up to 100 in the
    main menu (W1-W3, S1).
  - [x] Two audits: game modes (PvP and tutorials left alone, a round ends once, chat commands in single player) and several players
    (parties, a player's CPR, operations left open, the pilot told, downed players carried to a bed).
  - [x] Fighting back while repairing; the crew as teammates of the players; the downed fetched out of a friendly outpost.
  - [x] Review rounds 1 to 3 (seven reports), their findings fixed; those on the fight under fire are finished on their own branch.
  - [x] Release documents: changelog, README, ROADMAP, memory bank, Workshop texts, version, gallery cards.
  - [x] The last combat fixes merged (9444350e); pushed, tag `v2.25.2`, installed; the owner's first two rounds on 12-23.

- [x] **2.22.10.2: the life-critical medic** (`dev-2.22`; SPEC-2.22.10.2, G44; the owner's new behaviour in an
  X.Y.Z.N version, Art. 11 deviation recorded).
  - [x] C0: contracts, nine new Feature switches (`<CareFixes>` urgentonly cutinarrest makeroom prepurgent pressure
    propofol surgerycraft clinic, `<StockFixes surgical>`), `<HomeStock append>`, labels, Lines families, wiring
    (`Surgery.HandsOn`, `Teamwork.MayRun`); no behaviour change. (`pressure` removed at the settle, G46.)
  - [x] Packages merged in order K4, K1, K2, K3, K5 and wired (G45): the clinic's queue reaches the surgery plan, the
    table prep names the surgical stock rows, the direct life-saver path carries the runner wait; K1's adapters
    NearestTakeable, NearestAcross, ReachableOrAcross(Count) and LifeSaverMatch deleted (`Reachable` keeps callers);
    ratchet R40 set at 73, R17 lowered to 197.
  - [x] Review round (37 verified findings) and settle `fix(2.22.10.2): review fixes, version and docs` (G46): table
    prep's ask has its hand (it found nothing), the surgeon claims its pick and waits for a claimed copy, the closer's
    own ask, the arrest needle optional, re-picks per item, the carry hands a CPR patient over, `<StockFixes homelist>`
    new, `pressure` removed, clinic advice said only when spoken, NoneAboard, A-10.12-A-10.14; modversion 2.22.10.2,
    CHANGELOG/README/ROADMAP/ARCHITECTURE/TESTING/VANILLA-NOTES/MOD-ITEMS pairs, workshop note, priorities notes.
    Static checks only; never run in game.
  - [x] Release gate `sh .githooks/pre-commit --range v2.22.10.1..HEAD` at 7c6a2c3: VISUALDOCS, XML, SCRIPTS, GREPS
    A8/A4/A10, LINT (whole source, findings=0), SETTINGS, MACHINES, TEXTS, HISTORY, STEAM, DOCGEN, BUILD server, INSPECT,
    BINDCHECK, CHECKPATCH: `PRECOMMIT selected=14 results=17 ok=17 failed=0 skipped=0` (only those checks, not a full
    run). Released 2026-12-22 (tag `v2.22.10.2`), installed; not yet played.
  - [x] Recheck 2 (G47): the claimed-copy wait read from the copies, a single copy fetched again after an abandon,
    predicate picks never say 船上沒有, MissingFor asks as the gate's surgeon, the stock ledger leaves kept items, the
    mid-operation respiratory arrest documented as 2.23, the cutinarrest summary whole. Pre-commit selected checks only.
  - [x] Recheck 3 (G48): granted stock moves of a kept item stopped before the pickup (and the row says why instead of
    "buy"), MissingFor kept from a refusal while another caregiver's gate passed, the claimed wait only for a copy that
    passes once the claim lapses (`SupplySource.JudgeUnclaimed`). Pre-commit selected checks only.
- [x] **2.22.10: consolidation** (`dev-2.22`; SPEC-2.22.10, D-10.1 "none by settle").
  - [x] C0, packages K3, K2, K1, K4 merged and wired (cf16299); constitution v1.0.2 (G24).
  - [x] Review round (53 verified findings) and settle `fix(2.22.10): review fixes, version and docs`: departure fixes
    (Missing held, dwell from docking, live dock, board-off hand-off), timer check, dockscope switch, reasons, docs,
    version 2.22.10, CHANGELOG roll-up, ROADMAP 2.23, hard lint rules, NOTES removed (G25-G27).
  - [x] Release gate, tag `v2.22.10`, GitHub Release (2026-12-21).
- [x] **Governance adoption** (dfe0b71, on `dev-2.22` since 2.22.6): CONSTITUTION, bylaws, this Memory Bank, ROADMAP,
  two diagrams per key doc, Conventional Commits, hook-first verification (G1).
- [x] **Rendered diagrams** (2026-12-22, branch `visual-docs` from 3da5087, not pushed): twelve Workshop diagrams of the
  code in `docs/diagrams/` with PNGs, 1920x1080 gallery cards and the hook's `DIAGRAMS` check; shown in the READMEs,
  ARCHITECTURE, the Workshop description (`[img]` on `main`) and listed for upload in `workshop/README.md`.

## Next

- [ ] **2.27.0** The improved edition: talk, ship life, medicine, the right round for the target, other mods, speed, slimming (G60, G68, ROADMAP). Deletions
  first, then shared contracts, then the packages side by side. **2.27.1:** the second half of the slimming, after a round with a stay at the station.
  2.26.2 is merged into the branch (2026-12-24): built on both sides, with and without the test harness; not run.
  Built, not run: foam at a cluster of holes and the outside weld in calm, one verdict per bot and patient.
  - [x] **Package A2** (2026-12-24, branch `w2270-a2`, G71): who may be offered a thing is asked once and who carries it finishes it (R7); the balance
    without deadlock (B): one gate over the dock, one table of floors, only what the station uses up, `!cabinet keep`, an answer for every shortage.
    The real rules run offline over a save and 400,000 random tables; built on both sides and with the harness. **Not run in the game.**
    Reviewed the same day: emptied tanks may cross back to be filled, a full sub at home sells again instead of waiting for a carry that is gone,
    a stock job handed over goes on, "to be bought" only for what the crew doesn't make itself.
    Read again with the other packages, taker by taker: what lies in a kept cabinet was still counted as medicine, cure, blood, extinguisher, welder or
    suit aboard, so nobody made or bought another; the escort put on a suit out of one, gear in one got its cell changed, shelves of rounds and tanks were
    filled; a dark reactor was refused the station's last two rods without a word. The mission's cargo is left alone by weapons, extinguishers, tanks
    and the floor sweep at our own outpost too. A full station was told to buy more of what the sub had no place to put; now the full station is named. Repaired, built, not run.
  - [x] **The ship's watch** (2026-12-24, merged, G72): one hand keeps the boat, docked and at sea, in place of the reactor warden, the dock watch and
    the gun watch's own roster; changing a rod is ordinary exclusive work. Built on both sides and with the harness. **Not run in the game.**
    Read once more together with the holes and the supply packages: in calm a leak only the watch could weld waited beside him while he sat (his own
    list ranks it at or below the seat), an outside weld waited for a welder the failure memory held back, a boat with everybody in the station had
    no welder, and a new watch was taken off a crate in the station while a free hand stood by. Repaired, built, not run.
  - [x] **The mods module** (2026-12-24, merged, G73): one snapshot of the player's mods, one table of those CWP knows (`Integrations/*/integration.xml`,
    `neighbours.xml`), a settings page "Your mods", settings that need a missing mod are grey, a folder for a player's own facts, `cwp_mods`; a job
    without a line works like the listed job with the same main skill. `inspect.ps1 mods` runs the table over 12 mod lists. **Not run in the game.**
    Left: the known problems in `!status` (with T1-8), `<Animal temper>` (with M1), rows 2 to 7 of M21.
  - [x] The quiet console, first part (2026-12-24, branch `w2270-a5`): one text file per language in the installed mod (`texts.py pack`, proved tag for
    tag), one line for a load and one for the first round, orange only for what is wrong, a client's log written while he plays. Built; not run.
  - [x] The quiet console, second part (the same day and branch): `<RuntimeFixes quietf3>`, published off: F3 shows each kind of line once
    and counts the rest, everything in `console_` files. The rule was run over three evenings' client logs (122 of 1,951 lines stay). Not run in the game.
  - [x] Three kinds of other mods' warnings cured in the definitions, before the round's items are made (the same day and branch): armour for everybody, two
    harmless ones with `quietf3`. Run over the files of the installed mods: put back letter for letter, about 60 ms once. Not run in the game.
  - [x] The quiet console, second reading (the same day and branch): the once-a-session lines of `Log.News` have their English and Simplified Chinese
    texts again, F3 holds nothing back when the `console_` file can't be written, and the memory of seen warnings has a bound and no Windows name. The
    rule was run over 99 client logs (57,458 lines, colours guessed from the text): every error shows the first time. Not run in the game.
- [ ] **2.28.0** The enemy crews' skill as the player's choice, shipped as vanilla, and PvP (G55, G56, G60).
- [ ] The leftovers of 2.25.2 (what only play can show, native readers), the 45 kept switches left, Gun/Watch on the
  board, S2 (R38/R23) and the older lists: see ROADMAP.

## Blocked

- [x] Deleting the old damage paths P1/P2 needed log evidence from a played round of 2.22.2 or later: the 12-18 rounds
  on 2.22.6 were that evidence (P1 0 s, P2 0, fallbacks 0; G20); deleted in 2.22.9.
