# Roadmap

**Next playtest** — Check medical standby through wound closure, assistance at detached stations, and gunner relief under attack. Verify automatic escorts on a ship with interlocked hatches and at a beacon station. Merge two parties and check the number of guards, a casualty handoff and the return trip.

**2027-01-02 · 2.28.6** improves handovers, gear requests, escorts, boarding defence and medical standby. Next, test changes of control and disconnections during requests and deliveries with two players.

**2027-01-01 · 2.28.5** adds checks for mod updates. After a restart, use `cwp_mods` to find crew tasks worth retesting. Next, verify recipe, supply and treatment changes with the affected mods enabled together.

**2027-01-01 · 2.28.4** brings shared goals, station escorts, production requests, medical supplies and bags together in Move Up. See the [release notes](CHANGELOG.md) and [繁體中文](ROADMAP.zh-TW.md).
Next, verify multiplayer requests and expedition handoffs. Voting, enemy crews and PvP remain future work.

Supply handoffs cover turret rounds, a change of caregiver during resuscitation and welding fuel. Check what nearby players hear, how other mods reserve crew and how a field team receives a retreat order after losing radio contact.

**2.28.4** Check reloads during boss warnings, handoffs, authority over scarce materials and field radio loss in multiplayer. Voting and paid trade remain separate work.

**2.28.2 local verification**. Compare the items picked up, refilled, requested and handed over before multiplayer checks.

## At a glance

**What do the next versions change, and what stays as it is?**

```mermaid
flowchart LR
  subgraph A["2.26.0, built: the inside, and repairs"]
    C1["Our crew: all its state<br/>in one set of objects"]
    W["Once for the world:<br/>level, items, clock,<br/>settings, texts"]
    X["53 repairs from two<br/>played rounds; good turret<br/>rounds kept for bosses"]
  end
  subgraph B["2.27, settings and teamwork"]
    T["Talk: more wordings,<br/>a memory of what<br/>happened"]
    S["Ship life: supplies,<br/>station missions, watches,<br/>a quiet boat"]
    O["2.27.1 rescues<br/>Bring an Ambu Bag early,<br/>treat in place if stuck"]
    Z["Speed, and one answer<br/>per question: less code<br/>(more after a station visit)"]
  end
  B --> G["2.28.3 Handoffs, rescue and armory approvals"]
  G --> H["2.28.4 Gear comparisons, care goals and pickup checks"]
  H --> I["2.28.5 Mod update checks<br/>Items, recipes and medical effects"]
  subgraph C["Future work on multiple crews"]
    C2["Crew 2: an enemy crew,<br/>or the other PvP team"]
    M["Messages: what happened,<br/>whose it is, who knows;<br/>each crew reads only<br/>what it knows"]
  end
  C1 --> E["The same code:<br/>board, damage control,<br/>combat, briefings, medical"]
  W --> E
  T --> E
  S --> E
  O --> E
  X --> E
  Z --> E
  C2 --> E
  M --> E
  PL["Players: counted and<br/>asked, never assigned"] -.-> E
```

**How does each version get from plan to your game, and what stops it?**

```mermaid
flowchart TD
  S["Spec and docs first:<br/>ROADMAP, design, CHANGELOG draft"] --> B["Packages in their own worktrees,<br/>merged on the dev branch"]
  B --> R["Review round"]
  R --> Q{"Important finding?"}
  Q -->|yes| FX["Fix"] --> R
  Q -->|no| C["Commit chore(X.Y.Z):<br/>version, CHANGELOG, memory bank"]
  C --> H["sh .githooks/pre-commit --range<br/>previous tag..HEAD"]
  H --> HQ{"Tree not clean, or a selected<br/>check failed or skipped?"}
  HQ -->|yes| STOP["Stop: no release; fix, run again"]
  HQ -->|no| T["Push, tag vX, GitHub Release"]
  T --> G{"Game closed?"}
  G -->|no| W["Wait, install later"] --> I
  G -->|yes| I["install-to-game.ps1"]
  I --> P["Owner plays: [CWP 回合]<br/>at the round's end, with<br/>the self-check; cwp_board<br/>check at any time"]
  U["Game or LuaCs update"] --> CA["Manual full run:<br/>publicize.ps1, then check-all.ps1"]
```

## Released since 2.22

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
| 2.22.9 | 2026-12-21 | Off means vanilla (D1): P1/P2 and `cwp_board legacy` deleted, 97 evidenced switches retired; surgeon and closer on the board |
| 2.22.10 | 2026-12-21 | Consolidation: the departure recall at any outpost, invariants as checks, reasons as ids, generated docs, the CHANGELOG split; batch B kept to 2.23 |
| 2.22.10.1 | 2026-12-21 | Hotfix from the first 2.22.10 round: life-savers brought over the dock, the wearing-off needle as life work with a deadline, the 120 s round clock and its hold (4 switches) |
| 2.22.10.2 | 2026-12-22 | The life-critical medic: one supply rule, Neurotrauma's data as the source, assistants fetch while the medic operates, surgical stock rows, outpost clinic advice (10 switches) |
| 2.23.0 | 2026-12-22 | The station is home: household list, station power advice, station defence with an order of answers, cleaning and nests, hauls by crate, residents' help; buying, consent and wiring as the player's choices |
| 2.23.0.1 | 2026-12-23 | Hotfix: the Steam copy finds its own settings, medical data and presets |
| 2.25.2 | 2026-12-23 | The crew as teammates: fights back while it repairs, helps and asks players, carries the downed to a bed; every player's own language (five); pistols in peace; routes; every way to play checked in the code |
| 2.26.0 | 2026-12-24 | A new inside: the crew's state in objects, one set per crew, new each round; less work per second, no self-check in play. And the repairs from the first two rounds of 2.25.2: wounds, guns, breaches, stores, the fabricator, F3 |
| 2.26.0.1 | 2026-12-24 | Hotfix: 2.26.0 did not load (one line LuaCs's compiler refused) |
| 2.26.1 | 2026-12-24 | Mining and everybody outside: out, to the ore and home again by a door that opens |
| 2.26.2 | 2026-12-24 | Guns and rounds that fit, an alarm only for who gets in, residents beside the crew, boat and station supplying each other, swaps with backpacks, crates and small craft as storage again |
| 2.27.0 | 2026-12-31 | Searchable settings, cargo rack switches, one-off questions and the emergency board |
| 2.27.1 | 2026-12-31 | Earlier Ambu Bag delivery, on-site care if a transfer stalls, prompt timing and settings layout |

## 2.26.0: one engine for several crews, and the repairs of 12-23

**Built (2026-12-24), not played.** What a player notices is in the [CHANGELOG](CHANGELOG.md).

**The inside.** CWP was written for one crew: 3,041 static fields held what that crew knew and did. They now stand in objects, one set per crew, so
the same code can later work for a second one ([the 2.26 design](docs/design/2.26-CREWS.md)). As built:

1. **The tool, its table and two ratchets** (`inspect.ps1 crews`): which field belongs to a crew and which exists once. The count of a crew's static
   fields is 0 and may not rise. The places that name the game's one main sub are counted the same way, and wait for 2.28.0.
2. **Speed:** the stock count, the item walk, the look for things to gather, the power scan and the spare parts no longer ask the same question again
   and again. The self-check left the round for its end, CWP is compiled in the background before the round, and a time table in the log says what a
   slow frame was. Measured outside the game only.
3. **Converted by the tool,** the whole mod at once and proven on the compiled code: 3,041 fields of 200 classes.
4. **A new round makes new state objects** instead of about 2,700 lines that set the old ones back.

**The repairs.** 53 items from the logs and the save of the two rounds, built in packages, each read again by a second reader: board and ship (14), guns
and fight (16), medicine (6), stores (10), broken bones and old dressings (2), help at the fabricator (5). Asked for by the owner beside them: the
good turret rounds are kept for bosses and enemy vessels. A final review of everything together then repaired where the packages got in each
other's way (21 commits), and a few older faults: a bot could, for one, take the parts for your recipe out of a mission's crate.

Beside it: an offline crew simulator for trying other values of the board's numbers (its first answer: the shipped ones stay), a meter for how the
crew talks, and picture stories that show what the crew does.

## 2.27.0: the improved edition

The emergency board groups help by patient. In the round, the crew asks permission for a particular action. Settings can be searched by description. The scope below records the original plan. See the [changelog](CHANGELOG.md) for what shipped.

Asked for by the owner on 2026-12-23: better play in every corner, built on what 2.26.0 changed inside. **Plans, not promises**; each new behaviour gets a
switch, every line five languages, and a mod that isn't installed costs nothing.

- **Talk with less of the machine in it.** The most heard sentences get several wordings, chosen without repeats. Whoever knows the subject
  speaks, routine gets quiet, long reports shrink to a line with the full page in `!status`. In a fight still only the shortest words that matter.
- **A crew that remembers.** One book of what happened (facts only, kept with the campaign): talk after a fight, silence after a loss, a word
  of thanks, a look back at the next docking, `!log`.
- **Ship life:** one hand per worn device, and the helmsman stays at the helm; topping up at sea what loses its strength; how long supplies last,
  by what was really used; kit and one line to fit the mission; somebody at the sonar when no player is; running quietly, on your order only;
  what the station needs; a break when docked.
- **Medicine:** a medical report that doesn't change its mind, medicines by their names, organs and gel packs that stay cold because
  somebody changes the battery of their box, people brought home from a wreck treated like crew, a downed player who is spoken to.
- **Matching rounds to creature armor or enemy hulls** is still on the roadmap.
  The NPC security officer on duty chooses the next box from shared stock. A player at the gun gets a heads-up without a prompt or vote.
  If the officer is absent or out of contact, normal resupply rules apply. The gunner keeps firing the current rounds while waiting for a runner.
- **Other mods:** calm animals left alone and mines not taken for bosses, guns ranked by what they do, any reactor known as one, powered suits
  only as a last resort, a page of recommended mods, and the known problems of the installed ones in `!status`.
- **Fixes from play:** saying who can open a locked cabinet.
- **Speed** (goal: under 1.5 % of the server's time, never reached yet): all crew-wide timers in one sweep with a budget. In calm, docked and with
  nobody hurt, that sweep runs at a third of its pace and goes back to full pace in the second something happens; docked and idle should cost less than
  half of sailing (on 12-23 it cost more). The slow walks through all items are taken apart, the armory's look for ammunition first. What to do
  about the board's own solve (2.6 ms on average, the limit is 2) is decided on 2.26.0's table, not before. Numbers published are measured in a
  played round, never offline.
- **Slimming: one answer per question.** Of about 165,000 lines that run in play, by estimate 6,300 are old ways beside new ones, or one rule written
  several times. The first half goes in 2.27.0: old ways nobody can reach, checks that can't fail, the test harness out of the shipped mod
  (13,470 lines that never run in play), and, if the owner agrees, the kept restore switches (45 left). The new features bring about 10,000 lines back.

**On the branch already, not played yet:** foam at a cluster of holes and the outside weld in calm; whoever is sent to a patient treats him; the own station
gets what it uses up, a cabinet can be kept to yourselves (`!cabinet keep`), and whoever carries a thing finishes the job; one hand on the ship's
watch in place of the reactor's warden, the dock watch and the gun watch; the page "Your mods", a folder for facts players add, notes on mods with a
known problem, and `cwp_mods`.

## 2.27.1 Keeping emergency care going

When breathing stops, a helper can fetch an Ambu Bag while the primary rescuer heads to the patient. If the transfer to a ventilator stalls, the crew
resumes treatment in place before trying again. Routine questions give the speaker time to talk before the 45-second prompt. Tabs and long text fit the settings window better.

**Follow-up work** after a campaign session with a station visit includes combining the seven ways to move supplies, assigning one cleaner per floor and one
operator per gun, putting station jobs on the board and using one rule to decide when the boat is calm.

### Verify port handoffs

Follow every dose to its recipient. Test interruption before and after starting the machine.

### Production playtest

Compare the quoted materials and actual ingredients. Check interruption and collection with a different maker.

### Cooperation playtest

Compare actual people, work keys and field outcomes in `cwp_board goals`. Exercise a shortage and a handoff during a flood, a fire, battle stations and an away party.

### Station escort playtest

Repeat the four-person docking test in a generated mining station with the full mod set. Check door access, the first fight, the medic's treatment log and all four positions on return. Repeat at a peaceful stop and around a submerged bend.

## 2.28.1 Move Up and crew coordination

[Crew Initiative and dispatch handoff](docs/design/CREW-INITIATIVE.md)

### Move Up · One order, several jobs

The security briefing advises the human leader. Validate a hostile station, multiplayer command changes, actual shortages and return counts. Automatic assault and room clearing remain outside this step.

Next, check two volunteers for one cylinder, a generator brownout and changing doors. With Crew Initiative, verify equipment protection after return and decide who handles care and tidying.

Can one gun cover the ship while the other is waiting for a box? Each station depends on a crew member at the controls, working equipment, power and ammunition. A spare box is useful but does not hold up a loaded gun. The crew share one board. Taking a job reports progress. Readiness follows what happens at the station.

```mermaid
flowchart LR
  O[Battle stations] --> G[Take a post]
  O --> A[Check compatible ammunition]
  O --> M[Check equipment and power]
  O --> D[Keep damage control available]
  G & A & M --> R[Report this station]
  R --> C[Report coverage across stations]
```

For expeditions the same distinction will matter at the airlock. Equipment, escort and a return route can be checked separately. The first slice covers shipboard stations. Enemy crews remain a separate opt-in plan.


Planned for 2.27.0 until 2026-12-23, when the owner asked for the improved edition first.

- **How well enemy crews work together is your choice** (planned: `<EnemyCrew skill="vanilla|trained|veteran">` on the tab Your call),
  **shipped as vanilla**, where CWP touches nothing. Trained: guns stay manned and fed, the holes that sink them come first. Veteran:
  also first aid, watertight doors, a retreat when losing. Better teamwork only: no better aim, no knowledge they couldn't have. For
  human crews of enemy submarines; in multiplayer the host decides.
- **PvP:** two player crews, each with its own ship, knowledge, chat and report. Until then CWP stays off in PvP.
- What it takes: "ours" and the main submarine asked of the current crew, every entry from the game knowing whose it is, one stream of
  messages tagged with whose they are and who knows of them. First a second crew that only watches and logs, then one that acts
  ([what is missing](docs/design/2.26-CREWS.md#6-what-a-second-crew-still-needs-planned-for-2280)).

## Left for later by 2.26.0

- **What only a played round can show:** whether the repairs hold ([the fifteen that matter most](docs/TESTING.md#what-to-look-at-in-the-first-2260-round)),
  whether the first round stutters less, what CWP costs per second now, whether a second round of the same evening is as normal as the first.
- **Answers that wait for the owner:** may the crew refill or recycle empty things a player put away; may it ask its questions at any friendly
  outpost; should somebody stand at the inner door when an outer hatch has a hole.
- **The mission's cargo at an outpost of our own team** (for 2.27.0): the game doesn't mark it there, so the search for weapons,
  extinguishers and tanks, and the sweeping of the floor, can still take it. Recipes and restocking no longer do.
- **Three values kept over a round "for now"** (`tools/crews/rounds.txt`): how long noses stay quiet after a smoke, at which cabinet
  gathering goes on, whether the worn devices were already named in this port. New each round would be cleaner, and a change of behaviour.
- **The client's own static fields** (about 65: the settings window, the language choice): not converted, and no second crew needs them.

## Left for later by 2.25.2

- **What only a played round can show:** the seconds and distances of the new rules (A-25.1 to A-25.41 in
  [ARCHITECTURE](docs/ARCHITECTURE.md)), whether the lines to players are too many or too few, idle time after the changes to
  chores, joined waypoints in big wrecks, whether the crew reaches the armory in time.
- **Several players, single player, dedicated servers:** checked in the code, never played.
- **A player and a medic doing CPR on the same patient with Neurotrauma:** what the game makes of both at once is not known.
- **Texts:** a native speaker for Japanese, Russian and Simplified Chinese; F3's detail lines, the output of the `cwp_` commands and the
  notes in `priorities.xml` are still Chinese.
- **Weapons the rule is unsure about:** `inspect.ps1 weapons` lists them; a wrong one is corrected in the data of its mod's adapter.

## 2.22.8: fire team, doors, the reactor's single owner

**Released (2026-12-21).** What changed is in the [2.22 changelog](docs/history/CHANGELOG-2.22.md). Everything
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

**Released 2026-12-21.** What changed is in the [2.22 changelog](docs/history/CHANGELOG-2.22.md). D2 was met by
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

**Released 2026-12-21.** What changed is in the [2.22 changelog](docs/history/CHANGELOG-2.22.md): the departure recall (B7) at any outpost as
board jobs, the invariants and their self-checks, reason ids in three languages, the timers on `Cadence`, the
allocation-free ledger recount, the generated docs and the CHANGELOG split. Batch B (D-10.1): none of the 53 kept switches
was retired, 5 became Features (D-10.2), 48 wait for 2.23. Every item that did not make it is under 2.23 below with its
reason. The perf targets T1-T9 are reported against the 12-18 baseline in the CHANGELOG (T1, T2, T3 and T7 not met).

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
- **The board's fuel kind off still runs `<ReactorFuel>`'s own early swap:** decide whether that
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

## After 2.23.0

**Left for later by 2.23.0, with reasons.**

- **The 48 kept restore switches:** still undecided (D-10.1); 2.23.0, 2.25.2 and 2.26.0 removed none, 2.27.0 so far three. The seven rounds played on
  12-22 and 12-23 never fell back to an old way; the proposal is to remove them all in 2.27.0.
- **The station's own guns by the crew:** vanilla's station commander orders the residents; taking them over needs a rule for
  who mans them.
- **Moving the wounded who can walk, and residents, to safety in an attack:** they are told or left to their own objectives.
- **Care beside a live vent pest:** a patient who isn't urgent may wait 20 to 30 s, because vanilla refuses treatment in a room
  with an enemy after the board granted it.
- **Tidying against refuelling at sea:** the cap that keeps a granted chore from vanilla's tidying applies at home only.
- **Automatic buying:** a server always charges a player's own wallet first; it needs a way to charge the crew bank alone.

## Later (was: 2.23 and later), not yet ordered

**Left for later by 2.22.10.2 (spec §5, the packages and the review), with reasons.**

- **The full MedFetch board job:** the surgeon's fetch and the runners share one supply rule and claims now; a board
  job of its own would move the operation's timing, which needs a played round first.
- **Patients on the table for dialysis, toxfilter or anaesthetic gas; the stasis bag; transplant and amputation by
  bots; loading antiseptic spray; Hardmode aortic rupture:** new medical behaviour with no round on the 2.22.10.2
  surgeon yet.
- **The supply rule for non-medical callers, a SupplyNeed enum and a global CheckItem postfix:** the rule is medical only
  in 2.22.10.2; widening it touches every logistics chore.
- **Operation rows generated from Neurotrauma's tables, its ids gathered in one adapter, `NtContract.Tested` re-checked
  against Neurotrauma 2.1.1:** K4 reads kit tools, tool tags and skills; the operation rows are still medical.xml.
- **Auto-buy:** bots never spend money (owner decision); the home list and the clinic advice only advise.
- **The blood pressure rule (`<CareFixes pressure>`):** Neurotrauma's blood pressure is a buff no treatment row can
  target; the switch was removed before release (review spec-3).
- **A propofol guard** (no propofol when blood pressure or oxygen is already low; review medical-5): needs Neurotrauma's
  blood pressure read as a number first, the same work as the pressure rule.
- **`RescueGate.Reachable`'s ten callers and `BuddyAid.FetchFilter`, `AIObjectiveBuddyAir` onto `SupplySource`:** kept
  as compositions over the supply rule; moving them is a refactor with no behaviour gain.
- **R40 below its baseline (73)** as those callers move.
- **The runner's wait as the patient's own clock** (A-10.13, A-10.14; review spec-11): today a fixed 30 s / 60 s.
- **Storage reshelving and Tidy respecting `Surgery.Keeps` and set-aside items; a hand-over walking to a cabinet out of
  reach:** the floor sweep, the hand-over and the stock ledger's moves (recheck 2) respect them now; the other storage
  chores don't yet.
- **A running operation stopped by a respiratory arrest nobody covers** (recheck 2, r2a-3): the start gate checks it,
  a running operation only a cardiac arrest; CWP sends CPR for a respiratory arrest only when the oxygen is low and
  Neurotrauma's CPR restarts no breathing, so stopping would end the very drainage that cures it. Needs a played round.
- **A separate `診所` log area;** the R11 mentions in docs/TESTING*.md.

**Left for later by 2.22.10 (packages and review), with reasons.**

- **Gun and Watch solved by the board** (with `gun.none`, the 砲位 line and A-9.1): it rewrites the gun-seat planner into
  board offers; no owner round on 2.22.8/2.22.9 and no test server, so a combat-wide change cannot be checked before
  release. `Gunnery.Leases` Ask stays, so R23 stays 2.
- **Item back-offs onto `ItemBackoff`** (cut 2): `Rounds.retry` and `Stranded.retry` are keyed by a character, the API by
  an item; many features and no player gain. The API is live and nothing calls it yet.
- **The post-incident merge** (cut 3, PostBattle into Recovery): not behaviour-equal (PostBattle raises publishers,
  Recovery tracks a list); a deliberate difference in ARCHITECTURE until a round compares them. `ErrandSource.PostBattle`
  is reserved until then.
- **The salvage single publisher** (cut 4) and **pump writes under CWP120 beyond "none"** (cut 5): cut in order.
- **The Overhaul and Quartermaster trip-table fold:** the jobswave2=false picks still write the same tables; clean only
  once that switch goes, and no round on the folded tables.
- **Stock targets as one source:** Readiness minimums, recovery's "back to target" and `Weights.ReserveThreshold` would
  change numbers, a behaviour change with no owner round (ARCHITECTURE, deliberate differences).
- **A reactor incident kind (D-8.37):** the reactor has no incident machine to key it to; design the machine first.
- **board-2 and `evac.carry.suitlater`:** whether a dive trip added before the evacuation drops the patient is unproven
  (vanilla deselects only the top-level objective); it needs a round to observe, and the optional line goes with it.
- **Deleting `Escort.ShadowHelp`:** it sends nothing; it counts disagreements for `Outcomes.Water` and
  `DevTest.WaterSmoke`, and goes with them.
- **The departure safety check keeps its own trigger** (deviation from SPEC-2.22.10 §3.3 "runs in Checking"): it also
  runs at sea in the round's first 300 s and under `<Departure enabled>`, where the departure machine stays Idle.
- **Private free tests:** `MedicDuty.FreeFor` and `TablePrep.Idle` are not on `Roster.Free` (they run outside a solve on
  bots the board has not appraised; `Roster.Free` needs a `FreeNeed` and a site).
- **"Why nobody does it" merge:** `RescueGate.Missing` is not yet the medical dead letter's detail, and `[CWP 時鐘沒人扛]`
  still prints from the clock watch.
- **`ShipEventKind.StockChanged`:** consumed, never published (reserved for the ledger's recount).
- **The `Log.Line` sweep** (2.22.10 cut item 1): R22 stays 382.
- **Dead-code leftovers** the text search cannot prove unused: `InjuryLog.LastHitBy` (overload), `GunProfile.Against`,
  `TurretFirst.Now`, `Lights.Find`, `LevelDangers.Summary`, `AIObjectiveSiteWork.Status`, `CarePlan.ResultFields`,
  `Surgery.Describe`, `Triage.Track.Next`, `DoorTouch.Holds`, `LocalPath.Cancel`.
- **The perf targets** T1 (3.75-4.44 % against < 1.5 %), T2, T3 and T7 (12-18 baseline), to be measured on a 2.22.10
  round first.

**The 9 untagged AddObjective sites (R38) and the 2 Leases.Request sites (R23)** (acceptance S2 not met in 2.22.10; the foam errand went in 2.27.0, so 8 are left):

| Site | Why it is still a direct add | Goes with |
| --- | --- | --- |
| `DamageControl/Doors/DoorControl.cs:171` | the 2.20.7 door job, runs only with `doorboard="false"` | the kept switch |
| `DamageControl/Doors/DoorControl.FireDoors.cs:101` | the fire-door close of the same path | the kept switch |
| `DamageControl/Repairs/WeldReach.Outside.cs:115` | the outside-weld errand, `weldboard="false"` | the kept switch |
| `Logistics/Upkeep/Upkeep.Round.cs:159` | the upkeep round's old pick, `jobswave2="false"` | the kept switch |
| `Navigation/Doorways/Doorways.Patrol.cs:153` | the door patrol pick, `doorboard="false"` | the kept switch |
| `Combat/Turrets/Gunnery.Assignment.cs:180` | the gun-seat planner | Gun/Watch on the board |
| `Combat/Husks/HuskMeds.Doses.cs:65` | an owner pick of a life-critical cure dose; needs a Life board job | a Life job kind for doses |
| `Teamwork/Lending/Lending.cs:111` | the CPR life-saver hand-over; a pinned job would add unmeasured latency to CPR | a measured round |
| R23 `Combat/Turrets/Gunnery.Leases.cs:131` | `Gunnery.Ask` (DivingGear asks through it) | Gun/Watch on the board |
| R23 `Work/RosterSweep/RosterSweep.Errands.cs:256` | the errand registry of `jobswave2="false"` | the kept switch |

**The kept restore switches (2.22.10, D-10.1).** No owner round on 2.22.8 or 2.22.9, so none was retired; each is kept
with its reason in `Fixes.KeptRows` ("kept: no owner round on 2.22.8/2.22.9" and what its false branch still runs) and
sits on the settings window's tab 進階（暫留，2.23 決定）. 2.23 retires each one that an owner round shows on with no
fallback or failure line (A-9.5); four of them failed the reclassification rule (keepwatch, stableline, surgerycall,
cleanupcrates: their false runs an older rule). The 48 (45 since 2.27.0: handover and stationcap went with the new balance, keepwatch with the ship's watch): jobswave2, fireboard, doorboard, reactorowner, weldboard, helpboard, dockhulls; outsideretry; from 2.22.6.1 playergates, surgerycall, prepsafe, coldstore, muzzlefrom, lanewall, laneshoo, combataside, handover, playercare, boardwater, ownsortie, switchrelay, fuelgens, refilltag; from 2.22.7 cleanupcrates, stationcap, stationspares, stationfuel, noplace, mainrepick, emptybin, shelfswap, cellsuse; from 2.22.8 armedwindow, covertenure, escortgap, escortammo, gunnergrace, stableline, keepwatch, opiateguard, lifefirst, needlerenew, deusizine, castbandage, bloodfit, missingnow, memokey, arrestfirst. With them wait the rod swap into
`AIObjectiveSwap` and deleting `ClaimBook`.

From the design's gap list, not yet ordered:

- Gear and a line chosen by mission (C5), a sonar watch when nobody sits at the sonar (C6): planned for 2.27.0.
- Shifts, fatigue across rounds (C8); of it only a break when docked is planned for 2.27.0.
- The outpost's stock estimated while away from home (C9).
- Economy: read money and the shop, advice only (no trading for you).
- Bigger crews: a scheduler beyond 6 bots, measured first (B14).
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
