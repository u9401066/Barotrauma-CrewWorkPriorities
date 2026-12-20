# Changelog

All notable changes. Versions before 2.6.0 targeted Barotrauma 1.13; from 2.6.0 on, Barotrauma 1.15 with the LuaCs
plugin. The in-game documentation (`priorities.xml`, Traditional Chinese) has the full notes per version.
[繁體中文](CHANGELOG.zh-TW.md)
Releases before 2.22.9 are in [`docs/history/`](docs/history/README.md), moved there verbatim in 2.22.10.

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
