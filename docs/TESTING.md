# Testing

CWP has no unit tests: nearly everything depends on the running game. Instead, there are offline checks for mistakes
the compiler can't find, checks that run in a real round on its real crew and content (`cwp_board check`, since
2.21.0), and, only when a normal round can't set a case up, a scenario on a dedicated server (never a suite by default).
Then the owner plays. [繁體中文](TESTING.zh-TW.md)

**The rule (since 2.21.0):** no tests that restate the code's own logic. A check either compares two independent paths
(the board's answer against the planner's or an older rule's, a formula against what the game measured) or reads what really happened in the
round (the journal, the live leases, the objectives the bots hold). A check that can't fail is removed, not kept.
A case worth keeping goes where it is run again: a de-identified log sample with its expected numbers in
`tools/samples`, a recorded board round for `tools/replay`, or a group of `cwp_board check`. Never a throwaway script.

## Where the evidence comes from

**Which check gives which evidence, and where does it run?**

```mermaid
flowchart LR
    subgraph R["Your clone (offline, no CI)"]
        H["pre-commit hook<br/>checks selected from the staged files"]
        RM["Same hook, range mode at release<br/>--range v2.22.6..HEAD"]
        CA["tools/check-all.ps1, by hand<br/>only after a game or LuaCs update,<br/>or when the owner asks"]
    end
    subgraph P["A real round: your crew, sub and mods"]
        SC["cwp_board check<br/>read-only, also by itself about 60 s in"]
        RR["[CWP 回合] round report,<br/>[CWP 稽核] audit lines, [CWP RESULT]"]
    end
    L["ConsoleLogs/DebugConsoleLog_*.txt<br/>(the Server one when you host)"]
    D["python -I tools/digest.py log<br/>at most 80 lines per round"]
    H -->|"names the checks it ran"| C["Commit"]
    RM -->|"the version's changed files"| V["Release tag + GitHub Release"]
    CA -->|"every check, CHECK OK"| U["Bindings and patches still match the game"]
    SC --> L
    RR --> L
    L --> D
```

**In what order does a change go through these, and where does it stop?**

```mermaid
flowchart TD
    GU["Game or LuaCs updated"] --> PB["publicize.ps1, then check-all.ps1 by hand"]
    PB -->|"not CHECK OK"| F
    PB -->|"CHECK OK"| C
    C["Change code, docs or samples"] --> S["git add the files"]
    S --> H["pre-commit: the checks the staged files can break"]
    H -->|"a selected check fails"| F["Fix, stage again"]
    F --> S
    H -->|"selected checks pass (not a full pass)"| CM["Commit"]
    CM --> RL{"Releasing this version?"}
    RL -->|"not yet"| C
    RL -->|"yes"| RG["Commit chore(X.Y.Z), then on the clean tree<br/>sh .githooks/pre-commit --range previous tag..HEAD"]
    RG -->|"tree not clean, a check failed or skipped"| F
    RG -->|"failed=0 and skipped=0"| PL["The owner plays a round"]
    PL --> LG["Read the log: digest.py, the RESULT line,<br/>red [CWP 自檢] and [CWP 稽核] lines"]
    LG -->|"red line or failed check"| F
    LG -->|"clean"| OK["Report which checks ran; never claim a full pass"]
```

## Offline checks

There is no CI and none is added: the repository has no `.github/workflows`. The checks below run on your machine, and
never all of them by routine:

- **Every commit:** the pre-commit hook (`.githooks/pre-commit`) reads the staged files, selects the checks below that
  those files can break, runs them on the staged version and prints which ones it selected. It never runs everything,
  so its report says which checks ran and never claims a full pass. How to turn it on is in
  [CONTRIBUTING](../CONTRIBUTING.md); which files select which checks is in
  [tools/README.md](../tools/README.md) ("The pre-commit hook"). `--dry-run` prints the selection only.
- **Release:** the release gate is the same hook in range mode over the version's changed files:
  `sh .githooks/pre-commit --range <previous release tag or commit>..HEAD` (for 2.22.7: `--range v2.22.6..HEAD`), run
  after the release commit on a clean working tree; it needs `failed=0` and `skipped=0`.
- **After a game or LuaCs update, or when the owner asks:** `tools/check-all.ps1` runs every check below and must end
  with `CHECK OK`. An update can break any binding, so this is the one time all of them run. It is not run before every
  commit and it is not the release gate.

| Step | Finds |
| --- | --- |
| Four builds: server and client, against LuaCs's references and the installed game | Code that only compiles with one of them |
| Binding check | Vanilla types and members that exist in LuaCs's references but not in the installed game (a `MissingMethodException` in play) |
| Patch check | Patched methods that don't exist, have different argument types, or have parameters with other names |
| `inspect.ps1 check` | Patches that don't match `patchlist.txt`, name the wrong class, or belong to a feature missing from `ModuleList`. Also calls to a higher layer, classes spread over several folders, wrong file names, files that are too long, missing or doubled summaries, and an outdated module index. |
| `lint_cwp.py` | Mistakes that once made it into a release |
| XML | Files that can't be read |
| `digest.py --selftest` (2.21.3) | The log digest no longer reproducing the known numbers of its samples (a de-identified cut of a real 2.20.7 log, and the 2.21.3 line formats) |
| Settings key list (2.22.3: `inspect.ps1 settings`, `settings_labels.py`) | A setting without its label in one of the three languages, or a label for no setting |
| Greps (2.22.3, A8) | Settings written outside the allowed files, the pressure-door job source used outside `DamageControl/Pressure`, or (2.22.8) `ErrandSource.ReactorRod` named outside `DamageControl/Reactor` |
| Machine checker (2.22.4, `MACHINES specs=7 … problems=0`) | A state machine spec breaking rules 1-8: an unreachable state, a state with no way out, a non-Held state with no timeout or horizon, two Ground states, a (state, event) pair neither an edge nor an explicit ignore, a preempting event that can't leave a dwelled state (`inspect.ps1 machines` prints the tables) |
| Doc grep (2.22.4, A10: `GREPS A10 … missing=0`) | ARCHITECTURE (both languages) or the design doc not naming ShipMode, BotStates, the breach and fire incidents, FrameDriver and the phases |

After a game update, first run `publicize.ps1`, then `check-all.ps1`. While working, `inspect.ps1 check` is quicker
(one build).

Each check exists because the compiler can't find that kind of mistake. When checking `inspect.ps1 check`, five mistakes
were added on purpose: a call upwards, a patch naming the wrong class, a feature missing from the list, a file named
after the wrong class, and a class in two folders. The build reported 0 errors. The check found all five.

Since 2.21.0 `inspect.ps1 check` also keeps `Domain` pure (no game type, no clock or chance, the time as a parameter),
and `lint_cwp.py` R13 forbids mutable static state there.

## In your own round: `cwp_board check` (2.21.0)

`cwp_board check` runs the checks of every 2.21.0 part against the round you are playing: your crew, your sub, your
mods. It needs no `devtest.flag`, only reads (nothing in the round is changed), and prints only the failures (red, each
naming the bot, task, item, turret or room) and one summary line:

```text
[CWP 自檢] 2.21 檢查：通過 84、沒對象 1（遠射）、失敗 0
```

Since 2.21.3 each part below runs in its own try: a part with neither a pass nor a failure is listed as "沒對象"
(nothing to check in this round, e.g. far fire without a hostile), and an exception, a board strike or an error caught
anywhere while a part runs is one failure naming the part. The check has its own perf slot (`自檢`) and runs again at
the round's end for the round report.

It also runs **by itself once per round, about 60 s after the start**, so the first session with a new version already
says whether something is wrong. Under the dev harness, `cwp:selftest` runs the same checks plus the parts that change
the round (a real order, a mode round trip off and on, a fault injected into a lease, a temporary flag on a turret);
those never run in `cwp_board check`.

| Part | What is checked (each can fail) |
| --- | --- |
| Domain (`DomainSmoke`) | The board invariants on the live snapshot; the clearing solved twice gives the same grants; **minds strength 0 equals neutral** on the live bids (and, at strength 0, the grants made this second equal a neutral replay); no player in the matrix; on ≤ 6 rows the assignment equals an exhaustive search; every lease's task forecast as staffed; the hull chart against an independent breadth-first search and never faster than a straight line |
| Board (`BoardSmoke`) | Every lease's holder is alive, managed and on the roster; no bot with two exclusive leases or two tethers; no lease on a player; each bound objective's current priority is what the executor gives (< 60, ≤ 20 parked) and an urgent suit run is never lowered; no CWP objective left without its lease; no objective list changed inside a tick; the board's time within budget; every read-only `cwp_board` sub-command answers |
| Roster (`RosterSmoke`) | Rows are the managed bots and the players, no duplicates, players never assignable; `PlayerWatch` sees every player the old checks (helm, periscopes, reactor) see; every fire-team member and duty holder has its lease and the other way round; a tethered bot is never refused a life by its tether alone while nobody else can take it; every "與舊判斷不一致" line of the round is explained |
| Free tests (`SweepSmoke`) | Every site that asked this round is a converted one; the recorded old and new verdicts differ only where a tether, a lease or a player explains it; no far site called a warden free since its grant (except the life floor); every errand lease has its latch |
| Care (`CareSmoke`) | Every arrest-treating item at oxygen −50 beats CPR on the list and in vanilla's comparison; one caregiver per patient; a holder treats only its patient (or a life in the nets); every life task has a holder, a player or a logged reason; **an urgent patient with a free bot in the same room for > 5 s is being treated**; with the board off and minds 0, the caregiver order agrees with what the crew does; the CPR runner never fetches a non-life-saver for a patient who needs CPR |
| Stations (`StationsSmoke`) | No bot holds two of gun, watch and helm; none on a player; a seat a player sits at has no bot lease after the grace; a post or helm lease not present for 15 s is paused; the planner's seats at minds 0 equal 2.20.7's except where a lease or tether explains it; drafts at minds 0 bit-equal with and without the mind's term; no watch hand-over in combat or a crisis; damage reserve never posted |
| Minds (`MindsSmoke`) | Every trait in the table is a loaded vanilla trait; every bot's trait resolves and `Info.PersonalityTrait` is never changed; every refusal this round was allowed (no floor, an alternative, a reason from the list, no player distrusted) and journalled; no task refused by every able bot for > 10 s; every line exists in all three languages, fills with this crew's names and fits a chat line; the `SetOrder` patches are really installed |
| Reactor warden (`FuelWardenSmoke`) | Vanilla's burn formula against the burn measured on the rods (15 %); the safe clock is kept by the game (a critical rod that burns out untouched before it fails); live wardens are ours, aboard, within the leash or walking back, with a loadable next rod; swaps above 2 % compared with the measured seconds left; every swap-only reactor inside the horizon has a warden, an open offer or a logged reason; no warden in danger; never a rod job beside a warden; no recall cycle within 60 s |
| Far fire (`ReachSmoke`) | Per turret: base range, loaded round, derived reach; a round that bursts within 1 s is never extended, no reach above 100 m, hitscan turrets extended; every turret's `AIRange` is back at its base outside the call (no leak this round); no far shot at anything but the flagged hostile |
| Safe scrap and station tanks (`EmptiesLiveSmoke`) | The list of what `safe` scraps in your content (`拆解名單：…`, printed when typed); each has an output at 0 % on a loaded deconstructor, no recipe takes it at 0 %, no container tops it up (all read through vanilla's own parsing, not the rule's); vanilla's extinguisher is on the list unless your content gives it another way out; after undocking every thing on the wrong side has its tag; with a station every tag became a record; a lent item due back for > 30 s with a free bot has a back trip |
| 2.21.3 fixes (`FixesSmoke`) | The fire's proxy clock counts welding fuel and oxygen tanks as exploding and a wrench not (loaded prefabs); the sub alert names the husk parasite only at its own icon threshold (≥ 50 %); every 2.21.3 switch and number is written on its element of the installed `priorities.xml` (the switches that are off are named) (the `cwp_board legacy` round case was deleted in 2.22.9 with the command) |
| Medicine (`MedicineSmoke`, 2.21.1) | Read from the game's own loaded status effects, not CWP's XML reading. S1: every harmful affliction (costs vitality, a vital sign, or a visible Neurotrauma one; not `<Ignore>`/`<Hold>`) has a treatment that works and that CWP uses, or a `<Chronic>`; S2: a declaration CWP uses really lowers it, one CWP put aside really doesn't, a type-expanded or derived row really lowers it, and a Neurotrauma-coded item with a row for K is listed for every harmful affliction of type K (**fails on 2.21.0: ointment × Ignis Latex Burns**); S3: each crewmate's missing list names only items that work there, not avoided or banned, not user-only for someone else; S4: the applications this round were for an affliction the item lowers, on its limb, not user-only on someone else. Information only: what can't be had aboard. Summary line `醫藥：病症 x 個、治療 y 組…`; full list in `medcheck.txt` |
| Fire coordination (`CloseCombatSmoke`, 2.21.3, `近身協同`) | S-CC 1: every loaded melee weapon is classified for a melee assist (usable, within 3 m only, or why not); S-CC 2: every coordination rule has its text, word and counter; S-CC 3: the real crew's front line and armour candidates with reasons, no medic or fixer among them unless ordered, and the acting medic stays light only when it isn't security; S-CC 4: a loaded Team2 human is never crew and is an armed hostile when it carries a weapon; S-CC 5: flank posts on the real sub stay out of the enemy's room, off ladders, out of wet or burning rooms and never need a walk through the enemy's room (the shooter stands in the next room); S-CC 6: the vanilla members the coordination patches and uses exist; S-CC 7: the assist's swing on the tangle scenario's layout with the loaded stun baton is not blocked by a crewmate fighting the enemy from the other side (the enemy's body covers it from head to feet) and is blocked by one on its own side |
| Combat loadout (`GearSmoke`, 2.21.3, `戰備換裝`) | S-GE 1: the gear trip's priority sits between the fight loop, the guns and cover below and the recall, the life-saver, diving gear and orders above; S-GE 2: the route rule agrees with the sub's own doors; S-GE 3: every armour aboard has a home (locked ones listed); S-GE 4: a recorded slot is held for the everyday swaps; S-GE 5: each live record is complete; S-GE 6: who may armour, with the planner's verdict and top pick per slot; S-GE 7: no combat armour on a bot without its record, several-slot armour listed; S-GE 8: a bot whose order outranks the trip is refused ("命令迎戰中") |
| Armour ratings (`WearRatingSmoke`, 2.21.3, `裝備評分`) | Every item prefab with a `<Wearable>` classified (everyday slot, combat candidate, diving gear, not Outfit's, blocked) with its reason; its protection per threat mix finite and within [−300, 100]; Outfit's everyday protection through the shared table equals the 2.21.2 formula on the live item; cursed or worn-out armour never a combat pick; Enhanced Armaments' outer-only armour a combat candidate, blocked, or a diving suit whose own definition gives pressure protection (its four suits; vanilla drops deep-diving gear indoors in a fight); the fighters with reasons; a legacy round rates as 2.21.2. One `[CWP 裝備]` summary line per round |

**When `近身協同`, `戰備換裝` or `裝備評分` is red:** the line names the bot, item or room. These features have run
once, on the test server before the post-run fixes (see [the first run](#the-first-run-game-115381)); run
`cwp:scenario tangle gear` again (the 12-10 fight again: a Team2 boarder with a knife
on a non-fighter while a guard with an SMG is near; stand aside, the shooter 1.6 m off, the assist from either side, the
call-back, three shooters on two boarders, and the combat loadout's phases), then `cwp:scenario tangle off` (every
`<CombatFixes>` switch off: only "no round fired into a tangle" must hold). A phase whose setup didn't take says "無效",
not "失敗". The commands and pass rules are under [the tangle scenario](#the-tangle-scenario-2213).

**If a check fails:** the red line names what failed. `cwp_board log` shows the journal, `cwp_board why <name>` a
bot's leases and refusals, `cwp_board dump` writes the board as JSON. `cwp_board off <kind>` hands that kind to
vanilla for the round (`legacy` is retired since 2.22.9: off means vanilla). Please attach the console log when you report it.

## The round report and the audit (2.21.3)

Every round now opens with one line and closes with a short report, so a pasted log says which version ran, with which
switches, and what went wrong:

```text
[CWP 回合] 開始：CWP 2.21.3｜船 …｜bot 6、玩家 1｜工作板 開（…）｜心智 強度 0.50｜2.21.3 修正：交班 結束原因 開、…
…
[CWP 回合] 結束：…｜長 42 分 10 秒
[CWP 回合] 自檢：2.21 檢查：通過 84、沒對象 1（遠射）、失敗 0
[CWP 回合] 傷亡：死亡 1（Bot3（救治））｜倒下 2 次｜記錄的損失 1
[CWP 回合] 例外：沒有
[CWP 回合] 稽核：時鐘沒人扛 1、傷亡 3｜監看：時鐘監看 看了 2400 件、命令監看 看了 2500 件、…
[CWP 回合] 報告：名冊 Dispatch.CanTake：不一致 2、無法解釋 0｜…
[CWP 回合] 計數：交班：到達÷預估 中位 1.30 最大 2.90（14 筆）｜…
[CWP 回合] 效能：單次最長 47.1 毫秒（「工作排程與補貨」，最慢的子項「補貨：挑下一件」 40.2 毫秒，開局後第 612 秒）｜…
[CWP RESULT] v=2.21.3 lc_fail=0 lc_none=1 lost=1 exc=0 perf_max=47.1@schedule audit=4
```

Since 2.22.4 the RESULT line also carries (each only when its part ran):
- frame and phases (`<RuntimeFixes slicer>`): `frame_max` (worst CWP ms in one engine frame), `frame_slow` (frames over
  8 ms), `phase_max` (slowest phase run), `lazy` (runs of the old 1 Hz chain; with the slicer on it should stay 0),
  `board_avg`/`board_max` (board roster + solve), `depart_max` (departure check). The 2.22.2 logtiers field that was called
  `phase_max` (slowest "每秒世界" slot) is now `world_max`.
- machines: `l3_looser` (the bot machine looser than the old checks: must be 0), `mach_bad`, `mach_inv`, `lease_bad`,
  `ship_diff`.
- incidents: `inc_breach`, `inc_fire`, `inc_unexplained` (unstaffed with no stated reason while someone was free).
- old damage paths (until 2.22.8): `oldpath=a/b/c/d/e/f/g/h/i` (the 損管舊路徑 round line, the evidence for D2). P1/P2 were
  deleted in 2.22.9; the field is gone and `shared=` (seconds of the shared judgement, P3) and `sealsafety=` (the A2
  seal safety) replace it, on the 損管 round line as 「共用規則 n 秒、A2 封洞安全 s 秒」.

Since 2.22.5 also:
- open water (`<IncidentFixes waterparty>`): `water_cover` (water calls answered by a board party), `water_nobody` (dead
  letters: nobody could go), `water_diff` (the old reinforcement rule and the board disagreed: the evidence for deleting
  `waterparty` in 2.22.9; every disagreement should be the board's richer inputs: monsters, the risk cap, StayInside).
- recovery (`<IncidentFixes recovery recoverydoors>`): `recov_done`, `recov_overdue`, `recov_doors` (doors reopened).
- survey (`<IncidentFixes survey>`): `clue_expired` (clues nobody looked at within `cluehorizon`).
- mirrors (`<MachineFixes mirrors>`, 2.22.5 review): `mirror_illegal` (escort or warden writes the table does not allow:
  must be 0) and `mirror_late` (the most mirror runs past their horizon at one sweep).

Since 2.22.6 also:
- care on the work board (`<CareFixes careplan explicitstakes rescueboard>`): `care_patients` (patients with a plan this
  round), `care_plans` (plans made), `care_dead` (Life plans that got a dead letter: nobody could go), `care_deferred`
  (deferred definitive treatments offered as calm-time jobs), `care_memo_hit` (the suitable-treatments memo's hit share in
  percent, -1: nothing asked).
- crisis crafting (`<CareFixes craftincrisis>`): `care_craft_crisis` (one-batch crafts of the remedy that blocked a life;
  the live check 醫藥 (d) proves each one was allowed).
- outside rescue (`<CareFixes outsideretry coverwait>`): `out_retry` (another exit taken), `out_giveup`, `out_silent`
  (a give-up with no line or reason: must be 0).
- evacuation (`<CareFixes evaccarry>`): `evac_kept` (casualties dragged out with the bot), `evac_dropped_intime`
  (casualties dropped although the drag was in time: must be 0).

Since 2.22.7 also:
- stock ledger (`<StockFixes ledger persist>`): `stock_gaps` (rows below target at the end), `stock_jobs` (gaps with a live
  job), `stock_advise` (gaps advised for purchase), `stock_none` (gaps nothing aboard can close and no store to advise:
  announced only), `stock_rows_known` (rows the last count saw), `persist_ok` (1: the D8 files were read or are new; 0: a
  read failed and the history was kept, not overwritten), `stock_turret_rows` (turret rows the ammo survey wrote).
- wave-2 chores (`<BoardFixes jobswave2>`): `chores_jobs` (chore grants this round), `chores_capped` (distinct jobs held
  off the board by the per-source cap), `exec_refused` (trips refused because a live job objective of the same type ranks
  as high), `exec_replaced` (CWP objectives silently replaced: must be 0), `exec_placefail` (stow, return and stock trips
  vanilla abandoned; healthy is about the last round's count scaled to the round's length).
- storage (`<StockFixes storage>`): `storage_full` (zones full now), `storage_lines` (`[CWP 收納]` lines printed).
- salvage (`<IncidentFixes salvagewrecks>`): `salvage_sites` (sites salvaged), `salvage_items` (items brought home),
  `salvage_aborts` (sites stopped for a hostile).

The last line is pure ASCII, so it survives any console encoding. During the round the audit (`<Audit>`) prints red or
orange `[CWP 稽核]【…】` lines, each once per round and each naming the mechanism that acted (`（機制：…）`):

| Line | When |
| --- | --- |
| 【時鐘沒人扛】 | A running loss clock (a Critical or Floor task on the board, or a damage-control threat within the dispatch's horizon) has nobody on it: no lease on it or its target, no dispatch duty, no bot whose work aims at it, no player seen on it, for longer than the class's park and expire time + 5 s, or (after 3 s) its time left is shorter than the nearest idle bot's walk + 15 s |
| 【失手】 | A crew member died, a reactor with a load ran out of fuel, or a dry room went over half full: who was idle then (idle = a conscious bot aboard with nothing or vanilla's idle as its objective; one idle under an order is listed apart, "Bot2（有命令）", and isn't the "nearest idle" of 【時鐘沒人扛】) |
| 【傷亡】 | A death (with the first-aid owner's evidence when it had the patient) or someone going down: cause, room, suit, what they were doing, leases, orders |
| 【命令】 | 10 s after a player's order the bot's current objective still isn't it |
| 【重複】 | A bot and a player on the same breach or patient for more than 5 s |
| 【例外】 | The first exception of each call site (`[CWP 例外]` prints the first three of a site with the top of the stack, then every 100th) |
| 【不一致】 | Two parts of CWP disagree: the roster against the 2.20.7 free test it replaced, a speaker against the schedule |
| 【影子】 | What a switch that is off, or a rule kept for 2.21.2, would have done: the watchdog with `watchdog="false"`, a stuck holder nobody could replace ("卡住但沒人可換") |
| 【手術中止】 | A surgery stopped: why, and how far the patient was from the bed |
| 【誤傷】 | (近身協同) A round fired while a crewmate was wrapped up with the target (M-A1), also from the injury log: who fired, who was tangled with whom |
| 【協同】 | (近身協同) A non-fighter hand to hand with an armed boarder someone shoots (M-A2); more melee fighters on one enemy than the slots + one helper; a stand-aside that doesn't hold, turns to self-defence within 2 s, or a bot hit while aside that nobody covers (M-A5); an assist with no swing for 6 s, a held shooter pushing in (M-A6); a flank or a retarget under an order (M-A4); a boarder dropped from every bot's targets (M-A5t) |
| 【僵持】 | (近身協同) A crewmate tangled and a shooter held on the same enemy for 20 s, with the last rule that acted and whether the crewmate is grabbed (M-A3); a tangle-held shooter while another intruder nobody fights (M-A3r) |
| 【交叉火線】【擠在門口】 | (近身協同) Two bots firing at one target from bearings more than 150° apart within 2 s; two shooters within 1.2 m of each other for more than 10 s (M-A4) |
| 【戰備】 | (戰備換裝) Armour still on 120 s after its change back was due (M-B1); a trip while engaged, before the weapon, for a medic or mechanic, not current for 10 s, or standing in a dangerous room (M-B2); an item dropped by a swap (M-B3); one armour in two records (M-B4); an intruder within 3 m of a fetching bot, with the estimated and real contact time (M-B5); a player's item touched (M-B6); a diving suit swapped (M-B7); armour taken off by another mechanism, and by whom (M-B8); armour worn again within 30 min after a change back (M-B9); a hostile craft within 30 m whose crew nobody tracks (M-B10); a fetch replaced by another clothes trip |

Every monitor also counts what it looked at and how much input it had. In the `稽核` line, "本回合沒有對象" is a calm
round (no threat, no patient); "看了 0 件（輸入 N 件，資料可能接錯）" means there was input but the monitor looked at none of
it, which is a wiring fault to report. The first time a line fires, compare it with the trace and tune the threshold; don't remove the
monitor. `<Audit lines="all">` also prints the counters as they change, `lines="off"` only the round report
(`cwp_status` shows the audit's round either way), `enabled="false"` turns it all off.

To read a long log, run `python -I tools/digest.py <log>` (see `tools/README.md`): at most 80 lines, per round.

### Lines to look for in the first 2.21.3 rounds

Each 2.21.3 fix leaves a trace in the log, so a round shows whether it acted and which mechanism did:

| Fix (switch) | Look for |
| --- | --- |
| Arrival watchdog (`watchdog`) | `[CWP 交班] <task>：<bot> 卡住：前往 N 秒（預估 N 秒、上限 N 秒），N 秒沒有更近（…）→ 交出｜原因：卡住沒進展`, the radio line "我過不去那邊，換人吧。", or "卡住但沒人可換（照做，不交出）"; the counts line `到達÷預估 中位 … 最大 …` (how far off the ETA is) and `繞路不算卡住：…` |
| End causes, absence budget (`endcause`, `budget`) | `[CWP 交班] …｜原因：沒出發／卡住沒進展／去做原版認為更急的／反射動作（逃生、自救）／玩家命令／規則不讓做…`; counts `結束原因：…`, `斷斷續續（不算他的錯，不交出：…）` |
| Fire clock (`fireclock`) | `[CWP 火災] <room> 火寬 N px，代理時鐘 N 秒（<what it reaches>）` |
| Fire team, open offers (`teamleased`, `openoffers`) | counts `被拒等損管放手`, `被拒換人（損管更急）`; 【時鐘沒人扛】 naming 損管派工 or "（損管未啟動）" |
| Radio catch-up, sub alert (`catchup`, `alerttell`) | `[CWP 感知] <name> 醒來，從無線電得知 …` / `回到無線電上，補聽到 …`; `[CWP 感知] 船況通報：<speaker> 告知 N 人：…` (with "（通報靜音，仍經無線電告知）" when the chat line is muted) |
| Surgery (`surgeryroster`, `bedrange`) | "先去開刀，反應爐交給 X。"; 【手術中止】 with the distance from the bed |
| Backlog speaker (`backlogspeaker`, `backlogall`) | "人手不足！…" from a free bot; "我要晚 N 秒才到得了，誰比較近？" |
| Warden (shadow only) | `[CWP 燃料] 影子：Level 1 破洞時會讓路（剩 N 秒；乾艙破洞 N 處；顧爐 X；…）` — behaviour unchanged |
| Restock (`perf`) | `[CWP 效能]` without the 47–165 ms `補貨` spikes; `perf_max` in `[CWP RESULT]` |
| Fire coordination (`<CombatFixes>`) | `[CWP 協同] <bot> <what>（<why>）：<detail>（規則：<word>）` with the words 不近身, 退開, 自衛, 叫退：bot / 叫退：玩家, 換近戰, 守距, 後退, 側翼, 側翼放棄, 轉目標, 原版擋槍, 纏鬥停火; the lines "我退開，你打！", "被纏住了，我自己打！", "[name]，退開！我來打。", "我上去幫[name]！", "我從[room]那邊打。"; the `近身協同` counts in the round report; no 【誤傷】 |
| Combat loadout (`combatgear`, `approach`) | `[CWP 戰備] 第 N 場：<trigger>（機制：戰備換裝）`, then per bot and slot `[CWP 戰備] <bot> <slot>：<step>（<state>；機制：戰備換裝）` and refusals `[CWP 戰備] <bot>：<why>（機制：戰備換裝）`; the lines "敵人還要一陣子才到，我先去穿[item]。", "來不及了，不穿了。", "打完了，[item]放回去。", "沒有可用的護甲，就這樣打。"; the round report's `戰備換裝：穿上 N、換回 M、交給平時 H、放棄 K（來不及 a、交戰 b、拿不到 c）、移位 d、未換回 r`; `[CWP 戰備] 回合結束，<bot> …` for armour still on at the end |
| Ratings (`rating`, `firstpick`) | `[CWP 裝備] 戰鬥 N：護甲照「<mix>」評分（已知敵人 …）`, `[CWP 裝備] <bot> 不拿 <item>：留給前線的 <fighter>（firstpick）`, a worn-out report when armour comes off, and the live check's `[CWP 裝備] 評分掃描：…` summary |

**The server gate was waived.** The 2.21.0 plan had a 10 h server baseline before release; by the user's testing rule
(no long test-server suites, no tests that restate logic) it was replaced by these checks in the user's own rounds.
2.21.0 goes out after check-all and a review of every package; **nothing of it has run in the game or on a server
yet**, and none of the checks above has run in a round. 2.21.3 follows the same rule: five packages, an integration and
two review rounds, all through check-all; its round report and audit are the first real data on how the board behaves.
Its three new features (fire coordination, the combat loadout, the ratings) had three packages, an integration, two
review rounds and a walk of the 43-row scenario table. Their one exception is a single short test-server run of
[the tangle scenario](#the-tangle-scenario-2213) before the release: a dedicated server is the only place to put a
boarder, a guard and a non-fighter in one room on purpose.

### Lines to look for in the first 2.22.0 rounds

2.22.0 has only been through the offline checks. Its changes and monitors print only when they act or something is
wrong, so a calm round shows almost nothing new:

| Change (switch) | Look for |
| --- | --- |
| Load | `[CWP 相容] 綁定 N/N` (green); a red `[CWP 相容] 紅：…（找不到）→ 停用：…` names what is switched off. A red Lua line at round start means the C# part didn't load at all. |
| Ballast while sinking (`ballastsinking`) | `[CWP 損管] 船已過重下沉：壓載艙破洞照補（壓壞時鐘 N 秒；<room> 破洞 N…；舊規則看 300 秒線會延後）`, once per sinking; the deferral line names the clock it used (浮力時鐘 / 壓壞時鐘) |
| Ascend (`ascend`, `ascendat`, `ascendflood`) | `[CWP 掌舵] 船在下沉，自動駕駛往上開（… 掌舵；壓壞時鐘 N 秒、乾艙淹了 N%）（機制：上浮）`, `停止上浮：已經 N 秒沒在下沉…`, `玩家接手，交還（…）`, `…沒辦法上浮`; the radio lines once per sinking. A failed `A2 上浮：駕駛台的 velocity_y_out 接到泵浦` means this sub's helm can't drive its ballast at all. |
| Air and pressure (`airalert`, `airneed`) | `[CWP 通報] <room>一帶空氣 N 秒（N 人在裡面）`, `<room>將有致命水壓（N 秒）`, `→ 無線電：…`; `[CWP 損管] 空氣在倒數（…），<generator> 磨損／壞了／沒電 → 啟動損管派人` or `…：沒派人` with the reason |
| Casualty machine (`casualtymachine`) | `[CWP 狀態] 傷兵 <bot>：退下 → 治療中 → 觀察中 → 在崗`; `回去工作 N 秒又退下…：恢復和受傷的判斷互相矛盾` should not appear; "我過不去[醫官]那邊，誰來幫我一下！" only when the way is really blocked |
| Monitors | `[CWP 稽核]【不變式】I1 / I2 / I5 …` (red) and `inv=` in `[CWP RESULT]`. Each line names the mechanism; one that fires without a real problem is a threshold or input to fix, not a monitor to remove. |
| Matrix | `cwp_matrix` once per round: no red row (a faulted cell), and the 2.22.0 cells (維生 應對/回報, 損管 應對, 航行 應對, 醫療 善後) show their notes. |

`cwp_board check` has four new groups: 全船矩陣 (14 domains × 5 cells declared, the host ticking, the Detect counts =
the ledger), 帳本 (the ledger = the old clocks, the item buckets = a direct count, the board tick and the domains' cost),
相容與不變式 (bindings, the Lua sentinel, the monitors running, the state machines' specs) and 船況修正 (A1, A2, A4 and
the casualty machine, on this round's real state).

**No scenario run for 2.22.0.** The design's three-minute ascend scenario was dropped by the user's testing rule; what
it was meant to answer (does the server's helm write drive the ballast pumps, is it synced to clients) was read from
the decompiled vanilla code ([VANILLA-NOTES](VANILLA-NOTES.md#fire-water-and-the-reactor)).

### Lines to look for in the first 2.22.1 rounds

2.22.1 has only been through the offline checks. Dock at your own Home & Harbor outpost, let it settle for 20 s, and
work at a fabricator for a while; the home port prints one line per change and only failures from the checks:

| Change (switch) | Look for |
| --- | --- |
| Home loop (`loop`) | `[CWP 母港] 不在家 → 剛靠港 → 停靠中（…）`; `有狀況` while there is a fire, a leak, a casualty or intruders, back to `停靠中` 5 s after. `cwp_home` lists the backlog and the open home jobs with their holders. |
| Sub watch (`watch`) | `[CWP 母港] <bot> 留船值班（<room>）` and 「我留在船上值班，有事叫我。」 once; no red `I10`. |
| Rest (`rest`) | `[CWP 母港] 家裡的事都做完了：有空的人回船上休息（…）` once per empty backlog, and the radio line 「家裡的事都做完了，我們先休息，有事叫我。」; no red `I9` while the crew idles beside home work. |
| Requests (`requests`, `fabhelp`, `playerfirst`) | Type `!拿 鋼 5`: `[CWP 玩家要求] #N <you> 要 鋼 ×5`, a reply within 3 s, then 「…我去拿，馬上送到。」 and 「鋼 ×5 放進你背包了。」; `#N … → 送到了`. `!做 潛水衣`: the reply, `[CWP 庫存] <bot> 去 <fabricator> 做 …`, 「你要的潛水衣做好了」, then a delivery. Ordinary chat with 「；」 must get no reply. No red `I11`/`I12`. |
| Stock and crafting (`stock`, `craft`) | `[CWP 庫存] <bot> 收好／從哨站拿 <item> → <cabinet> (<target> 不夠)`, `… 去 <fabricator> 做 …`; oxygen tanks are never crafted; nothing is taken out of a fabricator's or deconstructor's input. No red `I6`. |
| Deconstruct bin (`deconbin`) | After `cwp_storage decon <id>`: `[CWP 庫存] <bot> 把拆解箱裡的 <item> 拿去 <deconstructor> 拆`, `… 拆好 …`; nothing that you didn't put there ever goes in. |
| The outpost (`stationstock`, `surplus`, `stationtidy`, `departure`) | `[CWP 哨站] …` carries; `[CWP 收納]` once per item per stay; on the recall, station items put back before boarding; `cwp_ready` with 「家裡補不到：…」 and 「補給中：…」. |
| Summary (`summary`) | `[CWP 母港] 停靠 N 分｜值班 …｜做完 …｜還缺 …｜要你決定 …｜要求 …｜待辦 …` at docking, at rest and in `cwp_home`. |
| Matrix | `cwp_matrix 母港`: 應對 is ◐ (no plan for an attack on the outpost); a stage with a switch off says which. |

`cwp_board check` has four new groups: 母港 (loop, watch, rest), 玩家要求 (the chat grammar on fixed lines, matching on
this round's prefabs, the take gate), 庫存目標 (counts against a direct walk, the reserve, a craft plan on loaded recipes,
the bin, "nothing crafted whose output doesn't count") and 哨站 (machines, surplus, the cleanup-spin filter, the five
stages against the switches, the summary). Only failures print.

### Lines to look for in the first 2.22.2 rounds

2.22.2 has only been through the offline checks and one review round on the code; it has never run in the game. Play a
round with a breach and an enemy submarine if you can. Only problems and key lines print by default; `cwp_log board
detail` (or `damage`, `combat`) opens an area's detail lines, and everything is in `ModConfigs/CrewWorkPriorities/logs`.

| Change (switch) | Look for |
| --- | --- |
| Load (`<Integrations>`, `<SafetyFixes>`, `usersettings`) | `[CWP 相容] 綁定 N/N`, one `[CWP 整合] <mod> <version>：啟用｜事實：…｜修正：n｜未修：m` per adapter (「沒有啟用」 for a missing mod), `[CWP 設定] …` naming `ModConfigs/CrewWorkPriorities/settings.xml`; `[CWP 模組安全] …` only when a mod disappeared or the save has unknown items. `cwp_compat` lists fixes only for mods you have. |
| Damage control on the board (`damageboard`, `<ActuatorFixes damage>`) | Grants end in `｜船層` (or `｜人命層` with somebody in the water); the welder already in the room keeps the breach; no red `[CWP 執行器] DamageDuty 退回舊路徑`; no red `[CWP 稽核] <room> 淹過一半：<bot> 有空、有損管任務能接卻沒派`. Watch for welders flipping between rooms and two bots at one device. |
| Why (`lives`, `layers`) | `cwp_board why <bot>` names the gain in lives, the subtracted terms (estimated ones say 「估計」), the runner-up and 「最快的人晚 N 秒做」. |
| Risk (`risk`, `paths`) | A rescuer backing out: 「<room>太危險了（<reason>），我先退出來！」 and no new try at that task for 30 s; the `why` risk is not near 0 in a room with able enemies. |
| Dead letters (`deadletter`) | Red `[CWP 工作板] 剩 X 秒，沒人能去：<task>：<reason>` at most once a minute per task and reason, one per boarding team; 「人手都在更要緊的事」 only when bots really hold Life or ship work. |
| Helm (`helmhold`) | No red `[CWP 掌舵] 換手太快` after a preemption, an order or an unfit helmsman. |
| Enemy sub (`enemyvessel`, `turretfirst`) | `[CWP 事故] 敵船 X：察覺 → …`, one key line per change with its reason; `[CWP 射界] 優先打敵船砲塔：…`. A silent enemy sub goes to 壓制 after 20 s. The respawn shuttle never appears as 敵船. |
| Boarding and rescue (`boarding`, `extract`) | Stand on the enemy sub with an enemy aboard: `[CWP 登艦] …` and 「我跟你上敵船，掩護你！」 from two armed bots; when its turrets fire again or the risk is too high they come home (「這裡太危險，我先回船上。」). A crewmate down there: `[CWP 救援] <name> 倒在敵船 …` and a bot dragging him home. |
| Post-battle (`checklist`, `postbattlecare`) | `[CWP 戰後] 敵船 X 已肅清 → 清單：補洞 a、抽水 b、治療 c、裝填 d、歸還護甲 e、拾回 f`. |
| Salvage (`salvage`, off by default) | With `<IncidentFixes salvage="true">`: `[CWP 拾回] 敵船 X 已肅清 → …`, items carried home and stowed, the count in `[CWP 回合]`; never from a player or a downed enemy's room. |
| Medicine (`<CareFixes>`) | `cwp_med` names why a remedy is missing; a self-treating bot borrows a dose; no kit on a stitched wound. |
| Quiet console (`logtiers`, `speechcaps`) | Awareness, sonar and tidying lines no longer print by default; the round report has the printed/skipped counts. |

`cwp_board check` has four new groups: 工作板經濟, 執行器與戰後, 敵我、補丁與敵船, 紀錄、設定與相容. Only failures print.

### Lines to look for in the first 2.22.3 rounds

2.22.3 has only been through the offline checks and one review round on the code; it has never run in the game. If you
can, open the window on the host and on a second client, and play a round with a flooding compartment and a dead power
line.

| Change (switch) | Look for |
| --- | --- |
| Settings window (`settingsmenu`) | On a client: `[CWP 設定選單] 按鈕已加入暫停選單（第 N 顆，共 M 顆）` once; the button under vanilla's Settings (with Neurotrauma's next to it). No `[CWP 設定選單] 失敗：…`, no `伺服器沒有回應` while the server runs 2.22.3, no red `[CWP 相容] 紅：… [settings]`. On the server: `[CWP 相容] 設定同步：已綁定 …` at load or at the first round start. |
| Writes and presets | One `[CWP 設定] 房主 <name> 改了 N 項：key old→new…` per Apply (`[CWP 設定] 拒絕…` with the reason for a refusal); a non-owner's window is read-only; the header line in your game language; `settings.prev.xml` next to `settings.xml` after a preset; 上一份 brings the old file back. |
| Master switch (root `enabled`) | At the next round start `[CWP 設定] CWP 已停用：本回合不掛 CWP 的行為修補（保留設定選單和相容修正）`; `cwp_compat` and the binding counts say 「本回合停用：修補已拿掉」; after turning it on, `… 已啟用：修補已重新掛上（n 個）` at the next round start. |
| Evacuation (`evacuate`, `evacmargin`) | `[CWP 撤離] <bot>：<room> 約 N 秒後致命（走出去 a 秒，餘裕 b < 15）→ …（人命 1，取代 …）` once per bot and room (later ones are detail lines); no bot turning back and forth at a door; no red `… 來不及`. A bot on your order: `… 照玩家 <name> 的命令留在 …` and one question on the radio. |
| Dry rooms (`pressuredoors`, `doorhorizon`) | `[CWP 撤離] <room>一帶 已淨空 → 關門保乾：<door> → <bot>` only after the last unprotected person is out; `… 保持開著：<who> 要從這裡出來｜經過` while someone is; never a door closed with a player in the compartment, within 300 px or just through it (`… 不關：玩家 …`); the door you reopen stays open 45 s. |
| Power (`starvedwhy`, `brokenlink`) | `[CWP 電力] <device>（<room>）缺電 N 秒：原因 <cause>（<blocker>）`: switch off a relay, cut a wire, scram the reactor and check that the cause matches. |
| Round report | `設定：…`, `撤離 N 人（及時 a、來不及 b、危險先解除 d）、照命令留下 c 人`, `關門保乾 d（只喊 e 次、保持開著 f 扇門）`, `缺電：N 台（…）`. |

`cwp_board check` has three new groups: 設定選單 (labels, tabs, presets, values, access, the master gate, the wire
format, the pause-menu button), 撤離 (each evacuation's destination and route read independently, the door jobs against a
recount, no held door with a close job, a door past its 12 s doorway wait that the flood rule
would close (water high enough, a free bot) but nobody does, a closer waiting at
the button over 12 s, the evacuee's Life lease) and 電力 (each settled cause against the grid). The
group 領域規則 runs in the round's automatic check again. Only failures print.

### Lines to look for in the first 2.22.4 rounds

2.22.4 has only been through the offline checks and two review rounds on the code; it has never run in the game. Play a
normal round with a fight, a breach or two and a small fire, then send the round lines and the `[CWP RESULT]` line.

| Change (switch) | Look for |
| --- | --- |
| Frame driver (`<RuntimeFixes slicer framecap slicedms phasebudget>`) | The round line 「效能：最慢畫格 N 毫秒、超過 8 毫秒 n 格…；相位最慢「…」…；退回舊路 0 次；過期 0」; `frame_max` and `frame_slow` on RESULT. An orange `[CWP 效能] 相位「…」連續 3 秒超過預算` names the slow phase; send it. `lazy` above 0 with the slicer on means the driver stopped. |
| Patch clock (`patchclock`, diagnostic) | From the next round after you turn it on: every patch timed (the 效能 line counts them in the frame). |
| Ship mode (`<MachineFixes shipmode>`) | `[CWP 船況] 船況：航行 → 戰鬥（…）` style key lines; the round line 「船況：靠港 a、航行 b、警戒 c、戰鬥 d、進水 e、棄船 f 秒；轉換 n 次；與舊旗標不一致 m 次」 and `ship_diff`. Disagreements are expected during a fight's tail and an undeferred breach; send them. Docked with a small ballast leak or a station-room fire: station work goes on. |
| Crew states (`botmachine`, `leasemachine`) | Round line 「名冊：狀態機 N 人；等候(dwell) 擋下 b 次；與舊判斷不一致 d 次（比舊的鬆 0）…」: 比舊的鬆 and `l3_looser` must be 0. 「狀態機：規格 7/7 通過；不變式違反 0；不合法租約轉移 0；逾時未報 0」. |
| Breach and fire incidents (`<IncidentFixes breach fire>`) | `[CWP 事故] 破洞 <room>：開始 發現`, `→ 沒人管（why）`, `→ 控制住` key lines (the rest is Board detail); a red `[CWP 事故] 破洞 <room>：沒人派也沒說原因（有空：…）` is a bug to send. The radio line 「<room>破了洞，現在沒人能去補（why）！」 when nobody can go; otherwise the board's 「沒人走得開，誰能去？」 as before. Round line 「事故：破洞 n（控制 c、沒人管 u）、火災 …；沒說原因的沒人管 0」. |
| Order ask (`orderask`) | A bot on your order asks 「[player]，[room]的[what]需要人，只有我走得開…要我去嗎？」 only when it is the only one free; it never leaves your order on its own. Round line 「照命令時問玩家 n 次」 counts only asks really said. |
| Post stakes (`<BoardFixes poststakes>`) | In a fight the gun and helm posts show on the board's Ship layer with a clock. |
| Old damage paths (P1 `<ActuatorFixes damage>`, P2 `<BoardFixes damageboard>`) | The round line 「損管舊路徑：P1 Rank 抬升 a 秒、A3 強修 b 秒、A5/A6 權重 c 秒、A2 派工 d 秒（A2 封洞安全 e 秒，仍在用）、P2 Dispatch 自己派 f 次、執行器退回 g 次｜工作板授予 h 次、P3 共用 i 秒」 and `oldpath=`. With the defaults a-d and f should be 0 and g ideally 0: these numbers decided D2 (met on 2.22.6; the line is gone since 2.22.9). |
| Retired key | A priorities.xml that still sets `<Dispatch enabled>` prints once 「設定 Dispatch.enabled 已退休（2.17.1 據點路徑已刪除，可以從設定檔刪掉）」. |

`cwp_board check` has four new groups: 效能 (the phases wired, the frame cap held, no stale pass), 狀態機 (every spec
valid, one machine per managed bot, every lease mirrored, every run past its horizon reported), 事故 (every known outer gap
and home fire has a run, Working has a lease, a declared reason or a free list for every unstaffed run) and 損管舊路徑 (the
board grants every duty when it decides, the meter's line and fields, the retired key; since 2.22.9 the group is 舊路徑,
see below). Only failures print.

### Lines to look for in the first 2.22.5 rounds

2.22.5 has only been through the offline checks and one review round on the code; it has never run in the game. Play a
normal round with a breach, a small fire and, if you can, a trip outside with a monster around (or an enemy sub), then
send the round lines 開放水域, 收尾, 查看 and 狀態機 and the `[CWP RESULT]` line.

| Change (switch) | Look for |
| --- | --- |
| Open-water backup (`<IncidentFixes waterparty waterrange>`) | `[CWP 登艦] <you> 在水中（敵人：…，q …）→ <bot> 跟出去（自身風險 …，上限 …）`, or `… 派不出人：<why>` with the radio line 「[player]，船上派不出人去支援你（why），先往船上撤！」. Round line 「開放水域：求援 N 次（有人去 a、死信 b：最常見「…」）；舊規則不同 d；舊增援自己派 0」: 舊增援自己派 must be 0 while waterparty is on. A guard dragging a downed crewmate home is never called in, even when an enemy sub opens fire. |
| Recovery (`<IncidentFixes recovery recoverydeadline>`) | `[CWP 收尾] 破洞 <room>：等事故穩定 → 收尾中（清單：…）`, then `… → 完成（用時 N 秒）` and the radio 「…收尾完成，回到備戰。」 (only when calm). A red `… 逾時放棄：<item>（why）` is worth sending. Round line 「收尾：事故 N，完成 a、逾時放棄 b、進行中 c（最常卡：…）；重開門 r（玩家動過略過 p）」. One list per incident (it no longer re-arms after it completes); a wet room (ballast, airlock) is not surveyed. |
| Door restore (`recoverydoors`) | `[CWP 收尾] 重開 <door>（<bot>）` and 「[room]那邊乾了，我去把[door]打開。」 (a fire door: 「[room]的火滅了…」). A door you opened yourself is not counted (detail line 「已經是開的（不是…按開的，不算重開）」). |
| Survey (`<IncidentFixes survey cluehorizon>`) | `[CWP 查看] 線索 敲擊聲@<room> → 派 <bot> 查看`; round line 「查看：線索 N，看過 s、過期 e；事故後先巡 h 間」. A monster ramming a dry hull is Rest work now; only a knock or blast by an open breach goes first. |
| Suit deadline (`<ShipFixes suitdeadline suitminutes>`) | `[CWP 潛水衣] 平息 5 分鐘：還有 n 件沒收 → 改放最近的櫃子`. Your own suit is never touched. |
| Departure devices (`<ShipFixes readydevices>`) | Once per docking 「出港前：…狀況偏低（低於 95%），要整修。」. |
| Mirrors (`<MachineFixes mirrors>`) | The 狀態機 round line ends 「；鏡像 不合法轉移 0、同時超過觀察時限最多 h」 and RESULT has `mirror_illegal` (must be 0) and `mirror_late`. A `[CWP 狀態] 鏡像不合法的轉移` line is a bug to send. |

`cwp_board check` has three new groups: 開放水域 (every water charge has an offer or a dead letter, no own sends while
waterparty is on, every water lease has its escort, no water offer on an enemy vessel), 收尾 (every contained incident has
a list, every item a status and every waiver a reason, no restored door touched by a player, a builder per kind, no list
running in a crisis) and 查看 (the clue machine agrees with the clue list, Ship surveys staffed or dead-lettered), and 狀態機
gains the mirrors line. The 狀態機 group's spec count is now 11/11. Only failures print.

### Lines to look for in the first 2.22.6 rounds

2.22.6 has only been through the offline checks and one review round on the code; it has never run in the game. Play a
normal round with some wounded (a fight or a breach), ideally someone down outside with a monster near and, on a Neurotrauma
ship, a patient who needs blood, then send the round lines 醫療, 出艙救援 and 撤離 and the `[CWP RESULT]` line.

| Change (switch) | Look for |
| --- | --- |
| Care plan (`<CareFixes careplan>`) | `[CWP 急救] <patient>（生命 …）→ 計畫：<steps>；<bot> 去（… 條命）`; for a life at stake nobody reached, the orange `<patient> 沒人治：<reason>（來源：計畫）` (other plans write it as detail). A conscious player waiting is told 「[player]，現在沒人能過去治你（<short reason>）。[advice]」 at most once a minute, never while someone treats them. Round line 「醫療：病人 N、計畫 M、死信 d（最常見原因：…）」. |
| Follow-ups (careplan) | `[CWP 急救] <patient> 的延後治療：<then> → <bot> 去` in calm, then `… 的延後治療做完了：<then>`; 「延後治療 x（完成 y）」 on the 醫療 line. The same patient should not get the same visit again and again. |
| Board care (`<CareFixes rescueboard explicitstakes>`) | Grants of Treat/Carry in `cwp_board` with the stake in lives; `care_dead` on RESULT. A dying patient whose only carer was just backed off still gets him. |
| Outside rescue (`<CareFixes outsideretry coverwait>`) | `[CWP 出艙救援] … 換路`, `水中小隊 <guard> 已出發，一起出去` (once per guard), `<rescuer> 放棄救 <patient>：<why>` (once per wait). Round line 「出艙救援：N 次，帶回 a、換路 r、等掩護 w、放棄 g；沉默放棄 0」: 沉默放棄 must be 0. |
| Crisis craft (`<CareFixes craftincrisis>`) | `[CWP 醫藥] …：<bot> 做 1 批 <item>（擋住 <patient> 的救命治療；…）`, then `<carer> 去<fabricator>取出 <item>`; 「做藥（危機中）k」 on the 醫療 line. A red `危機做藥不合規則` is a bug to send. |
| Evacuation carry (`<CareFixes evaccarry>`) | 「[room]快撐不住了，我帶著[patient]一起撤！」 and the 撤離 line's 「帶著傷患撤 c、放下傷患 dp（來得及卻放下 0）」: 來得及卻放下 must be 0. |

`cwp_board check`: 醫藥 (a)-(j) (2.22.8 adds (k) and (l), see the 2.22.8 section) (one publisher per key, one reason for every 沒人治, the patch spans, crisis crafts by
the rule, a casualty run for every life plan, the memo's samples, the brief's steps under the frame cap, the medical
back-offs no longer than their seconds, the declared emitters found, no Treat/Carry task left blocked by the old path), 出艙救援 (a) no silent give-up, (b) a waiting run
covered by the water party, (c) no reused exit, and 撤離 (a) no casualty dropped in time. The 狀態機 group's spec count is
now 13/13. Only failures print.

### Lines to look for in the first 2.22.6.1 rounds

2.22.6.1 is a hotfix from the 12-18 games; it has only been through the pre-commit hook's static checks. Play a round
with a wounded player who needs surgery (lie on the bed), an enemy sub or a manned turret with crew near the hull, and a
stay at your own outpost, then send the lines below and the `[CWP RESULT]` line (it reaches the console again).

| Change (switch) | Look for |
| --- | --- |
| Player surgery (`<CareFixes playergates surgerycall>`) | `[CWP 手術] <medic> 替 <you> 開刀：…`, or `[CWP 手術] <you> 不開刀：<why>` at most once a minute; with surgerycall `[CWP 病床] <you> 不送病床：先不叫玩家去開刀：<why>` instead of 「躺上去，我來開刀」 in combat, at 0 % life or with no surgeon. |
| Table prep (`<CareFixes prepsafe>`) | The same item no longer `…放不進` within 10 minutes; `[CWP 手術台] <room> 沒有 bot 能用的櫃子放 <item>` at most every 10 minutes; nothing a player placed moves. |
| Cold storage (`<CareFixes coldstore>`) | Storage decisions say 「冷藏容器（要冷藏）」; `[CWP 收納] 冷藏：<item> ×N 在 <cabinet> @ <room> 正在壞（…）` once per stay. |
| Outpost (`<HomeFixes playercare handover>`) | No 「先不做哨站的照顧傷患：哨站已經有 N 人在做」 for a player; `[CWP 交班] …：A → B｜原因：…｜原本 A：<why>` then `[CWP 哨站] A：… 放進 n/m（Relieved：交給 B），B 接著搬` and B's own 放進 N/M. |
| Turret lanes (`<CombatFixes muzzlefrom lanewall laneshoo>`) | 「砲口前／砲口後 x 公尺」 in `[CWP 砲口]` and `[CWP 友傷]`; 「本回合擋下玩家 N 次扳機」 counts presses; `[CWP 砲口] <bot> 擋住 <gun>（… 在開砲）→ 叫他讓開…`. Nobody behind the pivot or inside the hull holds a gun. |
| Escort aside (`<CombatFixes combataside>`) | `[CWP 陪同] X：交戰中讓開 Y 的射線（combataside）` at most every 10 s. |
| Boarding (`<IncidentFixes boardwater ownsortie>`) | No 不出艙 block or recall for a player at a contained vessel; no 「登艦掩護：X 暫停｜玩家命令」 without an order, and no 「→ Y｜…｜原本 X：沒出價」 hand-over right after the sortie starts; `[CWP 陪同] X：自行出艙陪同 Y（船員自己派的…）`; fewer 「換手太快」. |
| Power and tanks (`<ShipFixes switchrelay fuelgens refilltag>`) | `[CWP 電力] … 發電機沒燃料（…）`, `[CWP 電力] X（room）沒電：開關關著（設計）（…），不算缺電`; no bot charging an ethanol generator; empty single-use oxygen cells recycled aboard. |

`cwp_board check` gains, in existing groups: 手術（玩家）, 手術台整備, 哨站 (player patients), 冷藏 (two), 砲口射線, 登艦掩護,
工作板自己派的掩護不算玩家命令, 哨站搬運（換手）, 電力（燃料發電機）, 安全拆解（可充）. False failures from 2.22.6 are gone
(SetOrder patch, power ledger, state-machine dwell, far air clocks, outpost surplus holders, outpost response, duplicates).
Only failures print.

### Lines to look for in the first 2.22.7 rounds

2.22.7 has only been through the offline checks and one review round on the code; it has never run in the game. Play a
normal voyage with a stop at an outpost that has a store, ideally with some empty oxygen tanks and a full locker zone, and
(with `salvagewrecks` on) a wreck the crew has entered. Send the round lines 庫存, 雜務, 收納 and 拾回, the `cwp_board`
overview's 執行器 counts and the `[CWP RESULT]` line.

| Change (switch) | Look for |
| --- | --- |
| Stock ledger (`<StockFixes ledger>`) | `[CWP 庫存]` gap lines with their remedy; round line 「庫存：缺口 N（工作 a、建議購買 b、沒辦法 c）｜本趟用掉…｜補回…」. A gap that stays on 工作 for a whole trip with no job running is a bug to send. Off: `ledger="false"` (2.22.1's docked targets only). |
| Purchase list (`<StockFixes advisebuy>`) | `[CWP 採購]` once per stay at a store, and the bot line 「船上缺…，這裡買得到（約 … 馬克），要買嗎？」. Storage room, battery, blood and turret rounds must never be on it. Off: `advisebuy="false"`. |
| D8 files (`<StockFixes persist>`) | `persist_ok=1`; after a few trips `consumption.xml` and `trips.jsonl` under `ModConfigs/CrewWorkPriorities/campaigns/`. A Problem line about a read failure means the history was kept, not lost. Off: `persist="false"`. |
| Storage room (`<StockFixes storage>`) | `[CWP 收納] <zone>（<place>）滿了（剩 n%）→ …` once when it fills and `有空位了` once past 15 %; with `cwp_storage sale <id>` set, 待售 counts on the 收納 line. Off: `storage="false"`. |
| Wave-2 chores (`<BoardFixes jobswave2>`, next round) | Round line 「雜務：工作 N（…）｜結束…；被同類取代 0」; `exec_replaced` must be 0; `exec_placefail` near the last round's. Off: `jobswave2="false"` (each feature picks its own bot as in 2.22.6). |
| Salvage (`<IncidentFixes salvagewrecks>`, off by default) | `[CWP 拾回]` site, bundle and back lines, `salvage.go` / `salvage.back` in the players' language, 「拾回：地點 n…帶回 k 件…；因敵人中止 h」. A salvager below half a tank is not sent; one out below 30 % turns home. |
| Outside rescue (`<CareFixes outsideretry>`, on by default from 2.22.7) | 「我沒辦法把[patient]帶回來（沒有人能出去），需要別人幫忙！」 once per block, not every 210 s. |
| 12-18 storage (`<StockFixes noplace mainrepick>`, `storage`) | `[CWP 地板] 沒有地方收 X（…）→ 大家先不收這種東西，直到有地方放` once per kind; the 收納 round line's 「沒地方放 滿 N、標籤不收 N…（記住 …、放進後忘掉 …、空出位置忘掉 …）」 and 「換主櫃 N」; `[CWP 收納] 主櫃換了：…` rare, never the same kind back and forth. Self-check 「收納：沒地方放的記憶和現在的搜尋一致」. |
| 12-18 canisters (`<StockFixes emptybin shelfswap cellsuse>`) | `[CWP 回收] 空罐箱 … 改選別的櫃子`; `…（架子滿了，一趟換位）`; `換下的 … 併進 … 裡的同一種（現在 …%）`. Self-check 「空罐箱：收得下 …」. |
| 12-18 outpost (`<HomeFixes cleanupcrates stationcap stationspares stationfuel stationadvice>`) | No carry into an `allowcleanup` crate; `[CWP 哨站] 多的 … 不再搬去哨站：…（上限 …）`; `…，留在這裡當備品（這裡沒有會充的架子）`; `（船上多的，轉給哨站）`; the docked 「要你決定」 summary's outpost canister advice and storage line. |
| 12-18 chat and origins (`<HomeFixes widthfold endtags>`) | 「！拿 鋼 ５」 and 「Brady；拿 鋼」 understood on the dedicated server (self-check 「P2 聊天指令文法」 passes); `[CWP 回收] 回合結束時還停靠在 …`; F3 shows 母港搬運(…) and 手術台整備(…). |

The 2.22.6.1 checks above still apply: 2.22.7 includes the hotfix.

`cwp_board check`: 物流 (a) every stock has a target and a remedy, (b) every gap became work or advice, (c) one writer per
stock, (d) one target source, (e) the home facts match Home & Harbor; 執行器 (a) one executor, (b) no silent replacement,
(c) placing failures within the last round's scaled count + 2; 雜務 (a) no feature picked its own bot, (b) pinned jobs
held by their bot; 拾回 (a) no salvage item on friendly, neutral or outpost property or a player, (b) no live job with a
known hostile, (c) no job on a live or unvisited site, (d) no heavy suit carried on a path needing gear. Only failures
print.

### Lines to look for in the first 2.22.8 rounds

2.22.8 has only been through the offline checks (the pre-commit hook's selected checks) and one review round on the
whole; it has never run in the game. Play a voyage with a fight (an enemy sub or boarders), at least one fire and one
breach, a reactor that runs low or overheats, a casualty who needs medicine or surgery, and a stop at your own outpost.
Send the round lines 火場, 門, 反應爐, 電力, 給藥, 哨站 and 戰鬥協助, the `cwp_board check` result and the `[CWP RESULT]`
line (new fields `fire_leases fire_unstaffed door_jobs door_refused door_writers2 door_src_unknown reactor_owners
reactor_nonowner power_feed power_fixed battery_jobs welders_zeroed dose_logged dose_wrong`).

| Change (switch) | Look for |
| --- | --- |
| FireTeam on the board (`<BoardFixes fireboard>`, next round) | `[CWP 火場]` grants per burning room (up to 3 hands), 「…著火了，我去滅！」 once per incident; round line 「火場：火災 n，滅火隊租約 a（第 2 手 b、第 3 手 c、泡沫 0）；沒人能去 d（原因…）」. A hand pulled off by an enemy is not counted as 「拿不到滅火器」. Off: the 2.20.7 team. |
| DoorJob (`<BoardFixes doorboard>`, next round) | `[CWP 門] <door>：關（淹水，船 0.8 條命）← 收尾想開 → <bot>`; 門 line 「門：工作 n（關 a、開 b）、決定衝突 c…；拒絕寫入 r（玩家剛動 p…）；set_state 來源…；兩個寫入者 0」. A patrol close is no longer withdrawn as its closer walks up; doors the battle system or recovery reopened are not shut again after the incident. `cwp_board legacy` mid-round turns the one-way door chart off too. Off: each rule writes its own door. |
| Reactor owner (`<BoardFixes reactorowner>`) | `[CWP 反應爐] <reactor>：唯一主人：<bot>（降溫/上電/改自動/換燃料/看燃料）`; the 反應爐 line 「反應爐：主人 n 人次（…）；讓出 y；非主人操作歸 0 z；玩家設定保留 k；有工作沒主人 u 秒」. With fire in the reactor room the owner still runs the controls when FireSafety allows. A switched-off spare and a circuit-driven reactor are left alone (Detail 「由船上電路訊號控制」). A bot ordered onto the reactor ends the owner's lease (「有人奉命操作反應爐」). 「反應爐先交給自動」 is said only by an owner who ran the controls. Off: the four 2.22.7 hands. |
| PowerFeed (`<ShipFixes powerfeed>`, needs `starvedwhy`) | `[CWP 電力] <load>（<room>）缺電（斷線…）→ 派人修 <box>` / 問玩家繼電器 / 交給反應爐主人 / 只回報（…）; 電力 line 「電力：缺電 n（斷線修 a、繼電器問 b、反應爐 c…）；修理派出…、修好 f；電池充 g…」. With starvedwhy off, one orange 「缺電有人處理開著，但缺電原因診斷關著」 per round. Off: diagnosis only. |
| Seal per gap (`<BoardFixes weldboard>`, next round) | `[CWP 焊補] 破洞 G… → <bot> 船外焊／泡沫`; 「焊料用完 n；船外焊 o、泡沫 p」 on the damage line; a board trip the board takes back logs 「不算焊失敗、不冷卻」. Off: errands 17 and 11. |
| Help jobs (`<BoardFixes helpboard>`) | Take-over, hand-over, clear-path, battery and reinforcement sorties appear as board jobs in `cwp_board`; 認領 (b) stays quiet. |
| Medication order (`<CareFixes opiateguard lifefirst needlerenew deusizine castbandage bloodfit missingnow memokey arrestfirst>`) | One `[CWP 給藥] <bot> → <patient>（limb）：<item> …` per dose; a red `[CWP 給藥] 檢查(n)…` only when a rule is broken; 給藥 line 「給藥：記了 n 次，違規 w（…）；胸腔針警告 k」 (printed only when a dose was logged). An awake drain or tamponade operation is no longer refused for hypoxemia (surgery anaesthesia keeps the overdose-25 limit). A ventilated respiratory arrest no longer stops medical crafting. |
| Surgery call, station, dock hulls (`<CareFixes surgerycall>`, `<HomeFixes keepwatch stationpatient>`, `<BoardFixes dockhulls>`) | The surgeon's own 「…躺上去，我來開刀」 in your language; 哨站 line 「哨站：受傷說明 s；留船值班接回 r」; an orange 「留船值班 … 秒內換人」 only when the previous keeper could still hold; the dock-passage ID clash is a Detail line with dockhulls on. |
| Combat assistance (`<CombatFixes armedwindow escortgap escortammo gunnergrace stableline armoryammo>`, `<IncidentFixes covertenure>`) | 戰鬥協助 line 「戰鬥協助：第二砲手換上 n 次（緩衝擋下 h、最短間隔 s 秒、太快 0）；掩護任期擋下…、提早交還…、一分鐘內第三人接手 0；…」. A kill shot is told as a kill, not as 「傷重死了」. A cover holder who is wounded or out of rounds hands over. |

`cwp_board check` adds: 火場 (a) leases granted by the board, (b) every unstaffed fire has a reason, (c) vanilla's loop at
0; 門 (a) one deciding writer per door, (b) no Job write inside a player's touch, (c) lease want = winner, (d) no write
outside the gate; 反應爐 one owner, Override false, no spent rod left; 電力 (a) broken links answered, (b) right causes,
(c) no charging in an overload, plus a line when powerfeed is on without starvedwhy (relays: CWP120 checks statically that
no CWP file writes `IsOn`); 焊補 (a)–(c); 認領 (a) no ClaimBook hold where the board decides, (b) no claim where a board
path is on; 醫藥 (k) no dose violation, (l) no chest needle worn out; 戰鬥協助 (a) no two second-gunner picks within 10 s,
(b) no third cover holder within a minute. Only failures print.

### Lines to look for in the first 2.22.9 rounds

2.22.9 has only been through the offline checks (the pre-commit hook's selected checks) and one review round on the
whole; it has never run in the game. The owner has not played 2.22.8 either, so a round on 2.22.9 is also the first
evidence for the 53 kept restore switches. Play a voyage with a fight, a fire, a breach, a casualty who needs surgery
(Neurotrauma), a water rescue or reinforcement sortie, and a flooding room while a bot drags someone. Send the round
lines 工作板, 手術, 留船, 潛水裝, 駕駛 and 損管, the `cwp_board check` result and the `[CWP RESULT]` line (new fields
`shared sealsafety board_vanilla surgery_leases surgery_none keepaboard_cut helm_none retired_keys suit_held`; `oldpath`
is gone), and the once-per-start `[CWP 設定] 已退役的設定` line if your settings file had retired keys.

| What changed (switch) | Look for |
| --- | --- |
| Off means vanilla (`<Board mode kinds strikes>`) | A kind that fails `strikes` times: one red `[CWP 工作板] <kind>連續出錯，本回合交給原版：<why>` (for executor misses, one line worded as misses); round line 「交給原版：<kind> n 次」 only when n > 0; RESULT `board_vanilla`. After it, no CWP pick for that work this round. |
| `cwp_board legacy` retired | Typing it answers one line that it is retired and changes nothing. |
| Retired settings (97 + `<Board claims>`, `<Dispatch margin>`) | Once per start 「已退役的設定…」 naming the keys you had switched off first; at the next window save 「已從 settings.xml 移除 n 個退役的設定，原檔存在 …/settings.retired-2.22.9.xml」; RESULT `retired_keys`. `cwp_config get <key>` on one says it is retired. |
| Surgery on the board (`<Surgery operate>`, needs the job kind) | `[CWP 手術]` grants (Life when urgent), 「…要開刀，我來。」, 「…的傷口還開著，我來縫合。」; nobody able: 「…需要開刀，可是沒人能做：<reason>」 once; a reactor warden taken: 「先去開刀，反應爐交給<name>。」; round line 手術; RESULT `surgery_leases surgery_none`. Job kind off: one F3 line that surgery is handed to vanilla; an open incision still gets the radio call. |
| Helm with no fallback (`<HelmWatch>`) | `[CWP 駕駛] … 15 秒沒派到人 … → 交給原版` with the reason; round line 駕駛; RESULT `helm_none`. |
| keepaboard budget (`<Escort keepaboard>`) | `[CWP 留船]` when a solve trims water places or sorties; round line 留船; RESULT `keepaboard_cut`. At least keepaboard able crew stay aboard. |
| Suit trip held for a carry | `[CWP 潛水裝]` hold lines; a bot dragging a casualty keeps dragging while in time; round line 潛水裝; RESULT `suit_held`. A red 「…卻還是加了換裝的行程」 is a bug to send. |
| Damage control without P1/P2 | The 損管 line's 「共用規則 n 秒、A2 封洞安全 s 秒」; no 損管舊路徑 or 派工比對 line. |

`cwp_board check` adds (only failures print): 舊路徑 (a) every isolation said and kept off, (b) no restore switch
outside the kept list and every kept one still declared; 派工 (a) every board-solved lease came from the solve (派工 (b),
no module name in the core, is the LINT rule R26, not a live line); 手術 (a)-(f); 留船 (a) the water budget within its
cap, (b) nobody more sent out while the ship was already short; 潛水裝 (a) no suit trip added while a carry was held in
time, (b) the hold ends; 設定 (a) every retired key in your file was noted, (b) no live `priorities.xml` note promises a
deleted fallback (`cwp_board legacy`, 舊路徑, back to 2.20.7).

## Checking a refactoring

When code only moves around, the compiled program must do the same thing. `inspect.ps1 compare` checks this method by
method:

```powershell
cd tools
# the four builds of the old version (check-all isn't needed for this)
foreach ($t in 'DedicatedServer', 'Barotrauma') { foreach ($r in 'luacs', 'game') { .\build.ps1 -Target $t -RefSet $r } }
Copy-Item work\cwp_*.dll C:\Temp\before\
# … refactor …
foreach ($t in 'DedicatedServer', 'Barotrauma') { foreach ($r in 'luacs', 'game') { .\build.ps1 -Target $t -RefSet $r } }
.\inspect.ps1 compare C:\Temp\before\cwp_luacs_DedicatedServer.dll work\cwp_luacs_DedicatedServer.dll renames.txt
```

Compare the other three builds the same way. `renames.txt` is optional, with one move or rename per line:

```text
Patches::CareThreshold -> Patients::CareThreshold
OldClass -> NewClass
```

- **Nothing to check:** things the compiler numbers by position (lambdas, closures, local functions) are compared by
  content. Private and internal count as the same.
- **`order`:** a class's field initializers come out in a different order. **`moved`:** static initializers moved to
  another class along with their fields. Both are harmless as long as no initializer reads another field, so check
  those classes.
- **Everything else** (`CHANGED`, `GONE`, `NEW`, `SHAPE`) needs an explanation, or it's a mistake.

`inspect.ps1 registry order` lists all hooks, resets, settings sections and patches in the order they run. Save the
output before and after to see whether anything moved.

## Live tests

The test harness is in `CrewWorkPriorities/CSharp/Shared/Dev`. It's inactive unless
`LocalMods/CrewWorkPriorities/devtest.flag` exists. **Delete that file before playing.**

### Before you start

- **Close the game.** Both share settings, and nobody should be playing while you test.
- **Back up** `serversettings.xml`, `config_player.xml`, `LuaCsSetupConfig.xml`, `creature_metrics.xml` and `Data/*.xml`
  in the game folder, as well as
  `%LOCALAPPDATA%\Daedalic Entertainment GmbH\Barotrauma\Multiplayer` (the saves). Save the hashes of the saves, so you can
  check afterwards that they didn't change. Restore the settings when you're done.
- **Never load a campaign.** Use sandbox mode (`gamemode 0`). If the server asks about a campaign or a save, don't answer
  `y` or with a number.
- **Note which logs exist** in `ConsoleLogs` and `ServerLogs`, so that you can tell the test's from your own. A test
  produces hundreds of them.

### Running a test

1. Install the mod: `.\install-to-game.ps1`. To leave your installed copy untouched, copy the repository's
   `CrewWorkPriorities` folder to, for example, `LocalMods/CWPTest`, and change the path in `config_player.xml` from
   `LocalMods/CrewWorkPriorities/filelist.xml` to that folder. The flag and command files still go in
   `LocalMods/CrewWorkPriorities`.
2. Create an empty `devtest.flag`.
3. Start the server with a random password on a separate port, and write its output to a file. The tests so far did
   this in Git Bash, which saves the text unchanged, in the Windows code page (950 on Traditional Chinese Windows).
   PowerShell's `>` converts the text and hasn't been tried.

   ```bash
   ./DedicatedServer.exe -name CWPTEST -password <random> -port 27035 -queryport 27036 > server.txt 2> errors.txt
   ```

4. Wait for `[CWP 測試] 開發測試通道已啟用`. The next line should be
   `[CWP] 已載入設定 … 84/85 段模組設定、0 個警告` (2.21.3; the one missing is the retired `<HomePort>`).
   If neither appears, the mod didn't load: look for `Compilation failed`.
5. Send commands by writing `devtest_cmd.txt`, one per line. Write to a temporary file and then rename it, so the server
   never reads a half-written file. It's read once a second, then deleted. Lines starting with `cwp:` are for the
   harness, the rest are server console commands. For example:

   ```text
   gamemode 0
   botcount 6
   startgame
   cwp:selftest
   cwp:scenario wounded
   ```

6. Results are the `[CWP 測試]` lines. Also look for the features' own lines (`[CWP …]`) and any exceptions.
7. Send `quit`. Restore the settings, compare the saves' hashes, delete the flag, and move the test's logs away. If you
   used a separate folder, remove it from `LocalMods`.

After changing code, restart the server: LuaCs only compiles at start-up. Check that the build works **before** you
restart. If it doesn't, the mod isn't loaded and commands aren't read.

### Commands

| Command | What it does |
| --- | --- |
| `cwp:selftest` | Checks the basics; every check must pass (the last line reads 失敗 0). In a round it also runs the older smoke checks (written in 2.20.7) on the real content, sub and crew |
| `cwp:scenario` | Lists all scenarios with their options. `cwp:scenario <name> [options]` runs one. |
| `cwp:status`, `cwp:ready`, `cwp:storage`, `cwp:perf` | The console commands of the same name |
| `cwp:bots`, `cwp:inv`, `cwp:orders [name]`, `cwp:arms [name]` | What the bots are doing, carrying, ordered to do and armed with |
| `cwp:watch [seconds]` | `cwp:bots` every 10 seconds |
| `cwp:cpu [seconds]` | Server CPU with CWP on and off in turns (three times each). Run it with the crew aboard and nothing else going on. |
| `cwp:site wreck\|beacon\|ruin\|off [name]`, `cwp:sites` | Which sites the next round will have; which ones this round has |
| `cwp:park`, `cwp:doors`, `cwp:look`, `cwp:leaks` | Moves the sub next to a site; details about sites |
| `cwp:physics full\|real` | See below |
| `cwp:quiet`, `cwp:shelves` | Speech for the whole crew; crates on shelves |
| `cwp:fixall` | Walls and devices repaired, fires out, dry rooms drained, air and burns back to normal (between the emergency scenarios) |

The server's own `seed <text>` and `submarine <name>`, sent before `startgame`, make rounds easier to compare. The crew
is still random.

### Which physics?

With no player connected, vanilla treats every player as infinitely far away and switches conscious bots to
**simple physics**. In that mode, dragging someone doesn't work at all, and bots move as simple colliders. That's not
how a crew near a player behaves. The harness therefore forces full physics. `real` (as a scenario option or
`cwp:physics real`) switches back to vanilla's distances. Check the `簡化物理 N 個` line before drawing any
conclusions about moving, dragging or fighting.

### The tangle scenario (2.21.3)

The one test-server run of 2.21.3: the 12-10 fight again. A Team2 boarder (`測試入侵者`, a diving knife, unkillable
unless `mortal`) fights a non-fighter A (an assistant if there is one) hand to hand in a dry room at least 6 m wide with
no fire and no player, while a guard G (a security bot, else any non-medic) with a submachine gun is near. F, G2 and G3
are further bots for the later phases. Each phase lasts 45 s with 5 s between, sampled every 0.1 s.

| Phase | Setup | Passes when |
| --- | --- | --- |
| every phase | – | no round fired while a crewmate is wrapped up with the target (`纏鬥中擊發 0`); a deadlock (tangled, and G armed on the boarder and seeing it but not firing, whatever held it) of at most 15 s |
| 1 stand aside | G 5 m from the boarder | A gets beyond 1.6 m within 8 s, or defends itself within 2 s of a blow by hand with no way out; no swing after stepping aside outside an allowed self-defence; a blow in the first 2 s doesn't send A back in; G fires within 5 s of the lane clearing (clear: nobody tangled, G armed on the boarder and seeing it, no crewmate within 1.6 m of the line of fire to the far wall, the shooter cap not full; timed per clear stretch, not judged when no stretch lasted 5 s) |
| 1b close shooter | G 1.6 m off (the 12-10 geometry) | G at the standoff range − 0.5 m within 6 s when the room allows, else a standoff logged "退不了"; no round |
| 2a / 2b assist (3 bots) | F (crowbar) tangled with the boarder; G gets a stun baton, on F's side (2a) or the far side (2b) | 2a: no assist from the near side; 2b: G holds the baton within 5 s, lands a swing within 10 s and doesn't switch back before 6 s |
| 3 call-back (3 bots) | F tangled, its vitality set to 40 % after 5 s (measured: one strength of internal damage isn't one point of vitality) | F beyond 1.6 m within 8 s of the call-back |
| 4 crowd (5 bots) | G, G2, G3 with submachine guns, A tangled, a second boarder two rooms away | never three shooters at the boarder within 2 s, no two firing bearings more than 150° apart |
| `gear`, before 1 | G's outer garment moved to a far cabinet, a body armour in a cabinet 1–2 rooms away, an idle boarder in the dry room farthest from both G and the armour by the hull chart (the real boarding trigger and contact clock, which assumes a known boarder walks: 2–3 rooms away was "來不及" in the first run on the Nautilus, contact 4–7 s; if even the farthest room leaves the trip less than its margin plus 10 s, or the crew doesn't know of the boarder within 10 s, the test clock of 60 s stands in, logged "測試鐘") | G fetches and wears the armour within 40 s with nothing else of its inventory lost; a helmet next to the intruder is refused by the real clock (too late, or the route) |
| `gear`, after 4 | the boarders gone, the quiet shortened to 10 s; then G armoured again and a diving suit put on over it | the change back within 30 s (armour in a cabinet, the slot as before, nothing on the floor); the displaced armour recorded within 2 s and taken home once the suit is off |

Every phase starts with the bots' wounds healed. A phase without the bots it needs says `略過`. A phase is `無效`, not failed, when simple physics was on, the boarder hit
nobody within 10 s, G had no combat on the boarder within 5 s, the boarder died without `mortal`, or G or the boarder's target is dead. `off` turns every
`<CombatFixes>` switch off for its run (put back after it): only the first rule counts, the rest is logged as
`（對照，不計）`, the 2.21.2 baseline. The last line is
`情境 tangle 結果（新規則｜對照）：纏鬥 a 秒、停火 b 秒、僵持 c 秒、G 開 n 槍、纏鬥中擊發 0、…｜通過 N、失敗 M`.

The run, after steps 1–4 of [Running a test](#running-a-test) (flag, settings and saves backed up, server started).
Send each block only after the previous one has finished:

```text
gamemode 0
botcount 6
startgame
cwp:selftest
```

```text
cwp:scenario tangle gear
```

About 8 minutes; wait for `情境 tangle 結果（新規則）`.

```text
cwp:scenario tangle off
```

About 5 minutes; wait for `情境 tangle 結果（對照）`, then send `quit` and restore everything. Check the first line of
each run (`情境 tangle…：G=…、A=…、F=…｜…簡化物理 0 個`) before reading the verdicts, and keep the run's `[CWP 協同]`,
`[CWP 戰備]` and `[CWP 稽核]` lines with the result.

`off` picks its cast from the bots inside and on their feet when it starts (wounds are healed at each phase's start, not
before the cast): if its first line has G as someone other than the guard and F as "沒有", the guard is outside or down,
the control runs only phases 1 and 1b, and it isn't comparable with the new rules' run.

#### The first run (game 1.15.38.1)

K-01 Nautilus, 6 bots, no player, full physics, before the fixes in the last column.

| Item | Result | What was done after |
| --- | --- | --- |
| `cwp:selftest` | 1133 passed, 10 failed | The stretcher upstairs was a bug (`dragpath`); the rest were wrong medical lists and checks |
| live check | 128 passed, 13 failed | Flank posts (`flank`) and the assist's blocked swing (`meleeassist`) were bugs; the rest were wrong checks |
| tangle gear, phase 1 | No round into the tangle; A shot back 0.2 s after a blow; G held 16.3 s and fired 17.5 s after the lane cleared (failed) | How a clear lane and a deadlock are measured changed; the hold itself didn't: needs the next run |
| 1b, 2b, 3, 4 | `無效` (A and F stayed down, so the boarder hit nobody within 10 s); phase 3 set F to −22 % | Wounds healed before each phase; phase 3 measures first |
| 2a | passed | – |
| `gear` | No armour: the boarder was 2–3 rooms away, contact 4–7 s, and the planner refused as too late (right); change back skipped | The boarder goes to the farthest dry room |
| tangle off | Two bots left (the guard outside), only 1 and 1b; tangled 58 s, held 12 s, deadlock 8 s, G 8 rounds | See the paragraph above |
| new rules, total | 7 passed, 3 failed, 4 invalid; tangled 92 s, held 67 s, deadlock 16 s, G 96 rounds, 0 into a tangle | – |

Not run again after the fixes.

### Reading the results

These mistakes have led to wrong conclusions before:

- **Always compare.** Run the `off` control in the **same round**. Levels, crews and rooms differ a lot. To compare
  two versions, use the same seed, submarine and sites, and repeat the runs. One run each proves nothing.
  *Example:* the same fight in the same place killed 4, 3, 3 and 4 of 4 monsters with 2.14.0. The ones missing had
  swum away. Putting out a fire took 5 to 56 seconds, depending on the room.
- **Wait until a scenario has finished.** Some make bots invulnerable until the end. A `wounded` started during `fire`
  didn't injure anyone.
- **Beds (`bed`):** every variant counts "bad drags" (seconds a managed bot held the patient, the patient moved, and nothing
  in the holder's chain was about them) and must have none. The patient is kept down by paralysis and Neurotrauma's
  unconsciousness, put back every second (not in `awake` and `ntdown`): in run 132 a first-aider's paralysis cure woke
  the `shock` patient, who walked off. A run where the patient was up before anything moved them (looked at each second
  before they are put down again) is invalid, not failed. `ntdown` is marked invalid, not passed, when the patient's
  vitality is below 75 at the start (then vanilla keeps the rescue alive anyway). `breath far`, `cardiac`, `dying` and
  `wetroute` pass when nobody is moved and the log gives the reason (「太遠」, 「床幫不上」, 「撐不到」, 「路上不安全」; for
  `wetroute` the bed room's 「病床在…進水」 is right too, but then the route wasn't tested and the log says so);
  `breath far` and `cardiac` also need the medic treating in place: CPR, or 5 s by the patient with its rescue on them
  (with Neurotrauma the ambu bag keeps the oxygen up, so vanilla never chooses CPR). `wetroute` floods a room on the way
  that isn't one with the start's room (in run 132 the water ran into the start room), shuts that room's doors and
  hatches and keeps the start's and the bed's rooms dry every second (in run 133 the water ran through the open hatch
  into the medbay), and fails only when the patient is moved into a wet room; water in the start room is only logged.
  It is invalid when no such room lies between the start and the bed. Being at the bed counts only in its room: in run
  133 `down` and `shock` patients lying in the room above, inside the circle through the floor, counted as covered and
  waited 20 s; that no longer counts. Bed runs switch `<Surgery operate>` off for their length (operating has its own
  scenarios). Drags log how they keep hold: `一抓就被放開` (a grab vanilla undid at once, at most 12; only a grip that held
  0.5 s counts as a lost grip), `卡在艙口` (the patient hung in the hatch above: let go of and taken again from above; the
  third time ends the transfer) and `在梯子上等` (the carrier waits on the ladder for a patient who trails behind). `shock` keeps the shock and the painkiller until arrival (they used to fall below the row within 10 s).
  The event variants (`fire`, `order`, `firecall`, `parkedfire`) fail, not pass, when their event never happened (no
  transfer reached halfway, or nobody was parked). A transfer may wait while the medic gives what it carries in place
  ("先就地處置", surgery needs, at most 20 s from when it reached the patient; a respiratory arrest with the oxygen below
  50 and a bag valve mask carried, at most 8 s): its 15 s and the arrival limit count from then. `down farmedic` puts the medic in the farthest room: the timeout counts the drag from the first grip, so no
  "逾時" or "太久" failure is allowed. `parkedfire` sets the bed's room on fire 5 s after the patient was parked: the job
  ends within 3 s, the patient is out of the fire (or it is out) within 60 s, and the guard lets go of nobody. Run each
  variant three times with its `off` in the same round; lying down is logged, not judged. The last line of a run is
  `情境 bed … 結果：…｜通過 N、失敗 M` (an invalid run: `通過 0、失敗 0`), so a runner can wait for it. Every downed patient a
  medic is with gets a `[CWP 病床] … 不送病床：…` line, so a transfer that doesn't start is explained in the log.
- **Operating (`operate`, 2.19.1):** the patient is down by the bed with one condition (`ribs`, `artery`, `pneumothorax`,
  `foreignbody`; 2.20.0: `cavity`, see below), the medic beside them at medical 60 with the tools, two sutures, the implant or drain and painkillers.
  Every run checks, from the afflictions sampled each second: the patient is alive, no limb is left open at the end, and
  no incision appeared while the patient had neither analgesia ≥ 1 nor unconsciousness ≥ 0.1, no retraction or drilling
  without safe surgery or unconsciousness. The default, `nopain` and `kit` also need a cut and the condition gone;
  `nopain` also a painkiller that worked before the cut and an opiate overdose of at most 30. `nobed`, `lowskill` and
  `off` pass when nobody is cut, and the first two when the logged reason says why ("病床", "醫療"). `interrupt` gives an
  order as soon as the limb is retracted to 99, looked at 20 times a second (the suture follows within a quarter of a
  second, so in run 132 a look once a second missed it and the operation was over before any order came): everything
  must be closed within 20 s of it. What the surgeon fetches and its walk to the patient are logged (`[CWP 手術] … 去拿`),
  and either gives up with a reason after 45 s. The harness zeroes any surgical
  state left at the end so the round stays usable, but the run has failed by then. The pure parts (planner, gates, step
  machine) are in `cwp:selftest` and need no live run.
- **Check that the test can fail.** If the goal is already met when it starts, the result means nothing.
- **Check the bot.** Is it alive and wearing a suit, and does the order really apply to it? Invulnerable bots are also
  immune to pressure, and then don't look for a suit.
- **When something makes no sense,** check whether the game runs that code at all before adding a workaround (see
  simple physics).
- **Fast events** are missed when you check only ten times a second. Count the log lines instead.
- **Monsters** don't do much on an empty server, and turrets only fire when one comes close. `boss` and `battle` show
  who mans which turret; for real fights, use `fight`.
- **Miners and turret cover** (`minecover`, 2.18.2): a crawler that doesn't move is put next to the minerals outside an
  exit, then a bot gets the mining order. `cover` picks a spot a turret can aim at and passes when the miner goes out
  within 120 s without a single wait and someone sits down at that turret; `nocover` counts every turret as unusable and
  passes when the miner stays aboard and says on the radio what it waits for and how far away it is; `insist` is
  `nocover` with the same order given again after 40 s, and passes when the new order insists and the miner goes out
  within 120 s. The weak rule is off during the run (the miner might carry a weapon). The last line reads
  `情境 minecover 結果：…｜通過 N、失敗 0`. `cover` depends on the sub: if no turret can aim at the spots tried, it says so
  and stops.
- **Loose items outside sink.** Scenarios hold them in place.
- **Pressure is only in full rooms.** Live run 128's logs showed which suit a bot went for, not why it dropped one or how
  full and pressurised the rooms were. The emergency scenarios now add, for each bot without a suit, its room's water and
  pressure, its pressure timer and the suit run's plan, and list every room with pressure (`水壓：房間 壓力/水%`).
  `meltdown` fails on more than a second in a room at pressure 80 or more, and with `smallfire` also on going back into
  the flames, the fire escape cutting into the blast escape more than once (one turn back from a crossing, then waiting,
  is the design), or the safety net. Who was "in the blast" counts only bots with no wall or shut door between them and
  the reactor just before it blew (vanilla's cover: a wall lets a hundredth through), so a bot waiting behind the reactor
  room's floor is not a failure. `suitrun` (with `near`, `trap`, `stay`, `order`: under a player's order to fix leaks; it locks the other suits away with their
  cabinets, put back at its end, by `cwp:fixall` and on a new round) and `blasttrap` (with `weak`: passes only when the
  bot left early because it was trapped, before the reactor was found past saving; a start only after that is reported
  as inconclusive) test the suit run and the way out past a burning reactor room on their own; compare each with its
  `off` run.
- **The scenario must not cause what it measures.** Live run 128: the selfcare scenario's own holes blasted its bot
  (vanilla's wall-damage burst) to 37 %, and 14 emergency logs show the flooded, unpiloted sub sinking onto the seabed
  (+17 to +45 breaches, injuries, the safety net). The emergency scenarios (`meltdown`, `breachorder`, `selfcare`,
  `blasttrap`, `suitrun`, `burn`) now lock the sub's vertical movement; `sink` keeps vanilla's sinking (one `breachorder sink`
  in a suite tests the crush clock). The meter logs any impact (`船撞到海底`) and counts `撞到海底 N 次`. The safety net
  steps in once per incident (not every half second), logs the burns, damage and bleeding it heals, and moves the bot
  only when its room isn't safe, to the nearest roomy safe room's waypoint (`安全網把 … 放到船外` if that still fails).
- **selfcare**: run `selfcare suit` and `selfcare suit off` (likewise `duty`) back to back in the same round; run 128's
  on and off picked different bots and rooms. Its holes don't blast; under 50 % or urgent the run is marked
  `結果不準`. `suit` logs at +1 s the room's own-breach and pool clocks and the crew-wide alarm, and passes only when the
  bot starts for a suit within 3 s of the holes and within 1 s of its own-room trigger (learning of a quiet hole takes up
  to 1 s and the flood check runs once a second; trigger `自己房間` or `全船警報`), treats itself at most 1 s before
  suiting, and is suited within 45 s. `duty` takes the best electrician, counts only a duty that really ranks above its
  own care (`排得上`), and fails when any bot holds a device job it doesn't act on for over 5 s. The `off` run is
  expected to fail on the time spent treating itself.
- **escape** is measured every frame now: the flames start 40 px wide with their near edges 100 px from the bot (run
  128's started 10 px wide, 5 px off, then jumped), the bot is held at its spot as at a station until it is reached or
  taken out, and it must start out within one re-rank on the next frame of being reached (≤ 0.08 s; at vanilla's
  growth strictly before), see a new flame by the next frame, and set off within 0.3 s of deciding. The result line
  names what decided it (`預測`, `原版找安全處往火裡帶`, `已在範圍內`…). Movement is measured from the room, not in world
  X, so a drifting sub doesn't count as walking. Not comparable with run 128's numbers.
- **breachorder**: a power job the dispatch only holds (its hold or margin) is not counted as touching the reactor
  first (`調度保留反應爐 N 秒` shows it apart). `tail` opens one more hole within reach as damage control is about to end
  and checks that sealing it stays ahead of routine repairs and is done within 60 s. `high` is its own set of runs
  (2.20.1, below); what this and the run-135 notes say about `high` is the 2.20.0 test it replaces.
- **breachorder high** (2.20.1, the weld reach; from a session where three small holes in the K-01's reactor room
  ceiling, 222 px from the aim point against vanilla's 186, were stood under 34 times and never sealed). A hole high in
  the tallest dry room and two ordinary ones elsewhere, all reported to the crew at +2 s. `beam` (the default): the hole
  is above vanilla's reach from the floor and within the beam's; passes when it is sealed within 60 s, the bot welded
  under the longer reach (`照光束距離焊`), no verdict was given and no foam grenade was used (`crisis` forces a crisis
  and hands out a grenade first, to prove that). The other variants count the beam as no longer than vanilla's for the
  run (`WeldReach.TestBeamCap`), so the same ceiling stands in for one really out of reach. `water`: the room's water
  is held at 60 px and raised at +25 s to what a swimmer needs (outside and foam are off): a verdict within 25 s, no
  more than 20 s under the hole before the water, released within 5 s of the water, sealed within 60 s of it. `foam`
  (a small hole, a crisis forced through `DamageControl.TestCrisisUntil`, one grenade in a bot's pocket): the verdict
  is foam, exactly one grenade is used, sealed within 120 s. `outside` (a small hole, no crisis): the verdict is
  outside and someone was out there as the welder, sealed within 270 s, everyone aboard at the end. `none` (outside and
  foam off): judged within 10 s of the first bot getting there, once, and no more than 20 s under the hole in the whole
  run (it stays open; that isn't judged). Every run also checks: nobody at one gap for 20 s without progress, the other
  holes sealed, nobody down and nobody's oxygen at 0. `off` switches the weld reach off for the run and is expected to
  fail (compare in the same round, after `cwp:fixall`). The last line reads `情境 breachorder high … 結果：…｜通過 N、
  失敗 M`; a run that can't be set up (no dry room high enough, no welding tool) ends `結果：略過 … 通過 0、失敗 0`.
  The holes are small in `foam`, `outside` and `none` (`open=0.15`, an opening of 0.03, like the session's) so the room
  doesn't flood meanwhile. Run live on the K-01 (runs 138-140): `beam`, `water`, `outside` and `none` pass; `foam` can't
  be set up there (no dry room high enough: `略過`). The pure parts (the reach, the wall's depth, the water needed, the
  way chosen, the route round a hull with a tower, the foam's drop spot) are in `WeldChecks`. `outside` swims a route
  searched round the real hull (`[CWP 船外焊補] … 繞船殼游過去：N 段`); a spot walled in outside ends the trip with
  `找不到游到破洞外側的路` and the run fails.
- **burn**: the fire is kept at least (40 + grow × t) / flames px wide each whoever sprays it, so the "can't win" verdict
  is the expected end and the checks are about containing it: the verdict only after the whole team sprayed (up to two
  hands added; with fewer spraying, after 10 s) or when a boundary door was about to be in the flames' reach (`門`), at
  most one flip (`order`: two; run 128 had eleven), the compartment empty of managed bots within 10 s of it, its boundary
  doors shut within 20 s, and no extinguisher stowed while it burns. The doors are the compartment's boundary (rooms
  joined without a door count, duct blocks don't), not the room's own gaps (the reactor room's only one was a closed duct
  block). A door whose every button was already in the flames' reach at the verdict (within 1.5 s) is logged `關不了` and
  its check reported `略過` (run 128's `grow=30 solo`: the reach came through the door 2 s after the verdict); a door lost
  later fails the check with `開關在判定後 N 秒才進火焰範圍`. The verdict is taken as it is given, and the room's old
  verdict is forgotten at the start, so runs on the same room in one round don't read each other's. `link` sets the fire in a room joined to a dry
  room without a door (K-01: the oxygen generator room and the ladder room by door #501) and holds a bot there until the
  verdict; it has to leave within 10 s. K-01's reactor has MeltdownDelay 30 and FireDelay 10: plain `burn reactor` keeps
  that (it can't be saved, so the check is nobody in the blast), `touch` and `run` raise the meltdown delay to 120 s and
  put it back once the reactor is in range, cutting vanilla's meltdown timer (it only runs down 1 a second) to at most
  half the old delay, or the next overheat would melt it down at once. `touch` passes when the hand touched the controls and the automatic control
  brought the reactor back into range within 60 s, without a meltdown; `run` puts its flames at the far end of the
  reactor's room or a room linked to it on its floor, far enough from its sides (on K-01 the ladder room right of it), or
  prints `略過`. Every refusal ends with a `情境 burn 結果：略過` line, and the 2 s status ticks are back.
- **reach patient** needs a medical doctor in the round (an acting medic doesn't count: `略過`, not a failure). The patient
  lies out of the flames' reach in the room next door and its burns are held where the scenario put them (Neurotrauma's
  after-burn killed run 128's patient, placed inside the reach); the fire team is one bot so the doctor isn't sent to the
  fire (if it is: `略過`). `病人在火焰範圍外、一直活著` makes the run valid.
- **operate pneumothorax awake** (2.20.3; passes on run 151): the patient is conscious, in a room 8 m or more from the
  bed, with a pneumothorax of 20 and no painkiller; the medic is at the bed with the instruments and a drainage tube. To
  pass: the patient gets to the bed by itself, the medic gives a painkiller first (overdose 30 at most) and only then
  cuts, the pneumothorax is gone, every incision is closed, the patient lives. Watched for 240 s.
- **escortdown** (2.20.2; passes on runs 146, 147 and 151) needs three bots that aren't medics and a locker suit with a tank.
  One bot stands in for the one escorted (its AI off, in a suit, mortal) in open water about 29 m from the sub; a guard
  with a submachine gun is put 1.4 m beside it; at +8 s four crawlers that can't die or move appear within 4 m, one of
  them straight behind the charge as the guard sees it; at +15 s the charge goes down (paralysis). To pass: the guard fired
  and the charge took no round while up, no friendly hit at all, the drag starts within 10 s, a reinforcement is sent
  within 10 s, the charge is inside and alive within 120 s, and the medic never holds a turret post. `off` switches the
  shot gate, the evacuation and the reinforcements off (the control: passes when nobody is sent and no drag starts within 10 s; on run 147 it started after 52 s, with the rounds gone).
  Two traps of the test itself: a bot with its AI off is no bot for the server and gets switched off with no player near
  (it can't be hit or grabbed), so the scenario switches it back on every second; and the guard needs its order before
  its suit, or it puts the suit back in the locker. The last line is `情境 escortdown 結果：…｜通過 N、失敗 M`.
- **radiation** (2.20.1, Neurotrauma; passes on run 140) needs a medical doctor, three other bots and a cabinet away from
  the bed. A fuel rod is put into the cabinet and taken for a source (the harness adds the radiation itself: +2 a second
  within 1.5 m, so no modded item is needed), one bot is put next to it, two get radiation sickness 80 and 60 (one, at 80,
  in a crew of four), the last is sent to the cabinet with the harness's go-to at the priority of ordinary work (40). Every variant passes when: the source is found within 15 s (someone's
  radiation rose within its reach), the bot beside it is out of its reach within 5 s of that (at most 5 s inside
  afterwards), the bot sent to the cabinet spends at most 2 s in its reach, the medic said at least one diagnosis and one
  crew report, and the two patients spend at most 3 s steering, at a turret or welding while off duty. Default (three
  antirad on the medic): both are below 25 by the end and at least one antirad is left. `nomeds` (every item that treats
  radiation sickness is removed from the round): the report named a missing item, the medic stood by and moved less than
  8 m in the last 30 s, and a patient went to light duty. `off` switches the report and the aboard hazards off: the control, which passes when nothing is found,
  diagnosed or reported. The last line is `情境 radiation … 結果：…｜通過 N、失敗 M`. The pure rules are in `cwp:selftest`.
- **ntcare** (2.20.0, Neurotrauma) needs a medical doctor and a bot that isn't one; it clears both bots' afflictions and
  puts the antibiotics or thiamine on the doctor. `infection` (abdominal infection 10) and `sepsis` (20) pass when the
  doctor is at the patient within 60 s, the patient becomes a casualty and is never sent back while unfit, does no turret,
  helm, leak or repair work for more than 3 s, at least one dose is given and none while the last one still works
  (`afantibiotics` above 1 when the count drops), and the condition is lower at the end; `organs` (heart and lungs 92,
  liver and kidneys 100) adds that the left-over report says "移植"; `arrestsuit` (a suit worn, respiratory arrest held by
  hypoxemia 75) only needs the doctor within 30 s and logs how long vanilla's "find safety" ran. Run each with its `off`
  (the vital signs switched off), which is expected to fail. Doses are counted from the doctor's inventory, so another bot
  dosing the patient from its own pocket isn't seen.
- **scanner** (2.20.0) removes the doctor's scanners first. `helmet` forces "a helmet is needed" and puts a scanner (with a
  battery when it takes one) and `ballistichelmet1` next to the doctor; `nohelmet` only the scanner; `empty` puts a
  battery scanner with an empty cell slot in the doctor's bag and a charged cell 4 m away. Each passes when the doctor
  ends with a charged scanner that isn't in its hands (and `helmet`: a helmet on its head; `empty`: the scanner didn't
  count as one at the start). The `[CWP 協作]` lines show whether a crewmate brought the cell (the wait is 90 s, the run 150).
- **breachorder ballast threat / crowd** (2.20.0, the seal guard; from a session where seven bots were sent into a ballast
  tank with a monster in it). `ballast threat`: 3 holes (`holes=N`) into the biggest ballast tank and a hostile
  (`species=crawler`) in its middle that doesn't move (its AI is off, it is kept in the room). Each second the run counts
  the managed bots on their way to weld there and those in the room, against a yardstick worked out from the seal guard's
  own rules on what is true at that moment (with the hostile known: 0 welders, or the room's cap when its clock is under
  `force`; afterwards the cap, 1 for a ballast tank), the same with the guard on or off. It passes when the welders never
  exceed the yardstick for more than 2 s running, no unarmed bot is on its way to weld there (from 3 s after the hostile
  became known) or in the room (from 10 s after), the injury log counts no friendly hit during the run, the guard held the
  room back at least once, and every hole is sealed at the end. The breaches (2 s after they open) and the hostile are
  reported to the crew the way vanilla's report buttons do, so the run doesn't depend on who happens to look into the
  tank; with `unseen` the hostile isn't reported and whoever goes in has to find it (the result says `不確定` when nobody
  does). If it is still alive after 90 s the test removes it, so "sealed afterwards" is
  tested even when nobody aboard is armed (the result says who cleared it). `outside` puts the hostile 2 m outside the
  first hole, where nothing can kill it, and removes it after 60 s: at most one armed welder goes meanwhile, and cover
  must have been asked for (`[CWP 射界] … 請砲手掩護`). `crowd`: 6 small holes (`open=0.3` of the wall's health, 12 % open:
  bigger ones put the room's clock under `force` at once) low in the biggest dry room; passes when
  the welders stay within the room's cap (2 or 3; a welder per breach up to 5 while its clock is under `force`: the
  result gives the range of the yardstick, so check that the plain cap was really exercised) and everything is sealed;
  compare the time with `off`. `off` switches the seal guard off for the run and is expected to fail. The room has to be
  recognised as a ballast tank (`cwp:selftest` lists them; a tank whose pump was never seen running isn't one yet). Not
  comparable with the older `breachorder ballast` (2 holes, no hostile), which only checks the crisis level. The last
  line reads `情境 breachorder … 結果：…｜通過 N、失敗 M`.
- **operate cavity** (2.20.0): the `operate` setup with an abdominal infection of 40; the medic carries the tools, the
  antiseptic sprayer and one bag of saline. Besides the usual checks (alive, nothing left open, no cut without a
  painkiller, the infection below 1) the wash must have appeared (`caviclean`) and at least one bag of saline must be
  gone. Each second's line shows the wash and the saline count; the suture must come only after the infection is gone.
- **Neurotrauma coverage** (2.20.5; `NtCoverageChecks` in `cwp:selftest`, no scenario of its own): the pure rules (an
  item too worn to work, two entries of one item being different cases, what is worth the trip to the bed, the vital
  signs for blood loss, a cut artery, internal bleeding and traumatic shock) run with or without Neurotrauma; with it,
  medical.xml's rows and operations are checked for the thresholds this version set (needle 15 and 5, blood 40, internal
  bleeding 12, stroke 6, burns above 50, and so on). Nothing of it ran in the game. `medrules` now expects the needle for
  a pneumothorax only from an asker with medical 20 (the row is strict since 2.20.5), and the self-test's plan for an
  internal bleeding of 20 is "operate" (the threshold went from 40 to 12).
- **Home's machine upkeep** (2.20.5's own outpost life support, folded into `Refuel` in 2.20.6; `RefuelChecks` in
  `cwp:selftest`, 49 checks; no scenario of its own): the pure rules of `Refuel` (which machines by `<Refuel station
  sub>`, what may go into a machine's fuel slot, when it is due, when it is life-critical, the order: the ethanol never
  ahead of the air, which spare from which place through `HomeScope.MayDraw` and the reserves, which bot by
  `HomeScope.BotScore` and who can get there, too few spares before leaving, the air warning's re-arm), the old
  `<HomePort>` settings (each attribute to its new place, the new elements win, all nine read so none is "unknown") and
  `BuddyAid`'s air rescue (airless, breathable, drag or mask or tell), with or without the DLC. Nothing of it ran in the
  game: the test server has no Home & Harbor campaign. Look for `[CWP 哨站]` (station machines), `[CWP 換燃料]` (the
  sub's, only when its air is at stake by default), `[CWP 設定] <HomePort> 已併入` with a 2.20.5 settings file, and
  the station lines of the readiness list.
- **watch [off]** (2.20.5, needs Neurotrauma; `WatchChecks` in `cwp:selftest`, 30 checks, 26 without Neurotrauma): a bot
  that isn't a medic gets lacerations 12 on both arms. For 40 s nobody may take it as a rescue target (itself included)
  and both cuts must be watched; then the left arm goes to 30 (over the limit of 25) and someone has to take it within
  15 s. `off` switches watching off (the control: its first check is expected to fail). Under 50 % vitality or urgent the
  run is marked not valid. **Every other scenario switches watching off** for the session (`Watch.TestOff`, as with the
  ward round): they check immediate treatment (`medrules` asks on fresh afflictions, `selfcare` counts on light cuts
  being treated, `ntcare`, `radiation`, `operate`, `bed`, `bloodbank`, `passenger`). Not run in the game yet. The last
  line reads `情境 watch … 結果：…｜通過 N、失敗 M`.
- **Treatments that do nothing, other mods' items** (2.20.5; `EfficacyChecks` in `cwp:selftest`, 25 checks, 23 without
  Neurotrauma; no scenario of its own): the verdict on one application (a bandage on bleeding 30, a painkiller judged by
  its state, an antibiotic that only slows an infection, another mod's item that Neurotrauma works back within 2 s, the
  cases that can't be judged), the settle time, the count of two failures at two different times, the overlap that keeps
  two items from being judged, the rank of another mod's item, the kinds of origin; with Neurotrauma also that none of
  its coded items is foreign. **Every scenario switches learning off** (`Efficacy.TestOff`): afflictions set by hand
  would teach that the treatments didn't help. Nothing of it ran in the game: look for `[CWP 醫療] … 沒有降`,
  `… 沒有效果` and the `[CWP 相容] 其他模組的醫療物品` line at round start.
- **Other mods' medical items that declare nothing** (2.20.5; `DerivationChecks` in `cwp:selftest`, 19 checks; no
  scenario of its own): the verdict of `Derivation.Derive` on made-up items written as real ones are (vanilla's bandage
  and antibiotic glue must come back as their own declarations, an opiate dart, a stimulant, a snack on the user, a husk
  symbiosis syringe, a painkiller that is mostly a buff, holy water, a weapon, an item that has to be loaded, effects
  under conditions the code can't tell), the harm boundary, the cap of 100 and the conditionals; in a round also that
  every item used this way is of the derived kind and none is in the kit. Nothing of it ran in the game: look for the
  `[CWP 相容] 自動判讀其他模組的醫療物品` line at round start and run `cwp_meditems` (all items go to `meditems.txt`).
- **The ban list** (2.20.5; `BanChecks` in `cwp:selftest`, 17 checks, 3 more while a `<Ban>` row is in force; no scenario
  of its own): how a `<Ban>` row is read, what it forbids for whom (the bots always, the stores and the containers as the
  row and `<Bans stores loot>` say), that a row whose item doesn't exist is ignored, two rows for one item, a treatment
  list losing banned items, and the medic's salvage taking a banned medicine while every other rule holds; in a round
  also that no banned item is in the medical knowledge, the kit or a count aboard. The list ships empty, so to see more
  add a row in a copy (e.g. `<Pack mod="Vanilla"><Ban item="antibleeding1" /></Pack>`). Nothing of it ran in the game:
  look for `[CWP 禁用]` at round start, after a round ends at an outpost (a store taking items off its shelves), and in
  `cwp_medical`.
- **The watch rotation** (2.20.5; `RotationChecks` in `cwp:selftest`, 24 checks; no scenario of its own): who is next
  on the roster (least watch time for the share, then off watch longest, then nearest), busy bots skipped, a zero share
  only when nobody else can, nobody to take over, when a shift may change (shift stood, at least 60 s, quiet for 60 s,
  retry after 30 s), the better gunner on a contact (by `swapskill`, never back), and whole voyages of one, two, three
  and eight bots and of shares 2/1/1. The pure rules were also run once outside the game against the built DLL (22 of
  22). Not run in the game: look for `[CWP] 值班交接：換班／代班／敵蹤`, `砲塔換班` and the roster in the `砲塔：` line of
  `cwp_status`.
- **Other mods' broken definitions** (2.20.5; `ContentFixChecks` in `cwp:selftest`, 25 checks; no scenario of its own):
  the move rule between `afflictiontypes` and `afflictionidentifiers` on made-up sets (wrong way round both ways, valid
  in both, neither, empty, duplicates, case), the rewrite through vanilla's setters on a real `DamageModifier` (a right
  one is left as it was), the skill alias rule and its parser, and which extinguisher definitions lack vanilla's effect
  on people. The pure rules were also run once outside the game against the built DLL (21 of 21, plus the two real
  extinguisher definitions: vanilla's has the effect, Enhanced Immersion's lacks it). Not run in the game: look for the
  `[CWP 相容]` lines after loading, the last part of `cwp_compat`, and the tooltip of Abyss waifu++'s Combat Engineer.
- **The home scope** (2.20.6; `HomeScopeChecks` in `cwp:selftest`, 27 checks; no scenario of its own): when our own
  station counts (the general tier only while joined to the sub, the life tier also with crew inside and for `linger` s
  after the last one left: 9 s still, 11 s not; never an NPC outpost of another team, never a shuttle of our team), the
  two tiers on plain values and `<Home enabled="false">` (the general tier is then the sub only, the life tier stays),
  which place a sub is (sub, station, away, none), the order between places (life-critical 0 anywhere, the sub's
  ordinary work 1, the station's 2), the station's cap and the sub watch (`stationhands`, `subwatch`, the watch only asked
  of a bot leaving the sub, the recall), when the sub needs every hand, what may raise a crisis where (a station
  room never raises the sub's), the item origin rule, and the turret fix (a hostile inside our docked station is no turret
  target). All pure, with or without the DLC. Nothing of it ran in the game: docked at your own station look for
  `[CWP 哨站] 和自家哨站 … 接上了` and the `家園範圍：` line of `cwp_status`.
- **The ownership boundary** (2.20.6; `OwnershipChecks` in `cwp:selftest`, 20 checks; no scenario of its own): what may
  be stored where by its origin (a station cabinet's item never into a sub locker, a sub tank carried in the station never
  onto a station shelf, a sub item dropped on the station floor stays the sub's when picked up, a station floor item is
  recorded as the station's, a spent sub tank never onto a station refiller, things from away into either place, a
  container away is no business of home), taking across places (normal never; critical only when the consumer has
  nothing usable and above the reserve: 31 of 3 yes, 3 of 3 no; rescue even at the reserve, and a 10 % tank that isn't
  worth using doesn't count as usable), the record when someone takes a thing (hand to pocket doesn't relabel, a tank in a
  carried mask takes the mask's record, nothing recorded and carried is the sub's, from someone's hands the sub's, just
  spawned nothing), salvage (never the station's), the guard (refuses a bot whatever `<Storage>` says, never a player), and
  Home & Harbor's machines by type name. All pure, with or without the DLC; the pure rules also ran once outside the game
  against the built DLL (37 of 37). The lints R5-R7 in `lint_cwp.py` keep every chooser asking the boundary. Nothing of
  it ran in the game: docked at your own station look for `[CWP 收納]` lines whose source and target places differ (there
  should be none), `帶回原處`, and the `物歸原處：` line of `cwp_status`.
- **Knowing and air at home** (2.20.6; `KnowingChecks` in `cwp:selftest`, 14 checks; no scenario of its own): when a
  room's air fails for the people in it or next door (45 % under 50 with people in or next to it yes, nobody around no,
  55 % and exactly 50 % no), the one hostility rule at home (`HostileHere`: the sub's rooms as vanilla says; in our
  station a pet, penned stock or a creature it keeps that bit nobody is no intruder, a pen creature that bit someone in
  the last 30 s, a vent pest and a hostile human are; a human kept in a pen isn't), where intruders go (the sub's board
  the sub; the station's only while it is home, else they are the station's own; away nobody's), who speaks a warning
  about a place (a bot at home there or in a place joined to it first; once undocked not one on the sub; never one in a
  place that isn't home), and that station patients are under the crew's medical rules. All pure, with or without the DLC;
  they also ran once outside the game against the built DLL (23 of 23). The lint R8 in `lint_cwp.py` keeps every
  hostility check going through `HomeScope.HostileHere`. Nothing of it ran in the game: docked at your own station look
  for station rooms in the awareness lines (`哨站…`), `[站]` rows in the incident trace, `居民 X 看到… → 告訴 Y`, no
  boarding alert or `進入戰鬥` from pets or pen creatures, and the `家裡的空氣：` line of `cwp_status`.
- **Damage control at home and the departure recall** (2.20.6; `HomeDamageChecks` in `cwp:selftest`, 22 checks; no
  scenario of its own): the station gate (`HomeScope.StationGate`: ordinary station work waits while the sub has open work
  of the same kind, the sub needs hands, a recall is on, the cap is reached or the sub watch would be broken; life-critical
  work always, but during a recall only for a bot already in the station), who goes first for a job at home
  (`HomeScope.BotScore`: carrying what is needed or standing on the sub first, the same place 30 m closer, a caregiver
  last), a station room's trouble (more than half under water, a breach with water behind it, a fire; never its air) and
  the station's level (rooms with people → life-critical, only empty ones → ordinary), that a station room never feeds
  the sub's crisis, what a bot puts down before walking aboard (`MustLeaveBehind`: the station's things, a worn station
  suit too unless it still needs it on), the recall's states (`Departure.RecallNext`: helm 7 s no, 9 s yes; not in the round's
  first 5 minutes, nor within 60 s of the last one, nor undocked; held at 14 s without a player at the helm, released at
  15 s; undocking ends it, docking again resets it), and who hears which news across the two places (`SubAlert.Heard`).
  All pure, with or without the DLC; they also ran once outside the game against the built DLL (46 of 46). Nothing of it
  ran in the game: docked at your own station, start a fire or a leak in the station with and without people there and
  watch `[CWP 損管] 哨站：…`, `[CWP 哨站] X 先不做哨站的…` and who goes; sit at the sub's helm for 8 s and watch
  `[CWP 哨站] … 要開船了`, the bots putting down station things and walking aboard, and `出航召回結束` 15 s after leaving
  the helm; check the `哨站損管：…｜出航召回：…` line of `cwp_status`.
- **People at home** (2.20.6; `PeopleChecks` in `cwp:selftest`, 21 checks; no scenario of its own): where someone without
  air is taken (`HomeScope.RankBreathable`: the patient's own place 30 m closer, so a room 20 m away on this side beats one
  15 m away across the hatch but not one 5 m away against 40 m; never a room under `breathe` or one a drag gave up on;
  without a station only the distance counts), what a rescue may take (`HomeScope.RescueSource`: only what lies on the side
  of the dock where it is fetched, since vanilla's search never looks past it, so the sub's medicine is out of reach for a
  patient in the station; there the station's own when the crew has none of its own on that side, even from the reserve;
  things from away belong where they lie; a dweller uses the station's), the sub first for work that goes one by one
  (`HomeScope.SubFirst`: the medic's standby bed and the ward round's next visit; the station's only when the sub has
  none), the station gate for first aid (an ordinary station patient waits while the sub has one; down, out of breath or
  critical goes anyway), and how much care our station's dwellers get (`Passengers.Effective`: air by default, nothing
  while the station doesn't count, care only while joined, else air; report, none, the order of the levels) with
  `dwellers` read by a real settings reader (an unknown word is air with one warning). The knowing checks' station
  patients row now expects them on. All pure, with or without the DLC. The lint R11 in `lint_cwp.py` keeps
  `BuddyAid.Fetchable` and `RescueGate.MayTake` going through `HomeScope.RescueSource`, and R3 has no exceptions left.
  Nothing of it ran in the game: docked at your own station, let a crew member get hurt and go down in the station and
  watch who goes (`[CWP 哨站] X 先不做哨站的照顧傷患：…` while the sub has a patient), which side's medicine is used and
  the `（站裡有 …）` notes; let a dweller go down in an airless room and watch the drag (`[CWP 互助]`) and
  `[CWP 乘客] 居民 …`; check the `居民：` part of the `乘客照護` line and `船上有傷患` in the `家園範圍` line of `cwp_status`.
- **Movement, combat and gear at home** (2.20.6; `MovementChecks` in `cwp:selftest`, 18 checks; no scenario of its own):
  our own station is never away for the escort (`Escort.Away`: docked or not, with `outposts="true"` too; another friendly
  outpost, the sub, the water and a wreck as before), which room a bot leaves by (`AIObjectiveLeaveSub.ExitAllowed`: from
  home, the sub and the station joined to it, only a real way out of home, never a hole in a wall or another sub's exit; in
  a wreck or a ruin any room of it, as before), the restock gate (`Loadout.RestockGate`: everything on the own sub; in the
  joined station the station side and a walk aboard for what the sub has; nothing anywhere else), whose suits a bot may put
  on (`HomeScope.MayWear`: the sub's and found ones anywhere at home, the station's only for a bot in the station), where a
  bot in the water swims back to (`AIObjectiveComeAboard.RoomScore`: the sub's way in first when as near, the station's
  when more than 30 m nearer, a way in before any room), whose gear takes whose fresh cell or tank (`Recharge.GearPlace`: the
  station's gear the station's, everything else the crew's), the sub's fabricators before the station's
  (`Fabrication.MachineRank`), and the new station work kind (`保養`). All pure, with or without the DLC. The lint R5 in
  `lint_cwp.py` has no exceptions left (Fabrication asks `Loadout.IsRestockSource`). The pure rules also ran outside the
  game against the built DLL (30 assertions, all passing). Nothing of it ran in the game: docked at your own station, give
  an escort order and walk into the station (no `出門`), leave by the station's airlock (never a breach), let a bot in the
  station lack its gear (`[CWP 哨站] X 在站裡，缺 …：先回船上拿`, and `從哨站回船補給 N 次` in the `物歸原處` line of
  `cwp_status`), flood a station room with someone inside (station suits for the people there, the sub's suits stay for
  the sub), let a bot swim back with the station's hatch nearer, and craft with every sub fabricator busy (the batch in the
  station's, taken out after about 10 s, `[CWP 製造] … 取出`).
- **Review fixes at home** (2.20.6; `HomeReviewChecks` in `cwp:selftest`, 19 checks; no scenario of its own): over the
  station's cap the first to come keep their jobs and only the last puts it down (`StationGate` with the workers counted
  ahead of an incumbent, `StartedBefore`), the sub watch only asked of a bot leaving the sub (`MayStaff`: one in the
  station or already on a station job isn't stopped by it), which open sub repairs hold the station's (`SubWorkHolds`:
  someone on it, or workable and left alone less than 120 s), who is a patient where (`PatientHere`: down or out of breath
  in the station left behind counts on the life tier), which rooms count for the air (`Awareness.AirRoom`: no wet rooms,
  no pens), the station's level dropping only after 10 s (`DamageControl.HeldLevel`), when the carry-back needs a bot the
  sub can spare (`Ownership.CarryBackNeedsSpare`: not for a bot in the station walking a sub thing home or putting away
  what it carries), what spares may be taken from (`Storage.SpareHolder`: never a machine they feed such as the station's
  oxygen dispenser, nor someone's gear), the dwellers' things (`GuardRefuses` lets dwellers store their own; what a
  dweller carries belongs where the dweller is), the reveal to vanilla's loading across the dock (`CrossesHome`), what of a
  station fabricator's output is the crew's (`Fabrication.CrewMade`), where turrets never aim (`Gunnery.Sheltered`: our
  subs and our own docked station only; another outpost as in 2.20.5), and the fire team by the side that can fetch an
  extinguisher (`BotScore`). All pure, with or without the DLC; they also ran once outside the game against the built DLL
  (62 assertions, all passing). Nothing of it ran in the game: put more bots on station work than `stationhands` allows
  and see only the last one stop; let a player choke in a station without masks while the sub has them (a bot from the
  sub's side brings one, no 2-minute wait); undock leaving a player in the station and let them collapse there (air help
  still comes); a vent pest next to a player in the station (no `船上有敵人登艦`); a station fire with bots inside and
  extinguishers there (they go first); a lent sub tank in the station's dispenser (left there); a spent station tank after a
  swap (put away in a station cabinet).
- **The older smoke checks (written in 2.20.7)** (`StorageSmoke`, `GunnerySmoke`, `MedicalSmoke`, `EscortSmoke`, `UpkeepSmoke`,
  `EmptiesSmoke`, `CarrySmoke`, `RodsSmoke`, `RescueSmoke`, at the end of `cwp:selftest` while a round runs; no scenarios
  of their own): unlike the pure checks above they use what is really loaded and present (every item prefab of every
  enabled mod, the sub and our joined station, the crew and everyone else in the round) and ask whether parts that must
  agree do; each failure names the item, device, room or person. Run them at a real sub, best after a trip and with
  someone hurt (some parts skip with a note when nothing applies). None of them has run in a round yet.
  - `StorageSmoke`: every prefab gets a stock kind; the map holds only furniture and the cabinets by a fabricator are the
    workshop's; each refill shelf's wiring agrees with the oxygen the game lets in; every stored or floor item's home is
    furniture with room on its own side of the dock (a crate only with the same item, never a dead shelf for a spent
    tank), a homeless item really has no cabinet that takes it, put-away and gathering agree (no back and forth); one main
    cabinet per kind with stock; a bot outside is never sent to a cabinet.
  - `GunnerySmoke`: every turret's rotation limits; the planner's "can aim" against each turret's own arc at 8 bearings,
    15 and 80 m, still and drifting; the time to the real hull; the watch's sector rule with each turret as the current
    one; the battle-station plan on the real crew from each bearing (nobody outside, no bot on two turrets, nothing
    unusable, the same answer twice, a seated gunner who covers is never moved); no duplicates in the live duty.
  - `MedicalSmoke`: every medical item of every mod is reusable or used up without an error, and a device counted whatever
    its condition is never rationed (with Neurotrauma: defibrillators, AED, AutoPulse, Ambu bag reusable; stasis bag,
    needle, adrenaline, saline used up); every character: a hostile is nobody's patient, whoever needs no item is urgent,
    someone down at home is urgent and in care, a downed dweller's bed is in the station; for urgent patients nothing on
    vanilla's list is held back by the passengers' rationing or the last-dose reserve, and the gate lets the medic through.
  - `EscortSmoke`: every room of every sub is "a site to come home from" exactly where the escort counts as away; every
    site has a way to the sea; every closed sea door of a site is found by the door finder from 1.5 m outside (doors with
    no outside button listed); nothing is both escort kit and loot; no scooter flip within the hold time without a reason;
    no suit held by two bots; the sub has a proper room; live: nobody idle in a site past 2×`siteidle`+2 s, no step-aside
    through a wall, everyone following into a site from the water has someone steering.
  - `UpkeepSmoke`: why each home device is or isn't overhauled, and each worn one someone can do and vanilla's repair (with
    the patch) really takes at a priority of 1 or more; every machine's swap against the re-check at the machine (no walk
    for nothing), the station's spare count against what its machines can take, each room's air warning naming its own
    machine; each station spare under its reserve restocked into a cabinet that takes it, or a reason; every reactor's
    pulled rod against the recycle line read from the recipes (vanilla's rod 10 %).
  - `EmptiesSmoke`: every prefab gets a verdict at 0 % and full, every "recycle" has a recipe a loaded fabricator makes, a
    full item is never an empty; no rod is both recycled and still burnt by the reactor; one bin per place, map furniture,
    not a crate, the only one tagged; "refilling" and "refilled away" never both; every empty at home has a way out or a
    reason, and the way out agrees with storage, the home scope and the fabricators (a shelf that refills, crossing only
    when its own place has none, a batch that contains it and leaves the sub's keep); a suit in a dead locker gets its tank.
  - `CarrySmoke`: which carried containers of every mod tidying opens and which go back whole; per bot: the locked weapon
    is on it with ammo aboard (or melee) and isn't given back, vanilla's re-equip list lets go; with `ledger="on"` every
    carried item has an entry or a kept reason, nothing claimed, given or hauled by an escort is queued to go back, and
    every bag tidying doesn't open holds nothing stray.
  - `RodsSmoke`: every rod prefab's recycle line and which reactors take it; every rod present (cabinets, floors,
    pockets, reactors) in exactly one class, and none the swap or a free slot would burn counted spent; every reactor's
    plan: a second rod only on automatic control that rebalances with a free slot, the choice lasts the lead time with the
    rest and is no new rod while a leftover would do, nothing from someone else's pocket or the station while the sub has
    its own, an overheating reactor keeps enough.
  - `RescueSmoke`: every item of every mod that declares a treatment for an arrest, fibrillation or hypoxemia is a
    life-saver (unless `medical.xml` rules it out or surgery comes first); with Neurotrauma the defibrillator row and
    real, unbanned AED stand-ins; vanilla's "can't treat" text names the patient; every character: whoever needs CPR is
    urgent and passes the gate, nobody in arrest is dragged to surgery, a surgical drag only for someone a bot will
    operate on, a mission's people are never rationed, the medic is kept from the guns only for an urgent patient in care.
- **What ran outside the game** (2.20.0 part 2): the self-test's pure parts for the seal guard, the dispatch and the
  shooters' rule (`SealChecks`, `PlanChecks`), and the wash's planner and step machine on hand-made rows, were compiled
  with the mod's sources against the publicized game assemblies and run in a plain .NET process (65 checks, all passing).
  That harness is not part of the repository. It proves the rules' arithmetic, nothing about what the bots then do.
- **After live run 135** (2.20.0; what follows passed the offline checks only and replaces the older text above where
  they differ):
  - `breachorder` opens its holes without vanilla's wall burst (`blast` keeps it): `spread`'s 14 bursts at once cut a
    bot to 32 % (lacerations 158, no burns, no bleeding) before anything had started, and the safety net stepped in.
    The holes are also no higher than a welder reaches from the floor: in `fire` and `order` one was in the reactor
    room's ceiling (361 px up, 223 px from where the path ends, reach 186), so "sealed" never came. That case is
    `high`'s. `high` now measures its 18 s over the unbroken stretch a welder was near and on the hole (one that left
    for a suit restarted WeldWatch's clock but not the test's), and "no progress on one gap" counts only within twice
    the reach (the walk there was counted). The result line splits the head count at the reactor (running it,
    repairing it, under an order) and says how much of "the reactor before the hull" was a spare hand the dispatch
    itself sent: an ordered repairer and the hand that runs the reactor for it are two by design (`order`), and so is
    a routine repair beside the hand (`meltdown hot near`).
  - `burn`: where the reactor blows, time in the flames is judged up to the blast (after it the hull is open), and the
    door check is skipped (`略過`) when the crew was leaving the blast within 20 s of the verdict. `reactor run` on
    K-01 puts its flames in the ladder room every way to the reactor leads through, so the hand has to cross their
    reach; the log says `穿過去操作` or `不去`. A door shut on the fire and opened again logs who opened it. `link`: a
    door whose button nobody outside gets to without crossing the burning compartment counts as lost like one in the
    flames (`關不了`; on K-01 the oxygen room's floor hatch is pressed from the corridor below, and everything aft of it
    is reached only through that hatch, so with the crew forward "走不到" was true).
  - `blasttrap` has 60 s to the meltdown (K-01's reactor is past saving below 32 s: with 40 s that came at +8 s, before
    the trapped rule's 3 s, or 8 s for the fire team, were up) and holds its bot in its room until its blast escape
    starts (it had walked up into the fire as a fire-fighter). A start only after "past saving" now fails, and is
    inconclusive only when that came within 12 s. The blast line gives the share of the blast that got to the bot
    (run 135: 705 px of 750 with no wall, 6 %: inside by the rule, not hurt by it).

### What these tests can't show

Real players, joining and leaving, lag, and most mod combinations. Hostile outposts, Thalamus and automatic turrets haven't
been tested at all. Say so when you report results.

## Reference values

Version 2.15.0, 1 December 2026, no players connected, full physics, submarine K-01 Nautilus, about 70 mods:

| What | Result |
| --- | --- |
| Loading | 44/44 settings sections, 0 warnings, 67 features without errors, 59 patched methods (2.15.0; 2.18.0 has 53 settings sections and 82 features, `cwp_status`: 模組：82 個，都正常) |
| `selftest` | 35/35 |
| `fire` | With the fire team (3 bots): out in 6 and 7 s, with 2 bots going. In the gun room: 22 s with 5 bots going and 20 s with 3. Why 5 went isn't known yet; 2.14.0 sent at most 2 in five runs, all in other rooms. Without the fire team: 7 and 9 s, with 5 bots. |
| `wounded` | Bot pulls back, the medic treats it, back at work after about 20 s |
| `triage` | The medic treats the one with less time left first. Both survive. |
| `hatch` | 20 of 20 trips completed, 2.4 s on average |
| `mine near` | 6 of 6 minerals cut, brought back and stored |
| `haul` | All 3 items back aboard in three trips (about 110 s). One suit went into the suit locker; there was no room for the other two items, so they were left on the floor. |
| `fight` | Wreck *Kastrull* and beacon *Asumus*: 4 of 4 monsters killed in 26 s each. Wreck *Barsuk*, four runs: 2, 3, 3 and 4 of 4 (with 2.14.0: 4, 3, 3 and 4). |
| `cpu 40`, idle crew | About 7 ms more per second with CWP on (179.6 compared with 172.7 ms/s) |

Each result is from one to four runs, so small differences don't mean much.
