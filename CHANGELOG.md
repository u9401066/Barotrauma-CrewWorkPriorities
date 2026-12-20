# Changelog

All notable changes. Versions before 2.6.0 targeted Barotrauma 1.13; from 2.6.0 on, Barotrauma 1.15 with the LuaCs
plugin. The in-game documentation (`priorities.xml`, Traditional Chinese) has the full notes per version.
[繁體中文](CHANGELOG.zh-TW.md)

## [2.22.9] - 2026-12-21

Off means vanilla (decision D1). The 2.20.7 paths are gone: the damage dispatch's old picks P1/P2, `cwp_board legacy`,
the helm's own fallback pick and the surgeon's own pick. A board kind that is switched off, left in shadow or fails
three times in a round hands its work to vanilla, said in red once, instead of to old CWP code. The 97 fix switches
that the 12-18 rounds on 2.22.6 showed working (plus `<Board claims>`) are retired and always on; old settings files
still load. The surgeon and the closer are now granted by the work board, keepaboard is a budget on the board, and a
bot dragging a casualty out no longer turns away to change its tank while the carry is in time. **Players are counted
but never assigned. Your orders always win.**

**Tested: static checks only, never run in game.** A contract step (C0), four packages (K1-K4), an integration with
self-checks and round lines, and one review round on the whole, whose fixes are listed below. Every package, merge, the
integration and the review commit passed the pre-commit hook's selected checks (the review commit: XML, SCRIPTS, GREPS
A8/A4, LINT whole source, SETTINGS, BUILD DedicatedServer, INSPECT, BINDCHECK, CHECKPATCH). No full check-all run (the
owner's rule), no test server, no unit tests, no play. 2.22.9 adds no Harmony patch (90 on the server, 91 on the client).
The owner has not played a round on 2.22.8, so the spec's fallback applies: the 53 restore switches without round
evidence yet stay until 2.22.10 decides them.

### Correction
- The 2.22.7 and 2.22.8 entries say "D2 is still not met (no round of 2.22.2 or later has been played)". That was
  wrong: the 12-18 rounds were played on 2.22.6, and their round reports show damage old path P1 0 s, P2 0, executor
  fallbacks 0 and board grants 39/27/2. D2 was met before 2.22.7 was released (decisionLog G20).

### What you notice
- **Off means vanilla.** `<Board mode="off">`, `mode="shadow"`, a kind missing from `kinds`, or a kind that fails
  `strikes` times in a row this round: CWP sends nobody for that work and vanilla's own crew AI does it. The board says
  `[kind] kept failing and is handed to vanilla for this round: [why]` once (red). The kept restore switches below run
  their old pick only when their own switch is false; with the switch on and the board off, vanilla does the work.
- **`cwp_board legacy` is retired.** It answers one line ("switching a feature off now means vanilla") and changes
  nothing.
- **Retired settings.** 97 fix switches and `<Board claims>` are always on (the list with their words is
  `Fixes.Retired.cs`; by section: ActuatorFixes 1, BoardFixes 11, CareFixes 17, CombatFixes 9, DamageFixes 5, GearFixes
  4, HandoverFixes 8, HomeFixes 8, IncidentFixes 7, KnowingFixes 4, MachineFixes 4, MindFixes 4, RuntimeFixes 1,
  ShipFixes 6, StationFixes 8). A settings file that still sets them loads; once per server start one line lists them,
  the ones you had switched off first ("…and are now always on"; the 2.22.2 combat keys say "removed in 2.22.2"
  instead). At the next settings write they are dropped from `settings.xml`; the original is kept as
  `settings.retired-2.22.9.xml` and a console line says so. `cwp_config get/set` on a retired key says it is retired.
  `<Dispatch margin>` is retired too (it only fed the deleted P1/P2 pick).
- **Damage control** has no P1/P2 any more; the shared judgement (P3) and the A2 seal safety stay. With the board off,
  in shadow or the kind isolated, damage control is vanilla's.
- **Surgery on the board.** The board grants the surgeon (a life job when urgent or dying, else support) and the
  closer of an open incision. "[patient] needs surgery, I'll do it." / "…incision is still open, I'll close it." /
  "…needs surgery, but nobody can do it: [reason]." A reactor warden taken for an operation hands the reactor over in
  the same grant and says so. With the job kind off there is no CWP surgery (one F3 line says so); an incision a bot
  left open still gets a radio call for help once a minute.
- **Helm.** No 2.20.7 fallback: when the board offered the helm 15 s and seated nobody, the journal says why, and while
  a clock runs one bot says "Nobody can take the helm: [reason]. Order someone if you need it." Then vanilla acts.
- **Gun and Watch kinds off** (mode off or shadow, or isolated): the posts, the watch and the second gunner are let go
  with a reason and vanilla's gunners take over. Gun and Watch are still planned by the seat planner (see Known issues).
- **keepaboard is a budget.** When one solve would send several bots into the water (water rescues and the crew's
  reinforcement sorties), the spare hands go to the most urgent places. At least `<Escort keepaboard>` able crew stay
  aboard; players count but are never assigned.
- **The suit trip waits for a carry.** A bot dragging a casualty out does not go to change its suit or tank while the
  carry is in time on its own clock; it goes at once when the carry ends or runs late, or when its own tank would run
  out first.
- **CPR helper.** With the help kind off, or no grant within 3 s, the resuscitating bot calls its crewmates and keeps
  doing CPR; CWP no longer picks a runner on its own.
- **Investigation** (clues) is sent through the board only.

### Switches
- Added: none. Reclassified as Feature (kept, false runs no CWP code for that behaviour): actuatorfixes.labels,
  incidentfixes.checklist and enemyvessel, homefixes.requests, fabhelp, craft, deconbin, stock, summary and rest,
  shipfixes.ascend and airalert, gearfixes.approach.
- Kept until 2.22.10 (Advanced tab, "暫留，2.22.10 決定"; 53, `Fixes.KeptRestore`): jobswave2, fireboard, doorboard,
  reactorowner, weldboard, helpboard, dockhulls, outsideretry, the 2.22.6.1 and 2.22.7 switches and the rest of the 24
  of 2.22.8. With one of them on and its board kind not on, vanilla does the work (2.22.9 review).
- Retired: see "Retired settings" above.

### What to watch in F3
- `[CWP 工作板] … 本回合交給原版` (red, once per kind), `[CWP 設定] 已退役的設定 …` (once per start), `[CWP 手術]`,
  `[CWP 駕駛] … 15 秒沒派到人 … → 交給原版`, `[CWP 留船]`, `[CWP 潛水裝]`.
- Round lines: 工作板 `交給原版：<kind> n 次` (only when n > 0), 手術, 留船, 潛水裝, 駕駛, and the 損管 line's
  `共用規則 n 秒、A2 封洞安全 s 秒`. The 損管舊路徑 and 派工比對 lines are gone.
- RESULT: `oldpath` is gone; new `shared sealsafety board_vanilla surgery_leases surgery_none keepaboard_cut helm_none
  retired_keys suit_held`.
- `cwp_board check` (only failures print): 舊路徑 (a) isolations said and kept off, (b) no restore switch outside the kept
  list and every kept one declared; 派工 (a) every board-solved lease came from the solve; 手術 (a)-(f); 留船 (a) the
  water budget, (b) nobody more sent out while the ship is already short; 潛水裝 (a)-(b); 設定 (a) retired keys noted,
  (b) no live settings note promises a deleted fallback.

### Known issues and approximations (→ 2.22.10)
- Approximations (ARCHITECTURE): **A-9.2** surgery's expected lives = the rules row's risk × the patient's stake;
  **A-9.3** keepaboard trims greedily by value after the solve (replaces A39); **A-9.4** the suit hold's "in time" is
  SuitRun's deadline estimate; **A-9.5** switch evidence = "on in a round with no fallback or failure". A-9.1 (Gun/Watch
  costs) waits for the Gun/Watch move.
- Cut, recorded in ROADMAP 2.22.10 with reasons: Gun and Watch solved by the board (the planner is a joint plan; no round
  on 2.22.8; `gun.none` and the 砲位 round line wait with it); the Overhaul and Quartermaster trip tables; the rod-swap
  fold and the ClaimBook deletion (reactorowner, fireboard and doorboard are kept); the crew sortie's ammo top-up during
  the sortie; live checks for armedwindow, escortgap, escortammo and stableline; reason ids for medical.xml's bed
  reasons and other modules' free-text reasons; a reactor incident kind for the reactor lines (D-8.37 second half);
  `MindContext.StateScale` and `Pending.Neutral` cleanup.
- `<ReactorFuel warden="false">` or the fuel kind off still runs `<ReactorFuel>`'s own early swap (a feature of its own,
  not the board); 2.22.10 decides whether that becomes vanilla.
- The 53 kept restore switches are decided by an owner round on a version that contains them.
- Not seen in game yet: everything above.

### For developers
- Deleted: P1/P2 (`OldPathMeter`), `WorkBoard.Shadow`, `Roster.Verdicts`, `App/BoardKinds.Legacy.cs`,
  `Fixes.LegacyRound`/`KeepInLegacy`, the three-argument `WorkBoard.Guard`, `Actuator.FellBackFor`, `FreeNeed.Legacy`,
  the helm's `PickHelmsman`, `Surgery.PickSurgeon/PickCloser`, `Patients.TreatSpec/CarrySpec/SeekCareSpec/PassedOver`,
  the retired `Fixes` fields and `Fixes.Retire` (settle), the Gunnery C0 stubs.
- New: `WorkBoard.Isolation`, `WorkBoard.Budget` (`GrantBudget`, `KindSpec.Budget`, `BoardJobs.JobBudget`),
  `SurgeryJobs(.Checks)`, `DivingGear.CarryHold`, `HelmWatch.NoGrant`, `Dispatch.SharedRules`, `Fixes.Retired.cs`,
  `Leases.FaultingProbe` (the Dev strike injection), `DevTest.OffVanillaSmoke`.
- Lint: R33/R34/R35's legacy-tag exemptions removed (only `// R36 kept <key> 2.22.10` exempts); R36 562 → 0; R23 8 → 2
  (Gunnery's Ask, cut item 1; the jobswave2 errand registry, kept); R22 396 → 384; R20 126 → 125. New hot paths in
  `tools/hotpaths.txt` (budget pass, surgery appraisals, spare hands, suit hold); R19 unchanged. The SETTINGS check and
  self-check 設定 (b) fail on a live note that promises a deleted fallback.
- REFERENCES R129-R135. Constitution v1.0.1 (Article 14's transition done; G21).

### Review fixes
- Off really means vanilla: with jobswave2, helpboard, fireboard, doorboard or weldboard on but the board kind off,
  shadowed or isolated, the old picks no longer run (BoardJobs.OldPicks, Teamwork.HelpToVanilla, FireFighting's
  vanilla refresh, the flood, fire and patrol door picks, the outside weld and foam errands); the CPR runner's own pick
  is gone.
- Surgery: an incision left open when the board or the job kind goes off mid-operation gets the radio call and one F3
  line; the patient's gate is checked before a grant (no reactor tether dropped for a refused operation); no stale
  "reactor handed to X" line; the gates are cached per second (no LINQ per bot per solve); the "nobody can operate" news
  is said once, not twice for a passenger.
- The executor's misses write one isolation line, worded as misses, not errors.
- Self-checks: 舊路徑 (b) also fails when a kept switch is no longer declared; 潛水裝 (a) uses the hold's own condition
  (no red line for a correct tank swap); 留船 (b) fails only when someone more was sent out while the ship was already
  short; new 設定 (b); 派工 (b) (R26) stays a LINT rule, not a live line.
- Settings: the retired-key note names your switched-off keys first and all of them, in the host's language; the
  backup is per version and announced; `cwp_config get/set` answer "retired"; the settings labels of strikes,
  outsideretry, coverwait, craftincrisis and surgery operate say what really happens; `<Dispatch margin>` retired.
- Words: every live `priorities.xml` note, the console help and two console replies no longer promise `cwp_board legacy`
  or a 2.20.7 fallback; README, COMPATIBILITY, TESTING, ARCHITECTURE and the bug-report template follow "off means
  vanilla".
- The rosters of the helper pick, the lender and the health scanner are recorded again (RosterSweep).

### Recheck fixes
- Fire: with fireboard on and the fire team handed to vanilla, fires are no longer all judged "nobody can get there"
  and contained after 3 s (which kept every bot off every fire); the real number of bots who could go is used. New
  self-check line in 火場.
- Wave-2 chores (refuel, recharge, extinguishers, turret ammo, the ammo keeper, sidearms, the quartermaster, husk
  cures) and combat gear: with jobswave2 on and the board's jobs off, shadowed or isolated, they send nobody (vanilla);
  their old picks run only with jobswave2 itself off and are counted in 雜務 (a).
- Weld reach: with weldboard on and the board not deciding, no foam or outside plan is made that nobody would carry
  out, and a verdict no longer keeps vanilla welders off the breach.
- CPR helper: a grant whose runner cannot get the item keeps the job on the board for another runner (that bot is kept
  off it for a while); the rescuer calls once.
- Carry in shadow is published again (the shadow journal and the patient's plan show it); new self-check 醫藥 (k).
- 留船 (b) no longer reports a fault when a sortie or water rescuer steps back aboard while the ship is short.
- Settings: the retired-keys backup name is file-safe ("unknown" when the package version is not found); a failed
  backup is said once and the retired keys stay until it can be written, so the settings save is never lost.
- Surgery: a patient left with an open incision and nobody at work on it (the surgeon down or called away, no closer)
  gets first aid and the CPR call again; the treatment is only held back while someone is operating or closing. 手術 (b)
  reports an open incision whose treatment stays held back with nobody at work.
- Fire: in the vanilla hand-off (fireboard on, the fire team not deciding) the wounded leave fires to healthy crew again.
- Weld reach: with weldboard on and the board not deciding, no "out of reach, set aside" verdict or radio line is made
  any more (it held the breach for the whole crew while vanilla welders still went); each welder's own give-up applies.
- 留船 (b): a guard back aboard after its board sortie turned into a plain escort is no longer counted as a new departure.
- Surgery: a surgeon pulled away from an open incision (fleeing a fire or flood, a fight) no longer counts as still at
  work, so the patient gets first aid and the CPR call while the incision waits for a closer.
- Dose self-checks: only the operation's own surgeon or closer is exempt; another medic treating the same patient is
  checked as usual.
- Outside rescue: when the board's jobs go off or are isolated, the rescue runs end at once (no stale "waiting" or "on
  the way" in F3 or the late-work monitor while vanilla is in charge).
- Keep aboard: a water place or sortie handed from a bot already outside to a bot still aboard now counts as a new
  departure, so `<Escort keepaboard>` holds when several bots are sent in one go.
- Keep aboard: a water place or sortie handed to a bot that is already outside is no longer counted against
  `<Escort keepaboard>` (nobody leaves the ship), so it is not dropped and does not use up the last spare hand.
- Outside rescue: when vanilla takes over, the old "waiting: X still nearby" and "failed, retrying later" lines are
  cleared from F3 and the care plan too.
- Dose self-checks: a former surgeon who now treats the patient as a medic (the operation stopped, the incision still
  open) is checked like any other medic.

## [2.22.8] - 2026-12-19

One owner per device. The fire team, every door, the reactor, the starved power loads and every breach now have one
owner that the work board grants, and only one writer touches a door or the reactor's controls. The 12-18 games also
brought combat-assistance fixes (turrets, cover, escorts, kill lines) and a medication order you can audit in F3: every
dose a bot gives is one console line, and a red line appears only when a rule was broken. D2 is still not met (no round
of 2.22.2 or later has been played), so the old damage paths P1/P2 stay behind their switches. **Players are counted but
never assigned. Your orders always win.**

**Tested: static checks only, never run in game.** A contract step (C0), six packages (K1-K6), an integration with
self-checks and round lines, and one review round on the whole, whose fixes are listed below. Every package, merge and
the integration passed the pre-commit hook's selected checks (merges: K4 8/8, K1 9/9, K2 8/8, K3 9/9, K5 10/10, K6 9/9;
wiring 11/11; the review commit lists its own). The client build was run by hand. No full check-all run (the owner's
rule), no test server, no unit tests, no play. 2.22.8 adds no Harmony patch (90 on the server, 91 on the client).

### What you notice
- **Fire team from the board** (`<BoardFixes fireboard>`, next round). Each burning room gets up to three hands (the
  second and third count half and a quarter), priced by who is in or next to the room and what the fire can still
  reach; someone who cannot leave unaided makes it a life job. A hand that is not shrinking the fire for 20 s is
  replaced. "Nobody can get to the fire in X: <reason>" is said once per incident.
- **Doors from the board** (`<BoardFixes doorboard>`, next round). Flood, fire, pressure doors, reopening after an
  incident, the door patrol, rescue openings and battle doors state what they want; one decision per door (life over
  ship, then lives, a tie closes) and one bot goes. Only one writer touches a door. A door a player moved is left alone
  for 10 s (45 s unless a life is at stake). Doors whose buttons are only on one side are one-way for the route planner.
- **The reactor has one owner** (`<BoardFixes reactorowner>`). The same bot cools it, powers it up, swaps a spent rod,
  puts it back on automatic or minds the fuel, and gives it up for a more urgent breach or fire (saying so only when it
  actually ran the controls). Your settings are kept (`Override` off), a player's order wins, and a bot ordered onto the
  reactor makes the owner step back. A switched-off spare reactor and a reactor your circuit drives are never touched.
- **Starved power loads get a response** (`<ShipFixes powerfeed>`, needs `starvedwhy`). A broken junction box on the way
  gets a repair job, an open relay is only asked about, a stopped reactor goes to its owner and a stopped fuel generator to
  refuelling; batteries under the target are charged when the reactor has power to spare. The pumps' 0/s gets a reason.
- **Every breach on the board** (`<BoardFixes weldboard>`, next round). The board picks the fastest method for each bot:
  weld from inside, weld from outside in a suit, or a foam grenade; a dry welder or 15 s without progress hands over.
- **Help jobs on the board** (`<BoardFixes helpboard>`): take-over, hand-over, clear-path, battery asks and the armed
  reinforcement sortie. Stretchers and medical supply stay on the medical path.
- **Combat assistance** (12-18 games): a contained enemy sub with no manned or firing turret no longer keeps everyone
  inside (`armedwindow`); a cover or extraction holder keeps its job 30 s (40 s while preparing) unless it goes down,
  is wounded or has no rounds (`covertenure`); an escort in the water swims into the room you are in through its breach
  (`escortgap`); an escort out of rounds drops its cheapest clutter to take ammo (`escortammo`); the second gunner is not
  re-picked every update (`gunnergrace`); a downed player hears "stable, hold on, X is coming" instead of "stable"
  (`stableline`); the crew's own sortie gets an ammo top-up for the gun it holds (`armoryammo`). A kill shot is told as a
  kill, and a death long after the hit as a bleed-out. Human enemies are counted as "N enemies (nearest X)".
- **Medication order** (12-18 games): one `[CWP 給藥]` line per dose (who, whom, limb, item, for what, skill, arrest or
  critical, life %); eight checks print a red line only when broken. With Neurotrauma, no opiate in respiratory or
  cardiac arrest, hypoxemia 30 or more (20 for Deep Sea Warfare's enriched opiates) or overdose 10 or more
  (`opiateguard`; surgery anaesthesia keeps the overdose-25 limit); life first in a crisis (`lifefirst`); the chest needle
  renewed before it wears off (`needlerenew`); deusizine only from blood loss 40 (`deusizine`); a plain bandage before a
  cast (`castbandage`); only fitting blood named as missing (`bloodfit`); "missing" only when it really is (`missingnow`);
  a sharper medication memo (`memokey`); during an arrest the better resuscitator goes and no non-life crafting starts
  (`arrestfirst`).
- **Station and dock** (12-18 games): the keep-watch bot stays the keeper while aboard and within its leash and is not
  swapped in combat or flooding (`keepwatch`); a player hurt at the station gets a medic at a bed or a stated reason
  within 30 s (`stationpatient`); the surgeon itself says "lie down, I'll operate" (`surgerycall`); docking passages no
  longer merge rooms in the chart (`dockhulls`).

### Switches (defaults; false = 2.22.7)
- `<BoardFixes fireboard="true" doorboard="true" reactorowner="true" weldboard="true" helpboard="true" dockhulls="true">`
  (fireboard, doorboard, weldboard and helpboard apply next round).
- `<ShipFixes powerfeed="true">` (needs `starvedwhy`; with it off only the battery charging works and a self-check line
  says so).
- `<CombatFixes armedwindow escortgap escortammo gunnergrace stableline armoryammo>` and `<IncidentFixes covertenure>`, all
  true.
- `<CareFixes opiateguard lifefirst needlerenew deusizine castbandage bloodfit missingnow memokey arrestfirst>` and
  `<HomeFixes keepwatch stationpatient>`, all true.
- `cwp_board legacy` turns all 25 off (and, after the review, the latched door, weld and help switches too).

### What to watch in F3
- `[CWP 火場]`, `[CWP 門]`, `[CWP 反應爐]`, `[CWP 電力]`, `[CWP 焊補]`, `[CWP 給藥]`, `[CWP 擊殺]`, `[CWP 陪同]`.
- Round lines 火場, 門, 反應爐, 電力, 給藥 (only when a dose was logged), 哨站 and 戰鬥協助 (the second-gunner picks with
  the shortest gap, cover tenure holds, early hand-backs and third holders within a minute, escort gap entries, ammo drops,
  sortie top-ups, settled closes, stable lines held).
- RESULT adds `fire_leases fire_unstaffed door_jobs door_refused door_writers2 door_src_unknown reactor_owners
  reactor_nonowner power_feed power_fixed battery_jobs welders_zeroed dose_logged dose_wrong`.
- `cwp_board check`: 火場 (a)-(c), 門 (a)-(d), 反應爐, 電力 (a)-(c), 焊補 (a)-(c), 認領 (a)-(b), 醫藥 (k)-(l), 戰鬥協助
  (a)-(b). Only failures print.

### Known issues and approximations
- Approximations (APPROX in code, listed in ARCHITECTURE): **A-8.1** the fire stake; **A-8.2** a fire hand stalls after
  20 s; **A-8.3** hand shares 1, ½, ¼; **A-8.4** a door's source within 1 s upstream (6 hops, 32 items); **A-8.5** a door
  job stalls after 15 s on site; **A-8.6** a tie closes, an intent lives 2.5 s; **A-8.7** PowerFeed's stake; **A-8.8**
  reactor headroom for charging; **A-8.9** a button's side by one hop; **A-8.10** "welders zeroed"; **A-8.K6a-e** the CPR
  chance cap, the named surgeon, the memo skip, the temporary-measure limits, "cared for at the station"; review:
  **A-8.11** a cover holder who cannot cover (wounded, off duty, no loaded gun) without re-walking its way; **A-8.12**
  every armed craft in range must be quiet; **A-8.13** "in a room" by position; **A-8.14** the 2 s crisis-cut window.
- Cut and kept on purpose: `AIObjectiveSwapRod` stays the owner's swap executor (D-8.29 cut; D-8.32); `ClaimBook` stays
  for the legacy switches and P2 until D2 is met (D-8.17; its unused `Kind` was removed); foam is not a fire method
  (D-8.34: vanilla's foam grenade puts out no fire, so the 泡沫 count on the 火場 line stays 0).
- The starved-cause gate: PowerFeed acts on 2.22.3's diagnosis, so it does nothing but charge batteries with
  `starvedwhy` off (one self-check line per round says so).
- The seal and reactor radio lines keep their own speech keys; only fire and door lines are keyed by the incident
  (D-8.37).
- The crew's own sortie top-up queues below the escort, so it runs after the escort ends; it is counted only when rounds
  were picked up (2.22.9: run it during the sortie).
- armedwindow, escortgap, escortammo and stableline have round-line counts but no live check yet (2.22.9).
- A care-plan or surgery reason that is free text from another module is said in Chinese to Chinese hosts and as a
  generic word ("needs surgery", "more urgent work") to others (2.22.9: reason ids).
- Not seen in game yet: everything above.

### For developers
- New: `FireFighting.Board*`, `AIObjectiveFireTeam`, `FireStake`, `DoorIntents*`, `DoorGate`, `DoorTouch`,
  `Doorways.Sides`/`PatrolBoard`, `AIObjectiveDoor` (replaces `AIObjectiveCloseDoor` and `AIObjectiveOpenDoor`),
  `ReactorOwner`, `ReactorFuel.Owner*`, `ReactorRules`, `AIObjectiveReactorOwner`, `PowerFeed*`, `Dispatch.PowerFeed`,
  `Dispatch.Seal`, `WeldReach.Board`, `Teamwork.HelpJobs`, `Escort.Sortie`, `RosterSweep.Counts`, `DoseLog*`,
  `SubWatch.Keep`, `HullChart.Keys`, `Boarding.Tenure`, `InjuryLog.Kill`, `Outcomes.DamageWork`,
  `DevTest.DamageWorkSmoke`.
- New delegates (App/Wiring): `HullChart.DoorSide`, `WorkBoard.QuietPosts`; BoardJobs sources `Teamwork.HelpJobs`,
  `PowerFeed.Batteries`.
- Inspect rule CWP120 (single writer; the review added relays' `IsOn` with no writer). Lint R35 (claims outside a
  legacy tag) 12 → 0; R23 9 → 8; R22 397 → 396.
- REFERENCES R100-R128 (R53 extended; R116-R121 re-cited against the official source in the review).

### Review fixes (same switches; new line ids, no new switch)
- Doors: a patrol close is no longer withdrawn as its own closer walks up; doors the battle system or recovery reopened
  are not shut again after the incident; the fire close logs the burned side, so the reopen line names the right room;
  `cwp_board legacy` mid-round also turns off the one-way door chart (and the latched weld and help switches).
- Fire: a hand pulled off by an enemy or a removed target, or outside the hull, is not recorded as "no extinguisher".
- Reactor (critical): the owner may run a reactor whose room is unsafe only because of its fire, when FireSafety allows
  a hand there, so an overheating reactor is no longer left alone; a reactor with no fuel left asks for the swap before
  the power-up, and a bot that cannot refuel is not made the owner of an empty reactor; Auto only for a running, manual,
  not circuit-driven reactor; other bots are zeroed only while the owner claims the controls (the station reactor and
  idle stretches are vanilla's again, D-8.31); a bot ordered onto the reactor makes the owner withdraw; the yield line
  only for an owner that ran the controls, with a spoken reason in the host's language; an outside weld the board takes
  back is no failure; the PowerFeed log no longer claims a hand-off the owner will not make.
- Combat: the killing hit is recorded before the death fires (no false "bled out"); a cover holder that is wounded,
  off duty or out of rounds hands over; "in the room" is the charge's position, not its lagging hull, and the gap clock
  survives a flicker; every armed craft in range must be settled to close the stay-inside window; the 緩衝擋下 count is
  once per wait; a parked helper is not named in "X is coming"; the sortie top-up counts only rounds picked up;
  live check 戰鬥協助 (a) shortest gap 10 s, (b) no third cover holder in a minute; the K5 counters are on a round line.
- Medical: surgery anaesthesia is exempt from opiateguard's hypoxemia and arrest bars (only overdose 25), with the bar
  named in the refusal; dose check (2) flags only a dose given after the life-first cut actually happened; a
  ventilated respiratory arrest no longer stops medical crafting or flags check (8), and (8) skips an arrest already being
  treated or on another sub; the worn-needle warning only for a needle that was in; blood check (6) and the missing list
  follow `<Medical safeblood>`; the keep-watch line only when the previous keeper could still hold.
- Words: fire and station reasons and the surgeon's call are localized; the escort's enemy count stays one language;
  the dose line prints only when a dose was logged and the station counts have their own 哨站 line; the dock-ID clash is a
  Detail line when dockhulls handles it; the armoryammo and opiateguard settings say what they really do; powerfeed and
  starvedwhy name their dependency; the 電力 and 損管 domain cells describe 2.22.8.
- Housekeeping: dead foam code and the unused `fire.team.foam` line removed; the de-identified 12-18 name; Derived-from
  headers on the two files that transcribe vanilla; the tool docs (A4, A8, CWP120, R35) match the rules.
- Recheck: a water cover holder still fetching the gun aboard keeps its preparing tenure; a correct cover hand-over (the
  holder down, wounded, off duty, out of rounds or ordered away) and a grant that could not be sent are not counted as
  churn; the reactor owner enters a burning room only for a reactor in trouble (cool or power up), not for the Auto chore;
  a warden only watching the fuel no longer zeroes the others' operate; PowerFeed reports a broken or fuelless reactor
  instead of handing it to the owner; a door moved by an unknown source (a delayed circuit) gets the player-touch rule;
  the fire team shares the extinguishers by need (every burning room its first hand, a trapped person's room first)
  instead of by hull order; dose checks: no (5) for the suture of an aborted wash, no (1) when the surgical need went
  away, no (2) for a probe or a blood test, blood draw or husk dose, the worn-needle warning no longer lost to the held
  level's flicker, and (8) keeps one clock per patient in arrest.
- Recheck 3: a reactor owner offer nobody holds yet no longer stops every bot from running the reactor (only a held
  owner claims the controls), and a bot escaping a fire or a surgeon at work can still be the owner when nobody else
  can, as 2.22.7's spare hand; the 反應爐 line counts the seconds an offer stood with no owner (有工作沒主人). A grenade or
  explosive-round kill is a kill, not "wounded … died of wounds"; the escort's gap-entry count no longer counts a later
  entry through an airlock after the swim was given up; dose check (1) is not dropped when a shock row or an expired scan
  hides a surgical need that is still there.

## [2.22.7] - 2026-12-18

Logistics wave 2. One stock ledger keeps one target table for the whole voyage, at sea and in port: diving suits, oxygen
tanks, welding fuel, extinguishers, fuel rods, battery charge, turret rounds, medicine and storage room. A shortage
becomes board work (move, refill, recycle, craft, salvage) or, when nothing aboard can close it, one "buy this" advice at
the next store. The rates are learned per campaign in a host-side file. The remaining logistics chores (storage moves,
sweeping, tidying, empties, refuel, recharge, upkeep, carry-back, fabricator clearing, lending, turret ammo, sidearms,
quartermaster, combat gear, husk cure) are board jobs that one executor runs, and a CWP trip no longer silently replaces
another job's trip. Wrecks and ruins the crew has been inside can be salvaged (off by default), and never from outposts,
friendly or neutral property or a player's body. The Home & Harbor names left the home code (R26 = 0). D2 is still not
met (no round of 2.22.2 or later has been played), so the old damage paths P1/P2 stay behind their switches. **Players
are counted but never assigned. Your orders always win.**

**2.22.7 includes the 2.22.6.1 hotfix** (all its fixes and its 15 switches; see [2.22.6.1] below) and the fixes from
the 12-18 rounds (FIXPLAN-1218 section 2): storage, canisters and the outpost, full-width chat on the dedicated server,
origins kept across a docked round change and the executor's harbor and table-prep words, with 12 new switches (see the
three "From the 12-18 rounds" sections).

Every behaviour has its own switch (defaults below), and **`cwp_board legacy` still puts the whole round back to
2.20.7** (the line names the 2.22.7 switches too).

**Tested: static checks only, never run in game.** A contract step (C0), four packages built in parallel, an integration
and one review round on the whole (see "Review fixes"). Checks were the pre-commit hook's selected checks per commit
(XML, A4/A8 greps, lint with its ratchets, the settings keys and labels, the server build, the structure and binding
checks, the patch check, the machine checker where Domain changed) and a range run over the version; the client build
was run by hand. No full check-all run (the owner's rule: only after a game or LuaCs update), no build against the
installed game, no HarmonyX check, no play. 2.22.7 adds no patch; with the 2.22.6.1 hotfix merged in there are 90 on the server and 91 on the client.

### What you notice
- **One stock ledger, at sea and in port** (`<StockFixes ledger>`). Targets follow D5: diving suits = crew + 1, two oxygen
  tanks per suit, two full welding fuel tanks, the extinguisher and fuel-rod minimums; in port the target is topped up by
  the voyage ahead (this crew's rate × the usual trip length). A gap goes to the first remedy that is possible now: move a
  loose unit to its shelf, refill or recycle an empty, craft (`<HomeFixes craft>` now covers crafting at sea too, calm
  only, never eating a life-critical reserve, and only when the plan can actually be made), salvage, or advise buying. Battery charge and blood are reported only.
  Medicine is counted; the medic keeps crafting it, and only what nothing aboard can make is advised.
- **A purchase list** (`<StockFixes advisebuy>`). Docked at a location with a store (not our own station), once per stay,
  30 s after docking, a bot says what is still short and, when the store's price is readable, the total:
  "We're short of diving suit ×1, oxygen tank ×4. They sell them here (about 1200 mk), want to buy some?". CWP never buys
  or sells. Storage room, battery charge, blood and turret rounds are never on the list.
- **Consumption learned per campaign** (`<StockFixes persist>`). The host keeps `consumption.xml` and `trips.jsonl` in
  `ModConfigs/CrewWorkPriorities/campaigns/<save>_<seed hash>/` (never in the save, never on a client). Rounds shorter
  than 0.1 h at sea teach nothing. A file that cannot be read is never overwritten that round (the history is kept); the
  write goes through a temporary file. `triphours` (default 1 h) is the assumed trip before there is a record; `keeptrips`
  (200) caps the trip file.
- **Storage room** (`<StockFixes storage>`). Each zone's free slots are counted every 30 s. Under 10 % free the zone is full
  and stays full until 15 % is free again (no flapping line). At home, surplus moves to the outpost; items waiting for the
  deconstructor go there; sellable surplus goes to a cabinet you name with **`cwp_storage sale <id>`** (`cwp_storage sale
  off <id>` to undo). Only sellable items above the ledger's target (or loose salvage), not a player's, and never medicine,
  weapons, ammunition or explosives are moved. When nothing aboard can make room, a bot says once per zone per hour "The
  lockers in the cargo hold are full. Should we sell or scrap the extras?".
- **Wave-2 chores on the work board** (`<BoardFixes jobswave2>`, applies next round). Who does storage moves, sweeping,
  tidying, empties, refuel, recharge, upkeep (restock, round, overhaul), carry-back, fabricator clearing, lending, turret
  ammo, the ammo keeper, sidearms, the quartermaster, combat gear and husk cures is decided by the board (at most 8 live
  jobs per source). A failed chore backs off through the board's failure memory. Off: each feature picks its own bot as
  in 2.22.6, and the bot is registered as busy as before.
- **One executor.** A CWP trip that does not outrank a live CWP objective of the same type (vanilla keeps one objective per
  type) is refused instead of silently replacing it. When the board takes a job away, the bot is not blamed: no morale
  or confidence loss for an interruption.
- **Wreck and ruin salvage** (`<IncidentFixes salvagewrecks>`, **off by default**, on in the 全自主 preset). Only a wreck or
  ruin a crew member has stood in this round, whose core is dead and whose guardians are gone, with no hostile seen for
  30 s, and only while our sub is still or docked to it. Never outpost, friendly or neutral property, never a player's or
  crew body, never an item a player held in the last 60 s. A suited bot swims over, carries a heavy suit in both hands,
  brings a bundle that fits its pockets and stows it at home; it needs half a tank to set out and turns home below 30 %.
  A hostile stops the site at once (`salvage.stop`); a carrier stopped halfway still has what it carried put down aboard
  and counted. Items that close a ledger gap (oxygen tanks, welding fuel, extinguishers) are worth taking too.
- **The 2.22.2 enemy-vessel salvage now starts** (its trips were never registered and stayed below Idle).
- **Lending:** a loan no busy crewmate answers within 30 s falls back to asking the player who carries one, as in 2.22.6.
- **Outside rescue:** a rescue nobody could go out for gives up with "nobody can get out there", once while the same block
  lasts; a guard knocked down near the patient now holds that patient's run even with other cover out; a rescuer
  vanilla's combat reaction took off the job counts as stopped by the hostile. **`<CareFixes outsideretry>` is on by
  default from 2.22.7** (see Known issues).
- **Medical carry-ins:** triage signs, surgery's bleeding test and the blood bank read the adapters' affliction aliases;
  surgery, table prep and vitals run under any body mod that declares the capability (no change under Neurotrauma).

### Switches (defaults; false = 2.22.6)
- `<StockFixes ledger="true" persist="true" advisebuy="true" storage="true" triphours="1" keeptrips="200">`.
  `advisebuy` needs `ledger`; `persist` changes take effect next round.
- `<BoardFixes jobswave2="true">` (next round).
- `<IncidentFixes salvagewrecks="false">` (with `salvagehands`, `salvagetime`, `salvageminprice` of 2.22.2).
- `<HomeFixes craft>` keeps its default and now also governs the ledger's crafts at sea (D-7.4).
- `<CareFixes outsideretry="true">` (was false in 2.22.6; false = the 2.22.5 wait, give-up and retry).
- From the 12-18 rounds: `<StockFixes noplace="true" mainrepick="true" emptybin="true" shelfswap="true" cellsuse="true">`,
  `<HomeFixes cleanupcrates="true" stationcap="true" stationspares="true" stationfuel="true" stationadvice="true">`
  (false = 2.22.7 before these rounds).
- `<HomeFixes widthfold="true" endtags="true">` (from the 12-18 rounds; both apply at once).
- `cwp_board legacy` turns all of them off (and `persist` too: a legacy round never changes the rates).

### What to watch in F3
- `[CWP 庫存]` a gap and its remedy or why nothing is possible; `[CWP 採購]` the purchase list (once per stay);
  `[CWP 收納] <zone>（<place>）滿了（剩 n%）→ …` and `… 有空位了` on change only, plus a 10-minute digest;
  `[CWP 拾回]` site, bundle, stop and back lines; `[CWP 執行器]` a refused trip.
- Round lines: 庫存 (`缺口 N（工作 a、建議購買 b、沒辦法 c）｜本趟用掉…｜補回…`), 雜務 (`工作 N（…）｜結束…；被同類取代 0`),
  收納 (`…滿了的區 f、待售 p；[CWP 收納] 行數 L`), 拾回 (`地點 n…帶回 k 件…；因敵人中止 h；預算用完 t`); the cwp_board
  overview prints the executor's refusals, silent replacements and placing failures.
- RESULT adds `stock_gaps stock_jobs stock_advise stock_none stock_rows_known persist_ok stock_turret_rows chores_jobs
  chores_capped exec_refused exec_replaced exec_placefail storage_full storage_lines salvage_sites salvage_items
  salvage_aborts`.
- `cwp_board check`: 物流 (a)-(e), 執行器 (a)-(c), 雜務 (a)-(b), 拾回 (a)-(d); each prints only when something is wrong.
  `exec_replaced` and 執行器 (b) must be 0.

### Known issues and approximations
- Approximations (APPROX in code, listed in ARCHITECTURE): **A-7.1** used units per round and the α 0.3 smoothing;
  **A-7.2** reorder point and port top-up from the rate and the trip length; **A-7.3** our own stock is known; **A-7.4**
  default rates; **A-7.5** a converted chore's points are its old band; **A-7.6** a site is known once the crew stood in
  it; **A-7.7** a ruin is dead with no known guardian; **A-7.8** a bundle by `HowManyCanBePut`, weight ignored, a heavy suit
  in hands; **A-7.9** battery target 50 %; **A-7.10** a zone is full under 10 % free slots (15 % to be free again);
  **A-7.11** a player's body is one a client controlled this round; **A-7.12** the store offer is the cheapest store with
  stock; **A-7.13** reserve lives per missing unit; review: **A-7.14** a gap's lives are spent once per offer round
  (matching items share the row's missing units); **A-7.15** the sale pile takes one surplus, sellable item at a time,
  never medicine, weapons, ammunition or explosives; **A-7.16** "the medic can make it" is a known recipe
  with its materials aboard; **A-7.17** the salvage tank floor (50 % to leave, 30 % to turn home).
- **`<CareFixes outsideretry>` is on by default from 2.22.7 (decision G15, after G12).** The outside-rescue review found
  3 issues (one important: a guard knocked down beside the patient did not hold that patient's run; two minor), all fixed
  in the 2.22.7 settle, and recheck rounds 2-5 found none, so the run machine that shipped off in 2.22.6 is on by default.
  Set `outsideretry="false"` for the 2.22.5 wait, give-up and retry.
- Not done this version, recorded in the roadmap:
  - each wave-2 feature's private trip table stays beside the board lease (D-7.2 asked to delete them; about 1,200 lines,
    2.22.9);
  - most per-item back-offs (refuel's bad spares, turret ammo retries, sidearm marks, empties' scrap holds, upkeep skips)
    keep their own dictionaries instead of `FailMemory` causes (W5, 2.22.8);
  - the armory hand-out and the husk dose still use the legacy free test (W4, 2.22.8);
  - the I6 monitor in RESULT reads docked rows only; at sea the gaps are watched by 物流 (b) (2.22.8);
  - the ledger's 5 s recount still uses the 2.22.6 count with LINQ (not a per-second path; 2.22.10);
  - an Announce row prints an F3 line instead of posting a board dead letter (I1 lists it only on the console; 2.22.8);
  - a salvage carrier stopped by a hostile is not sent back to finish the stow; what it held is put down in a dry room of
    ours and counted (2.22.8: a return-only haul); a low tank is not swapped before leaving, the bot is just not sent.
- Not seen in game yet: the ledger's remedies at sea, the purchase list at a real store, the D8 files over a campaign,
  the sale pile, the wave-2 caps with 15 bots, wreck and ruin salvage with monsters about.
- Deviations from the spec, kept on purpose:
  - storage rows end with Announce, not Advise (room cannot be bought);
  - the D8 key uses the save path before the load path (the load path can name a backup save);
  - the ledger's moves carry one unit each (the spec allows 2);
  - the salvage hostile scan is the server's truth, stricter than A29 (an unseen monster also stops a site);
  - combat gear jobs sit in the Rest layer at their old priority band (the spec said Ship in Alert);
  - the Home & Harbor facts are declared even in a legacy round (2.22.6 recognised the same pens, machines and pests).

### For developers
- New: `Logistics/Stock` (`StockLedger` and its partials, `PurchaseList`, `ConsumptionFile`, `TripLedger`),
  `StockTargets.Sea`, `Storage.Room`/`Storage.Board` (rows, sale pile), `BoardJobs` wave 2 (`Legacy`, `Chores`, `SelfCheck`,
  `LegacyClaim`), `Executor.Trips` with `TripGuard` (Work/Scheduling/Managed moved into Board/Execution), `AIObjectiveSwap`
  (replaces `AIObjectiveSwapCharge`), `SalvageSites`, `WreckSalvage.Bundles/Sites/Aftercare`, `Haul.ForSalvage`,
  `HomeFacts` and the Home & Harbor adapter, `Compat.StoreOffer`, `Triage.Aliases`.
- Deleted: `Work/Loadout/ItemIndex.cs`, the `Managed*` types (renamed), `ItemScan.CopyInto`.
- New delegates (App/Wiring): `Executor.Trips.Forget`, `Executor.Trips.DamageActive`, `BoardJobs.LegacyClaim`.
- Ratchets (lowered only): R20 126, R22 397, R23 9, R26 0, R29 169, R34 0 (new: untagged logistics owner picks).
- `inspect.ps1 compare`, server build: C0 → K2 535, K2 → K1 353, K1 → K4 420, K4 → K3 233 differences.
- REFERENCES R80-R99 (R78 extended).
- Commit history notes (not rewritten): the four package commits and C0 have subjects over 72 characters, the package
  commits have no Checked/Not checked block, and C0 is typed `refactor` although it adds switches and labels.

### Review fixes (same switches; one new line id set, no new switch)
- Stock ledger: the sale-pile remedy names a surplus item (ledger-1, spec-2, experience-2); storage, battery, blood and
  turret rows never reach the purchase list and storage ends at Announce (ledger-2, experience-1); materials are counted
  by their own prefab only (ledger-3); a kept, player-placed or queued empty is not counted as spent (ledger-4); one read
  error never lets the save overwrite the history, writes are atomic (ledger-6); a gap's lives are spent once per offer
  round (ledger-7, A-7.14); welding fuel counts at 50 % and extinguishers above the recycle line (ledger-8); medicine the
  medic can make is not advised (ledger-9, experience-7); docked crafts need the plan to be possible (ledger-10); a craft
  started since the last count is subtracted (ledger-11); the station's share is measured against the ledger's top-up
  (ledger-13); material targets have Move, Craft and Advise (ledger-14).
- Jobs: every trip add checks the refusal and the actuator never re-adds a refused objective (jobs-1); an interruption
  by the board is not the bot giving up (jobs-2); the legacy path registers the busy bot again (jobs-3, experience-4); a
  ledger move skips an item a sweep is going for and the other way round (jobs-4); an admitted job no bot takes for 30 s rests
  60 s so later items get the slot, and `Capped` counts distinct keys (jobs-5); a swap never takes a unit a player just put down (jobs-6); the full
  tidy's want survives the light scan (jobs-7); combat gear jobs are built once per record (jobs-8); the legacy adapter
  has no back-off gate (jobs-12); the silent-replace count sees a dropped table trip (jobs-10); no per-appraisal closure
  in lending and no per-second box in the sale search (jobs-14).
- Salvage: a tank floor before leaving and a turn-home line (salvage-1, A-7.17); the swim is appraised suited
  (salvage-2); ledger-gap items are eligible (salvage-3); a heavy suit fits the hands (salvage-4); an item a player touched
  leaves the queue (salvage-5); the ownership self-check ignores items players picked up or lying in water (salvage-6); a
  stopped carrier's load is put down and counted (salvage-7); role words and site names are localised (salvage-8); no
  site scan with no free hands (salvage-9).
- Outside rescue: a guard downed near the patient holds the run (rescue-1); combat preemption records the spot (rescue-2);
  a stint with no grant gives up as "nobody" once (rescue-3).
- Lines and console: purchase list in the players' language (experience-3); `storage.full` and `stock.refill` are spoken
  (experience-8, spec-3); storage full/free hysteresis (experience-9); the lending fallback (experience-10); short hops do
  not shorten the trip length (experience-11); the placing-failure check scales to the round's length and prints "—"
  before a first round (experience-12); the 全自主 preset's text names wreck salvage (experience-6).

### Second recheck (same switches; one new line id, no new switch)
- **Feature time-outs count again.** A chore that the actuator stops because the feature's own time-out or abort ran out
  (for example an empty tank that stays out of reach), or because it stalled, is no longer recorded as "taken back by the
  board". The feature's back-off applies again, so the same unreachable item is not re-offered every minute. A combat
  gear change-back that keeps stalling reaches its three-strike hand-over again (r2a-1).
- **Sidearms:** when a fetch or hand-over is interrupted by more urgent work, a player's order or the board, the weapon is
  no longer marked "route blocked" and skipped for 5 minutes (r2b-1).
- **Life and ship chores are never capped.** A critical refuel, a husk cure, a fire-room extinguisher or a quartermaster
  hand-over always gets onto the board, even while 48 routine chores are live. A refill that closes a life-critical gap
  never rests behind routine empties (r2b-2, r2a-3).
- **Salvage:** a bot that put on a suit with a half-empty tank and stopped aboard no longer counts as a finished salvage
  run. It ends as taken back, and that bot is not sent again until its tank is refilled (r2a-2). Items without a role that
  close a ledger gap (oxygen tanks, welding fuel, extinguishers) are counted as "other items" in the site's tally and in
  the `salvage.back` line (new line id `salvage.role.other`, three languages) (r2a-7). The salvage jobs are built once per
  item and reused every second (r2b-3).
- **Welding fuel:** partly used tanks (above the recycle line and under half) count by the fuel they hold. Every 50 %
  together counts as one usable tank, so four tanks at 30 % no longer send the crew to craft or buy new ones (r2a-6,
  A-7.18).
- **jobswave2 off:** the upkeep round's lapse closes the round as in 2.22.6, and a legacy claim's lapse is recorded as the
  owner's time-out, not as a hand-over (r2a-5).
- **Self-check 執行器 (c):** the last round's length is taken when the round ends, so lobby and campaign-map time no longer
  inflate it (r2a-4).

### Third recheck (same switches; no new line, no new switch)
- **Called away is not a failure.** A chore stopped because peace ended, the ship is leaving, the site turned hostile or
  the bot was recalled is recorded as taken back again, with no mood or confidence penalty. Only a feature's own time
  limit, run out while the bot was working at it, counts as a failure (r3a-2). With `<HandoverFixes endcause="false">`,
  a chore the board took away for something more urgent is again an interruption and the item is not backed off (r3a-1).
- **Ledger gaps rotate.** Empties that close a ledger gap give their slot up after 30 s untaken when other empties of
  that gap wait, so pinned or unreachable ones no longer block the rest (r3a-3).
- **Salvage:** a bot that stopped aboard because its suit's tank was low is kept off that site for 2 minutes, instead
  of being sent again at once (r3a-4).
- **Husk cure:** the crafting job is offered only when there is something to do (a finished cure to collect, or fewer
  cures aboard than wanted), and not to a medic busy with more urgent work, so the medic is no longer pulled off and
  sent back every second (r3b-1).
- **Fabricator clearing:** a player's fresh output that bots may not take yet is not offered, so no bot is pulled off
  its work and released at once every second (r3b-2).

### Fourth recheck (same switches; no new line, no new switch)
- **Sale pile:** what lies in a sale pile no longer counts as stock, and sale moves under way come off the surplus, so the
  crew piles no more of a kind than the ledger has above its target (an O2 tank surplus of 1 sends 1 tank, not 3) (r4b-1).
  The station's own O2 tanks and reactor fuel are never piled from a station cabinet (r4b-2). A sale pile on the sub and
  one at the station each serve the full zones of their own place; `cwp_storage sale` lists both (r4b-3).
- **Salvage:** the 2-minute air rest now covers the whole site, not only the bundle whose run stopped, so the bot is not
  given the site's other bundle with the same half-empty tank (r4a-1).
- **Ledger gaps rotate (fixed):** a key that gave its slot up rests the full minute; it no longer comes back every other
  second when the cap happens to be free (r4a-2).
- **Time limits:** fabricator clearing (90 s) and the station restock carry (180 s) running out while the bot works at
  them count as timed out, as the other chores do, not as called away (r4a-3).

### Fifth recheck (same switches; no new line, no new switch)
- **Sale pile:** the station's spare reactor fuel rods are really kept now (the fourth recheck missed them) (r5a-1).
  The surplus counts every kind of a row together, so one extra suit no longer lets a diving suit, a combat suit and a
  modded suit all go (r5a-3). A station cabinet's items go only when the station has more than it keeps for the sub, and
  the sub is not short of them (r5a-2). A sale that just finished is no longer counted twice, so the sale pile is not
  dropped for one count (r5a-4).
- **`cwp_board legacy`:** the round no longer refuses a CWP trip because another one of its type runs; trips are added as
  in 2.22.6 (r5b-1).
- **Consumption history:** turning `<StockFixes persist>` on mid-round takes effect the next round, so the round end can no
  longer replace the campaign's history with that one round (r5b-2).

### From the 12-18 rounds (canisters and harbor)
New switches, all default true; false = 2.22.7 before these rounds; all off in `cwp_board legacy`.
- **Empties bin takes tanks** (`<StockFixes emptybin>`): the empties bin must be able to hold an empty oxygen tank. A
  crate shelf that only takes crates was chosen in the 12-18 rounds and every empty tank then had nowhere to go. F3:
  `[CWP 回收] 空罐箱 … 放不進氧氣瓶這類小東西（只收貨箱），改選別的櫃子`. Self-check `空罐箱：收得下 …`.
- **Swap on a full refill shelf** (`<StockFixes shelfswap>`): when every refill shelf is full of refilled units, a bot
  takes the empty to the nearest shelf, swaps it for a full one and puts the full one away in one trip. Each refiller kind
  keeps one slot free, and gathering never fills a shelf's last slot. F3: `… 換上 …，充好的 … 拿去 …（架子滿了，一趟換位）`.
- **Single-use cells used to the end** (`<StockFixes cellsuse>`): single-use oxygen sources (no `refillableoxygensource`
  tag) are not swapped for a top-up before leaving. A swapped-out partial is combined into a matching partial at the same
  place (vanilla combine, recorded in `cwp_items`). F3: `換下的 … 併進 … 裡的同一種（現在 …%）`.
- **Sale pile only takes what sells** (`<StockFixes storage>`, no new switch): only items the vanilla store buys
  (sellable, not marked unsellable, 90% or more unless sellable when broken), and never into a container tagged
  `dontsellitems`. Refillable oxygen tanks never go there. The docked "your call" summary gains a storage line: free
  slots on the sub and at the outpost, the most-held item, kinds with no home, and the full areas' remedy.
- **No carries into cleanup crates** (`<HomeFixes cleanupcrates>`): station carries and the last-resort crate tier skip
  crates that vanilla "clean up items" empties (`allowcleanup`). Vanilla cleanup no longer takes items whose home is such
  a crate. Self-check `哨站搬運：不搬進原版會清空的貨箱`.
- **Station surplus cap** (`<HomeFixes stationcap>`): sub surplus stops going to the outpost once the outpost holds the
  sub's keep plus its own target. F3: `[CWP 哨站] 多的 … 不再搬去哨站：哨站已經有 N 個（上限 M…）`.
- **Station partial tanks kept** (`<HomeFixes stationspares>`): at an outpost with no refill shelf, tanks swapped out at
  40% or more stay in an outpost cabinet (up to `<Home reserveoxygen>` of them) and are used first once a machine is
  15% below them, instead of being sent to recycling (the 12-18 rounds sent
  57%-94% tanks to recycling). The departure top-up only has to last until the first swap after arrival. F3:
  `換下的 …（…%）放進 …，留在這裡當備品（這裡沒有會充的架子）`.
- **Outpost fuel machines fed from the sub** (`<HomeFixes stationfuel>`): an outpost alcohol generator that is empty with
  no outpost spare gets fuel from what the sub holds above its keep, and that fuel then belongs to the outpost. F3:
  `（船上多的，轉給哨站）`.
- **Outpost canister advice** (`<HomeFixes stationadvice>`): the docked "your call" summary names outpost refill shelves to
  link to an oxygen generator or intake, empty outpost fuel and oxygenite tanks (they stay; move them aboard to recycle),
  used-up single-use cells (put them in the decon box) and refillable tanks far over the outpost target. Advice only:
  outpost items are not taken for recycling.
- Not changed: cross-shelf refills already wait for a really free slot; carrying a batch of empties is left for later
  (a trip carries one item, and the full shelves were the real cause).

### From the 12-18 rounds (storage)
Storage (FIXPLAN-1218 S7-1, S7-4, S7-5, S7-6, S7-12). Two new switches, `<StockFixes noplace mainrepick>` (on; false =
2.22.7 before these fixes; `cwp_board legacy` turns both off); the rest sits inside `<StockFixes storage>`. Offline checks
only (the pre-commit hook); not played.
- **One "nowhere to put it" for the whole crew (`noplace`):** when a kind of item has nowhere to go at the sub or the
  station for a reason that is the place's (all cabinets that take it are full, none takes it, no cabinet, fire or
  radiation), the crew remembers it once. Tidying, the floor sweep and vanilla's cleanup (no more walking to the same item
  again and again) skip it until something of that kind is put into a cabinet there, a cabinet that takes the kind has
  room for it again (counted every 30 s, so a take is seen; the cabinets there change in number), or the entry runs out
  (full 10 min, none takes it 20 min, fire 1 min). A locked cabinet or no way there stays the asking bot's own wait. In round 1 of 12-18 there were 374
  "沒有地方收" lines; vanilla's cleanup asked 277 of them.
- **The cause is named:** the reason says full, locked, none takes it, unreachable or fire, not all of them at once; the
  round's 收納 line counts them (`沒地方放 滿 N、標籤不收 N…`, and the memory's own counts).
- **Far is not lost (`noplace`):** a tidying, floor-sweep or reshelving trip that stopped far from its cabinet marks the
  cabinet unreachable for that bot only when the bot got no closer than when it set off.
- **Main cabinets move (`mainrepick`):** a main cabinet full for 5 minutes, or main for more kinds than its size allows
  (one kind per 4 slots), hands one kind to a cabinet of the same zone that takes it and has far more free slots (at least
  3, and twice the old one's plus 2); never a main cabinet you set with `cwp_storage home`. A new main cabinet is chosen
  by free slots, not size. At the 12-18 station a 6-slot supplies cabinet held 7 kinds with 0 free next to an empty
  medicine cabinet. A full main hands its kind only to a cabinet that holds all of the kind's stacks there with a slot
  to spare, never back to one it left this round, and once per 30 minutes per kind; a refill shelf or cold box main is
  never "full", and fire or radiation at the main pauses its clock.
- **Storage room counts what is usable (`storage`):** refill shelves and docks, cold boxes, NonInteractable, ID-locked,
  burning or irradiated cabinets are no room. The "full" line says how many slots to free (not a percentage), how much
  more fits on the stacks already there, and the biggest hoard. The sale pile takes the lowest tier first (loot and
  clothes, materials, work items, then a life-saving kind's surplus) and only items at 90 % condition or more. Parking at
  the station's free slots and a designated overflow cabinet wait for the owner's decision (D6).
- **Quieter (`storage`):** "沒有櫃子放得下這種東西" and the other "nowhere" lines of tidying and the floor sweep print
  once per kind and round (the Crate Transport Mule printed 24 times); turret ammo is labelled 砲彈, not 手持彈藥.
- **Self-checks:** 物流 has "收納：沒地方放的記憶和現在的搜尋一致" (the memory against a fresh search). 戰備換裝（歸處）
  counts only items that protect (a uniform or a bandit outfit is no armour) and lists full cabinets as a note, not a
  failure.
- F3: `[CWP 地板] 沒有地方收 X（船上能放它的櫃子都滿了）→ 大家先不收這種東西，直到有地方放` (once per kind),
  `[CWP 收納] 主櫃換了：…`, `[CWP 收納] 醫療區（船上）滿了（可用空格 1/40，還差 3 格；…）`, and in the journal
  `[CWP 收納] 記住：…` / `忘掉：…`.

### From the 12-18 rounds (chat, origins, executor words)
- **Full-width chat commands on the dedicated server (`<HomeFixes widthfold>`, new, default true):** the chat grammar
  turns full-width letters, digits and punctuation (U+FF01-U+FF5E) and the ideographic space into ASCII itself. The
  dedicated server runs with invariant globalization, where the NFKC normalisation it relied on changes nothing, so
  「！bring steel x3」, 「Brady；拿 鋼」 and 「５」 were not read (the self-check "P2 聊天指令文法" failed in every 12-18 round).
  The self-check now also tries 「！拿 鋼 ５」 and 「Brady；拿 鋼」 and names each failing case with what it read.
  false = 2.22.6 (NFKC only) (S7-13).
- **Origins kept across a docked round change (`<HomeFixes endtags>`, new, default true):** a round that ends while still
  docked at our station writes the saved origin tags (`cwporigin_*`, with `<Empties origintags>`) as the undock does;
  what a crew member carries counts as aboard. In 12-18 a station Gel Pack in a bot's pocket lost its record when the
  round changed in port and was then stowed in a sub cabinet. F3: `[CWP 回收] 回合結束時還停靠在 …`; live check
  "endtags 停靠中結束回合：放錯邊的東西都帶著原處記號". false = 2.22.6 (tags only at the undock) (analysis-b cold-3).
- **Executor words (with `<BoardFixes jobswave2>`):** harbor carries, the station restock and the stock targets' draw
  from the station show as `母港搬運(…)` and the operating table's prep as `手術台整備(…)` in F3, not `整理彈藥(…)`. They
  stay ammo-stock trips for damage control's deferral (S7-11).
- **Not done here:** the power-2 note (a stopped power source handed to refuelling or the reactor's keeper) stays in
  2.22.8; it is a new dispatch, not a small fix.

### Review of the 12-18 fold-in (same switches; no new line, no new switch)
- **"Nowhere" memory lasts (`noplace`):** a "full" entry is forgotten when a cabinet that takes the kind (or a crate
  already holding it, the last overflow) has room again or the place's cabinets change, not whenever anything is taken
  anywhere there (most entries ended at the next 30 s count). A mix of a cabinet in fire and one this bot can't use is no longer written for the whole crew as "fire". With
  `noplace` off, the round's 收納 line no longer shows the "沒地方放" counts and no cause is looked up.
- **Main cabinets settle (`mainrepick`):** see the storage section above; a kind larger than any cabinet (94 oxygen tanks
  in the airlock cabinets) no longer moves its main every few minutes with a gathering wave each time.
- **Outpost partial tanks (`stationspares`):** a kept partial tank no longer counts toward the outpost's oxygen reserve,
  the sub's keep or the arrival report, so full tanks are still carried over. A kept one is used once it is 15 % above
  what is in (a 45 % tank for a machine at 30 %; was 25 %), and the outpost keeps at most `<Home reserveoxygen>` of them:
  the rest go to recycling as before instead of piling up in the outpost cabinets.
- **Shelf swap (`shelfswap`):** an empty diving-suit locker slot no longer counts as a free tank shelf slot.
- **Single-use cells (`cellsuse`):** a used cell is never combined into one in a cleanup crate or across the
  sub/outpost ownership line.
- **Outpost fuel from the sub (`stationfuel`):** the sub keeps its stock-ledger top-up too, as the spares carry does.
- **Full-width names (`widthfold`):** item, alias and bot names are folded the same way as the chat line, so
  「！拿 手槍（消音）」 matches again on the dedicated server.
- **Outside rescue (`outsideretry`):** "nobody can go" is said again after the patient got up, after any other give-up
  and after the machine was off (rule R3).
- **Surgery (`surgerycall`):** the player surgery call and the arrival line check the surgery capability as 2.22.7 does
  elsewhere (no change with Neurotrauma).
- Words: the `cwp_board legacy` line uses each switch's own name; the Simplified Chinese guard line says 米.

## [2.22.6.1] - 2026-12-18

Hotfix from the three 12-18 games (an enemy sub, Dugong_NPC, then two stays at our Milda outpost). Player surgery never
ran: 15 「躺上去，我來開刀」 and not one operation. Table prep carried the ship's only surgery kit, which a player had
placed, to the outpost floor. The boarding cover never reached the player on the enemy sub. A welder under the player's
pulse laser held the gun as 「在砲口前 0 公尺」. Station carries failed at every hand-over. Every behaviour change has its own
switch (false = 2.22.6), all on by default, and **`cwp_board legacy` still puts the whole round back to 2.20.7** (the line
names the 15 new switches too). **Players are counted but never assigned. Your orders always win.**

**Tested: static checks only.** Nothing in 2.22.6.1 has run in the game or on a test server; it was reasoned from the
12-18 server and CWP logs, the four saves and the decompiled vanilla code. Three packages built in parallel and merged;
every commit passed the pre-commit hook (staged): XML, the A4 and A8 greps, lint on the changed files (ratchets not up),
the settings keys and labels (761 keys in three languages, no orphans), the machine checker, the server build against
game 1.15.40.0 and LuaCs 1.0.125, inspect, the binding check (276 types, 1474 members, none missing) and the patches (90
on the server, all found). The release gate (`--range v2.22.6..HEAD`) also built the game client (309 types, 1567
members, none missing; 91 patches found) and linted the whole source (no findings). `check-all.ps1` was not run.

### What you notice
- **Player surgery actually runs** (`<CareFixes playergates>`). Three older gates rejected every player before the 2.21.2
  player rule was reached. Now a player lying on a treatment bed or the operating table, or down at home, reaches the
  surgery step. A downed player is never moved: he is operated on where he lies once deep enough unconscious (0.5),
  no longer stuck at 「先送到病床旁」. Why a player is not operated on goes to the console at most once a minute:
  `[CWP 手術] <you> 不開刀：<why>` (for example 「在病床旁，但還沒有 safesurgery」 or 「醫療技能不夠」). A reason held back by
  the minute is written once the minute is up, and a reason that changed only in a number (the in-place 「昏迷夠深（0.3，
  要 0.5）」) is not written again.
- **「躺上去，我來開刀」 only when it can happen** (`<CareFixes surgerycall>`). Not in combat, not at 0 % life, not when
  no medic can operate on you now; the console says why instead.
- **Table prep keeps to its own place** (`<CareFixes prepsafe>`). It takes instruments only from its own place (the sub
  or the outpost), never what a player placed, holds or just touched, and only uses shelves a bot can open (not
  decorative, locked, without access or on fire). An item that would not fit and that shelf each wait 10 minutes; on a
  failure the bot keeps the item and storage puts it away, instead of dropping it on the floor.
- **Cold items go cold** (`<CareFixes coldstore>`). An item whose own XML spoils outside a `refrigerated` container
  (Neurotrauma's gel coolant packs, organs, severed limbs; blood packs are not) is stored only in a refrigerated
  container (Neurotrauma's portable organ box in a cabinet counts). With no cold space the bot keeps it (it does not
  spoil on a person or on the floor). A bot's misplaced one is gathered into cold storage; a player's is only reported.
- **A player hurt at our outpost is treated** (`<HomeFixes playercare>`). The station hands cap (`stationhands`) no
  longer keeps every medic away from a player patient at the outpost; the sub watch, the reactor tether, ship work of
  the same kind first and the departure recall still hold.
- **Station carries survive a hand-over** (`<HomeFixes handover>`). When a carry is handed to another bot, the old
  carrier only puts away its own pockets and no longer kills the new carrier's job; a hand-over is no failure and sets
  nothing aside for 5 minutes. What a player just put down or holds is not offered; the sub watch and the reactor
  keeper do not take station carries; a carry nobody was granted is let go.
- **Turret lanes start at the muzzle** (`<CombatFixes muzzlefrom>`). The lane starts where the round leaves (the barrel
  end, or the first wall the barrel passes through). Behind the muzzle only the round's blast counts (pulse laser
  1.5 m), nothing behind the pivot. The player guard, the bot's shot at launch and the bot gunner's decision use the
  same lane. Lines say 「砲口前／砲口後 x 公尺」. Shots held for a player are counted per trigger press, not per frame.
- **Crew behind a wall are not in the lane** (`<CombatFixes lanewall>`). Someone just outside a room (vanilla still
  counts 1.5 m of a gap as inside) with an intact wall or door between them and the lane is not counted.
- **Whoever blocks a gun is told to move** (`<CombatFixes laneshoo>`). One line, and for a player's gun the radio
  「[player]，我擋到你的砲口了，馬上讓開！」 (once per 30 s per bot); the bot re-plans and, outside without a reason, goes
  back in. A turret held a moment ago keeps its lane for 3 s. The move follows `<CombatFixes muzzlelanes>`: with
  muzzlelanes="false" no bot is told to move, re-planned or sent in (the 3 s lane stays).
- **An escort in a fight steps out of your line of fire** (`<CombatFixes combataside>`), then fires as vanilla does.
- **Boarding cover in the water** (`<IncidentFixes boardwater>`). A player in the water within 30 m of an enemy
  vessel's hull, or already covered, keeps the cover whatever is in his hands (on 12-18 a plasma cutter). Next to a
  vessel already contained (我方穩住 or later), the stay-inside
  window no longer blocks or recalls the outside cover (the same exception as boarding). The radio's reason now says
  「不出艙的時段（敵船砲塔在射程內）」 instead of 「砲火射界」 (wording only).
- **The board's own cover is not a player order** (`<IncidentFixes ownsortie>`). Boarding and extract leases park only
  on a real player order (the board's own escort is not one), so seven bots are no longer pulled in 3 s; a helmsman
  taken by a life job is a hand-over the ship needed, not 「一分鐘內沒理由換手」. The escort's line says
  「自行出艙陪同 X（船員自己派的，不是玩家命令）」 (log only). The holder of a live boarding or extract lease is not
  counted as under orders anywhere the board asks (its roster row, its bid on its own key, the bots' machine), so the next
  solve keeps the cover with it instead of handing it to the next bot as 「沒出價」; a bot sent out by anything else, or
  whose lease has ended, still counts as under orders.
- **Power diagnosis.** A load behind a relay that a switch, lever or button controls is 「開關關著（設計）」, not starved,
  and stays off the round's starved line and the recovery checklist (`<ShipFixes switchrelay>`). Bots no longer
  "charge" fuel generators such as the ethanol generator (`<ShipFixes fuelgens>`). A starved load behind an empty fuel
  generator says 「發電機沒燃料（酒精發電機，在 <room>）」, not 「電池沒電」 (wording, no switch). Nobody is sent to fix
  the power yet (2.22.8).
- **Single-use oxygen cells are scrap** (`<ShipFixes refilltag>`). Safe deconstruction counts an item as refillable only
  when the shelf's own condition takes it (`refillableoxygensource`), so an empty EK Oxygen Cell is recycled aboard like
  other empties (the outpost's are still left alone).

### Switches (defaults; false = 2.22.6)
- `<CareFixes playergates="true" surgerycall="true" prepsafe="true" coldstore="true">`
- `<HomeFixes playercare="true" handover="true">`
- `<CombatFixes muzzlefrom="true" lanewall="true" laneshoo="true" combataside="true">`
- `<IncidentFixes boardwater="true" ownsortie="true">`
- `<ShipFixes switchrelay="true" fuelgens="true" refilltag="true">`

### What to watch in F3
- Surgery: `[CWP 手術] <medic> 替 <you> 開刀：…`, or `[CWP 手術] <you> 不開刀：<why>`; with surgerycall
  `[CWP 病床] <you> 不送病床：先不叫玩家去開刀：<why>`.
- Table prep: the same item no longer `…放不進` again within 10 minutes; `[CWP 手術台] <room> 沒有 bot 能用的櫃子放 <item>`
  at most every 10 minutes.
- Cold: `[CWP 收納] 冷藏：<item> ×N 在 <cabinet> @ <room> 正在壞（…）`, once per stay per item.
- Outpost: no 「先不做哨站的照顧傷患：哨站已經有 N 人在做」 for a player; `[CWP 交班] …：A → B｜原因：…｜原本 A：<why>` then
  `[CWP 哨站] A：… 放進 n/m（Relieved：交給 B），B 接著搬`.
- Turrets: `[CWP 砲口] … 在砲口前/後 x 公尺 …（本回合擋下玩家 N 次扳機、bot M 次）`, `[CWP 砲口] <bot> 擋住 <gun>（… 在開砲）→
  叫他讓開、改走射線外的路`, `[CWP 友傷] <user> @ <turret>：<who> 在射線或落點上（砲口前 x 公尺）→ 不開砲`.
- Escort: `[CWP 陪同] X：交戰中讓開 Y 的射線（combataside）` (at most every 10 s), `[CWP 陪同] X：自行出艙陪同 Y（船員自己派的…）`;
  no 「登艦掩護：X 暫停｜玩家命令」 when nobody gave an order and no 「→ Y｜…｜原本 X：沒出價」 hand-over of a boarding or
  extract cover right after its sortie starts, no 不出艙 block at a contained vessel, fewer 「換手太快」.
- Power: `[CWP 電力] … 沒電：電源沒電：發電機沒燃料（…）`, `[CWP 電力] X（room）沒電：開關關著（設計）（…），不算缺電`.
- Round end: the round report and `[CWP RESULT]` are on the console again (they were cut by the 20 lines a second budget).
- `cwp_board check` (about 60 s in and at round end, only failures print) has new checks: 手術（玩家）, 手術台整備, 哨站
  (player patients), 冷藏 (two), 砲口射線, 登艦掩護, 工作板自己派的掩護不算玩家命令, 哨站搬運（換手）, 電力（燃料發電機）,
  安全拆解（只有標成可充的才算可充）.

### Self-checks and the round report (no switch)
- The round report and `[CWP RESULT]` skip the console's line budget (`Log.Report`).
- False failures fixed: the SetOrder patch is Escort's merged one; power's Produced is the ledger only; the bot-state
  dwell reads 「狀態機等候」; air clocks both far (over 600 s or none) agree; the outpost surplus check counts human
  holders only and names them; the outpost response cell is Partial by design (「哨站被攻擊時沒有專門的對策」); the
  same failure is reported once per run. Perf's trace and incident-log slots are diagnostic and left out of `perf_max`.

### Known issues and approximations
- The surgery kit that was carried to the Milda outpost floor stays there: CWP never moves what a player placed. Carry it
  back aboard by hand.
- An awake player gets Neurotrauma's safesurgery only by lying on the bed (selecting it); standing next to it is not
  enough. After this fix the next likely blocker is the surgeon's skill (rib implants need medical 45): look for
  「醫療技能不夠」.
- Table prep still counts what it has in the table's container only, not the whole room (minor, not changed).
- The escort's step-aside in a fight has no live self-check; it depends on a live fight's aim and positions.
- Why the crew's lane tick missed the welder on 12-18 was not found; laneshoo and the 3 s held lane cover that case.
- Power: diagnosis only. Nobody is sent to refuel a generator or close a relay (2.22.8).
- Cold storage adds no carry of its own; with no refrigerated space left the item stays with the bot.
- Ammo-only top-up for the armoury (no weapon fetch) is 2.22.8; only the armoury's text changed here.
- Patches: 89 → 90 on the server (90 → 91 on the game client), 87 → 88 vanilla methods (new:
  `AIObjectiveChargeBatteries.IsValidTarget`, for `fuelgens`).

## [2.22.6] - 2026-12-18

Medical care on the work board. Every casualty has one care plan: what comes next, who goes, and, when nobody comes,
one reason. Treating, carrying and seeking care are solved by the board like the damage work, every life counted as one
(player = bot = passenger) with the patient's clock from triage and the carer's skill priced as expected retries. Buddy
aid, the ward round, the medic's resupply, blood draws and typing, the outside rescue and a deferred definitive treatment
are board jobs. An outside rescue tries another exit, waits for the water party's cover and always says why it gives up;
in a crisis the one missing life-saver is made; an evacuation keeps the casualty it can still drag out. D2 is still not
met (no round of 2.22.2 or later has been played), so the old damage paths P1/P2 stay behind their switches. **Players
are counted but never assigned. Your orders always win.**

Every behaviour has its own switch (defaults below), and **`cwp_board legacy` still puts the whole round back to
2.20.7** (the line names the 2.22.6 switches too).

**Tested: static checks only, never run in game.** Four packages built in parallel, an integration, then one review round
on the whole (see "Review fixes"). check-all: four builds against game 1.15.40.0 and LuaCs 1.0.125 (server and client),
binding check (server: 274 types, 1471 members; client: 307 types, 1564 members; none missing), patches all found (89 on
the server, 90 on the client), structure of both builds, lint and its ratchets, CWP100-CWP103/CWP200, XML, the settings
key list and its labels (746 keys in three languages, no orphans), the digest self-test, the replay tool build, the
machine checker (`MACHINES specs=13 states=86 edges=253 problems=0`), the HarmonyX version, the A4, A8 and A10 greps.
`inspect.ps1 compare` was run on the server build at every merge and after the review (see "For developers").

### What you notice
- **One care plan per casualty** (`<CareFixes careplan>`). Each patient's next steps (to air, CPR, stop the bleeding,
  transfuse, carry to the medbay, surgery) and who goes are one line in F3, e.g. 「[CWP 急救] Lindy（生命 41%，90 秒內昏迷）→
  計畫：止血 → 輸血；Liza 去（0.42 條命）」. When nobody comes there is one reason with its source (缺藥, 工作板, 出艙, 手術…),
  no longer nine features each saying something different every second. A conscious player whose life is at stake and whom
  nobody has reached for 10 s is told why in short words, in your language, by a bot: 「Lindy，現在沒人能過去治你（船上沒有止血帶）。
  你身上有繃帶，先自己用。」. It is not said while someone (a player too) is treating you, nor when someone could go but is on
  more urgent work.
- **Deferred treatment is not forgotten.** A temporary remedy's definitive step (a cast after a bandage, the bone set after
  painkillers) stays in the plan. With no clock it is done in the next calm, by a bot that walks over and treats you: 「我來幫
  Brady 做之前延後的打石膏。」. It is offered only while vanilla's first aid can actually do something for you, and counted done only
  when the step is gone.
- **The board picks who treats and who carries** (`<CareFixes rescueboard>`). The walk, the risk on the way and the carer's
  medical skill (a low skill means more retries) decide, every life weighing 1. A player treating a patient who is not in
  danger is left to it. The 2.21.2 surgery rules are unchanged; who operates is not changed in this release.
- **Explicit stakes** (`<CareFixes explicitstakes>`): every life is S = 1 with q and the clock from triage, so an acute
  Neurotrauma sign with no forecast still gets a clock.
- **Buddy aid, the ward round, resupply, blood draws and typing are board jobs.** Air for someone whose air is running out
  is Life work, its clock taken from vanilla's oxygen rates. The ward round, the stock draws and typing run only in calm;
  a dying patient's emergency draw is never made in combat, flooding, abandon ship or with an enemy sub about (the donor
  would be a second casualty).
- **Outside rescue does not give up silently** (`<CareFixes outsideretry coverwait>`, **off by default in 2.22.6**: a trial, set `outsideretry="true"` to use it; it is turned on in 2.22.7 once settled). When the way fails the rescuer
  goes out by another exit, at most twice, never the one that failed. With an enemy near it waits for the 2.22.5 water
  party and goes out with it, up to `coverwait` (60 s). Giving up always says why: 「我沒辦法把 X 帶回來（等不到掩護（Crawler
  12 公尺）），需要別人幫忙！」, once per wait: while the same monster stays, the next try waits quietly.
- **The missing life-saver is made in a crisis** (`<CareFixes craftincrisis>`). Only when a patient's life step waits for
  an item nobody aboard has and one fabricator batch makes it: one free bot (not on a life or ship task, a post or damage
  control), at a fabricator no player touched in 10 s, makes that one item: 「船上沒有[item]，[patient]等著用，我去做！」. A
  carer takes it out of the fabricator. Blood is never made this way.
- **The evacuation keeps its casualty** (`<CareFixes evaccarry>`). A bot dragging someone times its way out at drag speed,
  so it leaves earlier; if it can still drag the patient out of the room before the pressure clock, it does:
  「機艙快撐不住了，我帶著 Lindy 一起撤！」. A bot that only holds a patient while treating in place is not carrying anyone and
  runs as before.
- **Inside work you don't see:** the medical patches went from 24 to 15 with the same behaviour (98 → 89 on the server),
  the medicine list is cached for a game second, the medical report is built one affliction per step (no more hitch on a
  heavy casualty), the stretcher is part of the bed drag, and the Neurotrauma adapter's aliases and capabilities are read
  (same results with Neurotrauma today).

### Switches (defaults; false = 2.22.5)
- `<CareFixes careplan="true" explicitstakes="true" rescueboard="true" outsideretry="false" coverwait="60" evaccarry="true"
  craftincrisis="true">`. All apply at once.
- `outsideretry` and `coverwait` work only with `rescueboard` on; `craftincrisis` needs `rescueboard` too, and
  `craftincrisis="false"` also puts calm crafting back on the old pick.
- In the settings window `craftincrisis` is a feature on the Medical tab; the others are on the Advanced tab.

### What to watch in F3
- `[CWP 急救] <patient> … → 計畫：<steps>；<bot> 去` and, for a life at stake, the orange `<patient> 沒人治：<reason>（來源：…）`
  (non-life plans write it as detail).
- `[CWP 急救] <patient> 的延後治療：<then> → <bot> 去` and `… 的延後治療做完了：<then>`.
- `[CWP 出艙救援] <rescuer> 放棄救 <patient>：<why>` (each wait once), `換路`, `水中小隊 <guard> 已出發，一起出去`.
- `[CWP 醫藥] …：<bot> 做 1 批 <item>（擋住 <patient> 的救命治療；…）`, `<bot> 去<fabricator>取出 <item>` and the red
  `危機做藥不合規則` (must never appear).
- `[CWP 撤離] <bot>：拖著 <patient> …` and the red `放下 … 原本來得及（自檢 撤離 (a)）` (must never appear).
- Round lines: 醫療 (`病人 N、計畫 M、死信 d（最常見原因：…）｜做藥（危機中）k｜延後治療 x（完成 y）｜選藥快取命中 h%`),
  出艙救援 (`N 次，帶回 a、換路 r、等掩護 w、放棄 g；沉默放棄 0`), and 撤離 adds `帶著傷患撤 c、放下傷患 dp（來得及卻放下 0）`.
- RESULT adds `care_patients care_plans care_dead care_craft_crisis care_deferred care_memo_hit out_retry out_giveup
  out_silent evac_kept evac_dropped_intime`.
- `cwp_board check`: 醫藥 (a)-(j), 出艙救援 (a)-(c), 撤離 (a); each group prints only when something is wrong.

### Known issues and approximations
- Approximations (marked APPROX in code, listed in ARCHITECTURE): **A41** a trend-only death forecast is q 0.7; **A42** an
  acute NT sign with no forecast gets 60 s at q 0.5; **A43** skill as expected retries, P floored at 0.25; **A44** the
  plan's skill requirement is the strongest affliction's best remedy; **A45** a deferred treatment with no clock is Rest
  30 points in calm; **A46** the casualty incident's times; **A47** making the missing remedy is half of saving the life;
  **A48** drag speed from vanilla's drag clamp; **A49** a medical brief over several frames may mix two moments;
  **A50** `coverwait` 60 s; **A51** the treatment memo is up to one game second old; **A52** the rescue-gate cache;
  **A53**-**A57** the outside rescue's two legs, exit ranking, buddy-air clock, gear seconds and the ward round's
  preference as seconds; review: **A58** a plan's Held block is a rule, Unaware comes from the appraisal, and a held
  (stasis) or unknown patient has no plan; **A59** the Treat back-off's life floor opens one solve late; **A60** a crisis
  batch's take-out is offered until the batch time × 1.5 + 120 s; **A61** a follow-up is offered only while vanilla's
  rescue would take the patient (asked every 10 s); **A62** an outside rescue's quiet give-up lasts while its wait does not
  clear.
- Closed: **A28** (the medical look is cut one affliction a step) and **A38** (the BattleDoors report reads BattleDoors'
  own set). The 2.22.3 item "the evacuation drops the casualty" is fixed (`evaccarry`).
- Left for later, recorded in the roadmap: surgery's own surgeon pick (2.22.9); husk cures (not in the 2.22.6 list); the
  R23 legacy tags stay until the old paths go (2.22.9); the fracture, bleeding and organ tests read the adapters' aliases
  and the surgery and triage guards ask `Capabilities` (2.22.7; only the arrest test and the blood guards do now);
  `Modules.Patched` for patch-less owners and one binding record per old body (2.22.10); the blood objectives' merge
  (AIObjectiveDrawBlood modes, AIObjectiveBloodTest, AIObjectiveDose) was cut (first in the cut order).
- A diving-suit trip DivingGear starts itself (priority 59.6) can still take over a kept carry, as in 2.22.5.
- If one merged medical patch fails to bind (a vanilla rename), every old body on that method is off together (before:
  only that module's). The binding report counts 8 records under 「醫療補丁」 instead of 17 under their old modules.
- Not seen in game yet: the plans and their one reason with real casualties, the board's Treat picks under fire, the
  outside retries and cover, a crisis craft, a kept carry.
- Deviations from the spec, kept on purpose:
  - D-6.12: stock draws and typing are calm only; a dying patient's emergency draw keeps 2.22.5's gate (not while boarded)
    and, with `rescueboard` on, is also blocked in combat, flooding, abandon and while an enemy sub is about, but not by a
    dead letter (that very patient's dead letter would block the draw that ends it);
  - only Teamwork's medic resupply moved onto the board; take-over, supply, ammo, clear-path and battery errands keep
    their 2.22.5 path;
  - the Carry offer is still published by Teamwork's stretcher scan (its destination is Teamwork's) and only granted by
    the board;
  - the Carry appraisal times the walk to the patient; the drag is the stake's WorkCarry for every bot (A48);
  - a crisis craft takes over an unfinished normal crafting job (「危機做藥優先」), not counted as a failure;
  - the care plan's Held reason is a station rule and Unaware is read from the appraisal (A58); a stasis-held or unknown
    patient has no Treat offer and so no plan;
  - the outside reason's words for a rescue that is not the board's run come from that path (`OutsideRescue.Status`).

### For developers
- New: `CarePlan` (Medical/Plan: steps, reason, follow-ups, words, checks), `CareStakes`, `CareStep`/`CareBlock`,
  `Patients.Appraise` (Treat/Carry/SeekCare cells), `Casualty.Feed` (IncidentKind.Casualty), `RescueRunMachine` and
  `OutsideRescue.Board/Grant/Ends`, `BuddyAid.Board`, `Rounds.Board`, `Teamwork.Board`, `MedicalCrafting.Crisis/CrisisJob`,
  `BloodBank.Board`, `BloodTypes.Board`, `SuitRun.EvacCarry`, `RescuePatches`/`TreatPatches` (module 「醫療補丁」),
  `MemoSuitable`, `RescueGate.AllowsCached`, `MedicalKnowledge.ConceptSet/HasBloodTypes`, `FailMemory.LongestLeft`,
  `ShipMode.EnemyOpen`, `Leases.AllInto`.
- The merge rule: one CWP patch per vanilla method; each old body runs in its old order and only while its old module is
  on (`RescuePatches.OwnerOn`: `!Modules.Gated` for an owner without patches, `Modules.Patched` otherwise). 醫藥 (c)
  flags a foreign patch inside a merged priority span.
- The medical back-offs live in `FailMemory` with `rescueboard` on, each on its own sub-key of the patient's Treat key
  (1 the rescue gate's pause, 2 the failed fetch, 3 the Treat back-off), so the lease core never holds them.
- Ratchets (lowered only): R17 201, R29 173, R33 0 (new: untagged medical owner picks); R19 stays 12 (the memo's five
  methods are on the hot-path list).
- `inspect.ps1 compare`, server build, per merge: C0 → K2 244, K2 → K4 148, K4 → K3 333, K3 → K1 239 differences (C0 →
  integrated 955: gone 41, new 770, changed 144; every difference sits behind a new switch); integrated → review 124
  (gone 6, new 58, changed 60).
- REFERENCES R64-R79.

### Review fixes (same switches)
- **Care plan:** a player treated by another player (or a bot at his side without a lease yet) counts as a hand, so the
  plan, F3 and the casualty incident agree and nobody radios "nobody can reach you"; care.nobody speaks short localised
  words (new lines `care.why.*`) instead of the internal reason, is not said for an unknown patient or queued work, is
  said by a bot (never a player medic) and uses its minute only when said; the orange 沒人治 line is for life plans only
  and the round's 最常見原因 counts each kind once per plan; a Life plan's missing remedies are only those for its life
  afflictions, so a crisis craft can't make a cast while the patient dies of a tamponade; the reasons are cached (no
  strings built every second); the outside reason is built in the plan from the run's state.
- **Follow-ups:** offered only while some bot's vanilla rescue would take the patient; a visit is done only when its step
  is gone, and a visit that changed nothing is not repeated until the patient's afflictions change.
- **Treat back-off:** noted on its own sub-key, so the life floor sets it aside again for a dying patient whose only carer
  was just backed off (2.21.1's guarantee); the lease core no longer refuses that carer.
- **Blood:** the blood-type checks ask `NtBridge.Present || Capabilities.Has(BloodTypes)`, so a `cwp_board legacy` round
  or `<Integrations neurotrauma="false">` no longer turns transfusions off; the emergency draw is also barred while an
  enemy sub is about.
- **Outside rescue:** one hostile gap for waiting and going (no flip every second), the wait counts across returns so
  `coverwait` runs out, the cover line once per guard, and a covered rescuer is not aborted at 8 m; a threat abort no
  longer keeps the only suited rescuer off for 60 s; a lost grip at the airlock no longer ends the rescue as done while
  the patient lies in an unsettled room; the give-up names the rescuer who went out; the cover self-check (b) tests the
  water party, not a reason string; the wait line is said by the run's rescuer; runs are cancelled when the board's jobs
  go off; a lane-only wait gives up at `coverwait` like a hostile one, said once (recheck 2 below).
- **Buddy aid:** a helper pulled to other work keeps the door request (no false failure, no 30 s pause); "no gear aboard"
  is said only when no bot can bring the gear at all.
- **Crisis craft:** the take-out is offered from the started batch until it is collected; only a carer takes it out
  (so it ends up with someone who can treat); "under way" means a fabricator making it, not the normal job's retry
  table; the lease rule and the self-check read the same leases.
- **Evacuation carry:** kept only for a downed patient on a path out of the room, weighed for climbing and swimming;
  a bot treating in place is no carry.
- **Docs and settings:** `coverwait` has a description; outsideretry, coverwait and craftincrisis say they need
  `rescueboard`; the Cooldowns and FailMemory summaries name the medical back-offs; the BattleDoors report reads
  BattleDoors' own set (A38 retired).
- Not fixed, with the reason: the carry's margin against the room's clock stays 0 as the spec says (the evacuation already
  starts `evacmargin` early, and a margin on top would drop every carry at once).

### Second recheck (same switches)
- **Treat back-off and the life floor:** the floor opens from the previous solve's count however far apart the solves are
  (with `events` on they can be `solvemax` seconds apart), so the only carer of a dying patient is let through one solve
  after being backed off; the carer who holds the patient's Treat task is never backed off it, so the task is not dropped
  on the way when the floor closes again.
- **Outside rescue near a monster:** a granted rescuer of a patient bleeding out aborts on the same gap the run waits on
  (5 m, not 8 m), and after a threat abort the run waits until the monster is past 8 m, so a rescuer is no longer sent
  out, called back and sent out again every couple of seconds.
- **Outside rescue in a turret lane:** a wait caused only by a turret's lane gives up at `coverwait` too, with
  「等不到開火停下」, once; while the lane holds, the next tries wait and give up quietly. No more false 「等掩護 已 N 秒」
  self-check line.
- **Round line:** a quiet outside rescue that goes out after all is counted as a run (「n 次」 no longer less than the
  runs that ended).
- **Carry:** a carry the board granted but could not start (someone else picked the patient up, nowhere better to go) is
  released at once, so the plan and the casualty incident no longer show a carrier for a few seconds.
- **Notes:** the care-plan example uses a crew name.

### Third recheck (same switches)
- **Outside rescue near a monster:** a granted rescuer again aborts when a hostile comes within 8 m of the rescuer or the
  patient, whatever `hostilegap` is or whether the patient is bleeding out (recheck 2 had cut this to 5 m, and to nothing
  with `hostilegap` 0); the wait after the abort still keeps the run from being sent straight out again.
- **Outside rescue lines:** after a quiet give-up, a wait with a different cause (a monster instead of a turret lane, or
  another monster) is announced again and its give-up speaks. The give-up's reason on the radio is now a short phrase in
  the speech language (English, zh-TW, zh-CN); the detailed reason stays in the log.
- **Follow-up treatment line:** in English and Simplified Chinese the bot says "the treatment we put off earlier" instead
  of the Traditional Chinese step name from medical.xml.
- **Care plan reason:** the plan's block reason and the missing-medicine list read the last solve's tally however far apart
  solves run, so the F3 line no longer flips between "nobody has taken it" and "no medicine" in calm.
- **Carry:** once the stretcher could not be made three times in a round, carries go back to the old pick for the rest of
  the round instead of being granted and released every second.

### Fourth recheck (same switches)
- **Outside rescue near the airlock:** a rescuer let go because a monster came near *them* (not the patient) is no longer
  sent straight back out: the run keeps waiting while a hostile stays within 8 m of the place the rescuer was let go, so
  the wait builds up to `coverwait` and gives up with a line instead of looping grant, abort, grant.
- **Outside rescue wait:** the wait never holds for less than the 8 m abort distance, also for a patient bleeding out
  (bleeding still shortens the wait from `hostilegap` down to 8 m); the log no longer says "no enemy nearby" and then
  waits for one.
- **Outside rescue lines:** a quiet follow-up wait stays quiet while the monster it waited for is still near, whichever
  monster is nearest; it is announced again only when that monster is gone and another one holds the wait (two of one
  species count as two).
- **Care plan reason:** the plan no longer reads a tally left from the previous round.
- **Turning `rescueboard` on mid-round:** a Treat or Carry task the old path had marked "nobody can take it" is
  unblocked, so the board grants care and carries for that patient; `cwp_board check` 醫藥 (j) says so if one stays
  blocked.

### Fifth recheck (same switches)
- **Outside rescue near the airlock:** a wait held only by a monster at the place the last rescuer was let go (none near
  the patient) no longer raises the 出艙救援 (b) self-check or says "the water party hasn't gone" (the water party covers the
  patient, not the exit). The log, the give-up reason and the care plan say the distance is from that place
  (「…，在上次放手的地方」), not from the patient.
- **Outside rescue after a monster left:** the place the rescuer was let go is forgotten once no hostile is there or the
  wait clears, and it moves with the sub; a later monster near the old spot no longer sends a run back to waiting and
  makes it give up within seconds.
- **Ward round on the board:** when vanilla resets the medic's own jobs (after a failed job, or the last order dismissed),
  the round no longer ends as "the medic was called away" with a back-off on the medic; it closes and the
  next round may start at once with whoever is still due.

### Sixth recheck (same switches)
- **Outside rescue near the airlock:** a monster must be 11 m (not 8 m) from the patient or from the place the last
  rescuer was let go before the run goes out again, so a monster circling at 8 m no longer sends the rescuer out and back
  over and over; a quiet follow-up keeps that place while the monster is still there, even when another one is nearer
  the patient.
- **Outside rescue self-check:** a wait on a monster the water party never answers (a Swarmfeeder or other weak one, a
  boarder aboard, the Boarding kind or reinforce off) no longer turns 出艙救援 (b) red or says "the water party hasn't gone".
- **Outside rescue after an order is dismissed:** a rescuer whose jobs vanilla reset is no longer kept off that patient for
  a minute as if it had failed.

### Seventh recheck (same switches)
- **Outside rescue on the way back:** when the rescuer carrying the patient is downed or lets go with a monster near, no
  one else is sent out until the monster is 11 m from the patient and from where the rescuer was let go; before, a new
  rescuer was sent and called back every second. A run that runs out of time this way names the monster.
- **Ward round:** a medic knocked down during a round closes it as "called away: down", with the usual wait before the
  next round.

### Eighth recheck (same switches)
- **Outside rescue, rescuer downed by a monster:** when a rescuer on the way out is knocked down with a monster within
  11 m, the run waits for cover again and holds on where the rescuer fell; before, the next crewmate was sent out the
  same way at once. While nobody is carrying the patient back because of a monster, the status and the plan name it.
- **Outside rescue gave up on the way back for want of cover:** the follow-up run stays quiet while the same monster is
  there and remembers where the rescuer was let go, as after a give-up while waiting (no second wait and give-up line).

### Consolidation (same switches)
- **Outside rescue, one rule for every step:** a rescuer called off near a monster (by vanilla, an order or the danger
  watch, not only one knocked down) also makes the run wait for cover where it was let go, and no one is sent out in the
  second a monster comes back; a quiet follow-up ends when the patient gets up, is brought in or dies, so a later fall is
  said again.

## [2.22.5] - 2026-12-18

Back to readiness. A player surrounded outside, or anyone down out there, gets armed backup through the work board under
the boarding risk caps. Every breach, fire and enemy-sub fight ends with a recovery checklist that reopens the doors the
crew shut, walks the hit rooms again, stows the suits and puts the extinguishers back, and the crew says when it is back
to readiness. Clues are surveyed through the board, suits have a stow deadline, and the departure check names worn
engines, pumps and sonar. The 2.22.4 deferrals are in: the escort and reactor-warden mirrors and the unmasked roster bits.
D2 is still not met (no round of 2.22.2 or later has been played), so the old damage paths P1/P2 stay behind their
switches. **Players are counted but never assigned. Your orders always win.**

Every behaviour has its own switch (defaults below), and **`cwp_board legacy` still puts the whole round back to
2.20.7** (the line names the 2.22.5 switches too).

**Tested: static checks only, never run in game.** Four packages built in parallel, an integration, then one review round
on the whole (see "Review fixes"). check-all: four builds against game 1.15.40.0 and LuaCs 1.0.125 (server and client),
binding check (server: 274 types, 1468 members; client: 307 types, 1561 members; none missing), patches all found (98 on
the server, 99 on the client), structure of both builds, lint and its ratchets, CWP100-CWP103/CWP200, XML, the settings
key list and its labels (739 keys in three languages, no orphans), the digest self-test, the replay tool build, the
machine checker (`MACHINES specs=11 states=72 edges=223 problems=0`), the HarmonyX version, the A4, A8 and A10 greps
(`wraps=7/7`). `inspect.ps1 compare` was run on the server build against 2.22.4 (see "For developers").

### What you notice
- **Open-water backup through the board** (`<IncidentFixes waterparty waterrange>`). A player outside (open water, a
  wreck, a ruin), or anyone down outside, with hostiles within 30 m gets a Boarding offer from the board: monsters are
  weighed by vanilla's combat strength (a Crawler about one armed man, a Hammerhead about three), minus the armed crew
  out there with them (you count if you hold a weapon). Anyone down always gets one. The rescuer's own risk is capped
  as for boarding, so nobody is sent into a Moloch. When nobody can go, a bot tells you why:
  「[player]，船上派不出人去支援你（why），先往船上撤！」. While an enemy sub is firing nobody goes out and the swimmers
  are called in, except a guard already dragging a downed crewmate home. `<Escort keepaboard>` hands still stay aboard.
  The old reinforcement rule only shadows (「舊規則/工作板不同」).
- **Recovery checklists** (`<IncidentFixes recovery recoverydeadline>`). When a breach, fire or enemy-sub fight is
  contained and the ship is quiet (cruising, alert or docked), one list runs:
  - breach: reopen the doors the crew shut, walk the hit rooms again, stow suits; reports for welding fuel, oxygen
    tanks, batteries;
  - fire: reopen the fire doors, extinguishers back in their brackets, walk the rooms, stow suits;
  - enemy sub: reload, armour back, walk the hit rooms, stow suits; reports for breaches, pumps, the wounded and
    salvage (it replaces the after-battle 「[CWP 戰後]」 line).

  A new incident holds the list at once. When all is done F3 prints 「[CWP 收尾] 破洞 機艙 → 門 3/3、巡查 2/2、潛水衣
  5/5 → 完成（用時 N 秒）」 and a bot says 「機艙破洞收尾完成，回到備戰。」 (calm only). After `recoverydeadline` (600 s)
  the list is overdue but still worked; 600 s later it is given up with a red line naming the item that kept it.
  Recovery creates no work of its own except the door restore: a pending item raises the existing jobs of its kind.
- **Doors reopened** (`<IncidentFixes recoverydoors>`). Only doors the crew shut (flood, fire, pressure-door board
  closes), when both sides are below 5 % water with no fire, no rule wants them shut, they are not sea doors, airlocks or
  wet rooms, and no player worked them since the shut or stands near. The bot says 「[room]那邊乾了，我去把[door]打開。」,
  or for a fire door 「[room]的火滅了，我去把[door]打開。」.
- **Clues surveyed through the board** (`<IncidentFixes survey cluehorizon>`). Smoke, knocks and blasts are kept 600 s
  (was 120 s) and are board jobs; Rest work, except a knock or blast next to an open breach (likely a second hole). After
  an incident the upkeep round walks the hit rooms first.
- **Suit stow deadline** (`<ShipFixes suitdeadline suitminutes>`). Suits worn for an incident are stowed within 5 minutes
  of the ship going quiet; past that the nearest cabinet with room is used. Your suit is never touched.
- **Departure devices** (`<ShipFixes readydevices>`). The departure check names engines, ballast pumps and sonar below
  the overhaul line (95 %), and a bot says it once per docking.
- **Mirrors** (`<MachineFixes mirrors>`): the escort objective's phases and the reactor warden's states are tracked as
  read-only machines; an illegal move is a problem line.

### Switches (defaults; false = 2.22.4)
- `<IncidentFixes waterparty="true" waterrange="30" recovery="true" recoverydeadline="600" recoverydoors="true"
  survey="true" cluehorizon="600">`; `recoverydeadline` and `cluehorizon` apply at the next round.
- `<ShipFixes suitdeadline="true" suitminutes="5" readydevices="true">`.
- `<MachineFixes mirrors="true">` now has an effect.
- The wraps have no switch (behaviour-equal by design).

### What to watch in F3
- `[CWP 登艦] <name> 在水中（敵人：…，q …）→ <bot> 跟出去（自身風險 …，上限 …）` and `… 派不出人：<why>`.
- `[CWP 收尾] <incident>：等事故穩定 → 收尾中（清單：…）`, `→ 完成（用時 N 秒）`, red `逾時放棄：<item>（why）`;
  detail `重開 <door>（<bot>）`.
- `[CWP 查看] 線索 <clue>@<room> → 派 <bot> 查看` / `… 過期（N 秒沒人去看：why）`.
- `[CWP 潛水衣] 平息 5 分鐘：還有 n 件沒收 → 改放最近的櫃子`.
- `[CWP 狀態] 鏡像不合法的轉移` (must never appear).
- Round lines: 開放水域 (calls, answered, dead letters and the commonest reason, disagreements with the old rule, own sends
  of the old rule: 0), 收尾 (incidents, done, given up, open, the item most often stuck, doors reopened, skipped as
  player-touched), 查看 (clues, looked at, expired, rooms walked first), and 狀態機 adds 「鏡像 不合法轉移 m、同時超過觀察時限最多 h」.
- RESULT adds `water_cover water_nobody water_diff recov_done recov_overdue recov_doors clue_expired mirror_illegal
  mirror_late`.
- `cwp_board check` has three new groups: 開放水域, 收尾, 查看; 狀態機 gains the mirrors line (specs 11/11).

### Known issues and approximations
- Approximations (marked APPROX in code, listed in ARCHITECTURE): **A29** a threat within `waterrange` counts as known;
  **A30** the swim out is a straight line; **A31** an armed human outside weighs 0.3, danger 0.05; **A32** the Ship-layer
  survey stake; **A33** batteries reported below 50 %; **A34** monsters by vanilla's CombatStrength; **A35** the
  stay-inside line counted once; **A36** only crew outside offsets a charge's threats; **A37** a breach or fire that
  vanishes straight from an open state also gets a list; **A38** the enemy-vessel door report counts shut doors that
  DoorControl's log lacks; **A39** (review) the spare hands `keepaboard` leaves are ranked before the solve; **A40**
  (review) a bracket whose extinguisher a player keeps counts as returned.
- Not done, recorded in the roadmap: the `BattleDoors.KeptShut` accessor (A38, 2.22.6); keepaboard as a budget inside the
  board (A39, 2.22.9); `water.why.*` line ids and moving `Recovery.Tick` into `App/Wiring.cs` (2.22.10). An IL compare
  cannot switch the new switches off, so A1's "all new switches off" proof is left to `cwp_board legacy` in play.
- Welding fuel, batteries and a reactor left on manual are reported only (nobody refills fuel until 2.22.7; the reactor's
  single owner comes in 2.22.8).
- Not seen in game yet: the water offers with real monsters and players, the checklists after a real breach and fire,
  the door restore with players around, the suit deadline on modded suits, the cost of the new phase-4 and phase-6 work.
- Deviations from the spec, kept on purpose:
  - a relapse reopens the Done gate items of a live list (Survey, Suits, Extinguishers) instead of keeping them sticky
    (review recovery-3), so a second fire is checked again;
  - survey: Ship layer only for a knock or blast by an open breach (the zh-TW summary's reading; §3.4 also allowed any
    knock) (review survey-3);
  - the clue runs live in `Investigation.Board`, not `Awareness.Clues` (Awareness is Crew and may not hold a Board
    tracker); a changed `cluehorizon` rebuilds the tracker and carries each run's state;
  - `StowDeadline` covers every suit a bot wears that recovery waits for, not only those donned since Detected; "re-offer
    the stow to another bot" is impossible for a worn suit;
  - the domains' Recover cells count open lists; self-check 查看 (a) accepts a Rest survey that is only on the board;
    the readiness device line is a checklist problem with the prefix 「整修：」 and is said once per docking;
  - `DoorControl.Release` keeps the shut record, marked Released, until the door is seen open (a failed press keeps the
    door known to the checklist);
  - `CwpRetreat`/`CwpGoHold` have no `Reset` override (a base reset would start the walk one frame sooner);
    `CwpRetreat.CloseEnough` defaults to vanilla's 0 (LeaveHazard keeps 40); EscortMirror starts in Prepare, the
    objective's first phase; WardenMirror's Near is its Ground state;
  - the old reinforcement loop is skipped only while `Boarding.Water.Live` holds (waterparty, boarding, the board on
    for Boarding, the server); with boarding off the old trigger still sends.

### For developers
- New: `Boarding.Water` (the second Boarding publisher, `Boarding.WaterWay`, `WaterLines`), `HazardMap.HostileOutside`;
  `RecoveryMachine`, `RecoveryBook` (lists, lines), `Recovery` (items, probes, doors, power, lines); `ClueMachine` and
  `Investigation.Board`; `DivingGear.StowDeadline/WornSince`; `Readiness.Devices`; `Mirrors`, `EscortMirror`,
  `WardenMirror`; `MemberBits` in `MemberRow`; `CwpRetreat`, `CwpGoHold`; `Upkeep.InsertFirst/Visited/Surveyable`.
- check-all enforces the wraps (`$WrapsEnforced`, A4 `wraps=7/7`). `tools/hotpaths.txt` adds the water tick, the
  recovery tick, the shadow, the old reinforcement loop, the survey publisher and the door-restore publisher; R19 stays 12.
- `inspect.ps1 compare`, server build, a815f0f (2.22.4) → this release: `differences=987 (gone 6, new 858, shape 14,
  changed 109)`. Gone: the old `AIObjectiveCloseDoor` ctor (an `open` parameter), `BotStates.Read(bot)` (now reads the
  row), `DivingGear.StowFailed`, `Escort.Parties()` (now the shadow's), `Extinguishers.PickBot`, the old `MemberRow`
  ctor (the bits). Shape: the seven wrapped objectives and the two bases, `AIObjectiveFuelWatch.State` (the mirror hook).
  Changed by package: open water (Boarding 11, Escort 4, HazardMap 2), recovery and doors (DoorControl 6,
  AIObjectiveCloseDoor 4, Extinguishers 4, DivingGear 2, Doorways 1), survey (Investigation 5, Awareness 4), wraps and
  mirrors (the seven objectives, AIObjectiveEscort, AIObjectiveFuelWatch, BotStates), wiring (BoardKinds, ModuleList,
  MachineCatalog, Fixes, LogAreas, the domains, DevTest). C0 → integrated and K3 → integrated compares are in the merge
  commit ead1777; none of their differences touch the wrapped classes.
- REFERENCES R48-R63 (vanilla's target filter and danger scale, recovery practice, `FindSuitableContainer`, the ballast
  pump test, `AIObjective`/`AIObjectiveGoTo`, wet rooms and the respawn shuttle).

### Review fixes (same switches)
- **Open water:**
  - a guard already outside dragging his downed charge home is no longer released when an enemy sub opens fire, and
    StayInside exempts that rescue (it was a 2.22.4 rescue); new sorties stay barred;
  - `keepaboard`'s spare hands go first to places some bot can take (then each charge's first hand, then the higher
    threat), so a charge in a blocked turret lane or next to a Moloch no longer takes the only hand from a reachable one;
  - the outside hostile term ignores hostiles inside enemy-vessel rooms (the room term already counts them), so the
    enemy-sub boarding risk is as in 2.22.4;
  - in the 10 s hold after the need lapsed, the unheld places are withdrawn (「不需要再派人」);
  - the gunner's lane is read (and asked) only while a new sortie is wanted;
  - the shadow compares with any board answer, the vessel publisher's too (`water_diff` no longer counts boarding fights);
  - players in the respawn shuttle are not water charges.
- **Recovery:**
  - a list arms only on a fresh containment, so a completed or given-up list no longer re-arms every few seconds while
    its incident stays Closed (an enemy sub drifting nearby gave about 60 completions in 10 minutes);
  - the survey keeps asking the upkeep round every 15 s while the item is pending (one accepted ask was dropped after
    60 s); a room the round can never walk (a wet room such as a ballast tank or airlock, or no waypoint) is waived
    「巡查到不了的房間」 instead of stalling the list;
  - time held by a fight is banked across holds, so the deadline is not reset, and Overdue counts once per list;
  - a relapse reopens the Done gates (see "Deviations");
  - the stow deadline is renewed on every probe, so suits donned for a second incident get one;
  - the extinguisher item counts a bracket whose extinguisher a player keeps as returned, and is waived when the
    extinguisher keeper is off;
  - a door counts as restored only when the bot's own press opened it (a door you opened is not counted, and the
    self-check no longer flags it), with the player's last touch measured at the press;
  - the door line names the right room: the burned room for a fire door (new line `recovery.door.fire`), the wetter side
    for a pressure door;
  - each door's restore job is built once and refreshed (no allocations every second), under the new perf slot 「收尾工作」
    with the clue surveys, and on the hot-path list.
  - recheck 2: a list resumed after a hold no longer shows a false red "I2 收尾" line (the banked time never puts a run
    past its own timeout); the survey re-asks only for rooms a free walker can enter now, so a still-flooded neighbour no
    longer starts one early upkeep round after another, and it asks again after a hold; a room surveyed twice in a round
    is named in the journal both times; an incident contained again while its last list was still showing 完成 gets a new
    list; the Reload gate is waived 「n 座沒有可換的滿箱」 when the loaders left have no full spare (no more give-up after a
    fight that used the spares); the Suits gate no longer waits for a suit the crew keeps on on purpose (a wounded,
    off-duty, unconscious or low-oxygen bot, or a station suit with no way back); the extinguisher refill during recovery
    ranks one priority step above its setting instead of adding board points (it no longer pulls bots off repairs).
  - recheck 3: the Reload gate is waived for a shortage only after 4 minutes with no loader servable and the ammo keeper
    idle (a box being made, a top-up or a merge under way keeps it open), so 「收尾完成，回到備戰」 no longer comes while the
    keeper is still refilling; that waive is checked again when the enemy comes back or the next fight's list starts; an
    early upkeep round for the asked rooms goes to a walker that can enter them (not one kept out by its own hazards).
  - recheck 4: only keeper work for a kind with a needy loader (making, topping up, merging or collecting its boxes) keeps
    the Reload gate waiting, so recycling another kind's spent boxes no longer sends the list overdue; the wait is at most
    half of recoverydeadline, and an unchanged shortage asked again after a hold is waived at once; the Reload, Armour
    and Suits gates are checked again after a hold and when another incident's list takes them, so 「回到備戰」 is not
    said with loaders emptied by a later fight. Open water: a player on an enemy vessel whose incident the vessel
    publisher does not cover yet (detected, unstaffed, assigned with silent turrets, or enemyvessel off) gets the 2.22.4
    reinforcements again (counted 「敵船空檔舊規則派」 on the open-water round line); a water holder in a wreck, ruin or
    outpost room is read with its own suit and tank for that room, so a lethal room there triggers the risk abort.
  - recheck 5: a player down on an enemy vessel whose extraction is offered (held back while the vessel fires) gets no
    extra old-rule guards sent past that hold; reinforcements sent in the enemy-vessel gap and the open-water hands no
    longer count each other's departing bots as still aboard, so keepaboard holds; a shortage waive of the Reload gate is
    forgotten once the loaders change (refilled in the calm), so a later fight's empty loaders get the full wait again;
    a clue survey nobody can take is said once and is no longer a crisis (radio chatter, enemy-vessel recovery unaffected).
- **Wraps and mirrors:** `CwpGoHold.GoToward` passes the completion handler as given: StandBy and EscortReach drop the
  go-to as before, TestGo keeps its repeating go-to (a repeating go-to does complete through `IsDoneFollowing`; R62 and
  VANILLA-NOTES corrected). The mirrors' illegal writes and the most runs past their horizon are on the 狀態機 round line
  and RESULT.
- **Settings text:** the recoverydeadline note and a new description say overdue at the deadline, given up 600 s later,
  applies at the next round; waterparty's description says it needs boarding and the board's Boarding kind.
- **Docs:** version 2.22.5; ARCHITECTURE (the open-water publisher in the broker section, a section on open water,
  recovery and the mirrors, eleven machine specs, A39-A40); the design doc's 善後 column, 2.22.5 row and D-5.6/D-5.7;
  TESTING's 2.22.5 lines; VANILLA-NOTES; REFERENCES R62 corrected and R63; the package notes (NOTES-K1..K4) folded into
  the docs and removed.

## [2.22.4] - 2026-12-18

The machines go live. The whole ship has one state (L0), every bot has a state (L3, only ever stricter than before),
every lease write is checked against its table (L2), and breaches and fires become tracked incidents like the enemy
sub. CWP's per-second work is spread over the server's frames by a frame driver with a 6 ms frame cap. 2.17.1's
base-first damage-control path (P0) is deleted; the two later old paths (P1, P2) stay behind their switches and are
counted, because D2 is not met yet (no round of 2.22.2 or later has been played). **Players are counted but never
assigned. Your orders always win**: a bot on your order only asks.

Every behaviour has its own switch (defaults below), and **`cwp_board legacy` still puts the whole round back to
2.20.7** (the line now names the 2.22.4 switches too).

**Tested: static checks only, never run in game.** Four packages built in parallel, an integration, then two review
rounds on the whole (see "Review fixes"). check-all: four builds against game 1.15.40.0 and LuaCs 1.0.125 (server and
client), binding check (server: 274 types, 1465 members; client: 307 types, 1558 members; none missing), patches all
found (98 on the server, 99 on the client), structure of both builds, lint and its ratchets, CWP100-CWP103/CWP200, XML,
the settings key list and its labels (729 keys in three languages, no orphans), the digest self-test, the replay tool
build, the machine checker (`MACHINES specs=7 states=50 edges=152 problems=0`), the HarmonyX version, the A8 and A10
greps. `inspect.ps1 compare` was run on the server build (see "For developers").

### What you notice
- **One state for the whole ship** (`<MachineFixes shipmode>`): docked, cruising, alert, combat, flooding, abandon.
  It answers three questions that used to read separate flags: is the radio in crisis mode (D7: small talk stops, caps
  apply), may the after-battle restock and medicine crafting start, and may the station borrow hands. A fire counts only
  on the sub, a breach only when nobody declared a reason to leave it (a ballast leak "只影響浮力", one left to vanilla,
  no welding fuel), so docking with a small ballast leak or a fire in a station room no longer stops station work. The
  mode steps down only after 5 s of quiet. The old flags are still computed and compared: 「與舊旗標不一致」 counts the
  real differences from 2.22.3.
- **A state for every bot** (`<MachineFixes botmachine leasemachine>`): free, working, on a player's order, reflex,
  off duty, at the outpost, outside, down. The board asks it before choosing someone, and it can only say "not now"
  where the old checks said "free" (a bot just back from your order, a reflex or getting up waits 2-10 s). A looser
  answer is a red line and must never appear.
- **The order ask** (`<MachineFixes orderask>`): when a Life or ship job is about to go unstaffed and the only bot who
  could take it is on your order, it asks you once: 「[player]，[room]的[what]需要人，只有我走得開，但我還在照你的命令做。要我去嗎？」.
  It never leaves the order on its own. It is counted only when it was really said.
- **Breach and fire incidents** (`<IncidentFixes breach fire>`): each breached room and each fire is one incident:
  detected, nobody on it (with the owner's reason), assigned, working, contained, recovered, closed. When nobody at all
  can go, the nearest bot that knows says so on the radio: 「[room]破了洞，現在沒人能去補（why）！」 / 「[room]著火了，現在沒人能去滅（why）！」;
  until that line is really said, the board's 「沒人走得開，誰能去？」 is said as before. One nobody was sent to and no
  reason given, while someone could really go, is a red 「沒人派也沒說原因（有空：…）」 line. The welding-fuel stock now
  drains per welder working (A25).
- **Gun and helm posts in combat** (`<BoardFixes poststakes>`): in Combat mode the posts carry a ship stake and a clock
  (the lead threat's arrival, else 60 s), so a free gunner is not taken for a chore.
- **The frame driver** (`<RuntimeFixes slicer framecap slicedms phasebudget>`): instead of one burst a second, the work
  runs as 8 phases, one per server tick (item snapshot, situation, damage assessment, fire and dispatch, the ship's
  domains and incidents, the board's roster, its solve, the monitors), each with a budget, and the big scans (items,
  empties, the departure check, the medical report) run a step at a time in what is left of each frame, never past 6 ms.
  A phase over budget three seconds running prints an orange 「[CWP 效能] 相位「…」連續 3 秒超過預算」. Off: the 2.22.3
  chain.
- **A leak given up twice** (`<DamageFixes leakmemory>`): the bot leaves it to others for 180 s, kept in the board's
  failure memory, so its seal jobs wait too. Off: 2.22.3's own table.
- **`<Dispatch enabled>` is retired** with P0: a file that still sets it prints once 「設定 Dispatch.enabled 已退休（2.17.1 據點路徑已刪除，可以從設定檔刪掉）」.

### Why P0 was deleted, and what is kept
- P0 was 2.17.1's base-first "據點" order, used only with `<Dispatch enabled="false">`. All three of your round logs
  (p1217, p1217b, p1217c) print 94 / 125 / 139 「[CWP 損管] 指派：」 lines, which only the enabled branch prints, and no
  settings file overrode it, so P0 never ran in a played round. Deleted (D1); its symbols are ratchet R31 = 0.
- P1 (`<ActuatorFixes damage="false">`: Dispatch.Rank's raises, A3's forced repair, the A5/A6 weights, the A2 dispatch
  half) and P2 (`<BoardFixes damageboard="false">`: Dispatch gives jobs itself) are kept. The round line
  「損管舊路徑：P1 Rank 抬升 a 秒、A3 強修 b 秒、A5/A6 權重 c 秒、A2 派工 d 秒（A2 封洞安全 e 秒，仍在用）、P2 Dispatch 自己派 f 次、執行器退回 g 次｜工作板授予 h 次、P3 共用 i 秒」
  and `oldpath=a/…/i` on RESULT count them. The same decision points also run on the default path; there they count as
  "P3 共用", not as P1. With the defaults, a-d and f should be 0. D2 (deleting P1/P2) is decided in 2.22.9 from these
  numbers.

### Switches (defaults; false = 2.22.3)
- `<MachineFixes shipmode="true" botmachine="true" leasemachine="true" orderask="true" mirrors="true">`; `mirrors` has
  no effect in 2.22.4 (the escort/warden mirrors were not built; labelled so in the window).
- `<IncidentFixes breach="true" fire="true">`.
- `<BoardFixes poststakes="true">`.
- `<RuntimeFixes slicer="true" framecap="6" slicedms="1" phasebudget="2" patchclock="false">`; `patchclock` (a
  diagnostic) takes effect at the next round, and the window says so.
- `<DamageFixes leakmemory="true">` (new in the review).
- Retired: `<Dispatch enabled>`.

### What to watch in F3
- `[CWP 船況] 船況：<from> → <to>（why）`; the detail line 「與舊旗標不一致」.
- `[CWP 事故] 破洞 <room>：開始 發現`, `→ 沒人管（why）`, `→ 控制住`: key lines, at most 3 per incident; the other
  changes are Board detail (`cwp_log board detail`). A red 「沒人派也沒說原因」 is a bug: send it.
- Orange `[CWP 效能] 相位「…」連續 3 秒超過預算` (I8); `[CWP 名冊] 狀態機比舊判斷鬆` (must never appear);
  `[CWP 狀態] 不變式：…` (a transition that broke its invariant).
- Round lines: 效能 (worst frame, frames over 8 ms, slowest phase, 退回舊路, 過期), 船況 (seconds per mode, changes,
  disagreements), 名冊 (dwell blocks, disagreements, 比舊的鬆 0, 照命令時問玩家 n), 狀態機 (specs 7/7, violations,
  illegal lease writes, unreported), 事故 (breaches, fires, unstaffed with no reason 0), 損管舊路徑.
- RESULT adds `frame_max frame_slow phase_max lazy board_avg board_max depart_max l3_looser mach_bad mach_inv lease_bad
  ship_diff inc_breach inc_fire inc_unexplained oldpath`; the 2.22.2 field `phase_max` is now `world_max`.
- `cwp_board check` has four new groups: 效能, 狀態機, 事故, 損管舊路徑.

### Known issues and approximations
- Approximations (marked APPROX in code, listed in ARCHITECTURE): **A20** the ship mode's 5 s settle and its ceilings;
  **A21** the bot machine's dwells; **A22** the incidents' horizons, recovery thresholds and the 300 px outside welder;
  **A23** the post stakes (0.15 / 0.2 of the people aboard, 60 s clock); **A24** sampled patches left out of the frame
  mark; **A25** 0.5 welding-fuel points a second per welder; **A26** the item snapshot about 1 s old plus its walk, at
  most 10 s; **A27** the four rotated monitors run every 4 s each under the frame driver; **A28** one spread-job step is not cut (one Neurotrauma
  patient of the medical look can take a few ms past the frame cap).
- Only five timers use `Cadence.Due` and its deterministic offset (Armory, Husks, the deaths watch, Gunnery,
  CombatGear); the 127 raw module timers still fire unstaggered. They move in 2.22.10.
- The bot machine reads its signals again instead of from the roster's rows: the rows merge down with unfit and an order
  with a reflex, which the machine needs apart. The cost is on the 效能 line (phase 工作板：名冊); storing the unmasked
  bits in the row is planned for 2.22.5.
- The escort and reactor-warden mirrors (cut item 1) were not built; planned for 2.22.5.
- Not seen in game yet: the phases' real cost with 15 bots and 78 mods, the ship mode on modded subs, the incident lines
  in a large breach, the order ask's wording, the post stakes in a pirate fight.
- Deviations from the spec, kept on purpose: the bot machine has five extra edges (Outside/AtOutpost to Reflex, Down,
  OffDuty) that rule 7 needs; the order-ask wording uses nouns ("[room]的[what]需要人"); the Combat self-check accepts an
  enemy vessel in Assigned/Working as engaged.

### For developers
- New: `Domain/Machines` state kinds (Timed, Watched, Held, Ground, Terminal) and `MachineCatalog` with the static
  checker (`MACHINES` in check-all, `inspect.ps1 machines`); `Tracked.Check` transition-time invariants; `ShipMode`,
  `ShipSignalSource`, `BotStates`, the lease mirror; `IncidentKind.Breach/Fire` with `Breach.Feed`, `Fire.Feed`,
  `HazardIncidents`; `FrameDriver`, `Phases`, `Spread`, `Cadence.Due`; `OldPathMeter`.
- check-all gained the machine checker and the A10 doc grep (ARCHITECTURE in both languages and the design doc must name
  ShipMode, BotStates, the breach and fire incidents, FrameDriver and the phases).
- Ratchets: R17 202 (from 204), R20 127, R22 424, R29 177 (recorded), R30 0, R31 0.
- `inspect.ps1 compare`, server build: 4ac993e (2.22.3) → the merge ebd465c: 175 changed, 17 gone, 888 new, 2 shape, all
  in the classes the four packages own (the new machines, incidents, frame driver and meter; Dispatch, DamageControl,
  ItemScan, Gunnery, Empties, Departure for the deletion and the slicing). ebd465c → this release: 65 changed, 11 gone,
  61 new, 2 shape, each one a review fix below.
- REFERENCES R36-R47 (LuaCs think, the server loop, Nystrom's game loop, Jenkins `H`, `Structure.SetDamage`, the welding
  fuel, `SubmarineInfo.IsOutpost`, Harel statecharts, hysteresis, fire-service incident phases, `SortTimer`).

### Review fixes (same switches)
- **Radio and shadow comparison:** `IncidentBook.Calm()` is back to 2.22.3's meaning (enemy vessel and dead letter), so
  shipmode=false gives the 2.22.3 radio and 「與舊旗標不一致」 compares against the real 2.22.3 flags.
- **Station hands and after-battle quiet:** only sub fires and breaches with no declared reason make the sub "need
  hands" or break the after-battle quiet; DamageControl.Breaches alone no longer does.
- **I1 and the free list:** a bot holding a Ship-class lease or higher is not "free" for another breach or fire, and the
  owners' own eligibility is used (`Dispatch.CanSealFor`: the profile's fixleaks, a welding tool, the urgent-care medic,
  failure memory, the seal offer's own block; `FireFighting.CanJoin`: held back, knows the fire, may fight, wounded,
  profile). A complete fire team busy in another room is a declared reason (「滅火隊滿了，先打別的房間」), and a parked
  seal or fire lease is one too (「… 的補洞工作暫停中」).
- **I2:** a breach or fire run with a declared reason is not raised past its horizon. The I2 check 「逾時未報」 allows
  for the monitor's own cadence.
- **The radio line:** the board's 「沒人走得開」 is muted only after the incident's own line was really said; a line the
  crisis caps dropped is tried again. The order ask is marked and counted only when it was said.
- **Breach states:** a welder moving from one gap to the next in the same room keeps the incident Working (2 s grace),
  no more Unstaffed blips. A fire-team member spraying from the next room counts as on site.
- **The live check** skips a hull whose run was just retired and judges a lease against the feed's last read.
- **Regression counter** 「破洞沒人管先修裝置」 counts only breaches with no declared reason.
- **Performance:** the item snapshot is swapped in as soon as its walk ends (at most about 1 s old again); the medic's
  device batch counts live, so a device just made is no longer judged cancelled and made twice. The shelf survey yields
  every 16 shelves. The weld-tool check reads the snapshot's tag list instead of every item. Under the frame driver the
  monitors run crew, clocks, losses and close combat every second and the other four in rotation, and a deferred phase 7
  still runs the every-second four. A spread pass left half done over 0.5 s (slicer or driver off) is dropped, never
  finished with old reads.
- **Logs:** breach and fire key lines only for begin, →Unstaffed and →Contained (at most 3 per run); the damage-control
  line no longer prints 據點/下一圈.
- **Settings:** `patchclock` applies from the next round (window and labels); `mirrors` labelled "not used in 2.22.4";
  the new `<DamageFixes leakmemory>` switch (the leak give-up hold in the failure memory, allocation free); the retired
  `<Dispatch enabled>` warning uses the spec's text; `cwp_board legacy` names the 2.22.4 switches.
- **Old-path meter:** P1 counts only while the actuator is not running; the shared use is "P3 共用"; the A2 dispatch half
  is labelled P1.
- **Docs:** version 2.22.4; ARCHITECTURE's "While playing" with the frame driver and a section on state machines,
  incidents, the frame driver and the old damage paths; D11 narrowed to the five `Cadence.Due` sites; the design doc's
  2.22.4 status, state kinds, D10/D11; TESTING's 2.22.4 lines; VANILLA-NOTES; REFERENCES R45-R47; the package notes
  (NOTES-K1..K4) folded into the docs and removed.

### Second recheck (same switches)
- **One radio line per breach or fire:** once the board's 「…沒人走得開，誰能去？」 is said for a breach or fire nobody is
  on, the incident's own 「…現在沒人能去補／滅」 is not said after it (and the other way round). F3: 「工作板那句已說」.
- **A room left with no fire-team member** while another room has more than its share is no longer excused as
  「滅火隊滿了，先打別的房間」: its line and the I2 check report it again.
- **The order ask:** a question your teammate's bot could not say (you were busy, or the crisis cap) moves on to the next
  ordered bot the next minute, instead of the same bot trying again.
- **slicer=false and `cwp_board legacy`** run every outcome monitor every second, exactly as 2.22.3. With the frame
  driver, close combat is looked at every second too (its checks need it); the other four rotate.
- **Enemy vessel incident:** Assigned, Contained and Recovered are Watched 600/900/900 s again, as the spec says (an
  enemy that lingers past that prints the I2 line); D10's held states stay a player's order, downed and docked.
- **Second gunner:** in combat only the manned gun carries the ship stake; the second gunner stays a standby hand.

### Third recheck (same switches)
- **Breach and fire radio line comes first:** 「…現在沒人能去補／滅（why）」 is said as soon as nobody is free, before the
  board's 「…沒人走得開，誰能去？」, so you hear the reason (a fire with people near keeps its life-stake priority). The
  board's line only stands in when the incident's line could not be said. Each spell with nobody on it gets one line: a
  fire-team member downed later is reported again instead of going silent.
- **Robustness:** one incident feed that fails no longer stops the others, the ship mode or (with the slicer off) the
  board's decisions that second; the failing feed is named in the `[CWP 例外]` line.
- **Performance:** the fire team's "why nobody" reads no longer allocate every second.

## [2.22.3] - 2026-12-18

An in-game settings window, pressure evacuation that starts before a room turns deadly, closing the doors of a
flooding compartment to keep the dry rooms dry, and a cause for every important device that runs out of power. The
window is CWP's first client-side code; it lives only in the game client's build, so a dedicated server and a client
without CWP never see it. Evacuation and the door closing are offers and leases on the work board (Life and Ship
layers, priced in lives, every life equal, never a second casualty). **Players are counted but never assigned, never
shut in and never pushed by a door. Your orders always win.** The power diagnosis only names the cause; it changes
nothing.

Every behaviour has its own switch (defaults below), and **`cwp_board legacy` still puts the whole round back to
2.20.7** (the settings window, mod safety and the `ModConfigs` settings stay on).

**Tested: static checks only, never run in game.** Four packages built in parallel, an integration, then one review
round on the whole (see "Review fixes"). check-all: four builds against game 1.15.40.0 and LuaCs 1.0.125 (server and
client), binding check (server: 273 types, 1462 members; client: 306 types, 1555 members; none missing), patches all found
(98 on the server, 99 on the client: the pause-menu button is client only), structure of both builds, lint,
CWP100/CWP102/CWP200, XML, the settings key list and its labels (716 keys in three languages, no orphans), the digest
self-test, the replay tool build, the HarmonyX version check.

### What you notice
- **A settings window** (`<RuntimeFixes settingsmenu>`): press ESC; the pause menu has a **CWP 設定** (CWP Settings) button right after
  vanilla's Settings. Nine tabs (Overview, Board, Damage, Medical, Combat, Logistics, Comms, Compatibility, Advanced) and
  a search over every tab; each row shows its label in your game language (Traditional Chinese, Simplified Chinese or
  English), its range and its shipped value in the tooltip, when a change takes effect (now, next round, next launch)
  and a reset button. Changes wait in a list (green: changed, orange: back to the shipped value) until **套用** (Apply);
  **放棄修改** (Discard changes) drops them, closing the window drops them too. **全部重設** puts every setting back to its shipped value (the
  current file is kept as `settings.prev.xml`, unless it is an unchanged preset: then the earlier backup stays). Lists such as Profile, Job and Character are still edited in
  `settings.xml`.
- **Three presets** on the Overview tab and with `cwp_config preset`:
  - **原版** (vanilla): from the next round CWP's behaviour patches are off and the bots are vanilla bots. What stays:
    the settings window (to turn CWP back on), CWP's repairs of other mods' item definitions (相容修正), and the adapters
    for other mods, which stay bound but idle until a restart.
  - **平衡** (balanced): CWP's shipped values.
  - **全自動** (autonomy): balanced plus salvage of the cleared enemy sub (`<IncidentFixes salvage>`) and changing into
    combat gear at the monster alarm (`<GearFixes alarm>`).
  - Applying a preset keeps your previous file as `settings.prev.xml` (**上一份** / `cwp_config preset prev` swaps it
    back). The backup is not overwritten when the file didn't change or was an untouched preset, so applying the same
    preset twice never loses your own settings. The window shows the preset in force, with （已修改） when you changed
    something since.
- **Who can change settings in multiplayer:** only the host (the owner of a listen server, or the single player). Every
  other client sees the same window read-only, with the server's values. A dedicated server has no owner: its window is
  read-only for everyone; change it with `cwp_config` on the server console or in its `settings.xml`. Clients without CWP
  are never sent anything. A write that crossed another one is refused ("Settings were just changed by someone else and
  reloaded; apply again"). Every write is one `[CWP 設定]` line naming who changed what.
- **The master switch** (root `enabled`, the Overview's first row): off takes every CWP behaviour patch off at the next
  round start and takes CWP's objectives off the bots; chat requests are ignored while it is off. Turning it back on
  also takes effect at the next round start.
- **Evacuation before the room turns deadly** (`<ShipFixes evacuate evacmargin>`): a bot without a diving suit leaves a
  room when the crew-known time until lethal pressure is less than its walk out plus `evacmargin` (15) seconds. It is
  Life work: other work is put down (「[room]大約 N 秒後水壓致命，我先撤到[dest]！」), it goes for a suit or to a room
  that holds. A bot on a player's order stays and asks once (「…我還在照你的命令做，要我撤嗎？」). An evacuation that has
  started is kept until the bot is out of the room or the danger has stayed clearly lower for a few seconds, so a bot
  doesn't turn back and forth at the door.
- **Doors closed to keep dry rooms dry** (`<ShipFixes pressuredoors doorhorizon>`): once nobody unprotected is left in a
  flooding compartment, a crewmate outside closes its doors to the dry rooms (「[room]已經沒人了，關上[door]保住[dry]！」).
  A door stays open while anyone is still inside, coming out or passing through. **D3:** a door is never closed while a
  player is in the compartment, within 300 px of it or used it in the last 10 s; a player inside is told to get out (at
  most every 30 s). Nobody is sent to close a door while someone stands in the doorway. A door you open after the crew
  shut it is left open 45 s; a bot that opens it has it shut again after 5 s.
- **Why a device has no power** (`<ShipFixes starvedwhy brokenlink>`): an important device that is on but starved gets one
  orange line with one cause: no source, source down, overload, broken link (a junction box, relay or battery at or
  below `brokenlink` % condition), relay open, or unknown. Diagnosis only: nobody is sent and nothing is switched.

### Switches (defaults; false = 2.22.2)
- `<RuntimeFixes settingsmenu="true">`: the pause-menu button; on a server also whether anyone may use the window.
  Read once when the game or server starts (turning it off in the window doesn't lock the host out). Kept in a legacy
  round.
- `<ShipFixes evacuate="true" evacmargin="15">` (5–60 s).
- `<ShipFixes pressuredoors="true" doorhorizon="120">` (30–600 s: a room that turns deadly within this many seconds
  counts as flooding).
- `<ShipFixes starvedwhy="true" brokenlink="0">` (0–50 %).
- Root `enabled="true"`: the master switch (applies at the next round start).

### New console commands
- `cwp_config preset vanilla|balanced|autonomy|prev`: apply a preset, or swap `settings.prev.xml` back.
- `cwp_config` (get, set, reset, schema, import) now writes through the same service as the window, with the same
  `[CWP 設定]` line and revision.

### What to watch in F3
- `[CWP 設定] 房主 <name> 改了 N 項：key old→new…（預設組合：…）` for each write; `[CWP 設定] 拒絕…` with the reason;
  `[CWP 設定選單] 按鈕已加入暫停選單` once per session on a client.
- `[CWP 撤離] <bot>：<room> 約 N 秒後致命（走出去 a 秒，餘裕 b < 15）→ 去 <room> 拿潛水衣（人命 1，取代 …）`; `… 照玩家
  <name> 的命令留在 <room> → 只提醒`; red `… 來不及` when the pressure caught a bot on its way.
- `[CWP 撤離] <wet>一帶 已淨空 → 關門保乾：<door> → <bot>`, `… 保持開著：<who> 要從這裡出來|經過`, `… 不關：玩家 <name>
  …`, `… 關上後又被打開（<bot>）→ 5 秒後再關`.
- `[CWP 電力] <device>（<room>）缺電 N 秒：原因 <cause>（<blocker>）`.
- `[CWP 設定] CWP 已停用：本回合不掛 CWP 的行為修補（保留設定選單和相容修正）` and `… 已啟用：修補已重新掛上（n 個）`;
  while off, `cwp_compat` and the binding counts say 「本回合停用：修補已拿掉」.
- Round report: `設定：改了 N 次（M 項）、預設組合 x 次、拒絕 r 次｜目前：…`, `撤離 N 人（及時 a、來不及 b、危險先解除 d）、
  照命令留下 c 人`, `關門保乾 d（只喊 e 次、保持開著 f 扇門）`, `缺電：N 台（沒電源 …、不明 …）`.
- Self-check (`cwp_board check`, and once per round automatically) gains the groups 設定選單, 撤離 and 電力; only failures
  print.

### Known issues and approximations
- Approximations (marked APPROX in code, listed in ARCHITECTURE): **A15** a close job's ship stake is .05 × the people in
  the dry part plus its devices; **A16** `evacmargin` 15 s, and the evacuation's hold band (10 s above the margin for
  3 s); **A17** D3's 300 px and 10 s; **A18** overload above 1.02 × the grid's power, a source under 1 kW counts as down;
  **A19** a door waits at most 12 s for someone to leave its doorway.
- Starting an evacuation releases every lease but the bot's own needs, as the spec says, including a Carry or Treat on a
  casualty in the same room; the patient is not weighed and the walk out is timed at running speed, not dragging speed.
  Planned for a later version.
- A door shut by the crew and opened again through a "set_state" input (many subs' panels, motion sensors), with no
  player near it, is left open 45 s instead of the 5 s the spec gives a bot's reopening: vanilla does not record who
  used that input.
- Not seen in game yet: the button's place next to Neurotrauma's, the window at other resolutions, the multiplayer sync
  on the user's LuaCs build (a bind failure is a red `[CWP 相容]` line and the window stays read-only), whether the
  server binds the sync at load or only at the first round start (a window opened in the lobby before then waits 5 s and
  says the server didn't answer; 重試 asks again), the power causes on modded grids (不明 is a valid answer).
- The design's "pumps at 0/s" reason line is not in 2.22.3; it comes later with the starved-load response.
- On the server's own console, `cwp_config preset` shows its line twice (once from the log, once as the answer).
- A setting that a module caches at the round start applies at the next round even where the window says "now".

### For developers
- Client code: whole files under `#if CLIENT` in `Shared` (lint R28 keeps GUI types out of shared code); the source is
  parsed twice (server and client), patch lines found on one side only carry `[client]`/`[server]` in
  `tools/patchlist.txt`; both builds' structure is checked; `docs/MODULES.md` lists the client-only classes.
- `SettingsService` is the only writer of `settings.xml` (console, window, server sync), with one revision counter; the
  wire is `cwp.cfg.get|state|set|result` through LuaCs networking (reflection), owner-only writes, subscribers get each
  new revision.
- check-all adds the settings key list with its labels (`inspect settings`, `settings_labels.py`) and greps that only the
  allowed files write settings or use the pressure-door job source.

### Review fixes (same switches)
- The window's result line is in your game language (codes on the wire, words from the Menu texts), and so are a refused
  key's reason and a failed sync bind; the server's Traditional Chinese line stays in the log.
- A second open within a second no longer times out: the server answers a get that came too soon once the second is up,
  and "the server didn't answer" is logged only when this server never answered.
- Applying a preset no longer overwrites `settings.prev.xml` when nothing changed or the file was an untouched preset;
  全部重設 keeps the old file as `settings.prev.xml` and drops the old preset name; a UTF-16 `settings.xml` survives
  上一份.
- Turning `settingsmenu` off in the window no longer locks the host out at once: the server reads it at launch, as the
  label says.
- Turning CWP back on mid-round no longer lets chat requests be booked that the unpatched round would never carry out.
- The content fixes (相容修正) stay through the master switch, as the vanilla preset says; while CWP is off the binding
  and patch reports say so.
- Door closing: not given out while someone stands in the doorway (it was given and dropped every second); every door of
  an occupied compartment stays open, not only the ones on someone's way; a player in another room near a door is no
  longer shouted at; a door worked through "set_state" counts the player at it; a bot reopening a flood-rule door is a
  detail line under its own tag, a pressure door's a key line at most once a minute.
- Evacuation: a started evacuation holds (no turning back and forth), "in time" is counted when the bot got out, and the
  round line counts people, not episodes.
- The 領域規則 group is back in the round's automatic self-check; the evacuation self-check reads the destination and the
  route independently instead of the plan's own number.
- Whole-number settings step by 1 in the window; the zh-TW search hint, the vanilla preset's text (adapters for other
  mods stay bound but idle) and the legacy line (2.22.3 items) were corrected.

### Recheck fixes, round 2 (same switches)
- A fire door is no longer given out and withdrawn every second: someone in a flooding compartment withdraws only the
  flood rule's door jobs; a fire door job is withdrawn only when someone's way out crosses that door.
- "Someone in the compartment" now means someone in one of its rooms; a bot outside whose route crosses one door holds
  only that door, and the flood rule closes the others as before. When the flood rule leaves a door open only because
  someone is inside, F3 shows a detail line 「先不關（隔艙規則）」.
- A door left open because someone stands in its doorway is no longer closed by the old flood rule instead.
- A crew-shut door reopened while its last user is still the bot that shut it counts as that bot's only while the bot's
  path goes through the door; a remote panel's reopening is treated as unknown and left open 45 s. A player within a
  button's own interact distance (not only 100 px) counts as the one who pressed it.
- Reset all says, in its confirm and its result, that `settings.prev.xml` is left as it was when the file was an
  unchanged preset; the "unknown" refusal no longer shows Traditional Chinese in the English and Simplified Chinese
  windows.

### Recheck fixes, round 3 (same switches)
- A door kept open for someone in its doorway no longer stays open forever: someone on the dry side of it (awake or
  downed) or a creature no longer counts, since the closing door pushes them to the dry side; for anyone else the door
  waits at most 12 s and the old flood rule may then close it. A key line says so (「等 … 離開門口超過 12 秒」), and the live
  check reports a door that waits longer.
- The bot that just closed a door and is still standing beside it is no longer taken for the one who opened it again
  (a remote panel or a sensor): its finished path no longer counts as "going through".
- 上一份 (Previous) writes the backup first and `settings.xml` last, so a failed write never loses your current settings;
  the result says what was left on disk.

### Recheck fixes, round 4 (same switches)
- A crewman without a suit who is in a doorway on the flooding side (awake or downed) keeps the door open for as long
  as he is there; the 12 s limit no longer hands the door to the old flood rule, which would have pushed him into the
  flooding room. Someone in a hatch's opening (either side) also stops the close job from being given out, so no bot
  waits at the button forever. The live check now reports a door handed to the flood rule that nobody closes, and a
  closer waiting at the button for more than 12 s.
- A bot that goes back through a door it shut is recognised more often (5 s before it is shut again, not 45 s).
- A bot due to evacuate whose way out was too dangerous checks the way again every 3 s, so it still leaves early once
  the fire is out or the creature is gone.
- The fire rule no longer sends a second bot to a door a pressure close job is already closing.
- `cwp_reload` now updates open settings windows like an edit of the file does.
- 上一份 (Previous): a `settings.prev.xml` that can't be read (locked, no access) is reported as a read failure, not as
  missing.

### Recheck fixes, round 5 (same switches)
- Turning CWP off mid-round (or the Vanilla preset) stops CWP's work at once again, as in 2.22.2; only the removal of
  its patches waits for the next round. The load line says 「CWP 的動作已經停下，修補下一回合拿掉」.
- A door or hatch is no longer held open by someone its closing can't hurt: a crewman in a diving suit (either side),
  or one lying downed on the dry side. The close job goes ahead and the closer presses (F3 「照關：…」).
- A bot walking away from a door it just shut is no longer taken for the one who reopened it (a remote panel's opening
  is respected 45 s again).
- Evacuation and the forecast for closing doors come from the suit run: with `<SuitRun enabled="false">` F3 now says so
  once at the first flood, and the settings texts mention it.
- The live check no longer reports a door the flood rule leaves open on purpose (water not high enough yet, no free bot).

## [2.22.2] - 2026-12-18

"The core and the board as broker" (核心與工作板仲裁). The work board (since 2.21.0) becomes the one entry for crew work:
damage-control duties (sealing breaches, repairs, pumps) are now given out by the board and carried out by vanilla's own
objectives; the ammo keeper's box swaps and the post-battle work go through the board too. The board now prices work in
**lives**: a task is worth "how many more lives are saved by going now instead of a little later", minus the risk to
whoever goes, the post they leave, the stock used and the time; Life work is solved first, then the ship, then the rest,
each layer exactly (Hungarian). **Every life weighs the same (player = bot)**, and a rescue never creates a second
casualty. Also new: the enemy-vessel incident (detected → fighting → contained → cleared), a boarding party that covers
a player on the enemy sub, dragging a downed crewmate back from it, gunners firing at the enemy turret that is firing,
a post-battle checklist, salvage of the cleared enemy sub (off by default); a quiet console; settings kept in
`ModConfigs`; save and mod-safety warnings; adapters for other mods (Integrations); several medical fixes. Patches go
from 124 to 98 (vanilla methods 94 → 87).

Every behaviour has its own switch (defaults below), and **`cwp_board legacy` still puts the whole round back to
2.20.7** (mod safety, which only protects the save, and the `ModConfigs` settings stay on).

**Tested: static checks only. 2.22.2 has never run in the game or on a test server.** Four packages built in parallel,
each through check-all, an integration, then one review round on the whole (14 findings, all fixed, see "Review
fixes"). check-all: four builds against game 1.15.40.0 and LuaCs 1.0.125, binding check (268 types, 1449 members, none
missing), 98 patches all found, structure, lint, CWP100/CWP102/CWP200, XML, the digest self-test, the replay tool build,
the HarmonyX version check.

### What you notice
- **The board decides who does damage control** (`damageboard`, `<ActuatorFixes damage>`): each breach, broken device
  and pump to start is a task with a clock; the board sends whoever saves the most lives, and that bot runs vanilla's own
  seal, repair or operate objective. A bot already on site is not replaced by one far away.
- **Prices in lives** (`lives`, `layers`): the board compares going now with going 20/30 s later; Life work always comes
  before ship work, and ship work before the rest. Of two equally urgent tasks the near bot takes the near one. **The
  numbers are estimates** (marked APPROX; see "Known issues and approximations").
- **The rescuer's own risk** (`risk`): the way there and the site (pressure, drowning, low air, fire, radiation, enemies,
  our own turret lanes) count. A rescue risks at most a 20 % chance of death and never more than half the lives it saves;
  property work and salvage at most 1 %; nothing at all for what is already lost. When the risk on the way rises above
  1.25 × the cap for 2 s the bot backs out, says 「<room>太危險了（<reason>），我先退出來！」 and is not sent to that task
  again for 30 s.
- **Real walking times** (`paths`): vanilla's own path finder (the same routes the bots walk, CWP's avoid rules
  included); Life and ship work are timed at running speed.
- **Re-solve on events** (`events`): doors, breaches, flooding, fire, docking and turret lanes trigger a new solve, and at
  least every `solvemax` (5) s.
- **Dead letters** (`deadletter`): a Life or ship task with a clock that nobody can reach in time is named in red with
  its reason, e.g. `[CWP 工作板] 剩 45 秒，沒人能去：破洞@壓載艙B：太危險（水壓），沒有潛水衣的人`.
- **No more helm churn** (`helmhold`): the helmsman stays unless down, unfit, ordered, or taken by the board for
  something more urgent; with the players on another vessel someone goes to hold the sub.
- **The enemy-vessel incident** (`<IncidentFixes enemyvessel>`): an enemy sub within `range` (200 m) is one incident, and
  F3 tracks its state: detected → assigned → fighting → contained → recovered → cleared. A turret silent for
  `silentafter` (45) s with nobody at it no longer counts as able to fire.
- **Boarding party** (`boarding`): when you are on the enemy sub and it still has able enemies, the board sends
  `boardhands` (2) armed bots with you (suiting up when it isn't docked), 「我跟你上敵船，掩護你！」. Not while its turrets
  still fire; bots already out come home.
- **Rescue from the enemy sub** (`extract`): a crewmate or player down on the enemy sub is dragged home by an armed bot;
  a medic goes only under cover and treats in place or drags.
- **Gunners take the firing turret first** (`turretfirst`).
- **Post-battle checklist** (`checklist`): when the enemy sub is cleared, `[CWP 戰後] 敵船 X 已肅清 → 清單：補洞 a、抽水 b、
  治療 c、裝填 d、歸還護甲 e、拾回 f`; empty turrets are reloaded first, and everyone's watched small wounds are treated once
  (`<CareFixes postbattlecare>`).
- **Salvage of the cleared enemy sub** (only with `<IncidentFixes salvage="true">`, **off by default**): `salvagehands` (2)
  bots, within `salvagetime` (600) s, bring home its weapons, ammunition, medicine, diving suits and valuables (vanilla
  price `salvageminprice` 200 or more) and stow them. Never from a player or a crew member, never in a room with a downed
  enemy, only over a known route with at most 1 % risk; if an enemy shows up they stop and come home.
- **Medicine**:
  - why a remedy is missing is said (`missingwhy`): none aboard, kept for someone critical, watched, in a crewmate's
    pocket, locked or banned, unsafe, disabled by verification, not lowering the affliction…
  - self-care borrows a dose from a crewmate who carries one (`selfloan`; not while fighting);
  - remedies are chosen only if their effects really lower the affliction (`effectcheck`): e.g. no High-Grade Medical
    Kit on a stitched wound;
  - restocking medicine may start once the fight is contained; the "come to the bed" call (and every other instruction
    to a player) is made only while the player is aboard our sub or station, with no able enemy in the room and not hit
    by an attacker in the last 15 s (`nobedcall`).
- **Settings kept in `ModConfigs`** (`usersettings`): `ModConfigs/CrewWorkPriorities/settings.xml` overrides the shipped
  `priorities.xml`, so a mod update no longer overwrites your settings; `cwp_config set <section>.<attr> <value>`, and
  `cwp_config import <your edited priorities.xml>` moves old edits over.
- **A quiet console** (`logtiers`, `logfile`): by default only problems (red, orange, yellow) and key lines print;
  `cwp_log <area> detail` opens an area's detail lines; every line of every level is still written to
  `ModConfigs/CrewWorkPriorities/logs` (the last 10 files kept).
- **Speech limits** (`speechcaps`): one event, one line, one speaker. In calm the crew talks freely; only in a crisis
  (combat, boarded, sinking, an enemy vessel incident, contained ones included, or a Life/Ship dead letter) small talk stops and there are at most `botlines` (4) lines per
  bot and `shiplines` (12) per ship per minute; life, sinking and replies to players are exempt.
- **Mod safety** (`<SafetyFixes>`, on even in `cwp_board legacy`): mods enabled last time but not now are named in red;
  items in the save from mods that aren't loaded are listed and the save is copied to
  `ModConfigs/CrewWorkPriorities/backups` first (CWP never restores or deletes); every item CWP deconstructs or merges is
  logged (`cwp_items removed`).
- **Adapters for other mods** (`<Integrations>`): Neurotrauma, Enhanced Armaments, HaloWeapons, Deep Sea Warfare,
  Home & Harbor, Enhanced Immersion and Global Darkness each have one; at round start one line per adapter,
  `[CWP 整合] <mod> <version>：啟用｜事實：…｜修正：n｜未修：m` (or 「沒有啟用」). Fixes are in memory only, only for a
  clear defect against the mod's own declared intent, never balance, each logged and switchable. UNSC Hemostatic Foam
  is not patched: bots use it only on themselves.
- **Removed**: 2.21.3's melee coordination (the shooter follow, callbacks, flanking…, now vanilla's) and the gunners'
  far fire (`<FarFire>`, now vanilla's AI range) (SPEC M1/M2, no restore switch).

### Switches (defaults; false = 2.22.1)
- `<BoardFixes lives layers risk paths events deadletter damageboard jobs shadowappraise helmhold>` all true, `record`
  false, `solvemax` 5, `pathsperframe` 2.
- `<ActuatorFixes damage labels>` true.
- `<IncidentFixes enemyvessel boarding extract turretfirst checklist>` true, **`salvage` false**, `range` 200,
  `silentafter` 45, `boardhands` 2, `salvagehands` 2, `salvagetime` 600, `salvageminprice` 200.
- `<RuntimeFixes logtiers logfile speechcaps usersettings snapshot>` true, `botlines` 4, `shiplines` 12, `eventhold` 30;
  `<Logging detail="">`.
- `<SafetyFixes modlist unknownitems backups removals skippedoriginal>` true.
- `<CareFixes selfloan effectcheck missingwhy nobedcall postbattlecare>` true.
- `<CombatFixes gatecache>` true.
- `<Integrations neurotrauma enhancedarmaments haloweapons deepseawarfare homeandharbor enhancedimmersion
  globaldarkness>` true.
- Retired (M1/M2): `<CombatFixes meleeassist assistrange meleestick callback callbackhurt standoff standoffrange backoff
  flank flanktime retarget holdsee>` and `<FarFire>`; left in a settings file they do no harm and do nothing.

### New console commands
- `cwp_board why <bot name | task>`: why this bot does this, or why nobody does that task (the lives gained, what is
  subtracted, the runner-up; estimated terms say 「估計」).
- `cwp_board record on|off`: one JSON line per solve in `ModConfigs/CrewWorkPriorities/board/`, for the replay tool.
- `cwp_log [<area|all> key|detail|off]`.
- `cwp_config [get|set|reset|schema|import]`.
- `cwp_items removed [n] | unknown`.
- `cwp_med [stock <affliction|item>]`.
- `cwp_compat` now also lists skipped vanilla originals and the adapters' fixes and open items (only for mods you have).

### What to watch in F3
- At load: `[CWP 相容] 綁定 N/N` (green), one `[CWP 整合] …` per adapter, `[CWP 設定] …`, and `[CWP 模組安全] …` if any.
- The board: grant reasons end in `｜人命層` / `｜船層` / `｜其他層`; red `[CWP 工作板] 剩 X 秒，沒人能去：<task>：<reason>`.
- The enemy sub: `[CWP 事故] 敵船 X：交戰中 → 壓制、未肅清（…）`, `[CWP 登艦] …`, `[CWP 救援] P 倒在敵船 …`,
  `[CWP 射界] 優先打敵船砲塔：…`, `[CWP 戰後] …`, `[CWP 拾回] …`.
- The actuator: red `[CWP 執行器] DamageDuty 退回舊路徑（…）` (that kind went back to the old way for the round).
- Audits: `[CWP 稽核] <room> 淹過一半：<bot> 有空、有損管任務能接卻沒派`, `[CWP 掌舵] 換手太快：…` (only when there really
  was no reason).
- The round report `[CWP 回合]`: the board (solves, dead letters, 派工比對, path cache, helm changes), the actuator (damage
  duties done, stalled, withdrawn, too dangerous, unreachable), the console (printed/skipped), speech
  (said/skipped/exempt), `事故：敵船 N（察覺→壓制 中位 X 秒、→肅清 Y 秒；登艦 a、拖出 b、救回 c）`, salvage, item removals,
  missing-medicine reasons, performance.
- `cwp_board check` (failures only) has four new groups: 工作板經濟, 執行器與戰後, 敵我、補丁與敵船, 紀錄、設定與相容.

### For developers
- New parts: `Board/Execution` (actuator, failure memory, labels), `Board/Chart/PathCache*`, `Board/Risk/HazardMap*`,
  `Board/Jobs/BoardJobs`, `Board/Incidents/IncidentBook`; pure `Domain/Scheduling` (`Value`, `Risk`, `Stake(s)`,
  `ClearingHouse.Layers`, `Weights`) and `Domain/Machines/Incident*`; `Foundation/Diagnostics/Log*`,
  `Foundation/Safety/*`, the config schema and `UserSettings`; `Integrations/<mod>/`.
- Patches 124 → 98: M1/M2 deleted, M3 one weapon-choice postfix and one turret-policy prefix, M4 same-method merges
  (`GetNodePenalty` 5 → 1 and others).
- New lint rules R14–R26 with ratchets (`tools/ratchet.txt`); `docs/REFERENCES.md` lists every source (R1–R21).
- The replay tool `tools/replay` reads `cwp_board record` files and recomputes with the mod's own Domain code.

### Review fixes (same switches)
- A bot already on site is no longer replaced by one far away: "later" is measured from the task's fastest bot (`lives`).
- Salvage no longer withdraws its job once the item is picked up, so items really get home; an ammo swap no longer
  withdraws itself because of the box it reserved (`jobs`).
- A boarding or extraction that ends for danger or because the enemy fires again brings the bot home instead of leaving
  it out as a reinforcement (`boarding`, `extract`).
- The multiplayer respawn shuttle is no longer taken for an enemy sub (`enemyvessel`).
- Enemies aboard the enemy sub count in the rescuer's risk (`risk`).
- With stay-inside on, the path cache no longer records the way to the enemy sub as unreachable (`paths`).
- Life and ship work is timed and exposed at running speed (`paths`, `risk`).
- Ship work with no life at stake gets the 1 % property cap, not 0; the "free but not sent" audit reads the board's own
  verdict (`risk`, `damageboard`).
- Routine bare "[CWP]" lines (awareness, sonar, tidying…) are detail, not key, and the awareness lines belong to the
  comms area (`logtiers`).
- A helmsman taken by the board for something more urgent, ordered or unfit no longer counts as churn (`helmhold`).
- `cwp_compat` lists fixes and open items only for mods you have (`<Integrations>`).
- An unfilled second boarding place is not a dead letter and no longer holds back "recovered" or post-battle medicine;
  one dead-letter line per boarding team; "人手都在更要緊的事" counts the bots already at work (`deadletter`).
- A detected enemy sub whose turrets can't fire for 20 s counts as contained, so a player who boards alone gets cover;
  an unstaffed enemy sub is not calm (`enemyvessel`).
- Deep review 1 (board and damage control):
  - A life or ship job nobody can reach before its clock stays urgent and becomes a "來不及" dead letter, instead of
    dropping to idle-time work until the clock ran out; the CPR runner's run no longer counts the delivery twice (`lives`).
  - A breach that sinks the sub counts everyone aboard even when its room is empty; idle pumps count the sub while it
    sinks; a reactor meltdown, power loss and a broken pump weigh more than an ordinary device; boarders no longer count
    as lives to save; crew in a docked shuttle count aboard (`damageboard`, `lives`).
  - A stunned or cuffed bot no longer makes the path cache mark every route of its class unreachable (`paths`).
  - The board re-solves on time for a draft and for a holder's lapsed grace, and when a waiting task's chance starts to
    fall; opening or closing an ordinary door no longer forces a re-solve (`events`).
  - A bot pulled out as too dangerous isn't given the same task again within its cool-down; the risk abort counts
    players aboard as the grant did (`risk`).
  - Damage control: a device a player is repairing is left to them (no fake "done" every second); a device the triage
    set aside isn't given back to the same bot; fetching the welder or a tool no longer ends a seal or repair as stalled;
    a duty vanilla holds at priority 0 is handed on after the dispatch's hold (`damageboard`, `damage`).
  - Salvage: at most `salvagehands` bots at once; the item is carried into a container on our sub chosen at the grant
    (none: no trip, never dropped on the wreck); a bot with full pockets isn't sent; heavy suits only over a dry route
    inside; the walk home counts as progress (`salvage`).
  - Ammo: the keeper's top-ups and merges leave a board swap's reserved box and loader alone; a swap that lost its box
    to another grant in the same solve is let go at once (`jobs`).
  - Battle armour: a cleared wreck no longer hides a second hostile sub behind it (`checklist`).
- Deep review 1 (combat and runtime):
  - Our turrets hold fire when one of ours is in the line aboard the enemy sub, not only out in the water (`turretlane`,
    `playerguard`, the turret margin).
  - The enemy sub goes to "交戰中" only with a turret able to fire: our own shots at an unmanned sub, the boarding party's
    own fight aboard and a bandit hiding in a cleared wreck no longer pull the boarders home; an assigned sub no longer
    drops back to "察覺" every minute (`enemyvessel`).
  - A patient already dragged out of the enemy sub is carried home when it fires again, not dropped in the water; an
    unarmed medic isn't sent to a patient in the water with armed enemies within 30 m (`extract`).
  - A boarding sortie held by stay-inside stays inside (the journal no longer calls it a player's order); turning
    `boarding` or `extract` off mid-round ends the sortie within seconds; a sortie kept out after its lease ended comes
    home when its enemy sub fires again (`stayinside`, `boarding`, `extract`).
  - Calm chatter no longer uses up the crisis caps, and the reactor meltdown, "the fire is too big" and room air or
    pressure warnings are never dropped by them (`speechcaps`).
  - The log file is written at round end and on reload or shutdown (`logfile`); a client that also has CWP no longer
    writes the mod snapshot or prints the server's missing mods, and a manager who reconnects is told again (`modlist`).
  - Less work per frame: departure fuel reads the item snapshot and the stock list is spread over frames (`snapshot`),
    unknown save items are looked up in one table, one path lookup per bidder.
- Deep review 1 (foundation, consistency, spec):
  - Room air and pressure, station flooding, an escort's "X is down / out of air / poisoned, back to the sub" and the
    reinforcement call are life lines the crisis caps never drop; a room's air or pressure warning that could not be said
    is tried again every 5 s. A repair's or pump's retreat line is capped unless the sub is sinking, and a contained enemy
    sub still counts as a crisis for speech (`speechcaps`).
  - An instruction to a player out of place is dropped for every such line, not only the bed call (`nobedcall`).
  - A failed reload of `priorities.xml` prints in orange once (and the success line in green); a red line is never cut by
    the console's per-second budget; a log file that stops working says so (`logtiers`, `logfile`).
  - Mod safety: the missing-mods message reaches a manager in the lobby too and once more at the first round start; a new loss
    of the same mods gets a new backup (the old backup is named otherwise); an unreadable character data file no longer
    stops the scan; the server messages to English managers no longer carry Chinese separators.
  - `cwp_config`: root attributes, `<Logging detail>` and `<Board kinds>` can be set; `RuntimeFixes.usersettings` is refused
    (only the shipped file holds it); `import` takes child lists (`<Escort><Carry>`), skips an older version's default
    `<Board kinds>` and removed keys, and names what it imported and what it left; a removed key is noted once, marked
    （使用者設定） when it is in your settings.xml.
  - `cwp_board legacy` and a mid-round `<Integrations>` change apply to the mod adapters' facts at once.
  - The risk lines name the hazard in the speech language (no Chinese words or cap numbers on an English server).
  - The board's own appraisals (damage duties, boarding, salvage, ammo swaps) now pay the sole-skill surcharge and the
    absence cost too, and the risk abort uses the same total; an ammo swap through a hazard is held to the 1 % property
    cap (`risk`). The keeper makes ammo again, and medicine is really made, once the enemy sub is contained
    (`checklist`, `postbattlecare`).
  - Round report: sampled timing of the hottest patches, item moves per minute, and the damage-control regressions
    (a welder switching breaches, a repair before waiting breaches, a second pump waiting) by name; the journal names a
    CWP objective by its own name, not its crew-list label. `tools/digest.py` reads the `cwp_*.log` files (`--latest`).
- Deep review 2 (recheck):
  - Salvage: diving suits, turret ammo boxes and two-handed items are taken when the bot's hands or suit slot are free
    (or what it holds fits a pocket); an item nobody could take now no longer holds a salvage hand (`salvage`).
  - Our turrets hold fire for crew aboard the enemy sub only; a diver inside a wreck, ruin, beacon or outpost behind the
    target no longer silences them (`turretlane`, `playerguard`).
  - Mod safety: one backup per save and set of missing items (no new copy after every save while an unused owned sub
    keeps them); the message says vanilla deletes them at the next save after loading them.
  - The departure check no longer misses an item removed while the stock list is read over several frames (`snapshot`).
  - A failed reload of `priorities.xml` is tried once more quietly before it is reported (a file still being saved), and
    is no longer reported again every 30 s when `settings.xml` had changed.
  - The ammo keeper's job started after a battle ends when the enemy fights again, boarders come aboard or damage control
    starts (`checklist`).
  - Round report: "repair before waiting breaches" counts breaches with no hand at all, not open hand slots.
  - A boarding or extraction escort kept out after its lease ended is called home when its enemy sub fires again even
    when it is far out in the water.
- Deep review 3:
  - A cleared enemy sub whose hostile sits at a turret without firing counts as contained again, as in every other state
    (it was treated as a fight with no end, so a downed crewmate aboard was not dragged out) (`enemyvessel`).
  - An extraction escort dragging a downed crewmate home in the water is no longer called back (and the patient dropped)
    when the enemy sub fires again.
  - The ammo keeper's and the medicine maker's after-battle jobs keep running once the enemy sub is cleared (`checklist`,
    `postbattlecare`).
  - Our turrets also hold fire for crew inside a wreck, ruin or outpost room that is open to the sea (a breach, a broken
    wall, an open hatch) (`turretlane`, `playerguard`).
  - Mod safety: when the same missing items are seen again, the message says the save still holds them and enabling the
    mods is enough; the earlier backup is only the fallback (copying it back loses the rounds since).
  - Salvage now actually works: the trip may leave our sub (the bot swims over, takes the item, also from a dead enemy's
    body, and swims back) and is not called home as stranded; an item every bot just failed on no longer holds a salvage
    hand; a bot with two things in its hands takes a two-handed item only with two free pockets; the "can anyone take it"
    check is cached (`salvage`).
- Deep review 4:
  - An escort whose charge died out of the enemy sub is called home when that sub fires again, as before (only a living
    downed crewmate being dragged home keeps his escort out).
  - Salvage: a bot reaching the item from the water at a breach goes on inside before taking it (it floated there until
    the trip stalled); it checks again just before the pickup that it can take the item without dropping anything (the
    diving gear it put on for the way can fill a pocket); a trip whose way home fails keeps the item and the bot comes
    home with it (it was dropped in the water or the wreck) (`salvage`).
  - A gunner aimed at an enemy sub's firing turret that terrain hides lets it go for 10 s after 2 s without a good shot
    and fires at what vanilla picks instead (it stayed aimed and silent) (`turretfirst`).

### Known issues and approximations (marked APPROX)
- Every number of the cost model is an estimate: the linear success ramp and margin, the default stakes, ship-loss
  shares and device lives, every risk term, the sole-skill surcharge, casualty rates, stock reserves, one representative
  bot per class for paths, running speed for Life and ship work, the layer-by-layer trade-off, a pickup chosen per bot,
  the room-graph estimate until a path is known.
- While stay-inside is open, the board treats every outside leg as barred (boarding and extraction have their own rule);
  conservative, and with `stayhold` 30 s against `silentafter` 45 s it should rarely matter.
- A salvage trip takes one item; ammo swaps are on the board, recharging still picks its own bot. Heavy diving suits
  are salvaged only over a dry route inside (vanilla drops a wet walk while carrying one); across water: 2.22.7.
- Door events: a door counts as "openable" by vanilla's access test without its button side, so a door with one button
  only is treated as openable from both sides (its routes refresh every 120 s); the side-aware test: 2.22.3.
- Neurotrauma capabilities are declared but nothing reads them yet; the same for the adapters' declared hazard sources
  (HazardMap's radiation and fire terms don't read them) and affliction aliases (the medical code doesn't): 2.22.3.
- The welding-fuel stock term (C) is computed but no module records a welding-fuel stock level yet, so it is 0: 2.22.4.
- Damage-control regression counters: "welders zeroed" (a seal lease ending with an empty welder) is not counted yet;
  the three others are approximate (a repair while 2+ breaches have no hand; a pump while another pump's offer has none):
  2.22.4.
- `cwp_config import` can't tell an older version's default from your own value except for `<Board kinds>`; review the
  imported list it prints.
- The dispatch's 派工比對 still has its own line, not folded into the board's.
- How the crew-list order icons (`labels`) look on a client is unverified.
- **Please watch in play**: the enemy-vessel timeline, boarding and extraction end to end, turret-first, risk aborts,
  welders flipping between rooms now that damage control is on the board, two bots at one device, pumps restarted again
  and again, and every `[CWP 稽核]` red line.

## [2.22.1] - 2026-12-17

Includes the 2.22.0.1 and 2.22.0.2 hotfixes (their sections follow). Pressure evacuation moves to 2.22.3, after the 2.22.2 core.

"Home port autonomy" (母港自主). While the sub is docked at your own Home & Harbor outpost no countdown is running,
so it is the cheapest time the crew will ever have. Instead of standing around while you craft and research, the bots
now spend it on what the next trip and your own work need: the sub's stock, the outpost's spares and storage, and
bringing you materials when you ask in chat. Work is ranked by value on the work board like all 2.21+ work; when
nothing is left they say so once and rest. **Players always win**: a bot never takes what you hold, what is in a
container or machine you have open, or what you (or a machine you ran) put down or made in the last two minutes. This
version comes before the pressure evacuation planned in the 2.22 design, which moves to 2.22.3.

Every behaviour has its own switch in `<HomeFixes>` (true = new, false = 2.22.0), all on by default, and
**`cwp_board legacy` still puts the whole round back to 2.20.7**.

**Tested: static checks only. 2.22.1 has never run in the game or on a test server.** Four packages built in parallel,
each through check-all, an integration, then one review round on the whole (17 findings, two of them duplicates: all
fixed, see "Review fixes"). check-all: four builds against game 1.15.40.0 and LuaCs 1.0.125, binding check (252 types,
1421 members, none missing), 119 patches all found, structure, lint, CWP100/CWP200 (14 domains, 100 stage notes), XML,
the digest self-test.

### What you notice at the home port
- **One bot stays aboard as the watch** (reactor, fire, leaks) when you have 2 or more fit bots; the reactor warden counts
  as the watch. It says once 「我留在船上值班，有事叫我。」. Everyone else may work in the outpost.
- **The sub is restocked to targets**: diving suits = crew + 1, oxygen tanks = 2 per suit (half full or better), welding
  fuel 2, extinguishers 2, spare fuel rods 2 per reactor, battery cells 1 per crew member (`<HomeStock>`). In order: loose
  items aboard are shelved, the outpost's spares above its own reserve are carried over, then the rest is crafted at our
  own fabricators (never a resident's workstation, never a fabricator you have open or used in the last 2 minutes), never
  using materials a life-critical target (suits, extinguishers) needs. Oxygen tanks are not crafted: vanilla's recipe
  makes an empty tank.
- **The outpost is looked after**: its oxygen and fuel machines are kept at 2 spares each + `<Home reserveoxygen
  reservefuel>` + 1.5 × what this stay used, a pocketful per trip; surplus from the sub (beyond the targets) is moved to
  the outpost's storage; loose things on the outpost floor go back to its cabinets; vanilla's "clean up" that picks up
  and drops the same item over and over no longer spins; what a resident is repairing is left to them.
- **A deconstruct bin**: `cwp_storage decon <cabinet id>` marks a cabinet; what you put in it is taken to the nearest
  idle deconstructor and the output is shelved. Nothing else is ever deconstructed, and bots never put anything into it.
- **When the work is done they rest**: 30 s after the backlog empties a bot says 「家裡的事都做完了，我們先休息，有事叫我。」
  once and the free bots rest in their idle room (or the largest dry room near the dock) until new work comes.
- **Docked summary** (console, `cwp_home`, `!狀態`, one radio sentence per stay): `[CWP 母港] 停靠 N 分｜值班 …｜做完 …｜
  還缺 …｜要你決定 …｜要求 …｜待辦 …`.
- **Departure**: on the recall the outpost's work stops, a bot carrying the outpost's things puts them back there first,
  and the readiness list adds 「家裡補不到：…」 and 「補給中：…」.

### Asking the crew for things in chat
Start the line with `!` or `！` (full-width works everywhere; Chinese verbs need no space; the count may be `5`, `x5`,
`×5` or full-width). Item names may be the server language's name, the English name or the identifier; `<HomeRequests>`
adds your own aliases. If it isn't clear which item you mean you get a private message listing the candidates.

| Command | English | What happens |
| --- | --- | --- |
| `!拿 鋼 5` (`!拿鋼5`, `!要 鋼 5`, `!送 鋼`) | `!bring steel 5`, `!get steel x5`, `!fetch`, `!give` | A free bot brings 5 steel from the sub or the outpost (nearest first): into your inventory, else into the idle fabricator you have open, else at your feet. At most `requestmax` (20) at a time. |
| `!做 潛水衣 2` | `!craft divingsuit 2`, `!make` | Crafted at our fabricator and brought to you when done. The reply says when it uses a life-critical material, that runs are capped at 5, or that every fabricator is busy. |
| `!缺` (at a fabricator), `!缺 潛水衣` | `!need`, `!missing` | Brings what the recipe lacks, into the fabricator's input while it is idle. |
| `!取消` | `!cancel` | Drops your open requests. |
| `!狀態` (`!家裡`) | `!status`, `!home` | The docked summary and your open requests, privately. |
| `!說明` (`!?`) | `!help` | The commands, privately. |

Naming a bot: `!Brady 拿 鋼 5`, `!拿 鋼 5 @Brady`, or `Brady; 拿 鋼` / `Brady；拿 鋼` (without `!` only when the name
before the semicolon is one of our bots, so ordinary chat like 「好；要先補氧氣」 is left alone). The host can also use
`cwp_home bring 鋼 5`. With CWP's client Lua running, leaving a recipe selected at a fabricator for 6 s (`fabdwell`)
brings its missing ingredients by itself; switching to another recipe or walking away withdraws it.

### Switches (false = 2.22.0)
`<HomeFixes loop watch rest requests fabhelp playerfirst fabseen stock craft deconbin surplus stationstock stationtidy
summary departure>`, with the numbers `settle` (20 s), `busyabove` (30), `jobpriority` (24), `restafter` (30 s),
`deliverpriority` (45), `playerhold` (120 s), `fabdwell` (6 s), `requestmax` (20), `surplusmargin` (1). New elements
`<HomeRequests>` (aliases) and `<HomeStock>` (targets, `stationkeep`, `maxjobs`). The board kinds `keep`, `deliver` and
`restock` are in `<Board kinds>`. All listed in the round-start line and turned off by `cwp_board legacy`.

### New console commands
- `cwp_home`: mode (不在家 / 剛靠港 / 停靠中 / 有狀況 / 準備出港), the watch, the backlog, the open home jobs and who holds
  them, rest, the docked summary; `cwp_home bring <item> [n]` asks for the host's character.
- `cwp_storage decon [<id> | off <id>]`: list, set or clear the deconstruct bin.

### What to watch in F3
- `[CWP 母港]` one line per mode change, the docked summary, the rest line; `[CWP 玩家要求] #N …` for every request and
  how it ended; `[CWP 庫存]` when a target is met, being filled or can't be filled; `[CWP 哨站]` for the outpost's
  carries; `[CWP 收納]` once per item per stay at home.
- New invariant monitors (red `[CWP 稽核]【不變式】`): I6 庫存有路 (a sub target short for 60 s with nobody on it), I9 在家不閒
  (a free bot idle while there is home work), I10 留船值班 (no watch aboard while docked), I11 有求必應 (a request not
  answered within 3 s), I12 不拿玩家的東西 (a home job picked up something the take gate refuses).
- `cwp_board check` has four new groups: 母港, 玩家要求, 庫存目標, 哨站. Only failures print.

### For developers
- New: `Logistics/HomeLoop` (`HomeLoop`, `HomeJobs`, `SubWatch`, `HomeBacklog`), `Logistics/Harbor` (station spares,
  surplus, tidy, departure put-down, summary), `Teamwork/Requests` (`PlayerRequests`, `AIObjectiveDeliver`),
  `Work/StockTargets` (`StockTargets`, `DeconBins`), `Crew/Ledger/TakeGate`, `Domain/Home` (chat grammar, item matching,
  stock targets, the player-first rule, home values; pure). Home work is published only through `HomeJobs.Publish` onto
  the board kinds Deliver and Restock. See [ARCHITECTURE](docs/ARCHITECTURE.md#home-port-autonomy-2221).
- Patches 116 → 119: `Inventory.PutItem` prefix (I12, read-only), `AIObjectiveCleanupItems.ObjectiveConstructor` and
  `AIObjective.OnAbandon` postfixes (the cleanup spin).

### Review fixes (same switches)
- Bots never choose the deconstruct bin as a place to store things (before, a tidied suit or tank could be deconstructed).
- A fabricator's or deconstructor's input, and a running machine's output, is neither stock nor something to shelve: the
  stock jobs no longer pull your ingredients or deconstruct queue out of a machine.
- A full-width `；` in ordinary chat is no longer read as a command; without `!` only "OurBot；…" counts.
- Your own request lifts the two-minute hold only on what *you* made or moved, never another player's fresh output.
- What a bot delivered into an input or at your feet counts as yours (held for `playerhold`), so it isn't tidied away.
- `!做` output is really brought to you; the planner's notes are said on success; with the board off the reply says it
  will wait at the machine.
- 2.22.0's one-at-a-time station restock stands down only while the board really takes Restock jobs (not under
  `cwp_board off|shadow` or after strikes).
- Oxygen tanks are no longer crafted toward the target (vanilla makes them empty, so the gap never closed and all the
  aluminium was used); any target whose make comes out unusable is skipped and says so.
- Automatic fabricator help is withdrawn when you change recipe or leave the fabricator.
- A player's delivery is not held back by the outpost's hands cap, and a bot on a home chore may take it (60 s behind a
  free bot), so 「大家都在忙更急的事」 is no longer said while the crew tidies.
- I12 judges only pick-ups made by a running home job; vanilla's own fetches (a suit's oxygen, refuelling) are not
  reported as player-first violations.
- The overhaul backlog counts only devices some bot could take, so a device nobody is skilled for no longer keeps the
  crew from resting.
- A delivery gives up after 5 minutes of actually working on it (not counting time parked); one failed walk no longer
  sends it back after a later walk succeeded; a load returned for any reason but you walking away says the real reason
  and is tried once more.
- The 母港 matrix row is Partial (with the switches that are off) instead of Ran when packages are off; 應對 is always
  Partial (no plan for an attack on the outpost; research and residents' workstations untouched).
- `cwp_home` 「做完」 counts finished outpost carries; I6 prints a target at most once per docking.

### Known issues
- Nothing here has run in the game. The thresholds (`settle` 20, `busyabove` 30, `jobpriority` 24, `deliverpriority` 45,
  `playerhold` 120, `fabdwell` 6, `restafter` 30, the 60 s chore penalty for deliveries) are reasoned, not measured.
- An attack on the outpost has no plan of its own; the outpost's research and the residents' workstations are not used.
- Things a bot left at your feet are held for `playerhold` (120 s) only; after that the floor sweep may shelve them.
- A `!做` order with several runs is brought as the outputs become free; outputs still in a running fabricator wait,
  and a delivery that never finds its output is dropped after 10 minutes with a line.
- Vanilla's own fetches (oxygen for a suit, the reactor's fuel, extinguishers) still don't ask the take gate, so they may
  take an oxygen tank you just put away; I12 doesn't report those.
- Pressure evacuation and loads starved of power for other reasons than the reactor move to 2.22.3.

## [2.22.0.2] - 2026-12-17

Hotfix from the second 12-17 game (K-01 Nautilus against an enemy sub): the captain fired our only pulse laser at the
enemy and hit a crewmate welding outside the hull; the bots sent to save her got stuck outside and then stood in front
of the muzzle again (the beam hit the downed welder and her rescuer 35 times in a minute). Every change has its own
switch (false = 2.22.0.1), all on by default, and `cwp_board legacy` still puts the whole round back to 2.20.7.

**Tested: static checks only.** Nothing in 2.22.0.2 has run in the game or on a test server; it was reasoned from the
12-17 server log, the K-01 sub file and the decompiled vanilla code. check-all: four builds against game 1.15.40.0 and
LuaCs 1.0.125, the binding check, 121 patches on 92 methods all found, structure, lint, XML, the digest self-test.

### Fixed
- **A player's turret no longer fires through our own crew.** When a player fires a turret of ours and a crewmate of
  ours (alive, downed too) is out in the water anywhere along the shot (the barrel's direction, the round's whole
  reach, its spread), that one shot is not launched: no ammo or power spent, the charge kept, and the next press fires
  as soon as the lane is clear. The player gets a server message saying who is in front of which turret (at most every
  4 s; the first one says how to turn it off). Vanilla launches every turret shot on the server in `Turret.TryLaunch`,
  so the hold needs no client and nothing goes out of sync. Switch: `<CombatFixes playerguard>` (set false to fire anyway).
- **Bot gunners check the real shot when they fire.** The gate before a bot gunner's shot looked only along the line
  from the turret to the target's centre and 2.5 m past it. On 12-17 the bot gunner on the same pulse laser hit the
  welder outside: the laser is a beam that flies on far past a miss, a bot fires once the barrel is within 10° of its
  aim, and a crewmate just out of a breach still counts as inside the sub in vanilla (within 1.5 m of a gap), so the
  gate skipped her. Now the shot is checked again at launch against the barrel's actual direction and the whole reach.
  Switch: `<CombatFixes turretlane>`.
- **Crew keep out of a manned turret's lane.** A turret of ours that is being fired, charging or (a bot) aiming has a
  lane: from the turret along the barrel, `lanerange` (100 m) long, `lanewidth` (1 m) wide plus the round's own body
  and its blast radius (the pulse laser: 1.5 m), wider with the spread. Crew are tested by every limb's collider, as the
  game tests hits; crew inside an intact room are behind a wall and don't count. A bot outside whose body is in a lane
  re-plans (outside waypoints in a lane cost as much as lethal pressure), tells the player at that turret
  「[player]，我在砲口前面，先別開砲！」 (once per 30 s), and unless it is rescuing, escorting or cutting its way in goes
  back inside (「我在砲口前面，先回船內！」). Switches: `<CombatFixes muzzlelanes lanerange lanewidth>`.
- **Rescues wait for an unguarded lane.** An outside rescue or CWP's reinforcement for a crewmate lying in the lane of a
  turret without the guard (a player who turned `playerguard` off) waits, and the nearest bot asks the gunner on the radio
  to hold fire; with the guard on the rescue goes, and the rescuer says 「[player]，我要出去救 X，先別開砲！」.
  Switch: `<CombatFixes lanerescue>`.
- **The stay-inside window also keeps welders in.** On 12-17 the welder went out while the window was open: vanilla's
  welder steers by hand in water (straight at the gap, then along it), with no waypoints, so 2.22.0.1's rule on outside
  path nodes never saw it, and the wall section had been shot through. Now, while the window is open, a bot welding an
  outer breach in water whose body leaves the room is steered back to the room's middle first. Switch:
  `<CombatFixes stayholes>`. The exemption that let rescuers out is now labelled for what it was: CWP's own
  reinforcement (「增援 X（船員自己派的…）」), not 「玩家的命令」.
- **A stuck outside stretch is avoided.** Two bots, one of them dragging the other, spent over three minutes at the same
  outside waypoints of K-01 (0.1–0.4 m under the sloped hull plating, right under the lower-left pulse laser) on their
  way to four different entrances. Now, when a bot outside gives up on a stretch after re-planning did not help, every
  outside route avoids that stretch for `edgememory` (300) seconds unless there is no other way, so the next entrance
  and a drag back aboard go round. Said once: [CWP 卡住] … and 「這邊過不去，我換條路回船！」. Switches:
  `<ShipFixes outsideedge edgememory>`.

## [2.22.0.1] - 2026-12-17

Hotfix from the 12-17 game (an enemy-submarine mission). Every change has its own switch (false = 2.22.0), all on by
default, and `cwp_board legacy` still puts the whole round back to 2.20.7.

**Tested: static checks only.** Nothing in 2.22.0.1 has run in the game or on a test server; it was reasoned from the
12-17 server log and the decompiled vanilla code. check-all: four builds against game 1.15.40.0 and LuaCs 1.0.125, the
binding check, 117 patches on 90 methods all found, structure, lint, XML, the digest self-test.

### Fixed
- **The enemy submarine's crew counted as ours.** CWP treated "a second main sub" as PvP and then counted both teams as
  its crew. But an enemy-submarine mission also fills that slot (vanilla `SubmarineEncounterMission` sets
  `Submarine.AnotherMainSub`), so on 12-17 CWP handed the enemy crew sidearms, sorted their pockets, gated their turret
  fire, treated them as patients and never counted them or their sub as a threat (the round-start self check said so:
  「近身協同（Team2）…被當成船員」). Now both teams count as ours only in a real PvP round. Switch:
  `<CombatFixes encounterteam>`.
- **Nobody goes outside while an armed enemy sub is near.** Two welders were shot dead outside the hull by the enemy
  coilgun. Vanilla welds hull breaches from inside; they got out through vanilla's find safety, which lets a bot in a
  diving suit take a path through the outside. Now, while a hostile craft with a working turret is within `stayrange`
  (80 m), or our crew was shot from a hostile craft in the last `stayhold` (30) seconds, no bot path leaves the hull,
  bots already outside are called back in (「敵船在開火，我先回船內！」), and CWP's outside welding waits. Exempt: a
  player's escort order, an outside rescue of a downed crewmate, and a bot cutting its way back in. The console says when
  the window opens and closes ([CWP 不出艙]). Switches: `<CombatFixes stayinside stayrange stayhold>`.
- **Giving up good gear no longer leaves the giver much worse off.** On 12-17 a bot took off its Combat Engineer suit for
  a crewmate and ended up in a cook's outfit (rating 19.8 → 2.8). Now a bot yields an item only if what it changes into
  is about as good (it loses at most 25 % or two margins), or, when it isn't front line, if the other gains at least
  twice what it loses. It also doesn't yield an item that would then be kept for a front-line fighter (who on 12-17
  never took it), and others don't count an item kept for a fighter as theirs. The console says why
  (「X 不把 … 讓給 Y：…（fairyield）」). Switch: `<GearFixes fairyield>`.
- **A bot brings a diving suit to a player who has none.** On 12-17 the captain died of pressure without a suit; the
  buddy-aid errand only started once the room was already lethal and found no suit with a tank. Now, when a conscious
  player on our sub has no diving suit worn or carried and their room is lethal or will be within `playersuitahead`
  (120) seconds, the nearest free bot fetches a suit, puts an oxygen tank in it if it has none, and gives it to the
  player (into their inventory, else at their feet). One bot per player, through the usual buddy-aid errand; it never
  takes a suit from anyone. Radio: 「[player]，你沒有潛水衣，我去拿一件給你！」. Switches:
  `<ShipFixes playersuit playersuitahead>`.

### Not changed, noted
- An intact or damaged wall section stops projectiles until it is fully destroyed (see
  [VANILLA-NOTES](docs/VANILLA-NOTES.md)); the welders were hit while outside.

## [2.22.0] - 2026-12-17

The first step of the 2.22 whole-ship design ([design](docs/design/2.22-DESIGN.zh-TW.md), Traditional Chinese): "the
skeleton, plus sinking and air". The ship is described as 14 domains, each answering five stages (prepare, detect,
respond, recover, report), with one ledger of countdowns and stocks and three read-only invariant monitors. Behaviour
changes in four places only: ballast breaches are no longer deferred while the sub sinks too heavy, the autopilot takes a
sinking sub up when nobody is at the helm, air and lethal pressure are on the sub alert (plus an air need for the oxygen
generator), and the casualty retreat is a state machine with timeouts. Each has its own switch (true = new, false =
2.21.3), all on by default, and **`cwp_board legacy` still puts the whole round back to 2.20.7**. The 2.20.7 paths and
every earlier fix switch are kept (removing them is planned for 2.22.7).

**Tested: static checks only. 2.22.0 has never run in the game or on a test server.** Four packages built in parallel,
each through check-all, an integration, then one review round on the whole (16 findings, two of them duplicates:
all fixed, three of them only in part, see "Review fixes"). check-all: four builds against game 1.15.40.0 and LuaCs 1.0.125, binding check (247 types, 1400
members, none missing), 116 patches on 90 methods all found, structure, lint, the new semantic rules CWP100/CWP200, XML,
the digest self-test. The design's three-minute ascend scenario was dropped; whether the server's helm write really
drives the ballast pumps and reaches the clients was answered from the decompiled vanilla code instead (below).

### What you notice
- **A sinking sub with nobody at the helm goes up.** When no player is at the nav terminal, no bot is under a steer order,
  the sub is too heavy and sinking, and either the crush depth is less than `ascendat` (600) seconds away or more than
  `ascendflood` (half) of the dry rooms are under water, the autopilot keeps a position 20 m above the sub, which empties
  the ballast. On the radio, once per sinking: 「船在下沉，我把船往上開！」. Touch the helm and you have it back at once
  (「[you]，船交給你開了；剛才船在下沉，我在往上開。」); CWP keeps off it until you have been away 10 s. With no power or a
  broken terminal it says it can't. It ends when the sub has stopped sinking for 5 s (60 s while still too heavy) and
  goes back to holding position; within a minute of that only a short crush clock starts it again.
- **Ballast breaches are sealed while the sub sinks too heavy.** Before, a sub already too heavy read the crush clock
  against the 300-second buoyancy line and deferred its ballast breaches (12-10: 8 breaches into ballast tank B
  "先不派人補" at 1712 s to crush depth).
- **Air and pressure on the sub alert.** "X 一帶空氣 N 秒" and "Y 將有致命水壓（N 秒）" (within 5 minutes, rooms the crew
  knows; "空氣不夠了" / "已經是致命水壓" once it is happening). A room with people in it and under 2 minutes is said on
  the radio, once per room per episode (decision D7); everything else only on the alert and in F3.
- **A worn or broken oxygen generator during an air countdown starts damage control**, so the air duty repairs it; a
  generator without power while the reactor is out sends someone to the reactor.
- **The wounded don't flip back and forth.** Back to work only after vitality has stayed `casualtymargin` (10) points
  above the wounded line for `casualtysettle` (20) s; a bot whose way to the medic really is blocked asks for help once.

### Switches (false = 2.21.3)
- `<ShipFixes ballastsinking ascend ascendat ascendflood airalert airneed>`; `<CareFixes casualtymachine casualtysettle
  casualtymargin>`. `<Helm enabled="false">` also keeps the ascend off the helm. All are listed in the round-start line
  and turned off by `cwp_board legacy`.

### New, read-only
- **`cwp_matrix`**: the capability matrix, 14 domains × 5 stages, each cell ● (covered), ◐ (partly), ○ (vanilla only),
  ✕ (missing) or 關 (switched off); `cwp_matrix <domain or number>` prints a row's reasons, `cwp_matrix 全部` all of them.
  The table is made from what the code answers each second, not written by hand.
- **`[CWP 相容] 綁定 N/N`** at load: every vanilla method CWP needs was found; each one that wasn't is a red line naming
  what is switched off. If the C# part didn't load at all, the Lua part prints a red line at round start (and tells the
  host in multiplayer).
- **Invariant monitors** (`[CWP 稽核]【不變式】`, red; `inv=N` in `[CWP RESULT]`): I1 every air, lethal-pressure and
  crush-depth countdown within 10 minutes has someone on it or a said reason why nobody can; I2 no state machine run sits
  past its timeout; I5 CWP never changes a device a player is using, or used in the last 10 s, without saying so first.
- `cwp_board check` has four new groups: 全船矩陣, 帳本, 相容與不變式, 船況修正. Only failures print.

### What to watch in F3
- `[CWP 相容] 綁定 N/N` should be green at load.
- When the sub floods: `[CWP 損管] 船已過重下沉：壓載艙破洞照補…`, `[CWP 掌舵] 船在下沉，自動駕駛往上開…`, `停止上浮：…`,
  `玩家接手，交還…`; `[CWP 通報]` with air or pressure items.
- After a fight: `[CWP 狀態] 傷兵 X：退下 → 治療中 → 觀察中 → 在崗`, and no `【不變式】I2` line.
- At the round's end: the `inv=` count. Every `【不變式】` line should map to a known gap; please paste them.

### For developers
- New layers' content: `Domain/Ship` (countdowns, stocks, needs, violations; pure), `Domain/Machines` (the state machine
  spec and the casualty machine; pure), `Board/Domains` (`ShipDomain`, `Stage`, `DomainHost`, `cwp_matrix`),
  `Board/Machines` (`Tracked`, `MachineWatch`), `Crew/Ledger` (`ShipLedger`, `ItemScan`, `PlayerTouch`, `Actuate`),
  `Foundation/Compatibility/Bindings.cs`, `Foundation/Priorities/Bands.cs`, `App/Domains` (the 14 adapters),
  `App/Outcomes` (the monitors). See [ARCHITECTURE](docs/ARCHITECTURE.md#the-ship-domains-and-the-ledger-2220).
- `inspect` has two semantic rules: CWP100 (no 59.x priority literal outside `Bands.cs`) and CWP200 (a stage's note is a
  constant, every domain is created in `DomainList.Create`, no stage is only a `throw`), and a `bands` command.

### Review fixes (same switches)
- The casualty machine forgets the run of a bot that is out cold, paralysed or stunned (vanilla stops its AI then), so I2
  no longer reports it stuck and it no longer says "I can't get through" on waking; "stranded" is said only when the way
  to the caregiver really failed.
- The ascend no longer alternates with the hold while the sub is still too heavy (60 s settle while heavy, a minute of
  hysteresis after it ends); it keeps off the helm with `<Helm enabled="false">`; a calm second doesn't look the helm up;
  only our own crew's steer orders block it (pirates always have one).
- HelmWatch's 2.20 hold no longer shows up as an I5 violation (its own line comes first).
- I1 ignores countdowns beyond the dispatch horizon (600 s), and counts the power duty as holding the air in an outage.
- The air need only looks at countdowns within the horizon and names a worn generator as worn (with its output), not
  broken; a "nobody can" is declared for every room. Countdowns at 0 are said as happening now, not "in 0 seconds".
- The ballast line's episode needs a minute without sinking; the matrix cells say what still runs when a 2.22.0 switch
  is off; the perf self check gives the board and the domains each their own budget.
- Rejected in part: an oxygen generator below vanilla's repair line (80 %) still counts as one to fix (damage control's own
  device rule; changing it would make the need and the threat disagree); the frozen pressure forecast of a known breach in a room nobody looked at for minutes stays (it is
  the forecast from what the crew knows; the self check now counts a known breach as knowing the room); `保養 應對` stays
  ● with `<Upkeep enabled="false">` (repair ranking doesn't depend on that switch).

### Vanilla evidence for the ascend (decompiled, 1.15.40.0)
- `Steering.Update` returns before sending any signal without power. With the autopilot on and no `velocity_in` signal
  for a second it runs `UpdateAutoPilot`; with a position to keep, `TargetVelocity` moves toward
  `GetSteeringVelocity(pos, 10)` (full length for a target more than 500 units away). Every frame it sends
  `velocity_y_out = lerp((neutral ballast × 100 − 50) × 2, −100 × sign(y), |y| / 100)`; a pump's `set_targetlevel` makes
  that its target level `InverseLerp(−100, 100, v) × 100`, so a full "up" is 0 %: the ballast is pumped out.
- Manual steering moves `TargetVelocity` toward the player's input every frame, so the ascend writes `AutoPilot`,
  `MaintainPos` and `PosToMaintain` instead. In multiplayer `unsentChanges` makes the terminal send a server event (at
  most every 0.1 s) carrying the autopilot and the position; the pumps and the sub are simulated on the server. A
  client at the terminal overwrites the autopilot through `ServerEventRead`: that is the hand-back.
- The ascend needs the helm's `velocity_y_out` wired to the pumps; `cwp_board check` fails "A2 上浮：駕駛台的
  velocity_y_out 接到泵浦" on a sub where it isn't.

### Known issues
- Nothing here has run in the game. The thresholds (`ascendat` 600, `ascendflood` 0.5, the 60 s heavy settle, the 5 s
  helm-write hold in I1, `casualtysettle` 20, `casualtymargin` 10) are reasoned, not measured.
- The ascend only goes straight up: it doesn't avoid terrain, ice spires or a cave ceiling on the way, and doesn't
  continue a voyage afterwards (2.23). A sub whose helm isn't wired to the ballast pumps doesn't move.
- Nobody evacuates a room or shuts doors before lethal pressure (2.22.1); a load starved of power for a reason other
  than the reactor is only declared (2.22.1). A stranded casualty is only recorded as a carry need; nobody takes it
  before the care plan (2.22.4).
- The air need treats an oxygen generator below vanilla's repair line (80 %) as one to fix, as damage control already
  does; its output only falls with the condition squared, so the line says how much it still gives.
- The pressure forecast of a room uses the water the crew last saw (unseen = dry), so a known breach in a room nobody
  looks at keeps the same forecast until someone does.

## [2.21.3] - 2026-12-17

Comes after the 2.21.1 (medical, scanners, gear), 2.21.2 (Team2 enemies, surgery for players, operating tables) and
2.21.2.1 (game 1.15.40.0) hotfixes below and keeps them.

Fixes for what 2.21.0's work board got wrong, a fire clock and real clocks for repairs and doors, and a round record that
says which mechanism decided and how the round ended. Three new features from the 12-10 game: fire coordination when
crewmates fight hand to hand, the combat loadout and its change back, and armour rated by the fight's threats (switch
false = 2.21.2). Every behaviour fix has its own switch (true = the fix, false = 2.21.0), all on by default, and **`cwp_board legacy` still puts the whole round back to 2.20.7**, the
2.21.3 fixes and the 2.21.1/2.21.2 hotfixes that have a switch included (the few hotfixes without one stay on; the
console line names them). The line "一群廢物，我去啦。" is unchanged.

**Tested: one test-server run, before the last fixes; not in a played round.** The 2.21.x fixes: five packages and an
integration, each through check-all (four builds, binding check, structure, lint, XML, the digest self-test), then two
review rounds on the whole (30 and 23 findings, all fixed or answered). Fire coordination, the combat loadout and the
ratings: three packages built in parallel (the ratings twice, R3's build kept), each reviewed, an integration, two review
rounds on the whole (31 and 25 findings, all fixed or answered), then every row of the 43-row scenario table walked
against its code and monitor (eight gaps closed).

Then one run on the dedicated server, **game 1.15.38.1**, no players, K-01 Nautilus, 6 bots, full physics forced
([TESTING](docs/TESTING.md#the-tangle-scenario-2213)):
- `cwp:selftest`: **1133 passed, 10 failed**; the live check (`cwp_board check`): 128 passed, 13 failed (board, roster,
  idle test, medicine, fire coordination, ratings). Every red line was traced: one stretcher bug, two combat bugs, the
  rest checks or lists that were wrong (see "After the test-server run" and "Medical" below).
- `cwp:scenario tangle gear` (new rules): **no round fired into a tangle** in any phase (`纏鬥中擊發 0`, G fired 96
  rounds). Phase 1: A shot back within 0.2 s of a blow up close (it took 17.6 s to get clear) and never swung after
  stepping aside, but G held for **16.3 s**
  (limit 15) and fired **17.5 s** after the lane first cleared (limit 5): both failed. 2a passed (no assist from the near
  side). **1b, 2b, 3 and 4 were `無效`**: the boarder hit nobody within 10 s, because A had been down since phase 1 and F
  since 2a; phase 3 also set F's vitality to −22 % instead of 40 %. **The combat loadout never armoured anyone**: the
  boarding trigger fired, but the boarder stood 2–3 rooms away and the planner rightly refused the trip three times as
  too late ("來不及", contact 4–7 s), so the change back was skipped too. Result 7 passed, 3 failed, 4 invalid; tangled
  92 s, held 67 s, worst deadlock 16 s.
- `cwp:scenario tangle off` (the 2.21.2 baseline, same round): only two bots were aboard and on their feet (the guard
  was outside), so G was the assistant, in another room (11.7 m wide against 7.7 m), and only phases 1 and 1b ran: no
  round into a tangle, tangled 58 s, held 12 s, worst deadlock 8 s, G fired 8 rounds, its first round 4.8 s after the
  lane cleared. Not a like-for-like comparison.
- The log ends before a round report, so there is no `[CWP RESULT]` line.

Fixed after the run **without running it again**: the stretcher upstairs (`dragpath`), flank posts whose walk went through
the enemy's room (`flank`), the assist's swing judged blocked by a crewmate behind the enemy (`meleeassist`), the wrong
checks and lists, and the scenario itself (how a clear lane and a deadlock are timed, wounds healed before each phase,
phase 3's vitality, where the gear boarder stands). G's long hold and late fire were not changed: whether they were the
old measurement or a real hold needs the next run. check-all ends `CHECK OK` against game **1.15.40.0** (116 patches on
90 methods); nothing has run on 1.15.40.0 yet.

### What you notice first
- **A bot that can't get there says so, and another one goes.** A holder that has walked three times its estimate
  (+ 10 s) and hasn't got closer for 10 s says "我過不去那邊，換人吧。", the task goes to someone else, and it doesn't get
  that task back for 30 s. Fetching a suit or a tool for the work, or being sent by vanilla to something more urgent,
  doesn't count as stuck; a bot nobody could replace keeps the task (one shadow line).
- **Small crews hardly refuse, and refusals don't name anyone.** With three bots the crew almost never refuses (the
  shaken, exhausted and stress thresholds scale with the strength); a refusal gives the bot's own reason instead of
  guessing "[who] 可以去"; "怪" is now "敵人".
- **Fires by how fast they turn bad.** A fire close to an open gap, something that explodes, a critical device or a
  person is urgent; a small fire in an empty room behind shut doors can wait (`[CWP 火災]` says how its clock was
  estimated). A routine repair or door job no longer acts as if the ship had 60 s left: still never refused, but it no
  longer pulls a bot off work with a real clock.
- **The radio catches up.** A bot that comes to, puts its headset back on or comes back in range learns what was said on
  the radio meanwhile. While you are outside or at a station, the sub alert you hear also tells every bot that receives
  it; you hear the same as in 2.21.0.
- **"人手不足" comes from someone it is true of:** a free bot aboard with no order, now also on crews of more than six;
  "我要晚 N 秒才到得了，誰比較近？" from the bot that will be late; "我先放著" only when new critical work comes in.
- **Care:** a patient sliding out of the bed's reach during surgery gets 6 s and is pulled back instead of the operation
  stopping after 3 s; the reactor warden leaves to operate only to save a life and says "先去開刀，反應爐交給 X。"; a bot
  that fled a fire or followed your order is no longer put on the 20 s "took it and didn't come" back-off.
- **Stations:** a seated gunner puts the suit on by its own walk to the suit + 20 s instead of a fixed 90 s, and at once
  when the suit's room or the way there is running out of time; the gunners keep facing where a sonar contact was for
  60 s; an extinguisher is no longer put away while its bot is still fighting the fire.
- **Fewer hitches** from the restock's whole-sub scans (47–165 ms in the 2.20.7 log).
- **Nobody shoots into a wrestling match, and the wrestler gets help.** While a crewmate is hand to hand with a boarder,
  the shooters hold fire, keep their distance or go round to another door; a guard with a baton or a knife on the far
  side joins in ("我上去幫[name]！"); a crewmate who is losing is called back ("[name]，退開！我來打。"); an assistant or a
  medic steps out of an armed boarder's way ("我退開，你打！") and fights back only when grabbed or cornered.
- **Guards armour up when there is time, and change back.** Boarded, or a hostile crew's craft closing: the guard (with
  no guard, the bot first in `<Arm rank>`) puts on the best armour and helmet nearby if it gets there before the enemy
  ("敵人還要一陣子才到，我先去穿[item]。"), and after 90 quiet seconds changes back and puts the armour in its cabinet
  ("打完了，[item]放回去。"). Medics and mechanics stay light. Armour is rated against the hostiles of that fight.
- **A round report in the console:** one light-green line when the round starts (version, sub, crew, every switch) and a
  short report when it ends; during the round a red or orange `[CWP 稽核]【…】` line only when something went wrong,
  naming the mechanism that acted.

### After a round: what to paste
At the end of every round CWP prints, in light green:

```text
[CWP 回合] 開始：CWP 2.21.3｜船 …｜bot 4、玩家 1｜工作板 …｜心智 強度 0.20｜2.21.3 修正：交班 結束原因 開、…
[CWP 回合] 結束：CWP 2.21.3｜船 …｜長 42 分 10 秒｜bot 4、玩家 1
[CWP 回合] 自檢：2.21 檢查：通過 84、沒對象 1（遠射）、失敗 0
[CWP 回合] 傷亡：死亡 0（沒有）｜倒下 1 次｜記錄的損失 0
[CWP 回合] 例外：沒有
[CWP 回合] 稽核：沒有異常｜監看：時鐘監看 看了 2400 件、…
[CWP 回合] 報告：…
[CWP 回合] 計數：交班：到達÷預估 中位 1.30 最大 2.90（14 筆）｜…
[CWP 回合] 效能：單次最長 12.3 毫秒（…）｜…
[CWP RESULT] v=2.21.3 lc_fail=0 lc_none=1 lost=0 exc=0 perf_max=12.3@schedule audit=0
```

The first line comes when the round starts, the rest when it ends. Paste the `[CWP 回合] 開始` line, the block from
`[CWP 回合] 結束` to `[CWP RESULT]`, and any `[CWP 稽核]` and `[CWP 例外]` lines of the round. For a long log, `python -I tools/digest.py <log>` prints the same per round in at most 80 lines. How to read the last line:
`lc_fail` failed live checks (the red `[CWP 自檢]` lines name them; −1 = the check didn't run), `lc_none` parts with
nothing to check this round, `lost` deaths and losses recorded, `exc` exceptions CWP caught, `perf_max` the longest single
call in ms and its part, `audit` anomaly lines; ` legacy=1` at the end means the round ran `cwp_board legacy`. A monitor
listed as "看了 0 件（輸入 N 件，資料可能接錯）" had input but looked at nothing: please report it.

### Added / changed
- **Audit and round report** (new `<Audit enabled lines>`, read-only): a round-start line (version, sub, bots and
  players, the board's mode, the minds' strength, every 2.21.3 switch); during the round, only anomalies, as
  `[CWP 稽核]【category】…（機制：…）` once per thing per round: 【失手】 (a death, a reactor out of fuel, a room more than half
  flooded, with who was idle), 【傷亡】 (where, cause, suit, task, lease and order; a lost patient adds the care evidence),
  【命令】 (an order still not followed after 10 s), 【重複】 (a bot and a player on the same breach or patient for over 5 s),
  【時鐘沒人扛】 (a running clock nobody holds while the nearest idle bot can't make it anymore), 【例外】, 【不一致】, 【影子】.
  At the end, `[CWP 回合]` lines (live check, losses, errors, audit, counts per mechanism, perf) and one ASCII
  `[CWP RESULT] v=… lc_fail=… lc_none=… lost=… exc=… perf_max=…@… audit=…`. `[CWP 例外]` names the site, the count, the
  type and three stack lines; `[CWP 效能]` covers the last N seconds and names the slowest part; `cwp_status` has an audit
  line; the live check counts groups with nothing to check ("沒對象") and a group that throws as one failure.
  `tools/digest.py` summarises a console log per round (check-all runs its self-test on de-identified samples).
- **Roster check stricter:** a player in the same room no longer explains a roster difference by itself; only a player
  doing the same kind of work does. Expect a few more "無法解釋" lines in the first round.
- **Leases** (`<HandoverFixes>`): a lease ends with its cause, and owners penalise only a holder who didn't come or got
  stuck (`endcause`; journal lines end with "｜原因：…", also in `cwp_board why`); absence adds up within a window instead
  of starting over on each resume, so a flickering holder hands over (`budget`, `budgetwindow`, `budgetseconds`); a held
  lease's worth is computed again on each re-ask (`worthagain`); the arrival watchdog is live: travelling longer than
  `watchfactor` × the first ETA + `watchslack` without getting closer hands over and says "我過不去那邊，換人吧。", and the
  same bot isn't given that work again for 30 s while someone else can do it (`watchdog`; false = measured only); vanilla's
  Selected/Deselected/Completed/Abandoned events update presence, and a lease whose objective vanilla completed or
  abandoned ends at once (`selected`); the backlog is reported on crews above `smallcrew` too (`backlogall`) and said by a
  free, unordered bot aboard, a late task by the bot scheduled for it, "我先放著" only for new critical work (`backlogspeaker`,
  `leftgap`); a parked fire-team or damage-duty claim no longer holds the whole vanilla loop at 20 (`claimspecs`). The
  watchdog doesn't count fetching a suit or tool for the work, a current suit-up or own care, a shared vanilla loop (fire
  team, damage duty, treatment) at work on another target, or other work vanilla ranked higher as stuck (a loop walking to
  the lease's own target is measured), and keeps a stuck holder nobody could replace (one shadow line); the absence budget
  hands over only an absence that is the holder's own (stuck, no-show): time under an order, a reflex, more urgent work or
  the rules isn't counted and the lease is kept; a medic called to another, more urgent patient by vanilla's rescue loop,
  or a lease the mod's own rules put at 0 ("規則不讓做"), isn't penalised, but vanilla's own 0 (a patient it gave up on) is
  stuck; a bot that could take an unchecked task itself (an open offer, a large crew's row) isn't the one to say
  "沒人走得開", while one on work at least as important can. The
  draft's `nansite` switch is gone: on that path a task without a room was never beyond the leash.
- **Damage control** (`<DamageFixes>`): repairs and doors carry their real clock instead of a fake 60 s and stay
  undeclinable and, like the fake clock did, not held back by a bot's minimum tenure (`realclocks`); a fire's clock is a proxy from its size and growth and the distance to an open gap, an
  exploding item, a critical device or a person it threatens (not one fighting it), at most `fireclockmax` s, with a
  `[CWP 火災]` line (`fireclock`); the fire team and the dispatch count only members whose claim was granted and replace a
  refused one; a member refused for a damage duty the fire outweighs stays on the team, counted, a moment while the
  dispatch lets the duty go, and one whose duty is worth more stays on it (`teamleased`); threats and
  fires nobody was sent to are on the board as read-only open offers, so the backlog and the clock watch see them; the
  dispatch and the fire team still decide (`openoffers`).
- **What the crew knows** (`<KnowingFixes>`): someone who comes to, puts the headset back on or comes back in range
  catches up on what was broadcast (`catchup`); the sub alert counts as telling: the speaker and everyone who receives it
  on the radio learn its news, also when its chat line is muted, and what you hear is unchanged (`alerttell`). The alert's
  fires, breaches and boarders are ones a crewmate already knows, so this spreads them to bots that missed the general
  broadcast; an unseen fire is in neither (only the downed are named from the truth); the
  parasite is named only above vanilla's icon threshold, not from 5 % (`parasite`); a room nobody has seen for 60 s keeps
  its last water and air for `stalehold` s (300), then is unknown, not dry (`stale`).
- **Care** (`<CareFixes>`): the 20 s "took it and didn't come" back-off and an errand's timeout only for a real no-show
  (not a reflex, an order or something more urgent) (`treatbackoff`, `errandlapse`); surgery, lending and the husk cure
  pick through the roster, and a warden goes to operate only for a life (an urgent operation, a patient with a death
  clock), saying who has the reactor, and a surgeon at work isn't picked as warden (`surgeryroster`,
  `lendroster`, `huskroster`); a patient drifting out of the bed's range gets 6 s and is pulled back instead of aborting
  after 3 s (`bedrange`). Read-only: two caregivers on one patient for over 5 s is a 【重複】 line.
- **Minds and lines** (`<MindFixes>`): the shaken, exhausted and stress thresholds scale with the strength (a 3-bot crew
  almost never refuses; 6+ bots at the default strength as 2.21.0) (`statescale`); a cover request takes the class and
  clock of the work it protects, and only an armed, unshaken bot counts as cover; it takes only a bot on nothing more
  important than Support and not on standby (never off a patient, ship work, a gun, the helm or the watch), nor a warden
  off the reactor (`coverclass`); a refusal no longer
  guesses "[who] 可以去" (`noguess`); no space between CJK text and a filled-in Chinese name or room (`cjkspace`). Without a
  switch: "怪" is now "敵人" (monster → enemy), and `<Speech mute>` also takes the Chinese topic names. A round-end line
  shows what personality cost (refusals by reason, how long until someone took the work), also in `cwp_board minds`.
- **Stations and logistics** (`<StationFixes>`): a seated gunner puts the suit on by their own route time + 20 s instead
  of a fixed 90 s, checked again after a new breach, and goes at once when the suit's room or the way there is running out
  of time (`suitlead`); a parked gun lease isn't "at a post" for picking hands, while the gunner's rescue cap stays so the
  park can resume (`gunpost`); a
  sonar contact tells where to look for `trackseconds` s while firing, the alarm, a second gunner and the battle-value watch
  still need one seen within 15 s (`track`), and a
  creature vanilla hides from the sonar isn't "seen on the sonar" (`sonarhide`); 2.21.0's recall rules for empties now
  have a switch, the undocking line included (`recall`); three content caches (battery cells, ammunition spawns, fuel-rod
  recycling) are rebuilt every round (`contentcache`); the restock's whole-item scans use an index by prefab and spread
  their expiries (the 47–165 ms hitches) (`perf`); an extinguisher isn't stowed while its bot is still fighting the fire
  (`stowfire`). The warden still burns every rod to 0; yielding to a Level-1 breach is only counted (shadow).

### New: fire coordination, combat loadout, armour ratings
- **Fire coordination when crewmates fight hand to hand** (new `<CombatFixes>`; 12-10: the guard emptied an SMG into a
  boarder the assistant was wrestling, 15 friendly hits). 2.21.2's zero-tolerance hold and the shooter cap stay. Now a
  held shooter with a melee weapon, on the far side and close, helps hand to hand (`meleeassist`); the others keep
  `standoffrange` away (`standoff`), back off when too close (`backoff`), go round to another doorway instead of piling
  into one, never the opposite one (`flank`), or take another intruder when the target already has its shooters
  (`retarget`). Non-combat roles don't wrestle an armed boarder while someone shoots at it: they step out and say
  "我退開，你打！", and still defend themselves when grabbed, chased or cornered (`standaside`; `standasideall` for every
  enemy, off by default). A shooter calls back a tangled crewmate who is hurt or losing, and fires once the lane is clear
  (`callback`). A shot vanilla holds itself counts as a hold (`holdsee`). Log `[CWP 協同]`; anomalies 【誤傷】【協同】
  【僵持】【交叉火線】【擠在門口】.
- **Combat loadout** (new `<GearFixes>`): when boarded, or a hostile crew's craft will reach us within `approachwindow`
  seconds, the fighters (security; with none, the bot first in `<Arm rank>`) put on the best armour and helmet nearby,
  only when the walk and the swap end `margin` seconds before the nearest known hostile can reach them or the armour and
  the way doesn't pass an intruder's room; never while engaged, wounded, at a turret, under an order, in a diving suit or
  a wet room; weapons first. Medics and mechanics stay light. After `restoreafter` quiet seconds (never before the
  armory's weapon return), out of danger, the bot changes back: the everyday garment on, the armour into its home
  cabinet, pockets moved both ways (nothing left on the floor; a lost item is put back and reported). A fight within
  `flapwindow` after a change back makes the next one wait `flapquiet`. A monster alarm armours security only with
  `alarm="true"` (off by default). Log `[CWP 戰備]`; anomalies 【戰備】.
- **Armour ratings for a fight** (`<GearFixes rating firstpick>`): protection weighed by the known hostiles (boarders:
  gunshots and blades; husks: bites and the infection; monsters: bites and lacerations); vanilla armour doesn't lose
  protection with condition, so condition breaks ties, and a mod item whose effect depends on condition is scaled by it;
  worn-out armour is reported when it comes off (no repair errand). In peace the fighters' top picks are left to them.
  Enhanced Armaments' vests (also holdable in both hands) are rated by their worn slot for the combat loadout only; the
  everyday swaps still leave them alone, as in 2.21.2. No radiation or Ignis Latex gear swap. Log `[CWP 裝備]`.

### Review fixes 1 (same switches)
- **Stand aside** (`standaside`, `callback`): a stood-aside bot defends itself only when hit hand to hand with nowhere to
  go (12-10 again: the first blow after turning away sent the assistant back in with a knife); a shot from afar sends its
  retreat to another room; "chased" means the enemy is after this bot. Only grabbed or cornered may it swing at an armed
  boarder someone shoots; a losing crewmate who is only chased is still called back. A non-fighter holding a loaded gun,
  not wrapped up, isn't made to step aside by distance alone: it backs away firing (vanilla).
- **Melee assist** (`meleeassist`): starts only when a swing from where it would stand isn't blocked by the crewmate
  in the fight, the melee slot is free, a stun baton is charged and (a weak weapon) vanilla calls the enemy close; ends
  after 3 s of refused swings or no swing within `meleestick` ("換近戰被擋"), or as soon as a weak weapon's enemy isn't
  close (vanilla would leave the fight to fetch another weapon).
- **Flank** (`flank`): no post whose walk goes by the enemy's room ("要穿過敵人"); one shooter firing in a doorway and
  one held behind it now counts as a pile-up. **Retarget** (`retarget`): a shooter held 3 s by a tangle also takes
  another intruder nobody fights; none is claimed when its combat on the held one is top-level ("轉目標：上層戰鬥，不改").
- **Combat loadout** (`combatgear`, `approach`): guards armour up when boarded (the fight loop's own combats no longer
  count as "busy"); a `fightintruders` order blocks neither the swap nor the change back; before boarding it waits only
  for a weapon being fetched; a player's gift and several-slot armour stay on; speed and weapons skill are limited over
  the whole body (three pieces added past `combatslow`), and the score costs 1.5 per weapons point; armour the everyday
  swaps can't see (Enhanced Armaments' vests) is never handed to them, is tried again later and carries its change back
  over the round's end (item tag `cwpcombatgear`); a full cabinet takes the armour once the uniform is out; a new fight
  during the return isn't a change back ("fight's over" no longer said); a craft not closing isn't T2.
- **Elsewhere**: a boarder in a burning room no longer shortens the fire clock (`fireclock`); a shot is recorded once
  per round that leaves (the monitors counted frames); two monitors that read back their own enforcer are replaced (M-A2:
  the injury log's melee hits; M-A5c: sampled), and new ones watch a stand-aside that turns to self-defence within 3 s
  and a tangle-held shooter while another intruder goes unfought.

### Review fixes 2 (same switches)
- **Stand aside** (`standaside`, `callback`): a stood-aside bot carrying a loaded gun shoots back at once when the boarder
  hits it up close or chases it ("近身開槍還擊", still no melee; 12-10 again: the assistant was knifed in the back for
  5 s while the guard was held by him and nobody fired); "chased" takes 1 s once the boarder has hit it; chased or
  shooting back, then cornered or knifed with no gun and no way out, it may swing ("自衛升級"); it isn't called back
  while the boarder is on it. When a latch ends, a fight loop's combat gets its first mode back (its cool-down had
  ended it, and vanilla then dropped the boarder from every bot's targets). A blast (a grenade, an explosive round) is
  a hit "up close" only within 1.6 m; a syringe gun is no gun.
- **Melee assist** (`meleeassist`): a crewmate fighting the boarder from the other side no longer blocks the helper's
  swing (it hits the boarder first), so the assist can start at all; a peer's call-back ends an assist at once
  ("被叫退", 10 s before the next), and a helper above 35 % isn't called back for one exchange's loss.
- **Retarget** (`retarget`): a tangle hold sends the shooter to another intruder only after 8 s (counted from its last
  call-back), never while the crewmate wrapped up with the boarder is losing, was just called back or stands aside,
  nor from an assist or a far-side flank; it comes back once that crewmate is losing or hit.
- **Combat loadout** (`combatgear`, `approach`): a bot whose order has a target (60-70, e.g. fight intruders once one is
  known) isn't sent for armour ("命令迎戰中": the trip never ran and held the armour reserved), nor waits for a weapon the
  armory won't issue (armory off, a player's order); a guard held back by arming or a more urgent job keeps its best
  pick for up to 30 s ("留給保安"); a guard standing in as the acting medic still armours and fights; a docked hostile
  craft counts as an approach (fetches aren't dropped at contact). The change back waits while the crew is in combat or
  a known hostile craft is near or docked ("還在交戰", "敵船還在附近"), finishes as soon as its last step is done, holds
  only its own slot (the everyday swaps go on for the others), and hands armour over only when the everyday swaps would
  take it off (not with them off). The speed and weapons-skill limits count the bag and headset too.
- **Ratings** (`firstpick`): nothing is kept for a fighter's slot the planner never changes (a gift, a several-slot
  suit, diving gear); the yield never takes a piece kept for a fighter.
- **Elsewhere**: `cwp_board legacy` (and a settings reload) re-reads the radiation sources aboard (a latex canister was
  called a radiation source in a legacy round); monitors: a stood-aside bot hit while nobody fires (M-A5n), a boarder
  dropped from every bot's targets (M-A5t), a gear trip that isn't current for 10 s (M-B2), and two false alarms fixed
  (M-A5f flagged the 2 s self-defence the rule allows; M-A4p paired a cap- or tangle-held shooter with a firing one).

### Scenario gaps (same switches)

Every row of the 2.21.3 scenario table was walked against the code and its monitor; what was missing:
- **Fire coordination** (`retarget`): a retarget ends as soon as the shooter gets a player order ("轉目標結束：有命令");
  monitor M-A4 also reports a retarget under an order; M-A3's stalemate line says when the tangled crewmate is grabbed.
- **Combat loadout** (`combatgear`, `approach`): no fetch from a room that is flooded, burning, at lethal pressure or near a
  hazard source, and a fetch stops when the armour's room turns so ("東西在危險房間"); the bot's own room is judged the same
  way (it was water only). The return of the armour to its cabinet holds an errand lease like the fetch and the change back.
  Monitors: a fetching bot standing in such a room (M-B2), a fetch replaced by another clothes trip (V17), who moved a
  recorded armour out of its slot (M-B8: diving gear, a player, the holder, the everyday swaps, or unknown), and a hostile
  craft within 30 m whose crew nobody tracks, so the approach trigger can't fire for it (M-B10, "敵船沒被追蹤到").
- **Lint**: R6 also checks the combat loadout's armour home (`CombatGear.Restore.cs` `HomeOf`).

### After the test-server run (same switches; not run again)
- **Flank posts** (`flank`, bug): the "no walk through the enemy's room" rule only measured how close the walk came to the
  enemy itself, so in a big room the walk passed through it anyway (K-01: 反應堆機房, 下層對接艙口, 槍炮庫). A post is
  now refused when the shortest walk to it, avoiding the enemy's room, is longer than the plain one (hull chart:
  `HullGraph.SecondsAvoiding`).
- **Melee assist** (`meleeassist`, bug): a crewmate wrestling the boarder from the other side was counted as blocking
  the helper's swing when part of it stuck out beyond the boarder's collider; the boarder's body now covers it from
  head to feet, so the assist can start where the rule meant it to.
- **Checks that were wrong** (no behaviour change): S-CC 5 put the shooter at the gap's centre, which counts as the
  enemy's room (now the next room); S-WR 5 called Enhanced Armaments' four diving suits unexplained (they are real
  pressure suits; "潛水裝" is accepted when the definition itself gives pressure protection); the errand-lease check
  flagged a lease that had just ended and whose clean-up runs on the holder's next step (now "ending" for 10 s, an
  error after that: "收尾一直沒跑"); the roster check compared the gunner planner's verdict with its whole old test
  instead of the part the roster also asks (Hal Planck on a 59.5 armour trip was "不一致" although the planner never took
  him; the decision and the warden's tether line are unchanged); the board's tick cost counted the round's first tick
  (61 ms: the chart's first build), now only ticks after the warm-up, naming the slowest tick and part; the board's
  sweep and invariants have their own perf parts.
- **The tangle scenario**: a clear lane is now nobody tangled, G armed on the boarder and seeing it, no crewmate near
  the line of fire and the shooter cap not full, and G's wait is timed per clear stretch (a 0.1 s gap had counted as
  "clear"); held and deadlock are counted the same way with the switches off, so `off` is comparable; every phase starts
  with the bots' wounds healed, and a phase whose G or target is dead is `無效`; phase 3 measures what one strength of
  internal damage costs before setting 40 %; `gear` puts the boarder in the dry room farthest from G and the armour by
  the hull chart (the test clock only when even that leaves no margin) and names the planner's verdict when the trip
  fails.

### Medical: the first test run's red lines
Checked against the decompiled Neurotrauma CS 2.1.1 and vanilla; four were checks or lists that were wrong (also in 2.21.2.1),
one was a real bug:
- **Stretcher to a bed or medbay upstairs** (`dragpath`, bug): with nobody carrying the downed patient yet, the drag route
  was searched with the patient's own path finder, and vanilla refuses every ladder up to someone who can't interact, so
  the stretcher never took anyone to a bed above them ("走不到那裡（找不到路）"). Now the nearest crewmate who can climb
  finds the way.
- **Drug markers aren't illnesses**: Neurotrauma's `afstreptokinase`, `afpressuredrug` and `afimmunosuppressant` (the drug
  still in the body, -0.25/s, no vitality cost, nothing lowers them) are `<Ignore>`d in medical.xml; the medicine check
  S1 called them untreatable.
- **Gangrene**: medical.xml's `<Chronic from="1">`/`from="15"` (recedes below 15, only an amputation above, which bots
  never do) now counts for S1 and `cwp_medical`; only a `<Chronic>` without `from` did.
- **Thiamine check**: it still asked for the organ-damage `<Chronic>` 2.21.1 replaced with deusizine; the rows were right.
- **AutoPulse**: its 0.0009 for a respiratory arrest is a token CWP never reads (`ItemCatalog.NegligibleSuitability`); its
  code only works on a cardiac arrest, so the life-saver check no longer asks for it.
- **`<Salvage>`**: `monstermeat` (vanilla food), `mantisroe` and `molochmilk` (food with Home & Harbor) removed; anything
  usable from the health screen was never salvaged anyway.

### Switches (old behaviour)
- Everything at once, for the round: **`cwp_board legacy`** (now also every 2.21.3 fix off, and the 2.21.1/2.21.2
  hotfixes that have a switch: `<Surgery players prep>`, `<Scanner spares players>`, `<Outfit overprofile yield>`,
  `<Hazards emitters>`, `<Medical verify>` and `<CloseCombat tooclose>`; the round-start line says
  "2.21.3 修正：本回合 legacy，全關" and `[CWP RESULT]` ends with `legacy=1`). The next round reads `priorities.xml` again.
- Per fix, an attribute set to `false` gives 2.21.0's behaviour (the numbers are the defaults):
  - `<HandoverFixes endcause budget budgetwindow="60" budgetseconds="20" worthagain watchdog watchfactor="3"
    watchslack="10" selected backlogall backlogspeaker leftgap="60" claimspecs />` (`watchdog="false"`: measured and
    written as a shadow line, never handed over)
  - `<DamageFixes realclocks fireclock fireclockmax="120" teamleased openoffers />`
  - `<KnowingFixes catchup alerttell parasite stale stalehold="300" />`
  - `<CareFixes treatbackoff errandlapse surgeryroster lendroster huskroster bedrange dragpath />`
  - `<MindFixes statescale coverclass noguess cjkspace />`
  - `<StationFixes suitlead gunpost recall contentcache perf track trackseconds="60" sonarhide stowfire />`
  - `<CombatFixes meleeassist assistrange="400" meleestick="6" standaside standasideall="false" callback
    callbackhurt="0.5" standoff standoffrange="350" backoff flank flanktime="12" retarget holdsee />` (false = 2.21.2)
  - `<GearFixes combatgear approach approachwindow="120" alarm="false" margin="8" maxtrip="40" gainmin="8"
    combatslow="0.45" priority="59.5" restoreafter="90" flapwindow="60" flapquiet="240" brokenat="5" rating firstpick />`
    (false = 2.21.2; `combatgear="false"` stops new swaps, armour already on still changes back)
- The audit (new, read-only, never changes what a bot does): `<Audit enabled="true" lines="problems" />`.
  `lines="all"` also prints every count as it changes, `lines="off"` records and prints only the round lines
  (`cwp_status` shows the audit either way), `enabled="false"` records nothing and prints no round report.
- `<CloseCombat tooclose="true">` (new): 2.21.2's hold for a crewmate wrapped up with the target or close in front of the
  muzzle (false = 2.21.1).
- Without a switch: "怪" → "敵人" in the lines, `<Speech mute>` taking the Chinese topic names, the stricter roster check,
  and the new formats of `[CWP 例外]`, `[CWP 效能]` and the live check's summary.

### Console and patches
`cwp_board check` has a "2.21.3 修正" group (the fire clock's content, the parasite threshold, every switch written in
`priorities.xml` and its element read, a legacy round all off together) and three new groups "近身協同", "戰備換裝" and
"裝備評分"; the dev scenario `cwp:scenario tangle [off] [mortal] [gear]` replays the 12-10 fight. Lint R15
(`AIObjectiveCombat.Mode` written only by the stand-aside latch and the casualty retreat) and R16 (the clothes swap called
only by the clothes trip and the combat change back). The summary counts parts with nothing to check ("沒對象").
`cwp_board why <name>` and the `[CWP 交班]` lines end with "｜原因：…"; `cwp_board minds` shows what personality cost this
round; `cwp_status` has an audit line. New log tags: `[CWP 稽核]`, `[CWP 回合]`, `[CWP RESULT]`, `[CWP 例外]`,
`[CWP 火災]`, `[CWP 感知]`, `[CWP 協同]`, `[CWP 戰備]`, `[CWP 裝備]`.

**Patches:** 116 on 90 methods (`tools/patchlist.txt`); the four new ones are fire coordination's, on
`AIObjectiveCombat` `Attack` (postfix), `Act` (prefix), `Engage` (prefix and postfix) and `GetPriority` (postfix). The only new contact
with vanilla is that a lease listens to its objective's own `Selected`, `Deselected`, `Completed` and `Abandoned`
events (`<HandoverFixes selected>`); the handlers only write fields. The only new thing written into a save is the item
tag `cwpcombatgear` on combat armour still worn at the round's end (its change back goes on next round).

### Known issues
- Fire coordination, the combat loadout and the ratings ran once, in the test-server scenario on game 1.15.38.1, before
  the fixes above; nothing was run again after them, and nothing on 1.15.40.0. What that run showed: no round into a
  tangle and a stood-aside assistant that shot back, but in phase 1 the guard held 16.3 s and fired 17.5 s after the
  lane first cleared (by the old measurement; the hold itself wasn't changed). Not seen working at all yet: the melee
  assist from the far side (2b), the call-back (3), three shooters on two boarders (4), the close shooter's standoff
  (1b), **the combat loadout actually putting armour on** and its change back, the flank walk against vanilla's own
  follow and back-off, T2 (a hostile craft's crew must be a tracked contact). A second run of `cwp:scenario tangle
  gear` and `tangle off` should come first. In the first real rounds look for `[CWP 協同]`, `[CWP 戰備]`, `[CWP 裝備]`,
  the 【誤傷】【協同】【僵持】【交叉火線】【擠在門口】【戰備】 lines and the `近身協同` / `戰備換裝` counts in the round report.
- The `off` control picks its cast from the bots inside and on their feet when it starts; after `gear` the guard may be
  outside or down (in the first run it was outside, so only phases 1 and 1b ran). Wounds are healed only at each phase's
  start, not before the cast.
- The stretcher fix (`dragpath`) and the medical list changes were checked against the code and the decompiled mods
  only; the self test that caught them wasn't run again.
- Left open after the scenario walk: the armour fetch checks the armour's room and the bot's own, not water along the way
  (monitor M-B2 reports a fetching bot standing in a wet room); a helmet and a vest in one cabinet are two trips, not one;
  worn-out armour is reported when a change back finishes, not when the armour is handed to the everyday swaps; M-B10
  ("敵船沒被追蹤到") only reports a hostile craft whose crew nobody tracks and doesn't make the approach trigger see it
  (whether a sonar contact should count is a decision still open); a flank may overlap vanilla's back-off for up to
  `flanktime`, a reached post may be picked again after 10 s, the approach trigger stays on while a hostile craft
  lingers, and a bot whose armour return was interrupted fights with the armour in hand.
- Not in 2.21.3 on purpose: no radiation or Ignis Latex gear swap (with the installed content it takes a sealed mask and
  a hazmat uniform, or a three-slot suit; the ratings check only lists them), no repair errand for worn armour (vanilla
  armour doesn't lose protection with condition), no armour for medics and mechanics even under a `fightintruders`
  order (they may fight hand to hand under it), no armour before a monster arrives unless `alarm="true"`, no
  several-slot suits, no armour taken from the downed, no armour carried in a backpack.
- Not in a played round yet. The watchdog's constants (3 × ETA + 10 s, 5 s "near enough", 10 s "not closer"), the
  fire's proxy clock, the open offers' count and how often the radio catch-up fires need a real round; look at the round
  report (`到達÷預估` in the counts line, `[CWP 火災]`, `[CWP 感知]`).
- Still not in 2.21.3: the reactor warden yielding to a Level-1 breach is only counted (`[CWP 燃料] 影子：Level 1 破洞時會
  讓路…`); the warden still burns every rod to 0. Damage control is still decided by the dispatch and the fire teams: the
  open offers on the board are read-only. No new personality behaviour.
- The sub alert's fires, breaches and boarders are ones a crewmate already knows; a fire nobody has seen is in neither the
  alert nor anyone's knowledge, so nobody goes to it until someone sees it (only the downed are named from the truth).
- With more than `smallcrew` bots an owner-solved offer counts as unstaffed for a moment before its owner asks.
- Pulling a patient back onto the bed (SelectCharacter + manual steering) is untested; if vanilla lets go, only the 6 s
  grace remains.
- The surgeon's hand-over line always says "反應爐" (the only tether today).
- Read from vanilla, not seen in a round: the objective events fire once and are armed again every second; the husk
  parasite's icon threshold comes from the content (the live check fails below 50 %); the sonar's `HideInSonar` rule
  was checked only by the member existing (vanilla's `Sonar` wasn't in the decompiled set).
- The stricter roster check will print a few more "無法解釋" lines in the first rounds; that is expected.

### Merged with the 2.21.1 and 2.21.2 hotfixes
- Everything the big branch added that asked vanilla's `IsOnPlayerTeam` now asks `OnOurTeam()` like the rest of CWP
  (the round report's crew and player counts, the radio catch-up's crew list), so Team2 enemies are not counted as crew.
  New lint rule R14: `IsOnPlayerTeam` outside `Foundation/Configuration/OurTeam.cs` fails `check-all`.
- `<CareFixes bedrange>` never pulls a player back to the bed: a player operated on under `<Surgery players>` is only
  given the grace, then the operation stops (players are never moved).
- The live check runs the 2.21.1 medicine check as its own group ("醫藥"), and the restock's fresh-cell search uses the
  scanner's lower bar (`ScannerMin`) through the shared item index.

## [2.21.2.1] - 2026-12-17

Compatibility hotfix for game 1.15.40.0 (and LuaCs 1.0.125, which compiles mods against it). Without it CWP 2.21.2
doesn't compile in the game, so the whole mod is off (`Compilation failed`).

**Tested: no.** check-all passes against game 1.15.40.0 (four builds, binding check, 112/112 patches, structure, lint).
Nothing was run in the game.

### Fixed
- `AIObjectiveRepairItems.ViableForRepair` lost its `allowInFriendlySubs` parameter (vanilla now always passes false).
  The three callers go through the new `Compat.ViableForRepair`, which applies CWP's old sub rule itself, so home
  upkeep on our own outpost still works. Lint R17 keeps direct calls out.
- Two patch targets changed signature, so the patches would have been skipped: `AIObjectiveFixLeaks.IsValidTarget`
  (no more `allowInFriendlySubs`; the leak retry pause) and `Character.DamageLimb` (new
  `ignoreFriendlyFireRestrictions`; who-hit-whom for friendly-fire and death reports).
- Checked the mod updates waiting on the workshop (Neurotrauma CS 2.1.1, EK, Deep sea Warfare, DynamicEuropa, More
  Content for Europa and others): no item or affliction id CWP uses was removed or renamed; Neurotrauma CS 2.1.1 is
  2.1.0h1 with a new version number only.

## [2.21.2] - 2026-12-10

Hotfix from the 2026-12-10 game (the Home & Harbor "deeply in debt" loan sharks' attack sub, game 1.15.38.1).

**Tested: no.** check-all passes against game 1.15.38.1 (four builds, binding check, 112 patches, structure, lint).
Nothing was run in the game.

### Fixed
- **Enemy crews of Team2 were taken for our crew.** Vanilla's `IsOnPlayerTeam` is true for Team1 and Team2 (the two
  player teams of a PvP round); Home & Harbor's attack subs (loan sharks, coalition and separatist attacks on our outpost)
  spawn their crew as Team2. CWP managed them like crew (sidearms, speech, first aid first, "retreat to our medic"),
  gave our medic their care while the captain's abdominal infection reached 100, and never counted them as a threat,
  so the watch and the turrets stayed quiet until they boarded. "Ours" is now the main sub's team in every check
  (`OurTeam.OnOurTeam`, 103 places); with a second player sub (PvP) both player teams stay ours, as before.
- **Who shot whom.** A crewmate killed by a weapon: the medical report names the last one who hit them and with what
  ("被 Jina Mendez 誤傷（衝鋒槍）"). On 12-10 a crewmate died of gunshots fired at a boarder from 1.6 m and the death
  report did not say whose.
- **Surgery for players** (`<Surgery players>`): a player at home lying on or standing by a bed or operating table, or
  down, is operated on where they are, with the same gates as the crew; walking away ends it (closed up first). The
  radio hint now says "躺上去，我來開刀". Before, players only got a radio hint, whatever the need.
- **Operating tables made ready** (`<Surgery prep>`, Neurotrauma): in peace a caregiver or an assistant puts an
  analgesic gas tank and a dialyzer or tox filter into each operating table at home, and keeps the instruments in a
  cabinet of the table's room: the surgical kit (scalpel, hemostat, retractors, drill, tweezers) and one of every other
  surgical item `<SurgeryRules lock>` names (drainage, needle, shears, antiseptic, implants, stents...), sutures ×4;
  storage leaves them there. What can't be had is said once in ten minutes (`[CWP 手術台]`).
- **No firing past a crewmate wrapped up with the target.** A crewmate within 1.6 m of the target, or within 3 m in
  front of the muzzle (about 37° either side), now stops a gun from firing at all, cone or not, and the shooter moves
  instead. On 12-10 a guard emptied an SMG into a boarder 1.6 m away while an assistant fought it hand to hand: 15 hits.

### Old behaviour
`<Surgery players="false" prep="false">`. The team rule has no switch (it only stops treating enemies as crew).

## [2.21.1] - 2026-12-09

Medical hotfix. In tonight's game (Neurotrauma CS 2.1.0, Enhanced Armaments, about 78 mods) **Ignis Latex Burns could not
be cured and the whole crew nearly died.** What was wrong: the burn (`scp_firelatexburn`) has type `burn`, and
`medical.xml` only had rows for the affliction *named* `burn`, so CWP never knew that Neurotrauma's ointment and
Plastiseal lower it (Neurotrauma's code calls vanilla's `ReduceAfflictionOnLimb("burn")`, which matches the type too);
the UNSC Hemostatic Foam declares burns but every effect of it lands on its user, so the medic kept asking for it; and
two Ignis Latex Canisters in a medkit kept contaminating everyone within 2 m, but 2.21.0 only knew radiation sources,
so nobody found them, the medkit was stowed in the cargo hold and the medic kept going there for medicine.

**Tested: no.** check-all passes (four builds, binding check, 112 patches unchanged, structure, lint). Nothing was run
in the game or on a server. `cwp_board check` now has a medicine part that fails on exactly tonight's bug.

### Fixed / changed
- **`<Treat type="…" except="…">`** in `medical.xml`: one row for every affliction of a type that has no row of its own
  for the item. Neurotrauma's ointment, Plastiseal and antibiotic glue now treat every `burn`-type affliction
  (Ignis Latex Burns, EK frostbite…) from strength 2, with Neurotrauma's own limits (nothing while the limb's plain burn
  is above 50; Plastiseal not on an opened limb). `cwp_medical` lists what each type row was put on.
- **Declarations are checked against the item's own effects** (`<Medical verify="true">`): a declaration its effects
  don't back is not used, one whose effects only reach the user (the Foam, Halo beer) is used on oneself only; never
  asked for as missing. The missing list leaves out avoided and banned items and names first what the medic can make.
- **Sources of harm aboard, not only radiation** (`<Hazards emitters="true">`): an item that always gives nearby people
  something that costs vitality (or leads to it: contamination → latex burn) is found once someone's affliction rises
  near it; a container tagged to stop it (the Containment Toolbox) stops it, a CBRN suit keeps it off. The radio says
  where to put it. Bots no longer stow, move or fetch medicine from it or what holds it, and a patient down in its reach
  is dragged out before being treated. Items that hurt whoever is near are never stored as medicine.
- **Every Neurotrauma CS 2.1.0 affliction checked**: antidotes from 10 for the three poisons Neurotrauma hides,
  deusizine for organ damage, liquid oxygenite, the stent after an aortic balloon, suture on wounds only from medical 30,
  fluids that don't worsen acidosis/alkalosis, alkalosis, acidosis and the three poisons as vital signs, and explicit
  decisions (`<Ignore>`/`<Chronic>`) for markers, addictions and the afflictions of EK, Barotraumatic, Improved Husks
  and Artifacts and Ruins Enhanced. `<Ignore>` now also means bots don't use an item only for it.
- **Applying**: "left to the medic" only when the medic has something to give; a downed patient who needs no CPR and has
  nothing usable waits `<RescueGate wait>` seconds instead of being visited again and again; with no vitality left,
  what is taking it counts as life-saving; the efficacy learner doesn't judge a drug while the cause is still feeding
  the affliction; a surgeon's whole run of fetches has a time limit; the incident log names CWP's own reasons first
  (no more "不符原版急救條件" for them) and has no side effects; the vanilla treatment threshold check uses vanilla's
  adjusted strength.
- New medicine check in `cwp_board check` and `cwp:selftest` (S1–S4; full list in `medcheck.txt`).
- Old behaviour: `<Medical verify="false">`, `<Hazards emitters="false">`; delete a type row or add `from="999"` for one pair.
### Health scanners
- **Health scanners kept charged** (`<Scanner spares below players>`): the scanners the sub came with lay in the medbay
  without a cell all evening and the players took exactly those. Every scanner at home that nobody carries (cabinet,
  crate, medic crate, floor) now gets a charged cell when its slot is empty or its cell is below `below` (80 %), the
  medbay's first, by anyone free (a medic only after `wait` seconds; assistants first); the spent cell goes to a dock.
  The medic swaps its own when free instead of waiting for a crewmate nobody had asked; while it is busy (rounds,
  treatment) a free crewmate brings the cell and it is put in on the spot. With `players="true"` a player's scanner (no cell, or below 30 %) gets
  one brought and put in too. A medic picking a scanner takes a charged one first. No charged cell aboard: an empty slot
  takes the fullest cell there is, and if there is none it is said once in ten minutes (`[CWP 掃描器] 船上沒有充飽的電池…`,
  with the fullest cell and the docks) instead of a silent 5-minute skip. `spares="false"`: the spares as in 2.21.0 (only a stored one with a low cell).

### Gear
- **Outfit: bots now wear the bags, pockets and armour that are clearly better** (`<Outfit>`, new `slotvalue overprofile
  yield hold playerwait maxslow`). Before, only a bag's slots counted (a uniform's or vest's pockets counted 0, and a
  pocket with something in it kept that piece on for good), medicine-only slots counted as ordinary ones for everyone, the
  first bot to look took an item and kept it (an assistant wore the medical backpack the medic needed), the guard's
  profile pinned the plain body armour (DSW's heavy armour vest and EA's rigs were never worn), and a player's freshly
  made backpack was taken within seconds. Now every worn item's slots are counted one by one (ordinary in full,
  medicine-only in full for the medic, ammo-only two thirds for the guard, a third otherwise; tank/ore-only slots 0);
  protection counts half again for the guard; speed counts more for the medic and less for the guard (an always-on speed
  multiplier included); attack, repair and treatment stats count by job; healing while worn and buffs earn points.
  Never worn: an item giving a harmful affliction while worn (psychosis, internal damage, radiation, NT's wheelchair and
  body bag), locking the hands, a loss of 10 or more of the main skill, clothing slowing more than `maxslow` (0.2; the
  medic 0.1, the guard 0.3). A swap moves what was in the old pockets (any slot) into the new item, the other bags or the
  backpack, or is refused with everything put back. An item worth clearly more to a crewmate is left for them, and with
  `yield` a worn one is handed over (the bot puts on its next best choice and the item is kept for the crewmate 3 min).
  With `overprofile` a `<Wear upgrade="true">` listing armour is a floor (the guard's `bodyarmor` now has `upgrade`), and
  the profile counts the better item as worn. A changed slot holds for `hold` s; the gain must beat the margin and a
  tenth of the current score; what a player took or put down is left alone for `playerwait` s. Log:
  `[CWP 換裝] X：A → B（外衣：多 N 格／防護 +p／速度 -s%；評分 a→b）`, plus why a better-scoring item is never worn.
## [2.21.0] - 2026-12-09

The crew work board. Until now every feature picked its own bot with its own "is this bot free?" test (about 110 of
them), so two features could take the same bot, nobody could see who was busy with what, and a player at the helm or a
turret was invisible to most of them. Now features **publish** their work on one board, and the board (or the feature
that owns the work) **grants** it as a lease that is watched: a bot that stops doing its task loses it after a few
seconds, and every grant, pause, hand-over and refusal is written in the journal. On top of that: the bots' own
personalities, a reactor warden that burns every rod to 0, turrets that fire at what closes in beyond 35 m, a CPR
runner, scrapping that is safe enough to be on by default, and station tanks that find their way home.

**Tested: no.** Every package passed check-all (four builds, binding check, structure, lint; now 112 patches on 86
methods) and a review. Nothing was run in the game or on a server, and the board path has never executed in a round.
The 10 h server baseline of the plan was waived; instead `cwp_board check` runs the read-only checks of every part in
your own round (automatically once, about 60 s in). Every change has an old-behaviour switch, and **`cwp_board legacy`
puts all of 2.21.0 back to 2.20.7 for the round.**

### Added / changed
- **The work board** (new `<Board mode kinds shadow claims backlog backloggap smallcrew strikes log>`, `cwp_board`):
  the board holds the open tasks (who needs what, how urgent, by when), the roster (who is free, and why not) and the
  leases (who does what). A lease counts only while its holder is at it or on the way: absent for 3 s (a life), 5 s (a
  post), 10 s (support) or 30 s (chores) it is paused, then ended and reopened (`[CWP 交班] 租約逾時：…（在做 X）→ 開放`).
  A player's order or an escape reflex pauses a lease, which resumes afterwards; work taken over by something more urgent
  comes back when that is done. The board adjusts priorities after every 2.20.7 rule and never above 60, so player
  orders and emergencies still win. On crews of up to six bots it plans each bot's next three tasks, and when work that
  matters for a life or the ship has nobody or will be late, the nearest bot says so on the radio ("人手不足！…我先放著，
  …我先去。", once per set of tasks, at most every 30 s). A kind that throws three times in a row goes back to 2.20.7
  (shadow) for the round, with a red line.
- **Players count as hands, never as workers** (`<Board players>`): the roster sees you at the helm, a turret, the
  reactor, treating someone or welding a breach. Bots don't take the seat you sit at (5 s grace after you leave), damage
  control sends one bot less to the room you weld, and the reactor's hand limit counts you. Nothing is ever assigned to a
  player.
- **Care on the board** (kinds `treat`, `carry`, `seekcare`, `selfcare`): one caregiver per patient, kept while they
  are at it. A player treating a patient who isn't urgent keeps the bots away, but a patient who is urgent or in arrest
  is treated whoever holds them, and anyone in the same room may help save a life without a lease. **Caregivers by
  skill** is an option (`<Medical caregivers="skill">`: the best medical skill among the free bots with first aid goes
  first; for a life with nobody like that free, the others, said in the log); the default stays 2.20.7's order
  (`profile`).
- **Stations on the board** (kinds `gun`, `watch`, `helm`, `standby`, `suit`): 2.20.7's turret planner, watch rotation
  and their combat rules still decide. The board adds that a bot saving a life or on emergency repairs isn't pulled to a
  gun; a gunner called away is paused after 5 s and gives the seat up 10 s later; the helm goes to a free bot (captain
  first, medic last) while you are outside or left the sub moving; damage control keeps its reserve hands (best repair
  skill); and a seated gunner with no flood clock in its room puts the suit on later.
- **Personalities** (new `<Minds strength refuse orders lines>` with `<Trait>`, `<Character>`; `<Speech language>`):
  each bot's vanilla personality trait (professional, laid-back, rude, tough, joker, broken English, fearful, crazy; read,
  never written) shapes how it bids, refuses, volunteers, asks for cover and answers your orders; every trait has a gain
  and a cost. **Floors:** a running life or ship clock, a player as the one who gains, a chore, or nobody else able can
  never be refused, and when every bot refuses one is drafted within 10 s ("…好吧，我去", logged as a rule). The strength
  shrinks on small crews (×0.4 on three bots, so the default 0.5 becomes 0.2: refusals are rare, and personality shows
  mostly in the lines, who seeks care or suits up first, and who volunteers). Your orders are always obeyed at once and
  always answered: only the reply is in character, and vanilla's answer is used when the CWP line can't be said.
- **Reactor warden: rods burn to 0** (`<ReactorFuel warden horizon leash margin swapat lastswapat stage stagewalk
  chain>`, kind `fuel`): on a reactor that can only swap one for one (full slots, manual or signal control, someone at
  the controls; main sub only, one reactor at a time), for the last 180 s of a rod or for a leftover, one bot becomes the
  warden. The next rod waits in its cabinet near the reactor or in its pocket; the warden stays within 45 s of the reactor
  (escorts, station chores and far errands are refused: "我在顧反應爐，走不開。"; vanilla's own far repairs, leaks, fires
  and cleaning aren't picked either; idle, it waits in the reactor room), heads back in time by vanilla's real fuel use,
  and swaps at about 1 s left (5 s on the last burning rod): the pulled rod has about 0.1-1 % left instead of 5-9 %.
  Leftovers are loaded one after another until all are burnt. In combat, while boarded, in a boss fight, in a
  damage-control crisis, or with fire or water in the reactor room or on the way, there is no warden and 2.20.7's early
  swap is used, said on the radio and in `[CWP 燃料]`. Called away by your order or to save a life, the warden hands
  over or swaps early first. Also fixed (with the warden on): seconds left counted in condition points (thorium and
  quality rods were under-rated), the burn rate read each second, a fuel swap no longer put off during a flood when the
  rod is about to run dry, and no rods taken out of a worn suit (Enhanced Immersion).
- **Far fire** (new `<FarFire enabled arrival drag railgun>`): vanilla's gunner AI targets hostiles within 100 m but only
  aims and fires within 35 m, and drops the farther target in the same call, so a monster charging from 40-100 m was
  watched, not shot. Now, every 2 s, each turret with a CWP gunner (not one you ordered there) may flag one hostile the
  crew knows that is in its arc, closing in (at the hull within 25 s) and within the loaded round's reach. For that one
  call the turret's AI range is raised to the reach and set back right after (also when vanilla throws), so battle
  stations and every other reader still see 35 m. The far trigger is stricter: only the flagged hostile, the barrel
  steady on it, nothing in the way, never a wall or an ice spire, and nobody of the crew (divers, escorts, players) in the
  cone of the round's whole flight. Reach comes from the content: pulse laser 100 m, coilgun and railgun 100 m, chaingun
  about 72 m; flak and depth charges are never extended. Bosses only in a boss fight, not below half ammo with no spares,
  the railgun only at threat 2 or more. One line per fight: `[CWP 射界] 遠距開火 N 次（最遠 X 公尺）、遠距停火（瞄準未穩）M 次`.
- **CPR runner** (`<Resuscitation runner fetchwithin callwait>`): a lone rescuer no longer stops CPR to fetch adrenaline
  from a cabinet. A free crewmate brings it (straight from someone who carries one, in a fight too). When a runner would
  be much slower or nobody can go, the rescuer fetches it itself if it is near (15 s); otherwise it keeps up CPR, calls on
  the radio, and only goes itself after 20 s with no answer. CPR isn't stopped for a bandage, and a life-saver handed
  over beats CPR's score when oxygen is below 0.
- **Safe scrap, on by default** (`<Empties scrap="safe|spent|off">`, default `safe`): a used-up item goes to the
  deconstructor only if seven rules, read from the loaded content, all hold: used up by its own function; no other way
  out (no refill, no recycle recipe, no recipe taking it at 0 %, no container that tops it up); this deconstructor really
  gives something for it now (vanilla eats it even when nothing comes out); nothing special (alien, medical, weapon,
  quality, precious, player-placed, worn, not empty); never a player's (on a player, or touched by one this round); ours,
  at home, in peace; and checked again at the machine (only this item in the input, nobody using it, not running), else
  taken back and said why. In vanilla that is in practice the empty extinguisher (aluminium back). `cwp_board check`
  prints the list for your mods.
- **Station tanks come home** (`<Empties backevery origintags>`): during the departure recall nothing is taken to the
  other side to be filled; things lent to the other side and filled are taken back within 15 s; bots in the station on
  the recall pick up the sub's tanks and cells on their way aboard; things still on the wrong side at undocking get a
  saved tag (`cwporigin_station` / `cwporigin_sub`) and go home on the next visit. The tag is the only thing 2.21.0
  writes into a save. This fixes the 2.20.7 known issue (station tanks filled on the sub stayed there).
- **The 2.20 claims become leases** (`<Board claims>`): fire teams, damage-control duties, door jobs and the errands
  (escort sorties, station chores, empties, rod trips…) are still chosen by their owners but registered on the board, so
  posts and watches pause for them, an absent holder is replaced, and the journal says so.
- **New bot lines in three languages:** every 2.21 line (board, care, stations, minds, fuel, gaps) is in English,
  Traditional and Simplified Chinese and follows the game's language (`<Speech language="auto">`); the older lines stay
  Traditional Chinese.
- New patches: `AIObjectiveManager.SetOrder` prefix/postfix (minds: the order answer) and `Turret.CrewAIOperate`
  prefix/postfix/finalizer (far fire), both on methods CWP already patched: 112 patches on 86 methods. The
  `AIObjective.CalculatePriority` postfix now ends with the board's executor, and the target filters of leaks, repairs,
  fires, cleanup and rescue keep a warden's vanilla loops inside its leash.

### Switches (old behaviour)
- Everything at once, for the round: **`cwp_board legacy`** (board off, minds neutral with vanilla's order answer, no
  CPR runner, caregivers in 2.20.7's order, no warden, no far fire, `scrap="off"`, no back trips or origin tags, damage
  control ignores players). The next round reads `priorities.xml` again.
- `<Board mode="off">` (or `cwp_board off`): the board and all ~110 free tests back to 2.20.7; `mode="shadow"` (or
  `cwp_board shadow`): computed and logged ("影子：會給 X …"), 2.20.7 decides. One kind: remove it from `kinds`, list it in
  `shadow`, or `cwp_board off <kind>`. `claims="false"`: the 2.20 claims aren't registered. `players="false"`: damage
  control ignores players.
- `<Minds strength="0" orders="vanilla">` (strength 0 is exactly neutral), `<Speech language="Traditional Chinese">`.
- `<Medical caregivers="profile">` (the default), `<Resuscitation runner="false">`, `<ReactorFuel warden="false">` (or
  `cwp_board off fuel`), `<FarFire enabled="false">`, `<Empties scrap="off" origintags="false" backevery="0">`.

### Console
`cwp_board` (open tasks, leases, the backlog line), `cwp_board who` (each member: job, trait, stress, doing now, next,
refusals), `why <name>`, `log [n]`, `check` (the read-only 2.21 checks; prints only failures and `[CWP 自檢] 2.21 檢查：通過
N、失敗 M`), `on|off|shadow [kind]` and `legacy` (this round only), `minds <0..1>`, `trait <name> <trait|clear>` (round-only
override; the save is never touched), `dump` (the board as JSON in `ModConfigs/CrewWorkPriorities`). `cwp_status` has a
board line per bot. New log tags: `[CWP 工作板]`, `[CWP 交班]`, `[CWP 人手]`, `[CWP 名冊]`, `[CWP 心智]`, `[CWP 性格]`,
`[CWP 自檢]`.

### Known issues
- Nothing tested in the game or on a server; the board path, the warden, far fire and the CPR runner have never run in a
  round. Look at the `[CWP 自檢]` line about 60 s into your first round, and use `cwp_board legacy` if something is wrong.
- Board: a hand-over before the break (relief) exists only for the watch and the warden; the hand-over line has no
  overlap seconds. The small-crew agenda is advice only (`cwp_board who`, the backlog line). Walking times use a fixed
  speed, and a known hostile adds time only in the start and end rooms. Sealing, pumps, repairs, power and the other
  damage-control work are still decided by their 2.20 owners (only registered as leases); fire containment and coming
  aboard from a site keep their own free tests (they are reflexes).
- Care: the CPR runner needs only one free hand (2.20.7's rule); a refused carry lease never stops a drag to air; the
  "player is treating" test is coarse (a treatment in the last 3 s within about 2 m).
- Stations: putting the suit on later uses a fixed 90 s lead, not the suit route's own time; a second gunner is
  released about 15 s after leaving (was 20); the helm's choice ignores helm skill.
- Minds: lease outcomes don't feed a bot's confidence; relief is only proposed by the watch and the warden; a refusal
  doesn't ask cover for whoever goes instead; no thanks or chatter lines yet.
- Warden: in danger the early swap only loads the rod in hand if it outlasts the critical one (otherwise the lease is
  released and 2.20.7's swap fetches the fullest); an overheat surplus isn't moved while a warden holds the reactor; the
  relief is named by the warden's own cost, but the board may give it to another bot; the far refusals have no summary
  line; no trait-coloured fuel lines yet.
- Far fire: the hit rate, the 0.6 drag guess and how often the steady-aim rule holds fire are unverified; the per-fight
  line comes 20 s after the last far shot.
- Station tanks: not crossing during the recall, taking the sub's tanks along and the console line have no switch; a
  crossing already under way when the recall starts still finishes (the tag brings the item back next visit); the tags
  with Home & Harbor's station are untested. In a round away from home a tag only keeps a station thing from being
  scrapped, recycled or used as an ingredient; fuel, storage and restock use it as the sub's (as 2.20.7 did).
- The older bot lines are still in Traditional Chinese only.

## [2.20.7] - 2026-12-09

From the user's last play session: escorts got stuck; medical care was too slow for passengers and for the people of
our own station (three people who weren't crew died, and a rescued survivor in cardiac arrest was dragged to a surgery
that never happened and got no CPR); things were stored all over the sub; nobody looked after the home; empty tanks and
spent rods piled up instead of being recycled as a daily routine; the turret watch was slow and didn't move to a turret
that could see the threat; gear swaps failed and pockets filled up with things nobody needed; leftover fuel rods were
never used up (always a new one).

The answer is not one more special case per feature. What every feature touched without an owner now has one: the
bot's inventory (a carry ledger: who wants each carried item, and why), item homes (`Storage.HomeFor`: one home per kind
of stock, asked by every put-away path), the exit for empties (`Empties`) and the turret seats (one planner). Each
managed trip also records why it ended (`Managed.EndOf`), so a failure is judged by what really happened.

**Tested: no.** Each part passed check-all (four builds, binding check, structure, lint; now 110 patches on 86 methods)
and brought a smoke check that runs in `cwp:selftest` on the real content, sub and crew of a round. Nothing was run in
the game or on a server, and the new smoke checks have never run in a round. Every change has an old-behaviour switch.

### Added / changed
- **Escorts don't get stuck** (`<Sites siteidle holdsteer outsidedoors>`, `<Escort dismisshome airfirst scooteron
  scooteroff scooterhold scooterhatch asideclear asidemax>`, `<Trail settle>`, `<SuitChoice keep>`): a bot dismissed in
  a wreck or ruin, or idle there for 9 s, comes aboard (a player's own shuttle or drone isn't a site). Following into a
  site from the water has one steering owner (vanilla while it has a path, CWP otherwise), and the site's closed doors
  are opened from outside. The kit no longer loops on items no cabinet takes: for the spare tank, one stray item goes
  into a plain container in the room (never a fabricator's or deconstructor's input) or onto its floor. One scooter rule
  with a hold time for every bot; stepping out of a player's line of fire only when really in it, 5 s at most; coming
  aboard ends in a proper room, not the hatch shaft; a chosen suit is kept after an interruption.
- **Passengers and our station's people are patients** (`<Passengers dispatch airlife mission>`, `<Rounds passengers>`,
  `medical.xml <Treat reusable>`): one definition of who is a patient and who is urgent for all of medical care
  (`Patients.Kinds.cs`, `Patients.Urgency.cs`; there were about 15). Passengers and dwellers enter the crew's
  "known → dispatched" flow, ward rounds and forecasts include them, someone down or with an acute vital sign is urgent,
  and nothing is kept back "for the crew" from them. Reusable devices (defibrillators, AED, AutoPulse, Ambu bag) are
  never rationed. Dwellers now get full care by default. A mission's people (escort passengers, abandoned-outpost
  hostages, NTCS Mission Expansion survivors) get everything.
- **Resuscitation** (new `<Resuscitation cpr lifefirst watch mission holdguns>`, `<Surgery outsiders arrestfirst>`,
  `<Triage arrest>`, `<MedReport outsiders>`, `<Awareness playercalls>`, `<Speech ownlines>`, `<BuddyAid awake>`):
  someone in arrest is treated where they lie, not dragged to a bed for an operation (a breathing-only arrest on a
  ventilating bed still gets its surgery). The rescuer does CPR whenever vanilla wouldn't (nothing within reach to give,
  or about to hand over a bandage first) and gives life-savers (adrenaline, defibrillator…) before anything else,
  fetching them if needed; Neurotrauma's manual defibrillator treats an arrest and stands in for a missing AED.
  Passengers and dwellers are operated on like the crew. If nobody acts for 10 s the console and radio say why; their
  deaths are reported; the forecast counts an arrest down; a player's call for first aid reaches a medic; a rescue
  mission's start names what to take; a medic saving someone isn't sent to a turret; an awake dweller short of air gets
  a mask.
- **Storage: one home per kind** (`<Storage homes gather moves idlescan refillcheck workshop>`): each kind of stock
  (medicine, diving and oxygen, rods, cells, weapons, ammo, tools, materials…) has one main cabinet per place (sub, our
  joined station), kept by a saved tag; `cwp_storage home <kind> <id>|auto` overrides it. Every put-away path (tidying,
  floor sweep, reshelving, carry-back, suits, weapons, precious tools, ammo) asks `Storage.HomeFor`; with nowhere to put
  something a bot keeps it instead of letting vanilla stuff it into a suit, a gun or a crate. Quiet times gather
  scattered stock into the main cabinet without back-and-forth. A refill shelf counts only when it really refills (a
  charged cell on an unpowered dock is still a fresh cell). `cwp_storage` lists the main cabinets, `cwp_status` the share
  in them (`主櫃集中`).
- **Home upkeep** (new `<Upkeep>`): docked at a friendly outpost or our station, worn devices are topped up (below 95 %;
  vanilla leaves anything above 80 %), one bot each, at most two; an engineer or mechanic walks an upkeep round every
  10 min and logs what needs repair, refuel or emptying; the station's spares are restocked from the sub above the sub's
  own keep. `<Refuel>`: oxygen at 50 %, ethanol by time (90 s ahead, the emptiest spare still worth it) instead of at
  25 %, a top-up before leaving (60 % / 50 %), a re-check at the machine. The reactor swap waits for the recycle line.
- **Empties as a daily routine** (new `<Empties enabled recycle scrap bin interval priority cross batch>`): one exit for
  spent oxygen tanks, cells, fuel rods and welding or fuel tanks: a working shelf of its own place, a shelf of the other
  place when its own has none, the fabricator's recycle recipe (read from every mod, several at once, never below the
  sub's keep of a material), else the empties bin of its place (one plain cabinet by the workshop; recycle-kind empties
  wait there too). Every 10 min a routine clears pockets, floors, dead shelves and cabinets, one trip at a time; tank
  and cell swaps, refuels, rod swaps and tidying hand their empties over. A failed one waits 10 min, whoever sends it.
- **Fuel rods: leftovers first** (`<ReactorFuel leftovers minleft burndown putaway wait burnup>`): any rod with fuel
  left counts, the most used one that lasts first (the heat doesn't depend on what is left), but not one so low it is
  due again at once. On automatic control with a free slot a second rod goes in beside the old one, which burns to 0;
  otherwise one for one at the recycle line (about 10 %). In quiet times leftovers aboard (pockets too) are burnt up one
  extra rod at a time and burnt-out rods taken out; what comes out is put away by the bot that took it.
- **Turret watch: one planner** (`<Gunnery plan planhold switchcost sectorhold second>`): the lead enemy is the one that
  reaches the hull first, and "can aim" is the turret's own arc at the predicted point. The watch keeps its turret while
  it covers the lead, else moves to the nearest free one that does; a better gunner goes to a second covering turret
  instead of standing the seated watcher up; battle stations are one seat assignment for all gunners and turrets,
  applied as differences, and the watch stays put as a post. Seats and the lead have a hold so nobody is moved back and
  forth; one line per fight counts the moves and the seconds from sonar to a seated gun.
- **Carry ledger** (new `<Carry ledger grace unequipped free summary>`, `cwp_carry [name]`): every item put on a
  managed bot is recorded; tasks, escorts, armory issues, precious tools and gifts claim what they need, and tidying
  gives back what nobody claims, bags included. Equipping frees the slot first (packing into a bag), vanilla's "put it
  back on later" list lets go after 60 s, and each bot has one locked sidearm (`<Sidearm lock margin>`) that changes
  only when lost, broken, out of ammo or clearly beaten twice in a row.
- New patches: `AIObjectiveManager.SetOrder` (escort dismissal), `AIObjectiveRescue.GiveTreatment`,
  `ApplyTreatment` and `OnAbandon` (CPR, who gave what, CPR after a failed fetch), `AIController.TakeItem` (freeing the slot), `AIObjective.CalculatePriority`
  (overhaul). Nine smoke checks in `cwp:selftest` (see TESTING).

### Old behaviour
`<Storage homes="false">` (and `gather="false"`), `<Carry ledger="shadow">` (logs what it would return) or `"off"`,
`<Sidearm lock="false">`, `<Empties enabled="false">`, `<Gunnery plan="false">`, `<Upkeep enabled="false">`,
`<Refuel oxygen="35" fuel="25" fuellead="0" leaveoxygen="0" leavefuel="0">`, `<ReactorFuel leftovers="false"
burndown="false" putaway="false" wait="false" burnup="false">`, `<Passengers dwellers="air" dispatch="false"
airlife="false" mission="false">` (the default for dwellers is now `care`), `<Rounds passengers="false">`,
`<Resuscitation cpr="false" lifefirst="false">`, `<Surgery arrestfirst="false" outsiders="false">`, `<Triage
arrest="false">`, `<Sites siteidle="0" holdsteer="false" outsidedoors="false">`, `<Escort dismisshome="false"
airfirst="false" asideclear="false" scooterhold="0" scooteron="500" scooteroff="500">`, `<Trail settle="false">`,
`<SuitChoice keep="1">`.

### Known issues
- Nothing tested in the game; the new smoke checks have never run in a round. Run `cwp:selftest` (or watch the console
  lines named in `priorities.xml`) in the first session.
- Turrets: the planner seats a gunner at a turret that can aim, but vanilla still picks its own target and only fires
  within the turret's AI range (35 m); one lead enemy outside battle stations (watch plus a second gunner); walking time
  is estimated at a fixed speed.
- Fuel rods: with no free slot or on manual control, the rod is still pulled at the recycle line and recycled when the
  reactor can't take one more (up to about 10 % lost); a bot operating the reactor removes rods vanilla's way; station
  reactors aren't managed; switching to manual turns small leftovers into spent rods.
- Resuscitation: a lone rescuer stops CPR while fetching adrenaline (no split between two helpers yet); something in a
  locked cabinet can still make vanilla's fetch fail and retry; the forecast keeps blood pressure and blood loss fixed.
- Carry ledger: Loadout, the medic's medicine, deliveries and job items still keep through `Tidy.KeptWhy` (the fallback,
  with reasons); spare magazines beyond `<Sidearm ammo>` are now given back; mod clothes no bag takes are still dropped
  by vanilla; that the gift tag survives a campaign save is unverified.
- Empties: scrapping is off by default (`scrap="spent"`), so 0 % items without a recipe go to the bin; station tanks
  refilled on the sub stay there if the sub leaves first, and were **not** taken back on the next visit (the record
  lasted only the round; fixed in 2.21.0 by saved origin tags); empty tanks in cabinets wait
  there while no shelf anywhere has room; deconstructor output isn't collected.
- Storage: when no cabinet takes an item, vanilla's unequip drops it on the floor instead (watch for piles when storage
  is really full); loot from away goes to the sub first while docked at home.
- Upkeep: the top-up before leaving is only done by bots already in the station; Home & Harbor's connection level still wears devices while docked.
- A dweller dragged aboard the sub stops counting as a dweller. Passengers are now urgent below 50 % (was 40 %).

## [2.20.6] - 2026-12-08

The user asked: "When the sub is docked at home, shouldn't everyone be one community handling the whole station and the
sub, still in an order (the crew puts the sub first, the station starts short-handed so the crew helps), so that all our
settings apply and there is no second set?" This release does that: 2.20.5's separate own-outpost life support is gone,
replaced by one "home" scope.

**Tested: no.** Build, binding check (both targets, all 104 patches), structure and lint (CHECK OK), and pure-rule
selftests only; the rules were also run outside the game against the built DLL and passed. Docking at an own outpost has
not been seen in the game: watch the console for "[CWP 哨站]", "[CWP 收納]" and "[CWP 損管] 哨站".

### Added
- **Home scope** (`<Home enabled stationhands="2" subwatch="2" linger="10" recalldwell="8" reserveoxygen reservefuel>`,
  `Crew/HomeScope/`): while the sub is joined to the crew's own outpost, both are one home. Fire fighting, leaks, doors,
  damage control, alarms, senses, medical care (first aid, rounds, standby, surgery, blood bank), supplies, repairs and
  refuelling cover the station with the same settings. After undocking only life support (air, oxygen and fuel swaps,
  taking people to air) looks after crew left in the station.
- **Order:** people in danger come first wherever they are; ordinary work in the station waits until the sub has no open
  work of the same kind. At most `stationhands` bots do ordinary station work (no cap when the sub is quiet) and
  `subwatch` stay aboard; a fire, damage-control escalation or boarders on the sub release station work, last in first out.
- **Ownership** (`Logistics/Ownership/`): every item remembers whether it is the sub's or the station's. Stowing, floor
  sweeping and reshelving never cross the dock (the 2.20.3 bug can no longer happen), and things left on the wrong side
  are carried back. Crossing is allowed only to save a life (a mask for someone suffocating, medicine for a waiting
  patient) or for a critical shortage (no spare for an oxygen machine feeding an occupied room); the station keeps
  `reserveoxygen` 3 tanks and `reservefuel` 2 fuels except for rescue. Vanilla load/refuel tasks no longer cross either.
- **Refuel** (`<Refuel enabled station="true" sub="critical" …>`): 2.20.5's station oxygen and fuel upkeep is now a
  general module for station and sub; sub machines by default only when an occupied room's air is failing. Old
  `<HomePort>` settings are still read and mapped.
- **Station dwellers** (H&H): not commanded by CWP, but they count as people (their room running out of air counts as
  occupied) and get a mask or a drag to air when suffocating (`<Passengers dwellers="air">`, or care/report/none); a
  dweller who sees a fire, a breach or someone down tells the nearest crew member.
- **Departure recall:** with sub and station joined, a player at the helm for 8 s calls the crew aboard; station
  property (a worn station suit too) is left in the station; a life-critical station job gets up to 60 s. Leaving the
  helm for 15 s cancels it. A station fire is a notice, not a stop.
- New profile condition `when="home"`.

### Fixed
- Turrets no longer fire at creatures inside the crew's own docked outpost; other docked outposts as before.

### Known issues
- Nothing tested in the game. Watch: the arrival report, the dispenser swapped before 35 %, no "[CWP 收納]" line moving
  things across the dock, the recall at the helm and its release.
- Fetching a specific item (weapon ammo, transfusion gear, fabricators) still needs the bot on the sub side (vanilla
  searches only the side the bot is on); station deconstructors are not used.
- Products left in a station fabricator during a recall stay there.
- 2.20.5's known issues still apply.

## [2.20.5] - 2026-12-08

Ten requests from the user, plus one urgent one: at their own Home & Harbor outpost nobody swapped the oxygen or refuelled
the generator, and they ran out of air in their own station.

**Tested: no.** The user asked to keep testing for real play. This release had the build, the binding check (both
targets, all 102 patches), the structure and lint checks (CHECK OK) and the pure-rule selftests only; the rotation,
ban-list, derivation and content-fix rules were also run outside the game against the built DLL and all passed. None of
what follows has been seen in the game yet.

### Fixed
- **Own-outpost life support** (new module, `<HomePort enabled oxygen="35" fuel="25" air="40">`, `Logistics/HomePort/`):
  CWP turned off vanilla's refuel task and, since 2.20.3, an outpost isn't our sub, so 31 oxygen tanks sat in the station
  while its only dispenser ran dry. Now, at an outpost on the crew's team only (never an NPC outpost), while the sub is
  docked or crew are inside: when an oxygen machine is below 35% or empty within 120 s, or a generator is below 25% fuel,
  the nearest free bot fetches the fullest suitable spare (the station's first) and swaps it in, stowing the old one;
  never welding fuel or incendium. With people in a room below 50% oxygen, or the source about to run out, its priority
  is just under the reactor refuel. Radio and console "[CWP 哨站]" warnings below 40% air in a room, a report on
  arrival, and a departure warning when fewer than 3 oxygen spares or 2 fuels remain.
- **Suffocating crew are taken to air** (`BuddyAid.ToAir.cs`): first aid used to stay where the patient lay and gave no
  mask, and at the outpost nobody counted as a helper. Now a mask first, otherwise a drag to a connected room with air
  (the sub, or a station room at 60% or more). This part works without the DLC.
- **Neurotrauma treatment coverage** (`medical.xml`): internal bleeding operated from 12, also awake; needle only from
  pneumothorax 15 and tamponade 5; blood packs 45 → 40; no saline or Ringer above blood pressure 110; new rows for ice
  packs, acidosis and alkalosis, traumatic shock, alcohol withdrawal, husk infection, and stroke, burn, deep-wound and
  limb-fixation operations; one tourniquet only; several false declarations by mods cancelled. New vital signs: blood
  loss, arterial cuts. Not done: hard-mode aorta, hypertension drugs, propofol, dialysis, transplants, amputation.

### Added
- **Ward rounds** (`<Rounds>`) and **medicine stock** (`<Medical chains salvage>`, medical.xml `<Salvage>`): in quiet
  times the medic visits every crew member; when medicine runs short the medic deconstructs spare items, fabricates, and
  collects the products.
- **Watchful waiting** (`<Watch rise hold recheck players reserve>`, medical.xml `<Watch>`): minor wounds are watched for
  their trend and treated only when they grow, time runs short or they stop healing; the last dose is kept for those who
  need it.
- **Ineffective treatments** (`<Medical learn foreignweight settle>`): an item that did nothing twice for an affliction is
  not used for it again that round; other mods' unproven claims rank below proven items.
- **Other mods' medicine without declarations** (`<Medical derive derivedweight>`, medical.xml `<Derive>`,
  `cwp_meditems`): CWP reads the item's effects and works out what it treats, ranked below declared items; weapons,
  explosives, poisons, items whose buffs outweigh the benefit or that leave a permanent effect are not used.
- **Ban list** (medical.xml `<Ban item store loot>`, `<Bans>`): bots don't use, fetch or make a listed item; stores don't
  sell it and the level doesn't spawn it. Empty by default.
- **Turret watch rotation** (`<Gunnery shift="480">`, `<Profile watch>`): everyone takes turns, by watch time over their
  share (medic 0); busy bots are skipped and someone stands in; on contact the best gunner takes over, and the rotation
  resumes after 60 s of quiet; at a change the old watcher stays until the new one is seated. Security officers also
  load turret ammo.
- **Other mods' clothing repaired** (`<ContentFixes wearables extinguisher skillaliases>`, `cwp_compat`): protections
  written in the wrong list (Abyss Combat Engineer and Project Assistant radiation, HaloWeapons concussion…) and misspelt
  skills (`medic` → `medical`) are corrected on load; Enhanced Immersion's extinguisher gets back its effect on burning
  people. Each repaired item is named once in the console.
- **Docs:** `docs/MOD-ITEMS.md` (and `.zh-TW`) explains how CWP uses other mods' weapons, medicine, gear, tools, fuel and
  cells, with checklists for mod authors and players.

### Known issues
- Nothing was tested in the game. The outpost matters most: search the console for "[CWP 哨站]".
- On a one-turret sub the turret is unmanned while the new watcher walks over at a shift change.
- The clothing repair leaves alone: a mod overridden by another (Abyss's exosuit over Better Exosuit), missing tags,
  recipes, sprites, descriptions; also Neurotrauma's head fall-damage sign and EK Utility Mk-I's slowdown. Abyss diving
  masks don't supply air from an EK rebreather.
- As before: nobody guards against a hostile outside a breach; `burn reactor order` loses a bot to pressure.

## [2.20.4] - 2026-12-07

From a third session: three guards with the captain mining 80 m from the sub; one was poisoned by a bite and stopped
breathing. The other two "treated" him in the water for 40 s; the captain dismissed the escort orders to go on mining and
both swam home. The captain dragged the casualty in himself and kept hold of him; vanilla's first aid gives a patient up
while a player holds them, so the medic's started and stopped eleven times. A minute later he was dead, and the medic's
next line was "nobody is seriously ill".

**Hardly tested** (the user asked to leave testing to play): the selftest (529 of 529) and one run of `escortmate`. That
run failed and showed that with two guards out and one down the other never drags; fixed, not run again. Everything else
has been compiled, bind-checked and covered by pure-rule selftests only.

### Fixed
- **What can't be treated in the water is dragged at once** (`AIObjectiveEscort.Casualties.cs`): someone down in open water
  and not breathing doesn't count as treatable there (CPR takes a floor): 3 s, not 40; the last escort leaves the charge
  for a dying mate; a dying mate is pulled out with hostiles near.
- **Scooters while towing** (`Scooters`).
- **Dismissing an escort doesn't abandon a casualty** (`OutsideRescue.PickRescuer`): a bot already out there and only
  heading home takes the downed along.
- **Ranges**: outside rescue 50 → 150 m, reinforcements 60 → 150 m, and reinforcements may be bots already out there.
- **Fading warning** (`WarnFading`): someone about to pass out with nothing in the party to treat it: called on the radio
  with who, what, how long and how far home.
- **First aid while a player holds a downed patient** (`FirstAidRules.Held.cs`).
- **Deaths are reported** (`MedBrief.Deaths.cs`) with the cause and the last state; no all-clear for three minutes after.

### Added
- **Fire discipline** (`<CloseCombat discipline="true" minhit="0.15">`, `CloseCombat.Discipline.cs`): no shot unless
  enough of the cone lands on the enemy (except within 2.5 m or when it has hold of the bot); automatic weapons fire in
  bursts by skill (3 rounds / 0.75 s to 6 rounds / 0.35 s).
- **Danger avoidance** (`<Dangers>`, `Exploration/Hazards/LevelDangers.cs`): the level's own triggers that hurt people, and
  spots where one of ours was hurt out there by something with no attacker, are steered round.

### Known issues
- As in 2.20.3. Almost nothing new here has been seen working: towing speed with a scooter, who takes over after a
  dismissal, first aid beside a player, how the discipline feels with modded weapons, whether the avoidance pushes bots
  off where they have to go. The "bots kept hitting spikes" of that session left no trace in the log (damage without an
  attacker wasn't logged), so the avoidance is built on a guess; from this version such damage is written to the console.
- Planned for 2.20.5: the medic keeping stock by deconstructing and fabricating, ward rounds, a full check of
  Neurotrauma's afflictions against the treatments and stop-gaps, and timing treatment by the trend.

## [2.20.3] - 2026-12-07

Five things from the same session's log, and the user's remark on 2.20.2: "won't just holding fire get me killed by the
monsters? The NPC could move to avoid it."

**Tested** (dedicated server without players, K-01, Neurotrauma CS 2.0.18, nine bots, runs 148–151): selftest 520 of 520 (run 148; on run 150 519 passed and the "stretcher to the bed" check failed, see the known issues).
`operate pneumothorax awake` passed 7 of 7: the patient walked to the bed, the medic gave a painkiller first (overdose 15
at most), cut after 36 s, drained the pneumothorax and closed up. `escortdown` passed 7 of 7 (354 shots, no friendly hit,
the drag started in 1 s, the charge was inside in 19 s). `operate pneumothorax`, `operate cavity`, `medrules` (67),
`minecover cover` and `recharge` (one cell swapped) pass.
Performance (same map, nine bots, 200 s each): 15.1 → 5.5 ms a second overall; "work scheduling and restocking"
9.5 → 2.2 ms a second, calls over 8 ms 77 → 1.
Fixed while testing: on run 148 the patient already stood at the bed and nobody operated (the second cause fixed here);
the paralysis `escortdown` picked differed from round to round (the test's own fault, now fixed).

### Fixed
- **Guards move to where they can shoot** (`AIObjectiveEscort.Formation.cs`): the longer a crewmate (the one escorted,
  mostly) is in a guard's line of fire, the farther ahead and out its place moves, up to 3.3 m ahead of the charge and
  3.5 m to the side: the charge is then behind the muzzle. It used to move out sideways only.
- **Conscious patients with a pneumothorax or tamponade get their operation** (`medical.xml`: `awake="true"` on `drain`
  and `tamponade`; `Surgery.Walk.cs`): a needle only holds a pneumothorax around 15, drainage is the cure. A conscious
  patient walks to the bed and waits; one already standing at the bed now counts as waiting for surgery too (it didn't,
  so the medic never cut).
- **A docked outpost is not our sub** (`WorldState.IsCrewSub`): an outpost on the crew's own team is no longer tidied,
  swept, restocked from, or searched for suits and cells (in play bots carried the station's goods aboard and stowed
  the sub's oxygen tanks in the station).
- **"Won't treat …" no longer floods the console** (`RescueGate`): once per patient and reason for the whole crew in
  five minutes.
- **Items that can't be stowed** (`FloorSweep`): a kind that failed three times last round gets one try in the next;
  a trip given up at once counts as three and says so.

### Performance
- With nine bots CWP's share of the server went from about 15 ms to about 5.5 ms a second, and calls over 8 ms from 77
  to 1 in 200 s. `Recharge.CellContainer` went through every item prefab for every container (now once per kind of
  item); `Armory.AmmoSupply` and the sidearm search went through every item aboard per bot and kind of gun (now one
  shared list). `cwp_perf` lists the parts (`Perf.Part`).

### Known issues
- As before: nobody guards against a hostile outside a breach; `burn reactor order` loses a bot to pressure; the
  selftest's "stretcher to the bed" check fails from some starting positions; the `guards` scenario is out of date.
- The outpost rule has its selftest only: no docked outpost was tested (the sandbox has none). The guards' move was seen
  in the log and the evacuation scenario still passes; how much shorter a guard is held up was not measured.

## [2.20.2] - 2026-12-07

From the second session of the same day: the captain (the player) went out on a scooter with one guard carrying a
submachine gun and met eight fish. The guard had just said "you are in my line of fire"; four seconds later a burst hit the
captain in the head from 1.4 m, which with Neurotrauma put him down at once. The guard then "cleared the hostiles first"
while the captain bled out beside it for 68 s. Four of the crew were standing by aboard and nobody came out; the medic had
been sent to a turret.

**Tested** (dedicated server without players, K-01, Neurotrauma CS 2.0.18, runs 141–147): selftest 516 passed, 1 failed (six bots; 508 of 508 with four, see the known issues).
`escortdown` passed 7 of 7 twice: with the charge 1.4 m beside the guard the guard fired 289 / 351 times with no friendly
hit; after the charge went down the drag started in 1 s, a reinforcement was sent in 1 s, and the charge was inside in
18–20 s; the medic never held a turret post. `escortdown off` (the control): nobody is sent, the guard starts dragging
after 52 s when its rounds are gone, and the charge isn't home within 140 s. Regression: `minecover cover`,
`radiation nomeds`, `ntcare infection`, `operate ribs`, `medrules` (67), `escape`, `breachorder ballast threat` pass;
`breachorder ballast threat outside` is still 2.20.0's known issue (two checks fail, as on run 136).
**Not reproduced**: the control (the old rules) didn't hit the charge in this scenario either, so the very round that hit
the player wasn't reproduced; what changed are three gaps found in vanilla's code and the logs (rounds fired from the held
key without a check, an accepted chance that applied to players too, a cone checked for 15 m only), two of which (the
stray round, the turret) did happen in testing before they were fixed. The `guards` scenario is out of date (its guards
have no suits, and the air rule sends them home first); its result this time means nothing. What a human player changes
has to come from play.

### Fixed
- **Shot gate** (`<CloseCombat gate="true">`, `Combat/CloseCombat/CloseCombat.Gate.cs`): vanilla's
  `AIObjectiveCombat.UseWeapon` holds the Shoot key down as well as firing, and the character's own update fires the held
  gun from that key on the next frame (most rounds of an automatic weapon leave that way) with no friendly-fire check; a
  bot stunned by a bite gets no AI update, keeps the key, and fires wherever the gun points when it comes to. Every round
  is now checked as it is fired, and a held key with no fight behind it fires nothing.
- **No chances** (`playerrisk="0"`, `closerange="300"`): with a player, the one escorted, someone down or badly hurt, or
  anyone within 3 m of the muzzle in the cone, nothing is fired. `risk` (the accepted chance per second of hitting a
  crewmate) now only applies to able bots further away, and its default goes from 0.1 to 0.05. Players get twice the
  berth; crewmates within 5 m are no longer put to vanilla's sight check (its answer is cached for a second).
- **Length of the cone**: out in open water crewmates are looked for as far as the round flies (60 m at most); it was 15 m
  past the enemy (in testing a stray round hit a reinforcement 34 m off).
- **Turrets** (`turretmargin="250"`): bot gunners hold fire while one of ours out in the water is within 2.5 m of the line
  or the landing point (in testing a pulse laser burned the guard beside its target).
- **Evacuation** (`<Escort evacuate="true">`): with the one escorted down and hostiles still at them, guards clear for 6 s
  at most (2 s when the casualty is dying); against three or more, or with nobody left who can fight, the drag starts at
  once. Whoever can't fight drags, the others cover; the dragger isn't pulled back into a fight, and the drag isn't
  dropped because a hostile is near.
- **Reinforcements** (`<Escort reinforce="true" reinforcements="2" keepaboard="1" reinforcerange="6000">`,
  `Escort/Order/Escort.Reinforce.cs`): when someone is down out there with hostiles around, or the hostiles are three or
  more and over twice those who can fight, the crew sends armed hands out on its own (never the medic, one stays aboard,
  within 60 m of the sub) with a tank, a gun and rounds only. It is a plain objective, not an order: nothing is saved
  with the campaign, a player's order replaces it, and it ends when the casualty is aboard. The gunners are asked to
  cover. Also for someone down in the water with no escort (the outside rescue waits for hostiles to leave).
- **No medic at the turrets**: battle stations and the turret watch take the medic only with no other hands and no
  serious patient; a medic at a turret leaves it when one comes up. (In that session the medic was posted five times with
  four to seven hands standing by and two pneumothorax patients waiting.)
- **Vital signs no longer flap**: a patient off duty because a sign was rising stays off for 90 s after it last rose.
- **Missing medicine** is only reported for items tagged medical or chem (no more "no Beer aboard").

### Known issues
- From 2.20.0: nobody guards against a hostile outside a breach; `burn reactor order` loses a bot to pressure.
- Seen in the same session, not handled yet: a pneumothorax marked "needs surgery" got a needle only; docked at an outpost,
  bots took items from the outpost's cabinets and stowed the sub's oxygen tanks there; about 450 lines of "won't treat …
  nothing usable" in one session; items that don't fit any cabinet are retried every round; "work scheduling and
  restocking" took 118 ms once.
- The selftest's "stretcher to the bed" check fails at the start of a six-bot round (that bot has no path to the bed at
  that moment) and passes with four; unrelated to this version.

## [2.20.1] - 2026-12-07

From a real session (campaign, K-01, Neurotrauma CS 2.0.18 and about 80 mods): "nearly the whole crew was dying and
nobody said of what". The captain brought an EK Mods *Incendium Fuel Rod* back from a wreck and stored it in a cabinet
in engineering. That item's effect is "always, everyone within 1.25 m: radiation sickness +2 a second", and vanilla
applies an item's Always effects wherever it is, a cabinet or a bag included. The crew stowed loot in the cabinets next
to it 119 times in 25 minutes. Neurotrauma's radiation sickness takes no vitality, shows no icon, fades 0.02 a second,
damages lungs, bones and organs above 25 and causes seizures from 50 (ten seconds out cold, again and again). There was
no antirad aboard; the one bottle of another mod's pills was carried around as clutter. The medic ran to every seizure,
had nothing to give and left; 187 console lines said "nothing usable", and the captain was told nothing.
Not caused by the mod updates of that morning: radiation sickness is the same code in Neurotrauma 2.0.14h1 and 2.0.18.

**Tested** on a dedicated server without players (K-01, Neurotrauma CS 2.0.18, runs 138-140): all 498 self-test checks
pass, and so do `radiation`, `radiation nomeds`, `radiation off`, `breachorder high beam|water|outside|none`,
`ntcare infection`, `operate ribs`, `bed breath`, `breachorder ballast threat`, `escape`, `minecover cover` and `medrules`
(67 checks). `breachorder high foam` can't be set up on the K-01 (no dry room high enough) and wasn't run. Three things
were fixed during these runs: the outside weld went round the sub's bounding box and never reached the spot outside the
breach; the medic's standby ended every time a patient fainted, and blood typing and tidying took it for walks; the
`radiation` scenario needed five bots (four will do now). Known issues carried over from 2.20.0: a hostile outside a
breach isn't guarded against, and `burn reactor order` loses a bot to pressure. Anything with human players aboard
needs reports from real play.

### Added
- **Radiation sources aboard** (`<Hazards aboard="true" dose="50">`, `Exploration/Hazards/Hazards.Aboard.cs`): an item
  whose own Always effect irradiates whoever is near, wherever it lies (found by what it does). Once someone's
  radiation rises within its reach the crew knows it: said on the radio once (the item, the room, the cabinet or who
  carries it, "take it apart or throw it out"), every bot goes round it, stops at its edge and drops the trip after 8 s,
  nothing is stowed into containers in its reach, and a bot standing in it leaves (`AIObjectiveLeaveHazard`). Only a job
  with a clock goes in: a player's order, an escape, and for bots below `dose` radiation a fire, a fight, someone down,
  damage control in a crisis. Whoever wears gear that takes nine tenths of it isn't kept out. A rise nothing explains
  (three seconds in a row) makes a learned place for `memory` seconds.
- **Radiation sickness and repeated fainting as vital signs** (Neurotrauma): serious from 25 (the medic looks), critical
  and off duty from 50 or while it rises; passing out twice within five minutes with vitality left is critical too.
- **Medical report** (`<MedReport>`, `Medical/Briefing`): the medic says a diagnosis the first time it is with a patient
  ("確診：X 輻射病 101（缺消輻靈）、肺損傷 62（用 …）"), radios the crew's state when it changes materially (at most every
  `gap` seconds, again every `interval` while someone is serious), and says once per missing item how to get it (the
  recipe with what of it is aboard, a store). Console command `cwp_medreport`: the full list, and said now.
- **The medic stands by** while a serious patient can be given nothing: by the treatment bed, or the worst patient
  without one, instead of wandering, blood typing or tidying (`standby`); making and fetching medicine still come first,
  and patients that can be treated are treated, after which it comes back.
- **Light duty**: a bot off duty by its signs alone that nobody can give anything goes back to its own jobs after 45 s
  (still no helm, turrets or dispatch), and returns to the medic as soon as something for it can be had.
- **Borrowed medicine**: what a caregiver needs and only a crewmate carries is asked for (`<Lending>`).
- **A dose that still works isn't repeated**: an item whose own lasting effect is running on the patient and covers
  what it is for is not given again (vanilla looks 10 s ahead; a 120 s medicine was given every 2 s).
- **Neurotrauma contract check**: at the start of a round CWP checks every member it reads by reflection, the settings
  it reads, the ids of the vital signs and medical.xml's ids, and prints `[CWP 相容] Neurotrauma 2.0.18：… 都對得上`, or
  one red line per problem with what it costs; a version newer than the one checked (2.0.18) is noted.
- medical.xml: antirad for radiation sickness (from 25; two in the kit, made by the medic when the ingredients are
  aboard), a procedure note for radiation.
- Dev harness: `cwp:scenario radiation [nomeds|off]`, and self-test checks for all of the above.

### Changed
- A Neurotrauma seizure's ten seconds out cold is no reason for a medic to run there with nothing to give, and isn't
  "passing out soon".
- The "nothing usable" line names what the patient has and what is missing.
- "Not aboard: …" names the most effective missing item first (it used to follow the list order and named a beer).
- In wrecks an Always source inside a cabinet is recognised as the item it is, and radiation is never a "mild" hazard.

### Fixed
- "約 5 秒後昏迷" said about someone already out cold: Neurotrauma's unconsciousness marker (a paralysis at its maximum)
  was taken for a paralysis about to peak.
- Neurotrauma 2.0.18: the tamponade is cleared by drainage unless `NT_OpenCloseTamponade` is on (then by opening and
  closing); CWP's table had the 2.0.13 meaning (the other way round), which hid the drainage entry by default.
- medical.xml: alien blood's note (it no longer adds blood loss since 2.0.14; still never used).

### Weld reach (breaches high up in tall rooms)
In play, three small holes in the K-01's reactor room ceiling stayed open a whole session while the bots took turns standing
under them, 34 times. Vanilla decides a welder's reach from a number that adds the arm's length in metres to pixels: 186 px for
the welding tool, while its beam ends about 245 px from the shoulder and only has to touch the wall. A player aiming up seals
such a breach; a bot was stopped by that number.
- Weld reach (`<WeldReach>`): a bot whose path ends under a breach beyond vanilla's reach but within the beam's welds it from
  where it stands (8 s of that without the breach getting smaller counts as a miscalculation).
- A breach beyond the beam is judged once and held for the whole crew, then in this order: swum up to when the water is deep
  enough, waited for when the water gets there within 90 s, a foam grenade in a crisis, someone in a diving suit welding it
  from outside; only then is it left alone, with one radio line saying why and what would work.
- Welding from outside (`AIObjectiveOutsideWeld`): not during a fight, while the sub moves, or with a hostile no turret covers
  within 20 m of the breach; back in for a hostile close by, little air or health, no way there, or no progress. The way
  there is searched round the hull as it really is and the rock near it (`WeldReach.Route`: a 1.5 m grid joined by rays
  as wide as a swimmer, planned again every 3 s); walled in outside, the bot is back within 6 s and says why.
- No welder is sent to a breach whose spot is inside a known hazard (radiation, a discharge coil…) until it has passed (unless
  the room is about to be lost and the hazard doesn't kill).
- A foam grenade is dropped straight under the breach (it had to be within 2 m, so never for a ceiling) and may be used for a
  single breach nothing else reaches (still in a crisis only).
- The weld watch now only handles blocked welds; "held for everyone after two finds, for three minutes" is replaced by the weld reach.
- `cwp:scenario breachorder high beam|water|foam|outside|none`; 19 more self-test checks (WeldChecks).

## [2.20.0] - 2026-12-04

Part 1 of the medical core, from the death analysis of a real session (with Neurotrauma): a crewman shot in the torso
(most likely friendly fire while five bots crowded a ballast tank) got Neurotrauma's abdominal infection, which one dose
of antibiotics cures while it is 20 or less, but nothing told the bots so; it became sepsis, antibiotics were stacked five
doses deep (each one harms the liver, kidneys, heart and lungs), he gave himself mannitol at medical 30 (it needs 60), and
his heart, lungs, liver and kidneys reached 100 while CWP, reading vitality only (84-100 %), said "stable, back to work",
sent him to weld and left him at the helm for 12 minutes; the medic manned a gun, and vanilla refused to treat a patient
running its own "find safety". Also merged: the fourth round of damage-control fixes (after live runs 128 and 129).

Part 2, from the same session (13:40:58 to 13:41:10): six breaches into a ballast tank that only cost buoyancy started
damage control, six and then seven bots were sent to seal them while a monster was in the tank and another bit through a
breach, five drew guns in the tank at once, five of the session's nine new injuries were bots sent there, and that is
where the torso gunshot came from. The causes: damage control started at three known breaches whatever they led to, the
buoyancy job took one hand per breach without a limit, a dispatched job (59.15) outranked fighting intruders (59), nothing
looked at hostiles when sending someone, and vanilla's own limit (nobody joins when more than five others are on the
leaks) was switched off for dispatched bots. Now the seal guard decides who is sent to which breached room, only a few
bots fire at one hostile inside the sub, and the abdominal infection above 20 is operated on.

**Live tests (test server, no players, K-01, 4 bots, runs 135–137):** the self-test passes (475 checks).
- Pass: the four vital-sign cases (abdominal infection, sepsis, organ failure, respiratory arrest in a suit; the control
  with the feature off fails as it should), both light-wound cases, the four escapes (leaving before the first burn), no
  unarmed bots sent into a ballast tank with a hostile in it, the per-room welder cap, the abdominal wash operation, a
  battery brought for an empty scanner, all six meltdown scenarios (no deaths), the suit run, mining cover, operations
  (ribs, artery), the medical rules 67/67; a big fire is now fought by three bots from the corridor and its door is shut.
- Known issues (next version): a hostile outside a breach isn't held back by the seal guard and no cover is asked for;
  in the scenario that forces a meltdown with fire and flooding at once (`burn reactor order`) one bot still got no suit
  and was crushed; an extinguisher was stowed once while the fire burned; a patient taken to the bed sometimes leaves
  its range for a few seconds; two scanner scenarios ran out of their 90 s (the medic types blood first, which is the
  intended order; the limit is too short). Real players and other submarines are untested.

### Added
- **Neurotrauma's vital signs** (`Medical/Triage/Triage.Neurotrauma.cs`, `<Triage vitals="true">`): one classifier by
  affliction id, whatever the vitality. Serious: an organ at 60 or more, sepsis, an abdominal infection, gangrene from 10,
  pneumothorax or tamponade from 5, internal bleeding from 20, hypoxemia from 10, brain damage from 5, a stroke,
  fibrillation, traumatic shock from 20. Critical: an organ at 90, an arrest, hypoxemia from 50, brain damage from 30, a
  ruptured aorta, a heart attack, sepsis from 50. Acute (as urgent as passing out within the minute): an arrest, heart or
  lungs at 99, hypoxemia or brain damage rising over five seconds (not in a room without air: that is for diving gear).
  Off duty: critical, or serious and getting worse. Without Neurotrauma nothing changes.
- **Injury log** (`<Injuries>`): `[CWP 受傷] X ← Y (weapon, limb, afflictions)` for every hit on a crewmate by someone or
  a weapon, throttled per attacker and weapon; friendly fire is marked with what the shooter was doing, how far, in which
  room (the basis for the friendly-fire rules of part 2). Log only.
- **Health scanner choice** (`<Scanner>`): what a scanner is comes from the item (a StatusHUD, head-worn or held, a
  battery slot), not its id. A head-worn one is worn while no helmet is needed; with combat, boarders or a dive a helmet
  aboard goes on and the scanner into the bag; a handheld one is carried and kept charged. Scanner chores rank 21, below
  blood typing and blood-bank draws (22); the scanner never takes the hands; an empty or low battery is brought by an
  idle crewmate (assistants first) before the medic walks for it (`wait`, 90 s).
- **medical.xml:** `upto` (only up to a strength), `medic="true"` (caregivers only), forbids with limits (`id:n` above n,
  `id<n` below n), `<Chronic from>`, and `from` below vanilla's treatment threshold now treats early.
- **Tests:** `cwp:selftest` (the classifier on made-up affliction sets, off duty and back to work, the rescue-target
  override, the forbids grammar and mannitol's gates, the scanner plan, charged versus empty, the empty cell slot; with a
  round and Neurotrauma, antibiotics offered, no second dose, mannitol by the medic only, the report naming the organs);
  `cwp:scenario ntcare infection|sepsis|organs|arrestsuit [off]` and `cwp:scenario scanner helmet|nohelmet|empty`.
- **Seal guard** (part 2; new module `DamageControl/SealGuard`, `<SealGuard>`): once a second every room with known
  breaches gets a verdict, enforced where vanilla asks whether a leak is a bot's target, so it holds with and without
  damage control. Players and bots under a player's order to fix leaks are never limited.
  - *Danger rule:* with a known hostile in the room, or one outside within 4 m of a breach (`reach`), no unarmed bot is
    sent. Inside: nobody seals; one armed bot clears the room first (its fight ranks 59.75, above the dispatched jobs)
    and the room opens again once it is clear. Outside: at most one armed welder, and the turrets are asked for cover
    (`FieldsOfFire.RequestCover`) every second. When the room's clock is under 90 s (`force`), or a dry room has been
    held for 120 s (`maxwait`), armed welders go anyway and the crew calls for help on the radio when there are none;
    unarmed welders go only when the sub itself is lost within 90 s (buoyancy, crush depth, the last dry rooms) and
    nobody armed could go for 15 s (`lastresort`, 0: never). Console: `[CWP 損管] X 不派去 房間：裡面有 敵人（…）→ …`.
  - *Welders per room:* a ballast tank or airlock 1 (2 with the buoyancy at risk), a dry room 2, a room of 25 m² or more
    3, never more than its breaches, one room per welder, 6 ship-wide (vanilla's "more than five others"); a room lost
    within 90 s takes a welder per breach, up to five, whatever its size and the ship-wide number. The rest wait their
    turn; a welder that doesn't go for 12 s gives its room to the next. The dispatch's sealing job goes to those bots
    only.
  - *Buoyancy-only breaches* (ballast tanks, airlocks) wait during a fight or boarding and while anything has a shorter
    clock, unless the sub loses its buoyancy within 300 s (`buoyancyrisk`); and they no longer start damage control by
    themselves.
  - A device or reactor job in a room with a known hostile isn't given to an unarmed bot (unless its clock is under 90 s).
- **Shooters inside the sub** (`<CloseCombat roomshooters crowd crowdrisk toolsdown>`): at most 2 bots fire at one hostile
  inside the sub at a time (the one it has hold of or goes for always may); with 3 or more of the crew in the room the
  accepted chance of a wasted round on a crewmate drops from 10 % to 2 % a second, rounds through a crewmate aren't
  accepted, and a bot that just hit a crewmate (the injury log) holds its fire for 5 s; a welder or cutter isn't used as
  a weapon while a crewmate shares the room (an unarmed repairer backs away, as vanilla does with nothing to fight with).
- **Abdominal wash** (medical.xml `<Operation id="cavity">`, Neurotrauma): above 20 antibiotics do nothing, so the medic
  opens the torso, retracts, uses the antiseptic sprayer loaded with saline (`antibloodloss1`; the medic loads it), waits
  until the infection is gone (Neurotrauma clears it when `caviclean` reaches 100; the suture would clear the wash) and
  closes. The same gates as every operation. `<Operation awake="true">`: a conscious bot with it (seen by the medic's
  scanner) walks to the bed and waits, also with `<Surgery surgery="downed">`. New in medical.xml: `<Do loaded>`, a step
  with both `state` and `cures`, `<Operation awake>`.
- **Tests (part 2):** `cwp:selftest` (what starts damage control, the deferral, the welders per room, the danger rule,
  who gets which room and who queues, the dispatch's sealing and device jobs, the shooters' rule and the crowd, the
  wash's plan and steps); `cwp:scenario breachorder ballast threat [outside] [off]`, `breachorder crowd [off]` and
  `operate cavity`.

### Changed
- **Casualty care** takes a bot unfit by the vital signs off duty at any vitality and never says "stable, back to work"
  while it is; what is left that doesn't get worse (old organ damage, gangrene) is named when it goes back. Steering is
  left too.
- **No duty for the unfit:** the damage-control dispatch, the helm watch and the turret posts and watch skip them, and
  relieve one who becomes so. Their diving suit isn't stowed meanwhile.
- **The medic's first aid** ranks 59.35 with a serious or urgent patient: above battle stations (59.2), the dispatch,
  stowing, crafting and restocking; below the fire team, suiting up, the downed, escaping and the player's orders. A
  serious patient ranks before the merely hurt among the medic's patients.
- **Vanilla's first-aid refusals:** a patient running "find safety" only for its own breath (Neurotrauma's breathing in a
  room with air, no fire or water) or treating itself with nothing that helps is still a target for the medic;
  Neurotrauma's arrests pass the rescue gate (CPR needs no item).
- **The "left over" report** names Neurotrauma's hidden vital signs (organs, infection); what only a scanner shows
  counts only with a charged scanner (`MedicalKnowledge.HasScanner`, the patient assessment).
- **Damage control starts** at three breaches that count: those into ballast tanks and airlocks only while the sub loses
  its buoyancy within 300 s. The dispatch's sealing job takes as many hands as the seal guard gave its rooms, not one per
  breach; vanilla's limit on welders is no longer lifted without a bound for dispatched bots.
- **The buoyancy clock** counts a breached ballast tank only for the room it has left: with nothing coming into the dry
  rooms and less room in the tanks than the buoyancy budget, "the sub loses its buoyancy in N s" no longer counts down
  while a tank fills up.
- **The vital signs** say "藥沒用了，要開刀" for an abdominal infection above 20, the "left over" report "要開刀", and such a
  patient counts as a surgical need (a surgical entry now has to apply at the strength there is). The antiseptic sprayer
  is part of the medical kit list (1) and locked for first aid on an opened patient.
- **Antibiotics** treat the abdominal infection from 1 up to 20 and, like sepsis, one dose at a time (`given`); **mannitol**
  only by a caregiver with medical 60, never with hypoxemia above 30 or blood pressure below 70; **thiamine** not on an
  organ at 99 or more; an organ at 99+ is "only a transplant", gangrene from 15 "only an amputation", below 15 "recedes by
  itself"; respiratory arrest with the lungs at 99+ isn't taken to the bed.
- **Recharge** also fills an empty battery slot in powered gear a bot carries.
- **The medic's Neurotrauma scanner entry:** `fill="mobilebattery"`, priority 35 → 21 (the vanilla head scanner too).
- **Damage control, round 4 (merged):** after damage control ends, a breach into a dry room stays ahead of routine
  repairs (up to 5 minutes); a breach out of reach is put down after 15 s without progress and given to someone else
  after two tries; device jobs only go to bots vanilla would let repair them and are moved after 10 s unused; an
  ordered reactor repairer counts against the reactor's hands. Fire: bots in a burning room are checked 20 times a
  second and taken out before vanilla's escape leads them into flames; "can't win" only after the whole team sprayed
  (up to two more hands) or when a boundary door is about to be lost, the compartment is emptied before its doors are
  shut, the verdict holds at least 15 s, and extinguishers aren't stowed while it burns. Light wounds wait for the suit
  when the bot's own room floods within 60 s, and for a duty only when that duty really ranks. Emergency scenarios lock
  the sub's vertical movement (`sink` keeps it).

### Fixed
- Neurotrauma's abdominal infection was untreated (no known treatment); antibiotics were stacked at high sepsis.
- A crewman with failing organs was sent back to work, to weld and to steer; the medic manned a gun first.
- The report said "nobody knows how to treat" gangrene and organ failure.
- Six ballast breaches that only cost buoyancy started damage control and sent seven bots into a tank with a monster in
  it; unarmed bots were sent to seal and repair next to hostiles; any number of bots piled into one room to weld.
- Five bots fired at one monster in one room; a welder was used as a weapon in a crowd.
- Nothing could be done about an abdominal infection above 20.

### Fixed (live run 135)
Live run 135 tested part 1 and the fourth damage-control round. The fixes below were spot-checked in live run 137
(12 scenarios; see the test note above); not every item was re-run.
- **Meltdown:** a bot waited out of the blast in the engine bay, a dead end behind the reactor room; the blast breached
  both and it was crushed 9 s later with no suit and no way out. A room that leads on only through rooms wholly inside
  the blast is now the last choice for a bot without a suit (crossing flames it holds out for comes first). A bot
  already out of the blast's reach no longer leaves its spot to cross flames, and vanilla's "find safety" waits while
  it holds there.
- **Fire, nobody sprayed:** a spray spot was only looked for in the burning room and the one next to it, so a wide
  fire next to a short room had "no safe spot" and was never fought. Spots are now looked for along the whole floor
  within the extinguisher's reach.
- **Fire doors:** the "door about to be lost" verdict waited for the sprayed part to stop shrinking while other flames
  grew to the door; it now also counts the fire as a whole. A fire door is only given to someone who gets to its button
  without crossing the burning compartment (a hatch in its floor was given to bots on the wrong side, twice). A fire
  door found open again after the crew shut it, unless a player opened it, is shut again after 5 s and logged (it was
  left alone 45 s; what run 135's log suggests happened), and bots only walking past don't open the doors of a
  compartment being shut in.
- **Reactor behind a fire:** with the controls clear but flames on the only way there, every hand was turned back as
  it stepped into their reach. The hand of an overheating reactor now crosses them when it holds out for it.
- **Breach out of reach:** outside damage control a put-down weld wasn't counted, so the same bot went back to stand
  under the same hole again and again. It is counted now, and a hole found out of reach twice is left alone by the
  whole crew for 3 minutes.
- **Test scenarios:** `breachorder` opened its holes with vanilla's wall burst (14 at once cut a bot to 32 %) and some
  out of the welders' reach (never sealed); `blasttrap` never exercised its trapped rule; several measurements counted
  the wrong thing. See [TESTING](docs/TESTING.md).

## [2.19.1] - 2026-12-03

Phase 2 of the treatment beds (Neurotrauma): bots operate, on by default (`<Surgery operate="true">`) since it passed in
game. Live run 132 (test server, no players, K-01, one run each): the self-test passed (304 checks), and `operate ribs`,
`artery`, `foreignbody` and the refusals (`nobed`, `lowskill`) passed; no transfer to a bed started at all, and three
operations stood still. Live run 133 (the same, 4 bots, full physics forced, one run each), after those fixes: all nine
`operate` scenarios passed (`ribs`, `artery`, `pneumothorax`, `foreignbody`, `ribs nopain`, `ribs nobed`, `ribs lowskill`,
`artery interrupt`, `ribs kit`), `medrules` 67/67, and `bed ntdown` and `bed cardiac`; `bed down`, `breath`, `shock` and
`wetroute` failed. Live run 134 after those fixes: the self-test (323 checks), `bed breath` (twice), `shock`, `ntdown`, `cardiac`
and `ladder` pass, and the eight `operate` scenarios and `medrules` 67/67 still pass. Known limits: one `bed down` took 76 s
to reach the bed (another bot held the patient; the target is 60 s); the mid-drag events of `bed down order` and `fire`
did not trigger, so those are not tested live yet; `bed wetroute` got no medic that round. Real players and other
submarines are untested.

### Added
- **Bots operate (`<Surgery operate>`, Neurotrauma):** a medic operates on a bot of ours that is down by the bed, waits
  there for surgery, or is really unconscious (0.5) where no bed can be used. Players are never operated on, only told
  on the radio. What is done comes from medical.xml's new `<Operation>` rows: a ruptured aorta, a carotid cut, internal
  bleeding from 40 and an arm or leg artery (opened, retracted, closed: the suture cures them), pneumothorax and
  tamponade (drainage), skull, neck and rib fractures (drill, then osteosynthesis implants, on the real Head or Torso),
  spinal cord injury (spinal implant) and foreign bodies from 15 (tweezers). Several on one limb share one opening, life
  threats first. Saws, organ scalpels, transplants and the multiscalpel are refused whatever the file says.
- **Every gate before the first cut, each logged as `[CWP 手術] X 不開刀：…` when it changes:** the patient by a bed with
  safe surgery 30 or more (or unconscious in place), no fire, flood, intruders, boarding or combat there, nobody else's
  incision on them, and a forecast of at least 45 s unless the operation is the cure; the medic without an order, not
  hurt, both hands, Neurotrauma's surgery skill (medical) at least `skillopen` (30) to open and close and `skilldeep`
  (45) to drill and implant (Neurotrauma's success chance is skill/required, so bots only operate at 100 %), the tools
  (real ones or a surgical kit used as its buttons are), one suture per limb, the implant or drain, and, unless the
  patient already has analgesia or is unconscious, a painkiller the medic surely succeeds with whose dose keeps the
  opiate overdose within 30 (opium +25, morphine +30, from `<SurgeryRules painkillers overdose>`).
- **The operation (`AIObjectiveOperate`):** everything is fetched before the first cut and never after it; the cut waits
  for analgesia 8 (or unconsciousness); each use is checked a second later on the afflictions, because Neurotrauma's
  tools silently do nothing when a condition fails (two misses give the step up or abort); a state gets at most 30 s to
  reach 99; retracting and drilling need safe surgery or unconsciousness again right before.
- **It always closes:** an order, danger, traumatic shock at `shockabort` (25), cardiac arrest, the patient out of the
  bed's range for 3 s (in place: waking up), analgesia gone with no dose left, a tool without effect or a run over 6
  minutes abort, and an abort only sutures every limb it opened, then stops. While a limb is open the operation ranks
  just below vanilla's emergencies, so an order waits for the suture. A medic taken away anyway or down is replaced by
  another bot with medical 30 and a suture after `closeupdelay` (6 s); with nobody, the crew is asked on the radio.
- **Locks:** on an opened patient nobody's first aid uses the suture, drainage, implants, tweezers, cast, needle or the
  tools (`<SurgeryRules lock>`), nobody drags them, nobody takes them to a bed, and a second medic doesn't operate.
- **Settings and reports:** `<Surgery operate inplace skillopen skilldeep procedures kit closeup closeupdelay shockabort
  maxattempts>`; medical.xml `<SurgeryRules>`, `<Open>`, `<Operation>`/`<Do>`; `cwp_status` counts operations (done,
  aborted, closed up by someone else) and who is operating; `cwp_medical` lists the operations.
- **Tests:** `cwp:selftest` checks the rows, the forbidden tools, limb normalisation (Waist to Torso, Jaw to Head), the
  planner on made-up afflictions, the gates and the step machine move by move (abort closes every opened limb), and on
  a live bot the lock and Neurotrauma's surgery skill and kit tools. `cwp:scenario operate ribs|artery|pneumothorax|foreignbody
  [nobed|nopain|lowskill|interrupt|kit|off]` runs one operation by the bed.

### Changed
- **Bots operate by default:** `<Surgery operate>` is `true` now (it was `false` until live run 133). Set it to `false`
  to have patients only put by the bed.
- **Respiratory arrest goes to the bed whatever the hypoxemia:** medical.xml's ventilation row no longer rules out
  hypoxemia from 30 (only a cardiac arrest). Neurotrauma's hypoxemia rises only while the oxygen is below 50 (at most
  6.25 a second) and falls about 12 a second once it is back to 100, and the bed's ventilation gives that oxygen at any
  hypoxemia, while in place without a ventilation aid it only rises: the higher it is, the more the bed is needed. The
  drag is still at most 20 s (`maxeta`).
- **Tweezers only after retracting:** without an opened limb Neurotrauma's "field" tweezers add 5 traumatic shock per
  use whatever the painkillers; medical.xml's entry now requires `retractedskin` and a foreign body of 15.

### Fixed (live run 132)
- **No transfer to a bed ever started (2.19.0 too):** every bed hook on vanilla's rescue (the drag, keeping the rescue
  alive, its priority, letting go before fetching) only took rescues whose `SourceObjective` is first aid's `RescueAll`,
  but vanilla's loop adds its rescues without one, so none of them ever acted, silently. They now take any rescue that
  no other objective added (an escort's own still isn't theirs).
- **Every "no" is logged:** a medic with a downed patient writes why the patient isn't taken to the bed, also when there
  is no bed need at all, the bed can't help (respiratory arrest with cardiac arrest: 「床幫不上」), someone holds or carries
  them, they are there already or a failed transfer is cooling down. A reason is printed when it changes, at most every
  30 s while two take turns. Ruling-out reasons (too far, won't make it, an unsafe way) now come before "treat in place
  first", so a flooded route is named as such.
- **Treating in place before a surgery drag ends:** only what the medic (or the downed patient) carries counts, and at
  most 20 s from when the medic got there; then the drag starts and the treatment goes on by the bed. A condition that
  keeps coming back held the drag up forever.
- **Held while doing something else:** a rescuer that switched to other work (changing clothes, supplies) kept dragging
  the patient along, because vanilla tells only the top-level objective it was deselected. With beds active, a bot
  holding a downed person with nothing in its current work about them lets go (not on a ladder; not while the room is
  killing the patient). The medic also lets go before fetching an item anywhere, not only by the bed: vanilla dragged
  the patient to the cabinet through a flooded room.
- **The stretcher doesn't drag for convenience through water:** to a busy medic or the medbay only along a safe way;
  out of a room that is killing the patient as before.
- **Operations no longer stand still:** three operations (pneumothorax, ribs without a painkiller, ribs with only the
  kit) started and then did nothing for 150 s without a log line, behind a fetch or walk that never finished.
  `AIObjectiveOperate` now runs them alongside, ends a fetch as soon as the item is carried and the walk as soon as the
  patient is near, gives either 45 s, and logs what it fetches and that it walks over.
- **Tests:** `cwp:selftest` builds vanilla's own `RescueAll` and checks that its rescue is taken (and an escort's isn't),
  what counts as being about a patient, the reasons for not moving, the 20 s in-place limit, the operation's concurrent
  fetches and time limit, and the chest rule against the 2.19.1 lock (an opened torso's drain is the operation's, first
  aid doesn't offer it). `bed` keeps its patients down with Neurotrauma's unconsciousness too (a paralysis cure woke one),
  is invalid when the patient was up before anything moved them, keeps `shock`'s shock until arrival, floods a
  `wetroute` room not joined to the start's and fails only a drag into water, accepts treatment in place instead of CPR
  for `cardiac`, logs the room, water and who holds, and ends with `情境 bed … 結果：…｜通過 N、失敗 M`. `operate interrupt`
  looks for the retraction 20 times a second.

### Fixed (live run 133)
- **A patient hung in the medbay hatch ("抓不住 5 次"):** the carrier climbed down faster than the body came, stepped off
  the ladder, and the patient stayed lying across the hatch 1.4 m above it for 8 s; vanilla's drag then let go each time
  the carrier grabbed from below (it drops a grip with a floor between the hands and the arms), so the five "lost grips"
  were five frames in under a second. Now a grab is only made where vanilla's drag keeps it (no wall or floor between,
  not with the patient hung above in another room); a grip lost within 0.5 s is a slip, not a drop (at most 12); a
  patient hung in a hatch for a second is let go of and taken again from above or from the ladder (the third time the
  transfer gives up);
  and on a ladder the carrier waits (at most 4 s each time) while the patient trails more than 0.9 m behind, because
  vanilla pulls the body through the hatch only while it climbs. Each is logged (`一抓就被放開`, `卡在艙口`, `在梯子上等`).
- **The patient dropped halfway when the medic arrived:** a first-aider dragging a patient to the bed handed them over
  to the arriving medic by letting go where they were (in the hatch, in `breath`). A helper now finishes the drag; the
  medic takes over by the bed. A new carrier's drag starts its counters from nothing (the medic had inherited the
  helper's 4 drops).
- **Respiratory arrest abandoned on the way:** the drag stopped at hypoxemia 38 and never started again ("床幫不上"). On
  the way to ventilation now only a cardiac arrest stops it (not the falling oxygen, the hypoxemia or the forecast they
  make: the bed reverses them). A medic carrying a bag valve mask gives it first when the oxygen is below 50, at most 8 s.
- **"Already in the bed's range" through the ceiling:** a patient lying in the room above, 196 px from the bed, got its
  safe surgery through the floor and counted as covered, so no transfer started for 20 s, until a nudge took them 9 px
  out (`shock`; also `down`). Being covered now needs the bed's room, as arriving and staying always did (anaesthesia's
  own safe surgery doesn't count either).
- **Tests:** `cwp:selftest` checks the slip/drop rule, the hatch rule, waiting on a ladder, the counters for a new
  carrier, vanilla's wall test in the sub's coordinates, the ceiling not counting as the bed's room, a ventilation drag
  going on at hypoxemia 60 and stopping for a cardiac arrest, and no bag first while the oxygen is up. `bed wetroute`
  shuts the flooded room's doors and hatches and keeps the start's and bed's rooms dry (the water had run into the
  medbay); the bed room's reason is accepted too but logged as not testing the route. Bed runs switch operating off
  for their length.

## [2.19.0] - 2026-12-03

Phase 1 of the treatment beds (Neurotrauma), after the report "NPC 不會用船上的病床，所以不會進行手術". Bots still don't
operate in this version. Its checks are `cwp:selftest` and the `bed` scenarios listed below. In game no transfer ever
started in this version (live run 132, fixed in 2.19.1); with 2.19.1's fixes `bed ntdown` and `bed cardiac` passed in
live run 133, and `down`, `breath`, `shock` and `wetroute` were fixed after it.

### Added
- **Bots use the bed (`<Surgery>`, module 病床與手術):** Neurotrauma's hospital bed and operating table give safe
  surgery and artificial ventilation to everyone within 2 m, lying on it or not. A downed crewmate with respiratory
  arrest (reachable within 20 s), traumatic shock under a painkiller, or a wound only surgery cures is dragged next to
  the bed by the medic before treatment; a busy medic's stretcher helper takes them straight to the bed, not just into
  the medbay. Conscious bots in shock walk there and try to lie down.
- **Stopping on the way:** a medic called away, a patient getting worse, or fire or flooding on the route make the
  carrier put the patient down and treat in place; never on a ladder. A patient pushed out of range is brought back.
- **Players are only told on the radio, never moved.** Patients waiting for surgery are put by the bed so a player can
  operate there.
- **Data and tests:** the new `<Surgery>` settings section; medical.xml `<Station>` and `<Bed>`; stations are recognised
  by what they do, not by name. `cwp:selftest`; `cwp:scenario bed` (down, ntdown, breath, breath far, shock, awake,
  cardiac, dying, ladder, ladder busy, wetroute, down far, down farmedic, fire, order, firecall, parkedfire, each with
  an `off` control).

## [2.18.2] - 2026-12-03

A hotfix after a report that the mining order stopped working: the bot took the order and then stayed aboard, logging
"外面還不安全" every 30 seconds, without the player ever learning why. Tested on the test server (K-01: `cwp:selftest` 234/234; `cwp:scenario minecover` cover, nocover
and insist pass; the fracture and medical-rule regressions pass).

### Fixed
- **Miners stayed aboard because of a hostile the turrets could deal with:** any hostile within `safedistance` (20 m)
  kept the miner in, measured from the bot even while it was still inside the hull, and whether a turret covered it
  didn't matter. "In combat" kept it in as well, and that is exactly when a player sits at a periscope or a gunner has a
  target. Now, aboard, the distance is measured to the way out (from the exit to the nearest spot) and to every spot on
  its list; outside, from the miner as before. A hostile a turret covers doesn't count (someone at a usable turret that
  can aim at it within reach, or one the battle stations would man now, for 45 s after cover was first asked), and the
  gunners are asked to cover it. A hostile with at most `<Mining weak>` vitality (100; a crawler has 80) doesn't count
  while the miner carries a weapon. Combat alone no longer keeps it in (`<Mining combatwait="true">` brings that back);
  intruders aboard still do.
- **The player never learned why:** the first wait of an order is said once on the radio (what, how far, that it looks
  again every 30 s, and that the same order again makes it go). The same order again while it waits makes it insist:
  "好，不等了，我現在就出去。", and that order no longer waits or turns back for hostiles (vanilla's self-defence and
  fleeing still apply). Giving up after the most waits is said too.
- **Out, home, out again:** being sent home by a hostile now counts as one of the waits in a row (the count starts over
  when it gets something), so it can't go on forever.

### Added
- **Fields of fire (`<FieldsOfFire>`, module 射界):** what each turret on our sub covers: its arc (vanilla's rotation
  limits, flips included), its reach (vanilla's AI range × its kind × `reach`), whether it can fire (condition, ammo,
  power) and who mans it. Each weapon kind has a profile: coilgun, double coilgun, chaingun, pulse laser and others
  plain; flak not closer than 3 m; railgun not closer than 5 m and only against large hostiles; depth charges only below
  the tube (±30°) and only against large hostiles; a fixed modded turret along its barrel. Vanilla turrets are recognised
  by identifier, modded ones by their data; `<Gun item="…" kind="…" reach="…" minrange="…" against="…" />` overrides a
  turret or a whole kind. Being on the sonar isn't cover (the sonar sees about 100 m, the turrets reach 35 m), but it's
  enough to ask the gunners to stand to. `cwp_status` has a new line for it.
- **Cover for someone working outside:** a turret that can reach a hostile someone asked cover for gets a gunner at
  battle stations, a lone crawler included.

## [2.18.1] - 2026-12-03

A medical hotfix for 2.18.0, after a report that the medic made too many AutoPulses. Checked offline (`check-all`) so
far, not yet in game; the new checks run with `cwp:selftest` and `cwp:scenario medrules`.

### Fixed
- **The medic kept making AutoPulses:** Neurotrauma uses the condition of its AutoPulse, AED and bag valve mask as a
  cooldown, not as what is left. An AutoPulse it puts on a patient (outer clothes slot; no bot takes it off) is at 0% for
  3 s of every 3.3 s. The kit count only took items at 1% or more, so it missed that one, and the medic made another for
  every patient wearing one. A reusable medical device (its XML puts its own condition back once it breaks) now counts
  aboard whatever its condition, and the port checklist uses the same number. A device is also made at most its need per
  round (`[CWP 醫療] 這一趟已經做了… → 這一趟不再做`); only a batch that turns up counts toward that, and one the
  fabricator cancels (a player's cancel, an ingredient taken out) is tried again a minute later
  (`[CWP 醫療] X 沒做出來（製造被取消或材料被拿走）`).
- **What counts as aboard:** the medic and the port checklist now count the same things: items on our subs (a body lying
  there included) or carried by a living crewmate anywhere; not stolen goods, nor what a crewman who died off the sub
  still carries (the checklist would otherwise have shown that AED as aboard).
- **Devices someone wears:** an AutoPulse left on a patient who recovered still counts, but no bot takes it off. The
  port checklist now says who wears it (`其中 1 個穿在 A 身上，要用得先脫下來`), and when every one is worn the item is
  reported as missing.
- **Medical kit sizes (`medical.xml`):** one AED, one bag valve mask and one AutoPulse. They were two each under
  `<Medical kit="2">`, plus two manual defibrillators: six FPGA circuits. The manual defibrillator is no longer in the kit
  or made by the medic (the AED does its job, and Neurotrauma's new subs carry none), but one aboard is still used.
  Nothing already aboard is taken apart.
- **Passengers:** the crew's reserve (`<Passengers reserve>`) no longer holds back a reusable device. A bag valve mask or
  an AED is ready again seconds later, so a passenger who isn't critical yet gets it.
- **Neurotrauma's diving knife in the medical zone:** it also cuts a tourniquet, so put-away and reshelving kept carrying
  it from the armory into full medical cabinets. A weapon that treats something now stays in the armory zone.
- **Harmless marks reported as "不知道怎麼治" (no known treatment):** the treatment leftovers no longer name Neurotrauma's
  first-, second- and third-degree burn marks (they only show how bad the burn is; the burn itself is treated) or
  antibiotics' drunk vulnerability (`<Ignore>`).

## [2.18.0] - 2026-12-03

The emergency repair core, Neurotrauma treatment trees and a blood bank aboard. The medical part was tested on the
test server (Barotrauma 1.15.34.1, Neurotrauma and three add-ons); for damage control see the test note below.

Damage control changed after two reports from sub editor tests: bots fighting a fire burned themselves down, and
after a reactor explosion the repair crew went for the reactor while the hull breaches were still open.

### Changed
- **Damage-control dispatch (`<Dispatch>`):** damage control no longer goes by a "dry base" that shrank as rooms flooded
  (with 45 breaches open it looked sealed). Every threat gets a clock from the game's own rules (each pool of connected
  dry rooms filling up, the sub losing its buoyancy or sinking to its crush depth, the batteries, what power keeps going,
  a meltdown, the air), and once a second each bot gets one job, the shortest clock first. The reactor gets at most one
  bot (`reactorhands`), and only when it is more urgent than the breaches. The console writes the threats and who does
  what (`[CWP 損管] 威脅` / `指派`). `enabled="false"` goes back to 2.17.1.
- **Fire safety (`<FireSafety>`):** managed bots spray from outside the flames' reach (from the next room through an open
  door if the room is too small, and only where a door or hatch is behind them), are taken out of the flames after a
  second (or before they wouldn't hold out), stay out a while after, and a bot under orders stays out while going back
  in would down it. Bots near a fire are re-ranked four times a second. A fire that can't be won is shut in once nobody
  is inside. The downed in the flames are left to the fire team, which puts the fire around them out first.
  - Escape: bots leave early by how fast the fire spreads, for a door or hatch and a room the fire won't reach (through the
    flames if they must). Vanilla's "don't enter unsafe rooms" no longer blocks the way out, and a bot standing still in the
    flames for 0.75 s picks another room. A fire reaching into the next room through an open door makes that room unsafe for
    bots passing through (a medic, door closing or repair headed for that room still goes).
  - An overheating reactor whose controls are in the flames: a bot touches them only if automatic control is then in time,
    stays at the controls only if that is in time and it can hold out for the work plus the way in and out, and otherwise
    doesn't go. The reactor hand may enter a reactor room that is unsafe only because of fire.
- **Meltdown evacuation (`<Meltdown>`):** a bot goes to the controls only if, by the game's own formulas, it can bring the
  temperature back in time. When the reactor can't be saved, bots within the blast range (750 px, read from the reactor)
  plus `margin` leave at once; while it can still be saved, everyone in range except the bot saving it leaves in time for
  the walk out. They wait in a room wholly outside the blast until it goes off or the temperature is back in range. The
  first to leave says "the reactor is about to blow" once on the radio, which is also the players' warning. The way out
  avoids burning rooms, and crosses flames only when the bot can take it with a margin to spare.
- **Suit run (`<SuitRun>`):** in a big flood (say twenty rooms filling after a reactor blast) every bot without a suit
  gets one it can reach along the real path before the rooms on the way turn deadly with pressure, shared out across
  the crew so no two race for the same suit and nobody keeps switching. With none in time it waits in a room that won't
  fill, and vanilla's find-safety no longer walks it into pressurised rooms. `enabled="false"` goes back to the old choice.
- **Light wounds wait:** vanilla ranks treating yourself at 60–70 even for light wounds, above every job. A wound that isn't
  urgent now waits behind fetching a diving suit when the bot's room is flooding, and behind its damage-control job when
  it has one and 60%+ vitality. Heavy bleeding, emergency self-aid and casualty evacuation are unchanged.

### Added
- **Treatment trees (Neurotrauma):** bots now work through the steps instead of only giving painkillers:
  - A fracture is bandaged, then cast, and only by someone with medical 40+ (a failed cast is used up too).
  - A dislocation is reduced with a wrench: at medical 60+ straight away; at 30–59 after one painkiller the medic is
    sure to pass, with the mildest side effects; below 30 not at all, only bandaged. Never with an opiate overdose.
  - A dirty bandage is only changed where there is a wound or infection, a cast is never cut off, and trauma shears and
    diving knives are only used with enough skill.
  - Broken ribs or neck: a bandage anywhere on the body counts, so they aren't bandaged again.
  - A drug still working isn't given again (mannitol, thiamine, saline, Ringer's); a patient in a stasis bag is left alone.
- **Blood bank (`<BloodBank>`, Neurotrauma):**
  - In peace, a medic with medical 30+ draws healthy crewmates up to the stock target.
  - A donor isn't given blood or fluids for the drawn blood for 10 minutes; real blood loss, bleeding or heart trouble is
    treated as usual.
  - Emergency: when someone needs blood now and nothing aboard fits, the medic draws a compatible crewmate. Failing
    that, it announces the requisition on the radio and borrows one pack from a healthy passenger (not a mission
    patient, once per passenger per round, `passengers="emergency|never"`).
  - Players are never drawn automatically; with `players="ask"` the medic only asks on the radio.
- **Departure checklist** with per-item counts (saline 4, Ringer's 2, empty blood packs, cartridges); medical crafting never
  uses blood packs as ingredients.
- medical.xml: NT Medical Records, NTCS Mission Expansion, NTCS Gene Adaptation; `<Ignore>` and `<Chronic>` keep trial-drug
  states and helpful genes out of reports, and a mission's main illness is reported as "only at the destination".

### Fixed
- Taking over a reactor from the player no longer clears its last user, which set its temperature ranges to the
  narrowest until the bot reached the controls.
- A stroke's entry kept a cut on the hand from being sutured; conditions are now checked per limb.
- A blood analyser below 50 charge doesn't count as a test; after a Neurotrauma revival rerolls the blood type, the old
  record is no longer used.
- Another mod's bandage-removing tools made a dirty bandage without a wound count as needing care.
- The departure checklist was rebuilt every time while docked, causing hitches.

**Damage control on the test server** (K-01 Nautilus, 4 bots, runs 127–129):
- Passes: breaches before the reactor (with several holes open the crew seals them first; vanilla never finished);
  an overheat that can be saved is saved; when it can't, nobody is in range when it blows (also with the controls on
  fire); no pressure deaths in the flood after a blast
  (meltdown hot and the suit-run scenarios; three in development run 128); small fires, escaping a room
  without air; light wounds waiting for a damage-control job.
- Known issues, fixed next: a big fire judged unwinnable isn't shut in when its room opens without a door into the next
  one, so it spreads there; when the only way out of a blast leads through a reactor room on fire, a bot can come out
  badly burned (worse than vanilla); escaping a fast-growing fire starts about 0.5–1 s after the first burn; with only
  one or two small holes "suit first" may not kick in; damage control may hand a repair to a bot without repair work
  (a captain, say).

## [2.17.1] - 2026-12-03

### Fixed
- **Bots walking back and forth into walls:** vanilla took a hurt crewmate as a first-aid target, found nothing to give and
  dropped them, and took them again a moment later; with Neurotrauma whole crews did this for minutes. A managed bot now
  only goes to a patient it can give something to (carried, or aboard where it may take it), or one who needs CPR, and
  leaves a patient alone for a minute after giving up (`<RescueGate>`).
- **Vanilla first-aid lines flooding the chat** ("rescuing X", "I need X", "X is fine now" from every bot in turn): each
  is said once for the whole crew per patient every 120 s (`<Speech crewlines crewhold>`).

## [2.17.0] - 2026-12-03

Fixes from a Neurotrauma campaign: a patient transport, an escort and a fabricator that kept failing. Checked on
Barotrauma 1.15.34.1.

### Added
- **Passengers looked over first (`<Passengers care>`):** the medic who reaches a passenger reports on the radio what they
  have, what would treat it and how many are aboard, what can't be done aboard, and how long they have. Until it's urgent
  one caretaker treats them and the last 2 of each supply stay for the crew; when it's urgent the medic and one helper act
  with anything aboard. A mission patient no longer uses up the ship's medicine in the first minutes.
- **Fabrication (`Work/Fabrication`):** the husk cure, ammo boxes and the medical kit are made the same way. A busy
  fabricator or one with a full output is skipped; finished items blocking it are taken out after 30 s; materials left in a
  fabricator may be used; why a batch failed is logged and a batch that was only interrupted is retried after a minute.
- **Fuel at every port and departure:** reactors plus usable spares, how many minutes that lasts at the measured burn (the
  last voyage's in port) and the spent rods to recycle. Too little at sea is said on the radio (`<ReactorFuel reserve
  reserverods warn>`).
- **Paralysis:** the forecast knows that paralysis at its maximum means not moving; an escort team without an antidote is
  called home when someone gets paralysed; escorts carry one antidote; a guard badly hurt or half paralysed stops attacking.

### Changed
- **Blood types** come from Neurotrauma's donor card in the ID card first (shared with NT Medical Records), and the record
  is kept per campaign save, per character; never written in sandbox or while testing. The old shared file is taken over
  by name.
- **With Neurotrauma:** everyone carries a tourniquet (the medic three), the medic one antibiotic gel instead of four, no
  morphine for wounds, and the medic carries the handheld health scanner (Neurotrauma's can't be worn). `mod`/`notmod` on
  `<Carry>`/`<Wear>` keep vanilla lines unchanged.
- A medic's medical gear (a defibrillator) gets a fresh battery during fights too.

### Fixed
- First aid for what takes no vitality (Neurotrauma's organ damage at full vitality) ranked 0 and nobody went.
- Escorts swam back into the hatch over and over (25 s at one hatch): once on the way out they finish getting out.
- An interlocked airlock: the escort pressed the lever of the other door seven times; a lever that didn't open the door is
  now skipped.
- The port checklist's in-reactor fuel line ("剩 42") replaced by the fuel outlook.

## [2.16.0] - 2026-12-02

Bots act on what they can perceive, treat Neurotrauma injuries, and look after supplies, weapons and fuel better.
Checked on Barotrauma 1.15.34.1.

### Added
- **Senses:** sound travels through rooms (closed doors muffle it, walls let little through); explosions aboard and hits on
  the hull are heard; smoke spreads through open doors. Something heard or smelled is a clue, and the nearest free crew
  member goes to look (`<Senses>`, `<Investigate>`). Harmless "explosions" that mods use for sound effects are ignored.
- **Neurotrauma:** CWP's bots give first aid even though Neurotrauma turns vanilla bot first aid off (`<Neurotrauma>`).
  Patients are recognised by what they have, not by vitality (Neurotrauma's wounds take none), and treatments without a
  limb go to the torso, so Neurotrauma's items work.
- **Medical knowledge (`cwp_medical`, `medical.xml`):** every affliction from every mod, what treats it and where that
  comes from (the items, Neurotrauma's own tables, and `medical.xml` for what Neurotrauma keeps in code). Bots use it with
  per-patient checks (limb, steps needed first, never-do list) and say what is left that they can't treat (`<Medical>`).
- **Medical kit:** the port checklist lists what the installed medical mods need aboard; a free medic makes what the
  fabricator can make from what is aboard.
- **Blood types (Neurotrauma):** a type is known once a blood analyser was used on someone (remembered across rounds);
  transfusions use compatible blood, O- only when unknown; the medic tests the crew in peace.
- **Diving suits:** the best suits are left for players without one.

### Fixed
- Weapons: ammo is only what the weapon itself requires and its magazine slot takes (no more batteries, attachments or
  another mod's rounds); rounds inside a magazine aren't counted as spares; ammo left in a bag that fits none of the
  bot's guns is put away.
- Reactor fuel: partly used spare rods are used up first (rods below 50 % used to pile up); the checklist tells usable
  and spent rods apart and how many minutes the usable ones last at the current burn.
- `check-all.ps1` fails when `tools/work/pub` is from another game version.

### Tested
- On a dedicated server without players, with Neurotrauma: settings load, self-test 35/35, smoke/explosion/hull-hit
  clues, Neurotrauma injuries (dislocation, pneumothorax, arterial cut). **Not tested live yet:** the medical kit and
  crafting, blood tests, the weapon, fuel and diving suit changes, and real players.

## [2.15.0] - 2026-12-01

The source code was split into smaller submodules, and the developer documentation was completed. **Bot behaviour is
meant to be the same as in 2.14.0**, and settings don't need any changes. If you update by hand, remove the old folder
first; otherwise the mod won't load, because the old files are compiled as well.

### Changed
- **Structure:** 86 files are now 270, none longer than 400 lines, in four layers (`Foundation`, `Crew`, ten feature
  areas, `App`/`Dev`). A layer only uses itself and the ones below it. Each feature registers itself (`Register()`),
  `App/ModuleList.cs` sets the order, and `App/Wiring.cs` connects the five calls that go from a lower to an upper layer.
- **Split up:** `Patches` is now `PriorityRules`, `RepairRules`, `FirstAidRules`, `Patients`, `Heartbeat` and `ModLog`.
  `TaskSpawner` handed what bots carry and wear over to `Loadout`. `MedicDuty` (who goes to a patient) and `ShipFacts`
  (leaks, overheating reactors) are new, too.
- **`cwp_status`, `cwp_perf` and `cwp_compat`** list 67 features instead of 57. For example, first-aid rules, turret ammo and
  mining now have their own lines. Settings (44 sections) and patches (65 on 59 methods) are the same.
- **Test harness:** all 45 scenarios are in one list. `cwp:scenario` without a name shows what each one tests.

### Developer tools and documentation
- **`tools/inspect.ps1`:** `check` (now part of `check-all.ps1`) finds calls to a higher layer, patches naming the wrong
  class, unregistered features, misplaced or overlong files, missing summaries and outdated lists. `update` generates
  the module index and `patchlist.txt`. `compare` checks whether two builds do the same thing, and `registry` lists what
  each feature registers.
- **Safer scripts:** `sync-from-game.ps1` refuses to overwrite newer or uncommitted work. `install-to-game.ps1` checks its
  backup before installing, and keeps it outside `LocalMods`, where the game would list it as another mod.
- **Fixed:** with many files, `build.ps1` could report 0 errors although the compiler hadn't started. Files with the same
  name in different folders could also overwrite each other, and after `checkpatch.ps1`, the next build in the same
  PowerShell window could fail.
- **Documentation:** architecture, contributing guide with a complete example feature, testing guide, notes on
  vanilla behaviour, a generated module index, notes for AI coding agents, and issue and pull request templates. Both
  READMEs were rewritten.

### Tested
- All four builds were compared with 2.14.0: 2361 of 2385 methods are identical. Each of the other 24 is a deliberate
  change: new connections between layers, features that now clear their own data, and the test harness.
- On a dedicated server without players (two runs, plus a 2.14.0 run for comparison): 44/44 settings sections, 59 patched
  methods, self-test 35/35, all 67 features fine, no errors. Storage, recharging, fuel, injuries, triage, fire, hatches,
  hauling, mining, exploring and fighting in a wreck all worked. CWP's CPU use is about the same: 6.9 ms of server time
  per second, compared with 7.1.
- **Compared with 2.14.0:** fights ended much the same (wreck *Barsuk*: 2, 3, 3 and 4 of 4 monsters killed, compared with
  4, 3, 3 and 4). Fires in other rooms were put out in 6 and 7 s by 2 bots. In the gun room, 5 bots went once, although
  the fire team has 3. 2.14.0 never sent more than 2 in five runs, but none of them was in that room. The cause isn't
  known yet, and there were only a few runs.
- **Not tested:** real players, and carrying an unconscious casualty out (the bot in the test got up after 4 s).

## [2.14.0] - 2026-12-01

Exploring wrecks, ruins, beacon stations and hostile or abandoned outposts with several escorts. You lead; each bot gets
its own *Escort me outside* order.

### Added
- **Moving around sites** (`<Sites>`): bots leave a site before heading anywhere outside it (vanilla has no path from inside one sub
  to another, so they stood there until their air ran out). Where vanilla has no path, or only a long way round, they follow
  the way their leader went. Swimmers caught on the edge of an opening look for a way around it, and bots that fall behind
  ask you to wait. Linked airlocks (the inner door opens only once the outer one is shut) are used together. A door welded or
  jammed shut is cut open by someone who carries a cutter, unless a drier room would flood; otherwise the bots say why and
  wait at the door.
- **Hazards** (`<Hazards>`): fire, pressure beyond the suit's limit, active gas, acid and artifacts (by their effects, modded
  ones included), discharge coils and automatic turrets. Bots go around them, or stop at the edge and say what and where.
  Places where someone was burned or irradiated without a visible cause are remembered for a while. Mild effects (nausea,
  hallucinations) are reported but don't split the team.
- **Air and ammo** (`<Supplies>`): air left at each person's measured use is compared with the way home. Bots remind you in
  time; those that can't wait go back for air and then return, unless a crewmate gives them a tank. Guards report when they
  run out of ammo.
- **Injury forecast** (`<Triage>`): how long until someone passes out or dies, by vanilla's own rules. First aid, self-aid,
  falling back, outside rescue and escorts all use it to decide who goes first. The idea of watching how vitality changes comes
  from HealthTimer (3842136273); none of its code is used.
- **New order *Exploration work*** (`<SiteWork>`), for bots already in the site. *Search this room* takes the most valuable
  things that fit and reports what couldn't be carried. *Restore the beacon station* repairs devices, welds holes and inserts
  the fuel rods the bot carries. Starting the reactor, wiring and switching the sonar to active are left to you, and the
  bot lists what's still missing.

### Changed
- **Downed crewmates**: escorts treat each other, most urgent first. Without anyone to treat them, or after 40 s, a helper
  drags them home. A spare tank can also go to a crewmate who is nearly out of air.
- **Fighting inside sites**: guards with a clear shot hold their ground instead of chasing enemies into unseen rooms, defend
  teammates as well as you, use the swimming formation in flooded rooms and don't shoot through crewmates there. With two or
  more guards, one hangs back as the rear guard.
- **Dragging under water** (`<OutsideRescue grip>`): the torso is held as well, as vanilla does on ladders. Vanilla slows the
  dragger the further behind the body is (half speed at 1 m, stopped at 1.5 m).

### Fixed
- **Escort medics never treated downed teammates**: downed crew weren't counted as part of the team.
- **Draggers far from every player didn't move the casualty.** By default, vanilla switches bots more than 20 m (indoors) or 100 m
  (outside) from every player to simple physics, where dragging has no effect. Bots dragging an unconscious human now
  stay out of it (`<OutsideRescue fullphysics>`).
- **Cutting doors and hulls**: bots fired the cutter whenever it pointed within 45° of the target, and plasma cutters damage
  hull walls. Now the first thing the beam (including its spread) would hit must be the target; after 12 s without a clear
  shot, the bot gives up and calls for help.
- **Two bots pressing the same door button** could undo each other, as most buttons toggle. For 1.5 s after one bot presses a
  door's button, CWP's door actions won't have another bot press it. In the test beacon, crew had been left behind a linked airlock.

### Tested
On a dedicated server with no players connected (K-01 Nautilus, one seed with one wreck, one beacon and one ruin). Full physics
was forced, as when a player is nearby. Each result below is from one run in its own round unless noted, and on/off runs used
different crews. The wreck and fire runs predate the last airlock and button changes.
- **Leader suddenly back aboard:**
  - Wreck: 3 of 3 crew home after 60 s; after 240 s with the four `<Sites>` rules off.
  - Ruin: all 3 got in. In two runs, 2 of 3 were home after 240 s (the third was outside, still on the way), and 3 of 3
    after 210 s. With the rules off, 1 of 3 was with the leader at the innermost point and none were home after 240 s.
  - Beacon: 3 of 3 home in all three runs (60, 60 and 180 s). Just before the button fix, 1 of 3 runs succeeded.
- **Fire in the beacon:** nobody entered the burning area and all 3 stayed at 100 % health. With `<Hazards>` off, all 3 died.
- **Casualty with no medicine, dragged out of the wreck:** back aboard alive after 56 s and 72 s in two runs, the second before
  the final clean-up (they would die after about 110 s). Survival after that wasn't tested. In a test that kept the casualty
  alive, with no player nearby and an earlier build, the physics fix took 72 s; without it they were still in the wreck after 300 s.
- **Fights against 4 crawlers:** with the new rules, all were killed in the wreck (24 s) and the beacon (28 s) with nobody hurt.
  These runs had no comparison with the rules off.
- **Welded door in the wreck** (tested in vanilla's simple physics only): with cutters, one bot cut it open and all 3 were with
  the leader at the 30 s check, with no wall damage. Without cutters, they waited at the door.
- **Self-test:** 35/35. Server CPU with the crew aboard was 145.6 ms/s with CWP on and 138.4 ms/s off, a difference within the
  variation between samples. A team exploring wasn't measured.

### Known limits
- **Not tested:** real players; other wrecks, beacons, ruins or subs; hostile outposts; Thalamus, turrets and coils; a suit
  that can't take the pressure; cutting into a hull from outside with the new beam check. Room search, beacon repair, the
  injury forecast, air and ammo warnings, sharing tanks, gas and depth limits were only tested in vanilla's simple physics.
- **Cutting a hatch overhead from a ladder** didn't work in the beacon test; each attempt was blocked by crewmates in the beam.
- **Not handled:** collapsing passages and sudden flooding have no rules of their own, and guards don't choose positions
  beside doorways.
- **The test beacon flooded by itself** within about a minute of the round starting, even with no bots in it. The cause wasn't found.

## [2.13.0] - 2026-12-01

### Added
- **Kill cheers** (`<Kills>`): whoever kills something says what it was and how far off ("Nice! Killed X at 14 m!"), gunners
  with the turret's name and the distance from it. Kills within 2 s become one line; the nearest crewmate cheers for a
  player's kill. Replaces vanilla's "target down" line. (Bot lines are in Chinese.)
- **Lending** (`<Lending>`): when a cutter or flashlight for a mining or escort order isn't in any cabinet, a crewmate who
  isn't using one brings it; everyday gear only if they carry more than they need. Nothing is taken from players: they
  are asked on the radio.
- **Lights** (`<Lights>`): escorts take a charged flashlight, mounted on the gun if it fits, else worn on the head. Out in
  the water guards don't open fire on something that is neither lit, close (5 m) nor attacking; they give its bearing.
- **Guard formation** (`<Escort formation>`): guards with guns spread out beside you and shoot from there instead of
  closing in on the enemy; blocked ones move outwards. Several enemies are shared out. One guard calls the target with
  bearing, distance and number, and reports when the area is clear.
- **Closing hatches behind** (`<Doorways closebehind>`): the last bot through an airlock or hatch closes it, going out
  with the outside lever if there is one.
- **Plants** are picked by hand (no cutter needed). `<Mining plants="false">` mines ore only.

### Changed
- **Diving gear** (`<SuitChoice>`): vanilla weighs a per-item "bot priority" (combat suit 2, plain suit 1) against a
  distance that only counts fully at 100 m, and ignores the oxygen. CWP takes the nearest gear with air that stands the
  depth, and logs why nearer ones were passed over. Test: with a full suit 1.5 m away, vanilla went to a combat suit 30 m away.
- **Repair tools** (`<Toolkit>`): faster kinds are preferred (repair pack +20 %, heavy wrench +40 %). A repair pack
  replaces wrench and screwdriver for bots that carry both; the old ones go back to a cabinet, out of their bags too. A
  better-quality wrench or screwdriver doesn't repair faster (vanilla reads the machine's quality there).
- **Bags**: miners and escort helpers choose by how much ore fits, medics by how much medicine fits. A miner may swap an
  empty bag for one with at least 3 more places.
- **Friendly fire**: `risk` is now the accepted chance per second of firing, not per round. Out in the water bots no longer
  shoot through crewmates and leave room for people drifting.

### Fixed
- **Bots trapped in hatches, going up and down or around in circles:**
  - The way-home module compared a bot halfway through a hatch in the wrong coordinates, took it for hidden behind rock
    and led it back outside, over and over. K-01, lower hatch, following someone inside: 0 of 5 trips got in, now 5 of 5
    (7.0 s on average; all of CWP off, same round: 9.7 s).
  - A swimming bot could close the hatch on itself, and CWP's rule against opening sea doors kept it from getting free
    (upper hatch: 2 of 15 trips failed, then none of 10). A bot caught in a closed hatch for 1 s now opens it.
  - 2.12.0's "wrong button" rule kept returning bots from closing the outer hatch. With people outside, nobody is sent
    to the outer door of a flooded airlock any more (the inner door would let the water in).
  - Hatches on a motion sensor are pressed only within the sensor's range; pressed from farther off they shut again at
    once. Same round, 5 trips each, upper hatch, going out: 11.7 s on average with the rule, 16.6 s without.
- **Guards swapped gun and scooter several times a second** (vanilla's go-to takes out the scooter, combat the gun). No
  scooters in a fight or for 6 s after it, inside, or near hatches. Scooters taken out in 65 s: 29 to 35 with the new
  rules off, 1 or 2 with them on (enemy 14 m away).
- **Guards piled up in each other's line of fire** when blocked, as vanilla then swims towards the enemy. 65 s, enemies
  9 m away: within 1 m of each other or of the player's stand-in 45.9 s before, 1.6 s now; someone in another's line of
  fire 34.0 s before, 2.1 s now. They fired less in that test (about 65 rounds instead of 129).
- **A guard could lose its charge** when out of sight: the level's waypoints led it up to 215 m away. Routes much longer
  than the straight line are no longer followed.
- **Cutters**: what they run on is read from the tool (ion cutters and drills take batteries; everything used to be given
  oxygen). **The tank of the suit the bot is wearing is never taken for the cutter.** Without fuel for one cutter the
  bot looks for another.
- Plants were cut forever without result (vanilla's tools don't work on them), and plants the player had picked were
  logged as the helper's. Fake minerals that never come off are skipped.

### Performance
- Dedicated server, K-01, 6 bots, no players, idle: 3.1 ms per second (0.31 %). With tests running: 4.8 ms per second,
  longest single call 15.7 ms; work scheduling took over 8 ms 69 times in 637 s (cause not isolated). The search for
  better repair tools, which goes through every item aboard, was then cut from every 20 s to every 60 s (not measured
  again).

### Not tested or not solved
- Not tested: kill cheers for players, bosses or several kills at once; wearing the flashlight on the head; asking a
  player to lend something; swapping bags; the shorter follow route (it was never needed after the change).
- Guards were tested against enemies that don't move or fight back. The log doesn't show bots hitting crewmates, so it
  can't confirm hits in earlier sessions.
- Not solved: in one hauling test a bot couldn't find a way from the upper hatch chamber to a dry room and put the suit
  down in the chamber after about 40 s. It didn't happen in the next test, which used the lower hatch.
- Not reproduced: bots stuck in K-01's lower engineering bay, as seen in play. The existing handling (avoiding the spot
  for 15 minutes) still applies.
- Everything was tested on K-01, on a dedicated server without players.

## [2.12.0] - 2026-11-30

### Added
- **Go mining** (new order `cwpmine`, `<Mining>`): movement menu, *Near me* or *Around the sub*, no escort needed. The
  bot makes room, fetches a cutter, a suit, full tanks and a bag, mines and picks up, brings the ore to the cabinets and
  goes again until nothing is left. Home when a hostile comes within 20 m (it looks again every 30 s) or air runs low.
  *Haul it aboard* on a mineral still stuck to the rock mines it first.
- **Doorways** (`<Doorways>`): vanilla bots press the nearest button wired to a door *in any way*. Where the levers of a
  docking shaft's two hatches share a circuit, that opened the outer hatch to the sea. Bots now refuse the wrong button
  and press the door's own one, don't open a door to the sea when they aren't going out, don't shut hatches on others
  or on themselves, and an idle bot closes ways out left open (20 s). Test on K-01, five trips from between the two
  upper hatches into the sub: outer hatch opened 0 times (vanilla button choice: 8), average 3.7 s (5.2 s).
- **Fire team** (`<FireTeam>`): at least two per fire, no more than there are working extinguishers; once it's complete
  the others stay at their work instead of running for an extinguisher too.
- **Extinguisher upkeep** (`<Extinguishers>`): in peace, empty brackets are filled and ones below 50 % swapped for
  fuller spares; what's short is reported after a fire.
- **Departure check** (`<Departure>`): when a player takes the helm at an outpost (or first in a round), a crewmate
  reports what isn't safe (open or broken sea doors, crew not aboard or out cold, fire, breaches, flooding, an
  overheating reactor) and what to watch (wounded, batteries, extinguishers, supplies). Open sea doors are closed.
- Escort helpers: free places before leaving (`freeslots`, as far as possible), a scooter only if you use one and it's
  charged (and they use it on CWP's own routes), out of your line of fire while you cut or shoot (`keepclear`), and the
  console says why a helper isn't mining.

### Fixed
- **Bots hauling outside cut open our own hull.** Stuck under the sub on the way to something in the water, the
  self-rescue from outside breached a ballast tank. Only bots on their way *into* the sub may do that now (escorts
  were never affected).
- **Cutting minerals** (escort helpers too): the beam leaves the barrel, not the shoulder, so aiming at the middle of a
  mineral often passed beside it. The miss is measured and corrected before firing, and time with the beam off no
  longer counts as "can't be cut". Before, 3 to 5 of 6 test minerals failed per trip; after, all 6 were cut in each
  completed run.
- **Coming home**: a bot counted as "arrived" while still outside the hatch, stopped there and blocked it (hauling,
  escorts, carrying a casualty in). It has to be inside now.
- **Haul it aboard**: a second order never joined the running one (the first items were forgotten); find-safety pulled
  bots hauling on their own back in; an interrupted cleanup dropped items in the hatch room; items without a cabinet
  went onto the hatch room floor.
- Bots hung on a ladder when a hatch's button wasn't in reach *yet*.

### Performance
- On a dedicated server (K-01, 6 bots, idle, no players): 4.0 ms per second (0.4 %) for all of CWP, longest single call
  15 ms just after the start. Whole process, CWP on/off in turns: 127/121 ms of CPU per second.

### Not tested in play
- Mining the level's own minerals: the tests used ore placed in open water, not against rock.
- Scooters on CWP's own routes, the reasons a helper gives for not mining, and more than one miner at once.
- The new features have only run on K-01, on a dedicated server without players.

## [2.11.1] - 2026-11-30

### Fixed
- **Reactor fires caused by 2.11.0's "refuel ahead"**: it loaded a fresh rod *next to* the worn one. Every live rod adds
  its full heat no matter how worn it is, so the heat doubled at once; in one session four of six refuels set the
  reactor room on fire. If you run 2.11.0, update (or set `<ReactorFuel enabled="false">`).

### Changed
- `<ReactorFuel>` now swaps one rod for one in the same frame, for one with the same heat if there is one; doesn't
  replace a worn rod when the others carry the load; lets automatic control scale the fission rate in the very frame
  the fuel changes, whoever changed it (`balance`), so the heat doesn't jump; takes surplus rods out of an
  overheating reactor (`relieve`); stays away while a player is at the controls. New defaults `low="10" lead="75"`.
  Measured on a dedicated server at 50 % load: two extra rods next to the old one peaked at 100 and caught fire
  before, now peak at 52 with no fire; a like-for-like swap doesn't move the temperature.

### Added
- `cwp_perf`: how many milliseconds per second each CWP feature takes and its longest single call.

## [2.11.0] - 2026-11-28 (GitHub only; its refuelling overheats the reactor, use 2.11.1)

### Added
- **Refuel ahead** (`<ReactorFuel>`): the fuel left in every fuelled reactor is watched with its burn rate; under 20%
  of a rod, or 150 s from running dry, a free bot loads a fresh rod. Vanilla only refuels while someone sits at the
  reactor, and then at the last moment: on automatic control the sub went dark twice in eleven minutes and drifted
  into the rocks (14 breaches). No spare rod aboard: the crew says so in time.
- **Boss fights** (`<Gunnery bossstrength bossrange>`): a known hostile with combat strength >= 800 (Moloch,
  Charybdis, Latcher, Endworm, modded Praywhales...) within 90 m starts battle stations at once, every turret is
  manned, turrets aim at the boss's nearest body part instead of its centre, posts stay while it circles, one hand is
  kept for the leaks and everyone suits up before it rams the hull.
- **Teamwork 2.0**: *clear the path* (a crewmate carries off what blocks a stuck bot), *medic resupply* (medicine
  brought to a medic who ran out while patients wait), *ammo for an empty gun* (a magazine brought to a crewmate
  fighting boarders with an empty gun).
- **Stuck 2.0**: stuck spots remembered crew-wide for 15 minutes (the third time the console says what is there);
  *trap spots* where bots get stuck after going in to pick something up are left alone by the floor sweep and vanilla
  cleanup; items that really block characters are carried off; a last-resort push to the next path node when it is
  close with no wall between.
- **Crate shelves**: crates on a crate shelf count as storage (bought cargo gets sorted into the zones); loose crates
  and diving suits go onto the shelves.
- DevTest scenarios `fuel`, `boss [species]`, `medic`, command `cwp:shelves`.

### Changed
- Battle stations no longer swap gunners back and forth: surplus posts are released only after 8 s.
- Turret ammo boxes lying on the floor go into a cabinet when every ammo shelf is full (they used to stay on the floor).
- Items the floor sweep keeps failing on are skipped by vanilla cleanup too (bots went for the same unreachable item
  every minute or two for an hour).
- Compatibility report: LuaCs's own event hooks (`Item.Drop`...) are no longer listed as conflicts; commented-out
  `Hook.Patch` lines in Lua files are ignored.

## [2.10.0] - 2026-11-28 (not released on the Workshop)

### Added
- **Compatibility report**: at the first round start the console lists every other mod (C# mods, plugins, Lua
  `Hook.Patch`) that changes a game method CWP patches; `cwp_compat` shows it again.
- **Casualty care**: a bot whose own vitality drops below 30% (or that bleeds hard) backs out of the fight, leaves
  repairs/leaks/turrets/ammo/cleanup and treating others for later, and goes to the nearest free medic to be treated.
- **Haul it aboard** (new item order `cwphaul`): from the command menu on any item that can be picked up. The bot takes
  that item and every loose one of the same kind within 6 m, keeps collecting what fits its pockets and bags, makes one
  trip home per hand-carried item (ammo boxes, diving suits), puts each into a cabinet of its zone and returns for the
  next. A second order adds to the list; when done it returns to its previous order.
- Shared "leave the sub" step (walk to a way out, open the door or hatch, swim out), used by the escort and the haul;
  out of wrecks also through broken doors and hull holes.
- **Battle-station callouts** (`<Gunnery callouts>`): when battle stations (or the alert) start, a bot radios where the
  known hostiles are, grouped by side and nearest first ("Battle stations! Lower left: Crawler ×2 (40 m), above:
  Hammerhead (90 m)!"); during the fight new hostiles from a side not called out for 25 s get another line. Gunners
  going to a post say which side they cover. Before, only a bot at the sonar called out directions.
- **Quiet vanilla noise** (`<Speech quietlines quiethold>`): vanilla lines every gunner, welder and diver repeats on
  their own cooldown ("Firing!", "New target spotted", "Target down", the sonar's clock bearings, "All leaks fixed",
  "Swapping the oxygen tank", "Need a diving suit") go out once per 45 s for the whole crew. Warnings that need action
  (low oxygen, bleeding, pressure, out of ammo, reactor fuel) are untouched; `quietlines=""` restores vanilla.

### Changed
- Rear aid and automatic first aid never send a rescuer who is badly hurt or out in the water.
- Outside rescue: with the patient still bleeding, only an enemy within 5 m holds the rescue back (was 15 m).
- No more opiates for a patient whose opiate overdose reached 25% (self-treatment included).
- Diving suits are put away at priority 54 after a fight (was 30, below the turret watch and the helm); kept on during
  combat and boardings.
- Floor sweep: up to 3 bots at once; an item kind that fails 3 times in a row is skipped for 20 minutes; the report
  lists items no cabinet has room for.
- Source reorganised into feature folders (Core, Combat, Medical, DamageControl, Logistics, Escort, Navigation, Dev).

## [2.9.0] - 2026-11-28

### Added
- **Sidearm** (`<Sidearm>`): in peace every armed profile keeps one weapon in a pocket slot, loaded, with a spare stack;
  lower ranks first when weapons are short; a crewmate with the key fetches one out of a security cabinet.
- Battle stations "alert": a known hostile within any turret's range mans the posts before the first shot.
- Moonpools and open shafts count as ways out.

### Changed
- Weapon choice (escort guard, boarding, sidearm): rank × (0.3 + 0.7 × ammo readiness); a strong gun with one magazine
  and no spare ammo loses to a weaker one it can feed.
- Escort: a suit is the first job when the player is already outside; the escort walks to the exit the player used,
  opens it and swims out (vanilla follow only finds the way within 5 m of the hull); stuck detection.
- Helpers mine only where the player stops (not every vein on the way); the cutter stays holstered while swimming.
- "Your oxygen is low" needs 4 s of low readings and rechecks before swapping the tank.
- Battle stations also man turrets facing known hostiles not yet in range; with an undamaged sub only one hand is held
  back (was 40% of the crew); up to 6 gunners.

## [2.8.0] - 2026-11-28

### Added
- **Return routes** (`<Trail>`): routes swum outside are recorded; bots heading home with rock in the way swim them back.
- **Floor sweep** (`<FloorSweep>`): items lying on the floor (modded ones without a preferred cabinet, duffel bag
  contents) are put away.

### Fixed
- Modded weapons whose ammo requirement uses `tags=` were misread (a flashlight mount taken for ammo): read like vanilla.
- Escort kit over-fetching spare tanks until the pockets were full, then dropping the gun from the hands.
- Vanilla "return to the sub" swam to the level's outpost airlock on subs without an airlock-flagged room.
- Helpers mining only with a free pocket slot and leaving every mineral near the player.

## [2.7.0] - 2026-11-27

- Zoned storage reads cabinet labels; pre-departure readiness accepts substitutes and modded items; reactor fuel check
  fixed; tanks and batteries recharged on the way; escort guards check the weapon they carry; bots use the pockets of
  clothing, tool belts and bags.

## [2.6.1] - 2026-11-27
- Fixed: CWP not loading at all after the 1.15 update (a signature that changed between LuaCs's references and the game).

## [2.6.0] - 2026-11-27
- Ported to Barotrauma 1.15.33 and the LuaCs plugin (1.0.120): signature-drifting calls through reflection, behaviour
  differences between 1.13 and 1.15 reviewed.

## [2.5.0] - 2026-11-26
- Settings split into one section per feature, with typo detection for elements and attributes.

## [2.4.0] - 2026-11-26
- Unified bot speech: alert/help/report/chatter, per-topic muting, cooldowns, a queue so the radio isn't flooded.

## [2.3.0] - 2026-11-26
- Item catalog: every item (modded ones included) classified by function; melee weapons ranked by real damage.

## [2.2.0] - 2026-11-26
- Fire line checks outside (no shooting into rock), turrets hold fire on destructible rock, ammo stock keeper
  (`<AmmoStock>`), turret watch sweeps and looks ahead.

## [2.1.0] - 2026-11-25
- **Escort me outside** order (guard / medic / helper); husk prophylaxis with antibiotics; sub status radioed to
  players outside; stranded bots come aboard.

## Earlier
- Work priority profiles per job, understaffing fallback, loadouts, boarding armory, first-aid tweaks; then self-rescue
  when stuck, battle stations, buddy aid, outfit upgrades, tidying, husk tactics, close-combat friendly-fire checks,
  rear aid, intruder teamwork.
