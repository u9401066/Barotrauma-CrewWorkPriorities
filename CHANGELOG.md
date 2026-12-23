# Changelog

All notable changes. Versions before 2.6.0 targeted Barotrauma 1.13; from 2.6.0 on, Barotrauma 1.15 with the LuaCs
plugin. The in-game documentation (`priorities.xml`, Traditional Chinese) has the full notes per version.
[繁體中文](CHANGELOG.zh-TW.md)
Releases before 2.22.9 are in [`docs/history/`](docs/history/README.md), moved there verbatim in 2.22.10.

## The 2.22 line in one page (2.21.3 → 2.22.10)

From 2.21.3 to 2.22.10 CWP moved from many separate helpers to **one work board** that every ship system publishes to.
The board gives each task to one bot as a watched lease, prices it in expected lives (every life weighs the same,
player = bot = passenger), never sends anyone to become a second casualty, and counts players as hands without ever
assigning them. Your orders always win. Since 2.22.9, **switching a feature off means vanilla**: the 2.20.7 paths and
`cwp_board legacy` are gone. 2.22.10 consolidates the line: two new crew behaviours, the departure recall and docked chores (`<BoardFixes dockscope>`).

### What changed, by ship system

| System | What the crew does now | Since |
| --- | --- | --- |
| Damage and pressure | Breach incidents with one owner per breach; damage duties given by the board and done by vanilla's objectives; ballast breaches sealed when the sub sinks too heavy; evacuation before a room turns deadly; flooding compartments' doors closed (never on a player); one owner per door; a recovery checklist after each incident | 2.22.0-2.22.8 |
| Fire | One fire team per room on the board, a hand that isn't shrinking the fire replaced after 20 s, extinguishers put back | 2.22.4, 2.22.8 |
| Power and the reactor | One reactor owner (cooling, start, rods, automatic); a cause for every important device without power; starved lines repaired; batteries charged when there is power to spare | 2.22.3, 2.22.8 |
| Medical | One care plan per casualty; treating and carrying chosen by the board; CPR and life-savers where the patient lies; surgeon and closer granted by the board; an auditable medication order; blood drawn, typed and matched; a deferred treatment done in the next calm | 2.22.6-2.22.9 |
| Combat | The enemy-vessel incident; battle stations and one gunnery plan; no fire with crew in the line; a boarding party covering a player on the enemy sub; armed backup for a player surrounded outside; the sortie ammo top-up | 2.22.2-2.22.8 |
| Outside | Escort orders, the way back, an outside rescue that tries another exit and says why it gives up; salvage of wrecks and ruins the crew entered (off by default) | 2.22.5-2.22.7 |
| Logistics and stock | One stock ledger for the whole voyage; shortages become move, refill, recycle, craft or salvage jobs, else one "buy this" advice; every logistics chore a board job | 2.22.7 |
| Home port and stations | The home watch, station restock and crafting, chat requests, the station cap, spares and fuel | 2.22.2-2.22.8 |
| Navigation and departure | The helm kept by one bot (no needless hand-overs); the autopilot takes a sinking sub up; **the departure recall at any outpost** with a named reason for everyone not back | 2.22.0-2.22.9, **2.22.10** |
| Crew and speech | Bots act on what the crew could know; personalities from vanilla traits; the radio free in calm and limited in a crisis (D7) | 2.22.3-2.22.6 |

### The switches that remain

The full list with defaults, ranges and notes is [docs/generated/SETTINGS.md](docs/generated/SETTINGS.md). At
2.26.0: 320 Feature switches (false = vanilla, or for a later refinement the version before it), 382 values, 18 operations settings
and **48 kept restore switches** on the tab 進階（暫留，2.23 決定）, whose false branch still runs the 2.22.8 behaviour. They were kept
because the owner had not played a round on 2.22.8 or 2.22.9 (D-10.1); 2.23.0, 2.25.2 and 2.26.0 removed none, they are still undecided. Five former restore switches
became Features in 2.22.10 (D-10.2): `<HomeFixes stationadvice endtags widthfold stationpatient>` and
`<CombatFixes armoryammo>`. New in 2.22.10: `<Departure recall="true" recallwait="90">` and `<BoardFixes dockscope="true">`.
New in 2.22.10.1: four Features, `<CareFixes bringacross wearoff roundclock holdround>` (all true).
New in 2.22.10.2: ten Features, `<CareFixes urgentonly cutinarrest makeroom prepurgent propofol surgerycraft clinic>`,
`<StockFixes surgical homelist>` (true) and `<HomeStock append>` (false).
New in 2.23.0: twelve Features, `<HomeFixes household powersense stationdefence cleaning nests stationhands responseorder>`,
`<StockFixes bulkhaul>`, `<Purchase lifesaving fuel>` (true), `<HomeFixes wiring>` and `<Purchase materials>` (false).
New in 2.25.2: 21 Features, `<CombatFixes fightback laneplayers>`, `<Partners medic spotter sonar ammo asks split share>`,
`<Surgery carryplayers>`, `<Teamwork ashore>`, `<Speech perplayer>`, `<StockFixes assign armorykey>`, `<Sites mend offisland>`,
`<SelfRescue routes>`, `<Doorways idlespread>`, `<BoardFixes idlewalk>`, `<HomeFixes outposthands>` (true) and `<Sidearm guards>`
(false); the values `<Sidearm peace heavyfor>`, `<StockFixes seakeep>`, `<Partners gap>`; and `<RuntimeFixes modsettings>`.
New in 2.26.0: the value `<Board livecheck>` and `<RuntimeFixes warmup>`, no Feature.

### The commands that matter

`cwp_board why <bot | task>` (why this bot, the lives gained, the runner-up), `cwp_board check` (the self-checks),
`cwp_config` (your settings file: `get`, `set`, `reset`, `import`, `preset`), the settings window (ESC → CWP Settings),
`cwp_items` (what CWP deconstructed or merged, unknown items), `cwp_compat` (other mods on the same methods, the adapters),
`cwp_log <area> key|detail|off` (how much each console area prints). The full table is in the README.

### Superseded by

| Earlier behaviour | Replaced by |
| --- | --- |
| 2.17.1 base-first damage-control path (P0) | 2.22.4: deleted; damage duties from the board |
| 2.20.7 damage picks P1/P2, `cwp_board legacy` | 2.22.9: deleted; off means vanilla |
| 2.21.0 far fire (`<FarFire>`, the turret range raise) | 2.22.2: removed; vanilla's 35 m AI range |
| 2.21.3 fire-coordination patches on `AIObjectiveCombat` | 2.22.2: removed; one weapon gate on `UseWeapon` remains |
| 2.22.2 always-on speech caps | 2.22.3: the crisis mode (D7: free chatter in calm, caps only in a crisis) |
| 2.22.2 post-battle work (PostBattle) | 2.22.5: the recovery checklist after every breach, fire and enemy-sub fight |
| 2.22.6 each logistics feature's own pick | 2.22.7: board jobs (restore switch `<BoardFixes jobswave2>`, kept to 2.23) |
| 2.22.6 the surgeon's own pick | 2.22.9: the surgeon and the closer granted by the board |
| 2.22.6 keepaboard as a fixed rule | 2.22.9: a grant budget on the board |
| 2.20.6 departure recall (our station only, a direct order to each bot) | 2.22.10: the departure machine, at any outpost, the recall as board jobs |
| 2.22.0-2.22.8 fix switches (97) and `<Board claims>` | 2.22.9: retired, always on |
| 2.21.2 a downed player is never moved | 2.25.2: carried to a bed when there is time and the way is safe (`<Surgery carryplayers>`) |
| 2.21.0 one language for every bot line (`<Speech language>`) | 2.25.2: each player's own language (`<Speech perplayer>`, `!lang`) |
| 2.9.0 everybody carries the best weapon in peace | 2.25.2: a pistol; heavy weapons wait in the armory (`<Sidearm peace>`) |
| Fixed shares of guns and repairs under fire (`<Gunnery repairshare crisisshare>`) | 2.25.2: a forecast splits the hands (`<CombatFixes fightback>`) |
| 2.21.0 the self-check by itself about 60 s into every round | 2.26.0: at the round's end only (`<Board livecheck>`) |

### Removed settings

Retired keys are always on; an old settings file that names one is noted once per start and the value is ignored. Every
key with its own words is in [docs/generated/SETTINGS.md](docs/generated/SETTINGS.md#retired-keys--已退役的設定).

| Section | Retired in | Keys |
| --- | --- | --- |
| `<ActuatorFixes>` | 2.22.9 | damage |
| `<BoardFixes>` | 2.22.9 | lives, layers, risk, paths, events, deadletter, damageboard, jobs, shadowappraise, helmhold, poststakes |
| `<Board>` | 2.22.9 | claims |
| `<CareFixes>` | 2.22.9 | treatbackoff, errandlapse, surgeryroster, lendroster, huskroster, bedrange, dragpath, selfloan, effectcheck, missingwhy, nobedcall, postbattlecare, careplan, explicitstakes, rescueboard, evaccarry, casualtymachine |
| `<CombatFixes>` | 2.22.9 | standaside, gatecache, encounterteam, stayinside, stayholes, muzzlelanes, playerguard, turretlane, lanerescue |
| `<DamageFixes>` | 2.22.9 | realclocks, fireclock, teamleased, openoffers, leakmemory |
| `<GearFixes>` | 2.22.9 | combatgear, rating, firstpick, fairyield |
| `<HandoverFixes>` | 2.22.9 | endcause, budget, worthagain, watchdog, selected, backlogall, backlogspeaker, claimspecs |
| `<HomeFixes>` | 2.22.9 | surplus, stationstock, stationtidy, departure, loop, watch, playerfirst, fabseen |
| `<IncidentFixes>` | 2.22.9 | boarding, extract, turretfirst, breach, fire, waterparty, survey |
| `<KnowingFixes>` | 2.22.9 | catchup, alerttell, parasite, stale |
| `<MachineFixes>` | 2.22.9 | shipmode, botmachine, leasemachine, mirrors |
| `<MindFixes>` | 2.22.9 | statescale, coverclass, noguess, cjkspace |
| `<RuntimeFixes>` | 2.22.9 | slicer |
| `<ShipFixes>` | 2.22.9 | ballastsinking, airneed, playersuit, outsideedge, evacuate, suitdeadline |
| `<StationFixes>` | 2.22.9 | suitlead, gunpost, recall, contentcache, perf, track, sonarhide, stowfire |
| `<Dispatch>` | (own note) | margin |
| `<Speech>` | 2.25.2 | language (not read any more; each player chooses, `!lang`) |

Dropped from the retire table in 2.22.10 (D-10.23): the twelve `<CombatFixes>` keys retired with the 2.21.3 combat
patches in 2.22.2 (meleeassist, assistrange, meleestick, callback, callbackhurt, standoff, standoffrange, backoff, flank,
flanktime, retarget, holdsee) and `<Dispatch enabled>`. An old file that still names one gets the generic
unknown-attribute warning, one line per key per load.

## [2.26.0] - 2026-12-23

The same crew, lighter to run. This version changes how CWP works inside, not what the crew does: the game should stop less, and CWP has
less to do every second. What the crew remembers of a round is kept in a new way, so that a second crew (an enemy's, or the other PvP
team's) can have its own later.

**Tested: never run in game.** What was done instead is under [What was not tested](#what-was-not-tested). Back up your save before the first round.

### What you notice

- **The short freeze about a minute into every round should be gone.** It was CWP checking itself: on 12-22 the game stood still for
  1.4 seconds in the first round and about a quarter of a second in the others. The check now runs when the round ends, where it already
  ran a second time. `cwp_board check` still runs it whenever you like.
- **The first round of an evening should stutter less.** The game compiles each part of a mod the first time it is used, in the middle of
  play. CWP now does that in the background once all mods are loaded, on the server or in single player: while you are still in the lobby, and
  while the round loads. F3 says `[CWP] compiled ahead: … methods, … s` when it is done.
- **Less work all the time.** Counting supplies, finding a place for things, checking the power and looking for spare parts no longer ask the
  same question again and again (what kind of thing this is, what this cabinet takes).
- **A new round starts with new memory.** Until now the old round's was cleared by hand, value by value, and a forgotten one could follow you
  into the next round. One such leftover is fixed with it: a stretcher job of the last round was closed once more in the next.
- **Everything else is meant to be as in 2.25.2:** what the crew does, says and decides. Your settings carry over.

### Two new settings

Best left alone:

- **Automatic self-check** (tab Work board, `<Board livecheck>`): when it runs by itself. `end` (as shipped): when the round ends. `spread`: also from about a minute in, a
  part at a time. `start`: all at once after a minute, as before.
- **Prepare CWP before the round** (tab Comms, `<RuntimeFixes warmup>`): on as shipped. Off: as before. A change counts from the next time
  you enter a lobby or start a game.

### What to check first

1. After loading: no red line `[CWP 相容] red: Crews.…`. One would mean that a feature is off because the game changed.
2. The first minutes of the first round: no freeze at about a minute.
3. The round's end: `[CWP 回合] 自檢：…失敗 0`, which means that the self-check found nothing wrong. `lc_fail=0` in the `[CWP RESULT]` line
   says the same.
4. **A second round on the same evening.** Something odd that shows only there is what we want to hear about: please send the log.
5. Another mod seems to have no effect on the bots? Switch off **Prepare CWP before the round** and enter the lobby again. `cwp_compat` lists
   the small game methods a mod changed so late that CWP may have missed it (the words are Traditional Chinese, the names are not).

### What was not tested

- **Nothing of 2.26.0 has been played.** How much smoother it feels, and whether anything behaves differently, only a round can show.
- That the crew does the same was checked outside the game: the move of its memory by comparing the compiled code method by method
  (15,271 of 15,280 are identical, the other nine were read), the new round's start by filling 3,014 values with nonsense and looking
  which of them a new round still had (only those that are meant to outlive a round), and the faster counts by letting the old and the new
  build answer the same made-up worlds.
- All speed figures were measured outside the game too, on one computer with made-up stores. They say that the work became less, not how many
  milliseconds your round will save.
- Moving the crew's memory costs a little by itself, by estimate about a millisecond per second at most.

### For modders

- A mod that patches the game **while it loads** works as before. One that patches later (at the round's start, by a timer) may find that CWP
  no longer sees its change in very small methods, because .NET has already built them into CWP's own. `cwp_compat` and the report at the first
  round's start name these methods.
- `[CWP RESULT]` keeps its fields and gets more after them: `frame_16`, `frame_lost`, `start_16`, `start_max`, `gc_ms`, `mb_s`, `jit_ms`,
  `patch_avg`, `trace_avg`, `warm`. The log file has a time table, `[CWP 量測]`, every 10 minutes and at the round's end, and a slow frame says
  whether it was CWP's work, compiling or the garbage collector.

### For developers

- The crew's state is no longer in static fields: 3,041 fields of 200 classes were moved into state objects (`Class.CrewState.cs`; after the
  clean-up 225 objects with 3,028 fields) by a tool, `inspect.ps1 crews`, which also compared the result with the old code. A round's start
  makes the round's objects anew instead of about 2,700 hand-written lines that set them back. CWP130, the count of a crew's static fields,
  went from 3,041 to 0 and stays there. Why and how: [2.26-CREWS](docs/design/2.26-CREWS.md).
- Not quite the same as before, on purpose: whether the ship is docked, the outpost, who gives care and the power count start a round at
  their first values instead of the last round's, for up to a second, and a round too short for a self-check no longer reports the failures of
  the round before. An enemy vessel noticed in the round's first second stays known; it used to be forgotten and found again a second later.
- Still as before, for now: three small values that 2.25.2 forgot to clear go on into the next round, because clearing them would change what the
  crew does or says ([which ones](ROADMAP.md#left-for-later-by-2260)).
- Measured outside the game (.NET 8, one computer, 5,500 made-up items in 200 cabinets): the stock count took 5 to 10 ms and takes about 0.1; the look for
  things to gather took 33 to 42 ms in one frame and takes 6 to 13, spread over about ten.
- 17 modules had nothing left to register and went from the module list: `cwp_status` counts 128 on the server instead of 145. What their
  classes do is still there.
- `inspect.ps1 sim` plays simulated evenings, to try other values of the board's numbers: the mod's own code weighs and hands out the work,
  the game around it is a rough stand-in. Its first result: the shipped ones stay. `tools/talk.py` measures how the crew talks in a played
  log.
- Lint R42 counts the places that name the game's one main sub; the count only falls. The self-check of `CrossesHome` went with its rule:
  vanilla never read the list it kept.

## [2.25.2] - 2026-12-23

One release with everything built since 2.23.0: 2.23.1, 2.24.0, 2.25.0 and 2.25.1 were never released on their own. It answers the
first played session of 2.23.0 (12-22), a subscriber's report, and an audit of every way the game can be played.

**Tested: static checks only, never run in game** (the pre-commit hook's selected checks per commit, both builds, three rounds of
review, and the release range gate). Back up your save before the first round.

### The crew fights back while it repairs

- Under fire the crew weighs how fast the ship is being broken against how fast it can mend it, and splits its hands between the guns
  and the leaks (`<CombatFixes fightback>`). The aim: a gun that reaches the attacker stays manned and gets ammunition, also in a
  crisis, unless leaving it is what saves the ship. In the 12-18 fight an enemy submarine fired 366 rounds in its first attack and the
  crew 70, partly because its gunners kept being called away.
- A gunner is no longer called off to look at the noise of the hits. Vital rooms come first, and welding from inside goes on while an
  enemy submarine is near.
- If the ship would be lost first, the crew says which way to pull away. A helm nobody steers may open the range by itself; your own
  course is never changed.

### Your teammates

The crew treats you as one of the team. It asks you, it never assigns you, and it never takes a patient, a post or a tool from you.

- **When you treat someone** (`<Partners medic>`): a bot brings what you lack; you hear what saves the life and when time runs out.
- **When you sit at a gun** (`<Partners spotter ammo sonar>`): you hear what that gun can hit, where and how far, or who has what it
  can't turn to. The bot with the ammunition tells you it is coming, and your empty gun gets a runner of its own.
- **Requests, never orders** (`<Partners asks>`): the pilot is asked for a better position, a free player for work nobody else can take.
  Ignore it, or type `!busy` for ten minutes of peace.
- Only you hear these lines. In a fight they are only about a life or your gun, at most one every 15 seconds; a life doesn't wait.
- `!status` also lists who does what, you included (`<Partners share>`). An escort goes with the player who walks off alone
  (`<Partners split>`).

### Going down and getting help

- When you go down at home, bots give first aid where you lie, then carry you to a bed or operating table, if there is time for the trip
  and the operation and the way is safe (`<Surgery carryplayers>`, on the tab Your call; until now a downed player was never moved).
  With a torn aorta or carotid artery, a cardiac arrest or heavy internal bleeding you are treated where you lie, at once. Bots and
  passengers get the same rule. When no bot can carry you, the nearest free player is asked.
- Someone who goes down in a wreck or ruin with no enemy near is now fetched; before, nobody came. The same in a friendly outpost
  you are docked to (`<Teamwork ashore>`).
- The medic no longer swaps the suture and the surgical kit over and over (1,911 times in about a minute on 12-22). It clears room
  first, or lays its tools beside the patient.
- What an operation that can wait is missing (implants, for example) is made aboard, and finished items are taken straight from the
  fabricator.
- The medic knows when a player does CPR or treats, and closes an operation you walked away from; you are asked first.
- The 120-second round clock is also held while a bot is on its way to fetch you (still at most 300 seconds a round).

### Every player's own language

- The bots' lines, the settings window, F3 and the log follow each player's own game language, or his choice in the first row of the
  settings window ("Language / 語言") or with `!lang`. It applies at once and needs no host rights (`<Speech perplayer>`).
- New: Japanese and Russian, so five languages with English, Traditional Chinese and Simplified Chinese. The 214 crew lines that were
  only in Chinese are translated.
- F3's problem and key lines are in English and Chinese (Japanese and Russian players see English); most detail lines and the output
  of the `cwp_` commands are still Chinese.
- No native speaker has read the Japanese, Russian and Simplified Chinese texts yet: corrections are welcome.
- `<Speech language>` is gone; an old value is dropped with a note.

### Settings in the game's own menu

- The full settings are also in the game's Settings > Mod Settings once you are in a lobby or a round (`<RuntimeFixes modsettings>`).
  In the main menu the same tab shows the 100 most used ones; what you change there is used in your next single-player or hosted game.

### Weapons and storage

- In peace the crew carries pistols. Rifles, shotguns and submachine guns wait loaded in the armory and are fetched when enemies board,
  the station is attacked, someone goes outside with you, a hostile craft closes in, or you order a fight
  (`<Sidearm peace heavyfor guards>`; `peace="best"` is the old way). Launchers, flamers and stunners stay put unless you hand one over. Weapon mods
  need no list: each weapon is judged by its own definition, and `cwp_weapons` shows the result.
- `!cabinet weapons` (or ammo, medicine, tools, diving...) at an open cabinet says what it is for (`<StockFixes assign>`).
- Weapons lying about are put away by someone who can open the armory (`<StockFixes armorykey>`), and you are told which locked cabinet
  most of the crew can't open.

### Getting around

- Many beacon stations and wrecks have waypoint groups that lead nowhere. They are joined for the round where a body can really pass
  (`<Sites mend offisland>`). Swimmers are steered round edges again, and stuck bots are noticed while the ship moves.
- Stretches of your ship that keep catching bots are remembered; `cwp_route` blocks, links and clears them. The ship's file is never
  changed (`<SelfRescue routes>`).
- Idle crew spread over the rooms instead of gathering at the helm (`<Doorways idlespread>`).

### Work and supplies

- A bot that has a job keeps it; the same job no longer changes hands every second. Sweeping goes only to bots that can open a cabinet
  with room.
- Miners put everything away before going out again; without a cutter they first pick what comes off by hand.
- Away from home the crew now really stows scattered supplies and makes what is short; those jobs were never handed out before. At sea
  it leaves 6 of every material (`<StockFixes seakeep>`), except for life-saving stock, welding fuel and fuel rods.
- Idle crew walk further for chores (`<BoardFixes idlewalk>`) and go back aboard from an outpost when work waits
  (`<HomeFixes outposthands>`).
- An air warning is given only when the forecast holds.

### Ways to play

- **Several players:** a player at the helm in port no longer keeps medics from a dying crew member in the station. People who are out
  together share one set of guards and hear news once. Disconnected and idle players don't count as hands. Escorts find their player
  after loading, and the pilot hears who is still outside.
- **PvP and tutorials** are left entirely to the game. In PvP, CWP took both teams for one crew.
- **Single player:** the chat commands work, CWP's clock stands still while the game is paused, and Save & Quit keeps the round's records.
- **Hosted:** leaving in mid-round keeps the report and the learned routes; trips and consumption count only rounds the game saved.
- **Dedicated servers:** players with every permission can change the settings in the window.

### Fixed

- Several self-checks that failed in every round, slow timers piling up on one frame, "swapping" a weapon for itself at round start, a
  finished mining order that came back every round, diving suits counted as used up.

### What to check first

1. In a lobby, ESC shows the CWP Settings button. LuaCs now loads the mod by its `ModConfig.xml`; if the mod doesn't load, delete that
   file and tell us.
2. `cwp_board check` about a minute into the round: no red lines.
3. A fight: `[CWP 攻防] ...`, and at the end of the round how long a gun was manned.
4. `[CWP 路網] ...` in a wreck or beacon station; `[CWP 手術] ...` without "擠掉了".

### Known

- Many seconds and distances behind the new rules are estimates; they are listed in [ARCHITECTURE](docs/ARCHITECTURE.md) (A-25.x).

### For developers

- `Texts/Languages.xml` is the table of languages, a new one is data only ([how](CONTRIBUTING.md#adding-a-language)); the hook's SAID
  check says which lines have no text yet. `ModConfig.xml` must name every folder with code.
- Shared pieces: `Players` and `Party` (`Crew/Identity`), `Speech.Tell` (a line for one player), `Teamwork/Partners`,
  `Domain/Ship/FightRepair`, `Domain/Medical/LifeLine`, `RouteMend` and `RouteBook`, `App/RoundGate` and `App/RoundClose`. New tools:
  `inspect.ps1 weapons`, `texts` and `fight`.

## [2.23.0.1] - 2026-12-23

**Hotfix for everyone who subscribed on Steam.** The Workshop copy of 2.23.0 could not find its own files.

### Fixed

- Steam copies did not load `priorities.xml`, `medical.xml`, the mod integrations or the presets ("Could not read the preset file"),
  so the crew ran without their settings. The mod looked for its folder by the exact name "Crew Work Priorities", but the
  game names a published copy after the Workshop title, which had been made longer. It now also finds itself by its Workshop id.
  Local copies were not affected.

### Known

- About 196 crew lines and the F3 lines are still only in Traditional Chinese. Lines in each player's own language are planned for 2.24.0.

Static checks only, not run in a game.

## [2.23.0] - 2026-12-22

The station is home. The crew runs your Home & Harbor station the way it runs the ship: it knows whether the power is
enough, keeps the rooms clean, burns out nests, moves piles of empties by the crate, stops its chores when the station is
attacked, and tells you once what only you can decide. What costs you something (money, an operation while you are awake,
new wiring) is your choice in the settings window; as shipped those three behave as in 2.22.10.2.

**Tested: static checks only, never run in game** (the pre-commit hook's selected checks per commit, both builds, and
the release range gate).

### What you notice

- **A household list** (`<HomeFixes household>`). `!status` and `cwp_home` list what the ship and the station need: an
  alarm, power, oxygen, fuel, stock, water, dirt, nests, broken devices, empties. Each row says who does it: the crew now,
  queued, or you. The most important one is said once on docking.
- **Station power advice** (`<HomeFixes powersense>`). The crew compares what the generators can give with what the devices
  draw (battery charging apart), also what really gets past a battery in between, and says what is wrong and what to do
  first: fuel, a repair, a wire, and only then what is still missing. With Home & Harbor it names the cheapest
  generators to buy, with price, materials and research. Nothing is bought, wired or switched for you.
- **The station under attack** (`<HomeFixes stationdefence>`). Chores and stock trips stop, also while the enemy is still
  outside; arming, ammunition, medicine and power go on. Everyone who fights boarders fights here, guards the people and
  the reactor in between, and one bot keeps the ship. Against a strong enemy a lone fighter waits a moment for the others,
  never while someone of yours is hurt or you are in there. Only when the crew can't win, and no player is in the station on
  his feet, everyone goes back aboard, the fighters last, and the downed are brought along. The ship never undocks by itself.
- **Bots keep the station clean** (`<HomeFixes cleaning>`). Rooms dirty enough for a nest to grow in their vents are
  cleaned, the dirtiest first, with a sprayer and spare ethanol. The generators' and the medic's share stays, your paint
  stays on, and the sprayer goes back. With no sprayer, one goes on the stock list to craft or buy.
- **Vent nests are burned out** (`<HomeFixes nests>`). One bot burns a nest the crew has seen, with a welding tool if there
  is one (it starts no fires), while an armed crewmate covers with an extinguisher. They hold fire while a person or a tank
  is in the way.
- **Large piles of empties go by crate** (`<StockFixes bulkhaul bulkmin>`). Six or more pieces with the same way out are
  gathered in an empty crate, carried in one go and unloaded; the crate goes back. The same for what you put in the decon
  bin or marked for deconstruction. The deconstructor works a load off by itself. Called away, the bot puts the crate down
  in a dry room and whoever is free carries on.
- **Idle residents help** (`<HomeFixes stationhands>`) with hauling empties and cleaning, after everything they have to do
  themselves, never at an alarm. They never touch the ship, your things, medicine or weapons;
  for cleaning they may use ethanol the station has to spare.
- **"Your call", a new settings tab:**
  - Buying what is missing (`<Purchase mode="ask">`, off): docked at a store, the crew lists what it can't get at home and
    the total. `!buy` buys exactly that list, `!skip` doesn't; only the word typed alone counts, by someone who was
    sent the list. The wallet of whoever types `!buy` pays first, the crew bank the rest; the goods are in the cargo
    hold when the next round starts. There is a limit per docking and an amount to keep, and a changed list or price
    is asked again.
  - Consent to surgery (`<Consent mode="ask|critical">`): a conscious player is asked before each operation; only his
    own `!operate`, typed alone, starts it, `!refuse` doesn't; paralysed but awake he is asked too. As shipped
    (`lie`), being by the bed is consent, as before.
  - Wiring help (`<HomeFixes wiring>`, off): a new device in your station without any wire gets one to the nearest junction
    box, on `!wire` or by itself after a minute. Existing wiring is never touched; an overload, too little skill, batteries
    and reactors are refused with the reason.
- **A check of the order of answers at home** (`<HomeFixes responseorder>`, read only): a red F3 line when more urgent work
  waits over 30 seconds while someone free for it does something less urgent that the board itself rates lower.

### Fixed

- At home, a bot given a chore such as refuelling the station's generator no longer goes tidying instead until its time
  runs out (the 12-21 round). An empty generator that leaves important devices without power is refuelled before other
  chores, and a bot held up elsewhere hands the job on after 30 seconds.
- A power shortage at the station says what to do instead of only "not fed by a reactor". Fuel generators are no longer
  treated as batteries to charge.
- A monster that swam into your station counted as an enemy only after it had bitten someone; residents now tell the crew
  about intruders; bots left in an undocked station fight the intruders they know of; station carries under way stop when
  the ship needs every hand.
- The ammo keeper no longer scraps the last empty crate.

### What to watch in F3

- `[CWP 母港] 家務清單：…`, `[CWP 電力] 哨站用電：…`, `[CWP 守站] …`, `[CWP 清潔] …`, `[CWP 蟲巢] …`,
  `[CWP 回收] 大批搬運：…`, `[CWP 採購] …`, `[CWP 接線] …`.
- At the end of a round: `station_alerts`, `alert_to_armed_s` (a maximum; -1: none), `dwellers_lost`, `crew_lost_station`,
  `order_inversions` (should be 0), `bulk_hauls`, `bulk_pieces`, `bulk_s`, `bulk_single_s`.

### Known issues and approximations

- No automatic buying: on a server the game always charges a player's own wallet first, so an unattended purchase would
  spend one player's money unasked.
- The station's own guns stay with its residents (vanilla's station commander).
- How clients see a wire the crew connected, bots cleaning high vents, a bot climbing with a crate, and the withdrawal
  under fire have not been seen in a round.
- Outside home, vanilla's tidying can still take a bot off a refuelling job.

### Docs and images

- A thirteenth diagram, "The station is home", and the medical ones brought up to date (one supply rule, urgent surgery only
  on the dying); the gallery cards remade for 2.23.0.

### For developers

- Shared pieces: `Logistics/HomeLoop/Household` (rows, `HouseWeight`), `StationPower` over `Domain/Home/PowerBook` (also the
  wiring help's overload check, `Capacity`), `Crew/Situation/StationAlarm`, `Combat/StationDefence` with
  `Domain/Machines/StationDefenceMachine`, `Domain/Home/HomeResponse` and invariant I13, `Logistics/Cleaning`,
  `Logistics/BulkHaul`, `Logistics/HomeLoop/StationHands`, `Logistics/Purchase`, `Logistics/PowerWiring`. `ErrandSource` has its
  own file. `Cond.Peace` is false while the station alarm is on. Design: `docs/design/2.23-STATION.md`.

## [2.22.10.2] - 2026-12-22

The life-critical medic. The 12-21 round showed a medic who knew what to do but could not get the tools: the needles
were on the docked sub, the kit was being moved by an assistant, and the operation waited for a non-urgent rib fix.
2.22.10.2 gives medical work **one supply rule** (what may be taken, from where, and why not, judged once and fetched
as that very item), reads Neurotrauma's own data instead of a second copy, lets assistants fetch and stage the table
while the medic operates, puts surgical consumables in the stock ledger, and has the medic advise the outpost clinic.
The owner named this version 2.22.10.2 and asked for new behaviour in it (a recorded Constitution Art. 11 deviation,
as for 2.22.10.1). Every new behaviour is a Feature switch, on by default; off is 2.22.10.1. **Players are counted
but never assigned. Your orders always win. Bots never spend your money.**

**Tested: static checks only, never run in game** (the pre-commit hook's selected checks per commit, both builds, and
the release range gate).

### What you notice
- **A dying patient gets only the life-saving operation** (`<CareFixes urgentonly>`). When the patient is down or on
  a death clock, the non-urgent operations (a bone fixation, the skull) are left for later, also on the same limb, and
  the sutures needed follow the limbs that are left.
- **The operation goes on in an arrest while someone does CPR** (`<CareFixes cutinarrest>`). In a cardiac or
  respiratory arrest, an urgent in-place operation whose plan drains the presumed cause (a tamponade or pneumothorax
  strong enough to count; an approximation) proceeds only while someone other than the surgeon (a bot or a player) does
  CPR, or an AutoPulse runs. A needle at hand is put in before the incision (Neurotrauma forbids it once the torso is
  open); a needle that can't be fetched within 20 seconds is skipped and the operation goes on. The surgeon says "keep
  up the CPR" (a breathing line in a respiratory arrest). Once the cut is made, only a cardiac arrest stops it: a
  respiratory arrest that begins mid-operation does not (as in 2.22.10.1; left for 2.23).
- **The surgeon makes room before taking a tool** (`<CareFixes makeroom>`): the kit first, then one unplanned item
  stowed, a drop only as the last resort (never weapons, diving gear or anyone else's item); a tool that pushed out
  another planned one switches strategy at once.
- **The surgeon fetches the item that was judged.** Everything missing is said once; the kit comes first when several
  of its tools are missing; the item picked is claimed for the operation, so no runner, resupply or table prep takes it
  meanwhile. When another errand holds the only copy, the surgeon waits for it (up to the fetch limit) instead of
  cancelling, also when it carries one already or a crewmate holds another; only for a copy it could take once the
  errand lets go (not one on the other side of the dock or the station's), else it stops at once with that reason. With only one copy aboard, an abandoned
  fetch tries that copy again (three times) instead of stopping the operation. Re-picks are counted per item, not over
  the whole operation. A closer who takes over an open incision fetches with its own access and the life rule (it can
  use the other side of the dock).
- **Assistants fetch, the medic operates.** A medic who is treating, operating or wanted by a patient is sent on an
  errand only when nobody else can go; an assistant's walk counts half on the board too. A hand-over to a recipient with
  full pockets goes into a cabinet in the recipient's room (any open storage there), else at their feet, set aside from
  the floor sweep. The floor sweep never collects a surgery tool in use.
- **A carried patient reaches the table.** A stretcher for a patient on a clock goes above vanilla's rescue and drags
  to a ventilated table in the room; a medic's arrival ends it only when the medic has something to treat with, or at
  once when the patient needs CPR (CPR needs no item, and vanilla's medic waits while someone else holds the patient).
  A carry that ends without moving the patient says "沒拖到", never "完成".
- **The operating table is staged** (`prep`, and `<CareFixes prepurgent>` while a life waits). The table's slots
  (analgesic tank, dialyzer or toxfilter) come from its own definition, the kit, sutures, drainage and needle are put in
  the table room's cabinet, and the item comes through the supply rule (the hand the job goes to is chosen first). Prep
  never moves the kit, needle or suture a surgeon is fetching. With `prepsafe` off, the 2.22.6 rule (any free item at
  home, nearest first) runs as before.
- **Neurotrauma's data is the source.** Kit tools come from Neurotrauma's button table, the surgery tools from its
  `surgerytool` tag, a treatment's skill from the item's own hint (gelipack now needs medical 40, as Neurotrauma says;
  CWP keeps only its stricter values). Mod surgical kits work the way Neurotrauma sees them. A declaration that matches no
  loaded affliction (Enhanced Armaments' kits) is read from the item's effects. Transplant and amputation are named as
  "bots don't do it".
- **Propofol when there is no opiate** (`<CareFixes propofol>`). It lowers breathing and blood pressure and can cause
  fibrillation; an opiate is still preferred.
- **Surgical consumables in the stock ledger** (`<StockFixes surgical>`): sutures (one fabricator batch, 16), one
  analgesic tank and one dialyzer or toxfilter per operating table, two of each urgent operation's consumable; implants
  are reported only. The ledger never moves a suture or drainage a running operation keeps in its room: a move already
  under way stops before the pickup, and a row whose only loose units are kept says so instead of advising a craft or a
  purchase.
  `<HomeStock append="true">` adds your own `<Target>` rows to the defaults instead of replacing them
  (default false: as before).
- **Crafting for an operation** (`<CareFixes surgerycraft>`): an item a life operation lacks (too few usable on both
  sides, e.g. one suture for two limbs) goes to crisis crafting. An item on the other side of the dock is brought over
  instead. A copy the surgeon may not open counts as missing, but not while another caregiver who can operate has it.
- **Home shopping list** (`<StockFixes homelist>`): docked at your station, once per docking, what home can't make up
  and you should buy at the next port (with prices when home has stores).
- **Outpost clinic advice** (`<CareFixes clinic>`): docked at an outpost with a clinic, the medic says once per patient
  per docking what the clinic can treat that can't be treated aboard, or would take a long operation, and about what it
  costs (the game's own price). Once you queue it at the clinic, the bots don't start that non-urgent operation.
- **Single, explicit reasons.** A supply refusal names one reason: 另一側, 上鎖, 站方, 危險源旁, 已有人去拿, and now
  船上沒有 when there is no copy at all (it said 走不到); 船上沒有別的 when the only one is in the surgeon's own pocket.
- **The station-care reminder** is said again only when the reason changes in kind, not when a number in it moves.

### Switches
New Features (all true; false = 2.22.10.1): `<CareFixes urgentonly cutinarrest makeroom prepurgent propofol
surgerycraft clinic>`, `<StockFixes surgical homelist>`; new value-like Feature `<HomeStock append>` (false). Feature
switches now 287 (+10), values 373, operations 16, kept restore switches 48. `<CareFixes pressure>` (lower high blood
pressure) was planned but is not built and has no switch: Neurotrauma's blood pressure is a buff no treatment row can
target. 2.23.

### What to watch in F3
- `[CWP 手術] X 拿掉不急的術式：…（…，只做救命的：…；<CareFixes urgentonly>）`
- `[CWP 手術] M 替 P 心跳停止中開刀（C 在做 CPR）：…；推定原因 …（近似）`, `… 開刀前先替 P 插 …`, `… 不先插針，直接替 P 開刀`
- `[CWP 手術] M 拿 X 時把要用的 Y 擠掉了 → 之後先騰位置…` (should stay at one per operation)
- `[CWP 手術] M 去拿 X #id（…）`, `要的 X 已有人去拿，先等（最多 n 秒，不取消手術）`, `拿不到 X（船上沒有）`
- `[CWP 手術台] B：…（item #id 從 …）`, `完成`; `第 n 格（…）是空的，船上沒有可用的（交給庫存帳的手術耗材列補）` every 10 min
  only when the item is really missing
- `[CWP 協作] 傷患後送：… 交給 M 就地做 CPR`; `[CWP 協作] 醫療補給：A → B（醫療用品 X #id）完成`
- `[CWP 醫藥] 手術缺 X（P；船上兩側能用的不夠），交給危機做藥`; `[CWP 醫藥] 診所：P：…；這裡的診所治得好，合計約 n 馬克`
- `[CWP 採購] 家裡補不到，下一個港口要買：…`; the 庫存 line's `手術耗材列：…`
- `cwp_board check`: new groups 物資 and NT 契約; 手術 adds the table prep check.

### Known issues and approximations
- A-10.12: the arrest's cause is presumed from a needle-held sign above its serious threshold; it is not a diagnosis.
- A-10.13, A-10.14: a busy medic's runner cost is a fixed wait (30 s caring, 60 s holding an operation), not the
  patient's own clock.
- A player's CPR counts as cover for an operation in an arrest; if the player stops, the operation stops after 1.5 s.
- Left for 2.23: the full MedFetch board job; placing patients on the table for dialysis, toxfilter or anaesthetic gas;
  the stasis bag; transplant and amputation by bots; loading antiseptic spray; the supply rule for non-medical callers,
  a SupplyNeed enum and a global CheckItem postfix; operation rows generated from Neurotrauma's tables and its ids in
  one adapter; Hardmode aortic rupture; auto-buy; the blood pressure rule; a propofol guard for low blood pressure or
  oxygen; `RescueGate.Reachable` and `BuddyAid.FetchFilter` onto the supply source; storage reshelving and tidy
  respecting kept surgery items; a hand-over walking to a cabinet out of reach; stopping a running operation on a
  respiratory arrest nobody covers (CWP sends CPR for one only when the oxygen is low).

### Docs and images

- Docs: twelve rendered diagrams of the code (the work board and a lease's life, the layers and the entry points,
  medical care and surgery, the ship's and the crew's state machines, combat, compatibility, home port, logistics) from
  `docs/diagrams/*.mmd`, with 1920x1080 Workshop gallery cards whose text is at least 12 px; shown in the README pair,
  the ARCHITECTURE pair and the Workshop description (each a link to its full-size PNG), with the upload order in
  `workshop/README.md`. The hook's `DIAGRAMS` check also catches a changed theme or diagram tool.

### For developers
- `Domain/Supply/SupplyRules` (pure gate order and words, `SupplyMiss.NoneAboard` appended) under
  `Logistics/Supply/SupplySource` (Judge, Pick, Count, Has, Explain, Fetch, Claim); lint ratchet R40 (supply decisions
  outside the supply rule; baseline 73). `SupplyAsk.Table` for table prep.
- Surgery: `op.Ask` carries `SurgeryJobs.OperateKey`; `FetchStart` claims, `ReleasePick` unclaims; `FetchWaits`,
  `NeedleFailed`, `CloseGranted` rebuilds the closer's ask. `Surgery.ClinicQueued` reads `OutpostClinic.Queued`.
- REFERENCES R153-R158, R160-R170. Review fixes: decisionLog G46.

## [2.22.10.1] - 2026-12-21

Hotfix from the 12-21 round (2.22.10, Neurotrauma, docked at your station): you sat in the station with a chest needle
holding a cardiac tamponade at 7. Nobody renewed it, because the five needles were on the docked sub and vanilla's item
search never crosses the dock; the surgery call only named your broken ribs; and once you collapsed, vanilla ended the
round 120 seconds later while CWP still said "about 3 minutes until death". Four new switches on `<CareFixes>`, all on
by default; off is 2.22.10 (or vanilla). **Players are counted but never assigned. Your orders always win.**

**Tested: static checks only** (both builds, lint, settings labels, texts, generated docs, the pre-commit hook in range
mode). Not run in a game.

### What you notice
- **Life-savers come over the dock** (`<CareFixes bringacross>`). When the patient's life is at stake (or the item saves
  it now) and the remedy lies only on the other side of the dock, the board sends a runner to fetch that very item and
  hand it to the medic, also during CPR. It is the best remedy (the needle, not a nearer painkiller), the very item the
  medic chose, asked for even while something minor such as a bandage is at hand, and only for a medic that may really go
  to you (not one kept back by the station's cap, the reactor leash or another bot's first-aid task). When the board finds
  no runner within 3 seconds, the medic fetches that item itself; while the errand is on, vanilla's medic giving up on
  the item it can't find on its side no longer benches it for a minute, and switching the Help job off lets a run already
  under way finish. When another bot takes over your first-aid task, the errand goes to that bot; switching bringacross
  off mid-round ends the errand the same way (a run under way finishes, nobody new is sent). During CPR, when nobody can
  run it or the call goes unanswered, the medic fetches that very item over the dock itself, as on its own side (it used
  to keep up CPR with nothing coming); if that fails it goes on with CPR and crafting counts the remedy as missing (the
  failure is now noted the moment it happens, so the medic no longer starts the same fetch again every frame). When
  the patient of an errand collapses into CPR, the medic no longer stops CPR at once to fetch a second copy while the
  runner still brings the first: the CPR wait starts when CPR does, and it now counts the runner's trip (it was 20
  seconds whatever the distance, so the medic still went for a second copy over the dock). An
  errand also ends when the station undocks or the CPR runner switch goes off. A surgeon fetches
  tools, sutures and a kit from the other side the same way. Life-saving crafting now counts a remedy as missing when
  every copy is locked, banned, or across the dock where no errand can bring it (also once the medic's own fetch failed),
  and for a wearing-off needle it counts from the renewal threshold, not only once the sign is critical (it now also
  reaches the crafting, so the needle is made before the old one runs out, not after the sign turned critical). A copy
  next to a known source of harm (a radiation emitter) is brought over for a life-critical patient as a last resort, as
  on the same side; for anyone else nobody takes it and crafting makes one (before, nobody fetched it and nothing was
  made). Nothing is brought over the dock for a patient lying in a connected sub that is neither ours nor our station. Ownership
  is unchanged: the sub's stock is the crew's anywhere; the station's only when the crew has nothing usable on either side.
  The side rule itself stays: vanilla's search by name really skips a docked outpost (VANILLA-NOTES, Ref R151).
- **A wearing-off needle is life work** (`<CareFixes wearoff>`). The needle's hold gets a clock (what is left of it at
  0.15 a second, then the sign's growth to critical at about 0.5 a second). Once the needle may be renewed (about 200
  seconds before it wears off) or after it wore off, renewing it is a Life task with that clock, and the station's cap,
  watch and departure recall and the reactor leash no longer keep the medic from it, as for a critical patient. The renewal rows (`needlerenew`) now put the needle in again about 200 seconds before it
  wears off, not 100. A sign the needle holds counts for surgery even below the scanner's threshold; the most urgent
  operation is named first (the tamponade's drain before the ribs). The call to you adds the deadline ("the needle wears
  off in about N seconds, then the tamponade gets worse fast") and comes more often as it nears: every 5 minutes, 2
  minutes, 45 seconds (as an alert), then every 30 seconds once it is gone. Once the needle may be renewed, when no
  operation can be offered (no bed, nobody can operate now, a fight, away from home), the nearest caregiver still tells
  you the deadline and to renew the needle (not while you are under fire); the deadline goes out once per interval,
  whichever line carries it. A deadline over 90 seconds is said in minutes. A held pneumothorax counts only from 15,
  where the needle may be given for it (from 5 you were told to renew a needle nobody could give). A more urgent bed
  need or operation is still named first, with the deadline said on its own. The renewal is now taken on while you
  still look fine: under the needle a tamponade sits at about 7 and a pneumothorax at 15-20, below what vanilla's first
  aid treats, so at full vitality no bot came (nor fetched a needle over the dock) until the needle was gone. A sign the
  needle holds right at its renewal strength (a tamponade at 5, a pneumothorax at 15) no longer switches the renewal on
  and off every second, so the call and the deadline stop alternating between two needs. Under the needle Neurotrauma
  swings the sign by 2 every few seconds (a tamponade 4.3/6.3); the renewal is now offered on the low step too (from 2
  below its row's start while the needle is in; a first needle still from 5 and 15), a medic who carries the needle no
  longer gives up or calls you healed on that step, and the operation still includes the tamponade's drain the call
  promised (it could start for the ribs alone and open the torso, which blocks the needle). Once the needle is gone the
  reminder is one sentence ("the needle has worn off and the tamponade is rising; it needs a new one now"). That lower
  start is for the needle only, with `needlerenew` and `wearoff` both on: saline and Ringer's at blood loss 28-29, or
  morphine and opium at traumatic shock 28-29, are no longer given (their rows start at 30, as before). The renewal
  now really happens while the old needle is in: Neurotrauma's needle scores itself -100 per point of the old needle
  (to keep bots from overusing it), about -3000 at the renewal point (needlec 30) and -2500 at 25, so no bot ever
  gave, fetched or carried a new one until the old one was out, the same moment as in 2.22.10. With `needlerenew` and
  `wearoff` on, a renewal that may be given now no longer counts that penalty (above the renewal point it still does).
- **The round clock** (`<CareFixes roundclock>`). When every player is down, vanilla ends the round after 120 seconds
  (out cold counts, not only dead). A downed player's first aid, fetch and carry tasks now use that clock as life work,
  and the triage line says "the round ends in about N (all players down)" (with CWP's own death forecast, not credited to
  Neurotrauma).
- **The round is held while you are being saved** (`<CareFixes holdround>`, needs roundclock and triage). While a bot
  of ours holds your first-aid or fetch task, does CPR on you or operates, and you are not forecast to die within 10
  seconds (a bot doing CPR on you counts as a rescue whatever the forecast says), the round clock stays at 45 seconds
  left, at most 300 seconds a round. The chat says when the hold starts (once each time you go down) and when it ends
  (you died, the time is used up, the switch is off; "nobody is treating you" and "you can't be saved" only once 30
  seconds passed without the hold starting again, with the time left then), not when you get up, leave or vanilla's
  clock stops; the round then ends about 45 seconds later.
  After an end the hold waits 30 seconds before it may start again. Ending the round yourself still works at once.
  With two players or more, no end line goes out while another player's hold runs, and a death's line also waits 30
  seconds while someone else is down; it says "at most about N seconds" (a respawn may stop the clock). Once an end
  was said, a new hold says its start again. Switching CWP off ends a hold too. If you die while an end line is held
  back, the chat now says the round ends (you died) instead of nothing; after vanilla's clock stopped or you left, a
  new hold says its start again; a hold no longer starts with less than a second of its budget left. An end line now
  re-arms every player's start, not only the one it named (with two players down, the other's hold could restart in
  silence after the chat said the round ends), and getting up counts only after 30 seconds up: a player whose
  vitality goes back and forth across 0 during treatment no longer gets the start line at every fall. The end side
  waits out the same bounce: getting up, or vanilla's clock stopping because you did, drops a waiting end line only
  after 30 seconds, and if you fall again and nobody holds the round for 30 seconds the chat says it ends (before, the
  chat could stop at "the round won't end yet" and the round ended 120 seconds later without a word). With two
  players or more, a held player who leaves the game while the others are down now gets an end line ("the patient left
  the game"; before, the round ended about 45 seconds later after "the round will not end yet"), and another player
  going back and forth across 0 no longer repeats the hold's start line every 30 seconds (it is said again at once only
  where vanilla repeats its own "the crew is dead" line, when nobody can respawn). A waiting end line whose player
  dies or leaves meanwhile keeps the time it already waited (it started its 30 seconds again and could come after the
  round had ended), and a player who comes back into the game while still down is told the real reason, not "the
  patient left the game".

### What to watch in F3
- `[CWP 急救] <medic>：<patient> 要的 <item> 只在碼頭另一側（…）→ 請人送過來`, then `[CWP 急救] <runner> 從碼頭另一側拿 …`.
  A refusal line now says `在碼頭另一側，正在送過來` for the item the runner is bringing, and the runner's line is
  `[CWP 協作] 醫療補給：<runner> 替 <patient> 從碼頭另一側拿 …`.
- `[CWP 病床] <player>：…的暫時處置約 N 秒後失效，已提醒要換（沒有一起說開刀）` when the deadline is said without the surgery call (only once
  the needle may be renewed).
- `[CWP 給藥] 提醒：… 胸針快沒了 …` adds `約 N 秒後<sign>危急`.
- `[CWP 急救] <medic>：沒人能從碼頭另一側送 <item>，自己去拿（…）` when no runner took the errand, and
  `… 自己去碼頭另一側拿 <item> 沒拿到 … → 工作板再找人` when that fetch failed. During CPR:
  `[CWP 急救] <medic>：<patient> CPR 中，<item> 只在碼頭另一側，沒人能送 → 自己去拿（…）`, and `… 沒拿到 … → 先 CPR`.
- `[CWP 病床] <player>：…的暫時處置已失效（N，約 N 秒後危急），已提醒要換（沒有一起說開刀）` once the needle is out.
- `[CWP 急救] 回合鐘：<player> 全員倒下，<bot> 正在救 → 回合先不結束` and `… 不再延長（<why>；共延長 N 秒；原版剩 N 秒）`;
  a held-back chat line is logged as `… 30 秒內沒再延長 → 聊天室說回合要結束`, or `… 過世了（原本等著說「…」）→ 聊天室說回合要結束`.

### For developers
- `HomeScope.RescueAcross` (pure, selftest); `RescueGate.NearestAcross`, `ReachableOrAcross(Count)`, `HardGatedOnly`;
  `Resuscitation.AskAcross` (a Help task without the CPR call); `AIObjectiveOperate` fetches one item across.
- `Triage.Lapse.cs` (`LapseOf`, `LapseSeconds` selftest, `Deadline`), `MedicalKnowledge.Known`, `OpOrder`;
  `Triage.Round.cs` (`RoundLeft`, `HoldRound`, server only). REFERENCES R151, R152; VANILLA-NOTES corrected (down counts;
  a client in free cam stops the clock).
- Review fixes: `FirstAidRules.MayGo` (the first-aid check's rules after the rescue gate, also asked by the errand);
  `RescueGate.NearestAcross` takes the ids in order; `Teamwork.RequestLifeSaver` takes the gate's chosen item first;
  `Triage.WearingOff` follows `Triage.RenewBelow` (the needlerenew threshold; `LapseLife` removed); `HoldRound` runs on its
  own cadence before the `<Triage>` switch, with the end reasons `up`, `gone`, `stopped`.
- Review round 2: the Help grant passes the chosen item and the runner rule sorts best first only with bringacross on
  (D1); `Resuscitation.Across.cs` (split from Runner.cs: `AskAcross`, `AcrossErrand`, `AcrossStuck`, the rescuer's own
  fetch `OwnFetch`/`SettleOwn`); `RescueGate.AbandonPostfix` skips the pause for an across errand; the crisis-craft
  `lifeCase` adds `Triage.WearingOff`; `Triage.Round.cs` holds back restartable end lines (`holdEndPending`).
- Review round 3: `FirstAidRules.LifeWork` (`LifeCritical` or `Triage.WearingOff`) for `MayGo`'s station gate and
  tether, the Treat bar's station gate and Neurotrauma's tether; `AskAcross` hands the record to the Treat lease holder
  or when the first rescuer may no longer go; `RunnerTick` and `OwnFetch` honour bringacross off; `Surgery.Renew` waits
  for `WearingOff` and shares `LapseKey` with the bed call; `Triage.OtherDown`, pending end lines dropped while any hold
  runs; `HoldRound` runs before CWP's master switch.
- Review round 4: `CprFetch.OwnAcross` and `Resuscitation.CprOwnFetch` (the rescue's own get-item of the item across
  the dock; `Fetch.Far`, `Fetch.OwnRescue`), `CprAcrossStuck` for `HardGatedOnly`; `RunnerTick` and `OwnFetch` end an
  across errand when the station undocks or the runner is off; `Triage.RenewFrom` (the needle's lowest Treat `from`);
  `Surgery.Players` keeps a more urgent `NeedOf` need (`OpOrder`) and joins the deadline without a CJK space; the
  operation-start line counts with `ReachableOrAcross`; `SayPendingEnds` turns a pending end into the death's;
  `Triage.HoldLeast`.
- Review round 5: `CprOwnFetch`'s get-item records `OwnFailed` on abandon and settles an ended run through
  `SettleOwn`; `RescueTargetRules` takes a `Triage.WearingOff` patient as a target after vanilla's own refusals
  (`RescueDonePrefix` keeps the rescue, `Patients.Bar` prices it Life); `Triage.LapseOf` latches each counted sign
  (`Triage.Counted`, 2 below `RenewFrom`, dropped on renewal or critical; selftest), `Lapse.From`, and
  `MedicalKnowledge.Operated`/`OpOrder` take an `atLeast` strength; medrules checks the renewal target. VANILLA-NOTES
  R152 lists vanilla's round-end branches in order (Permadeath, AutoRestart, no respawn, campaign).
- Review round 6: `DecideFetch` restarts an errand record's CPR clock (`Since`, `RunnerTrip`, `OwnFailed`, `Told`);
  `MedicalKnowledge.FromOn` lowers a renewal row's `from` by `RenewSwing` (2) while its marker is in (`Enough`,
  `Early`, `EarliestFrom`; `Triage.LapseHysteresis` is the same constant; medrules checks tamponade 4.3);
  `RescueDonePrefix` keeps a rescue that carries a saver for the wearing-off sign, `RescueGate.Retry` takes back a
  `WearingOff` patient; `Surgery.Findings` reports a latched sign at `Triage.HeldFrom`; `Triage.HoldRound` clears
  `holdAnnounced` on any said end line and debounces "up" (`holdUp`, 30 s).
- Review round 7: `MedicalKnowledge.Renews` counts only a hold marker (`Triage.IsHoldMarker`: needlec) and `FromOn`
  needs `needlerenew` and `wearoff` (medrules: blood loss 29 with blood pressure 100 gets no saline; the needle steps
  moved to `DevTest.MedRenew.cs`); `CarePlan.MissingNow` counts `Triage.RenewingSign` as a life affliction (the crisis
  craft's `LifeBlocks`); `holdEndPending` keeps a `Quiet` time, an "up" end after a said start is pending too, and a
  bounced entry's line says `Triage.Unheld`'s reason.
- Review round 8: `DecideFetch` prices the live LifeSaver run when an errand turns into a CPR record
  (`Teamwork.RunSeconds`, else `RunnerFor`); `RescueGate.NearestAcross` searches the safe copies, then (a last-resort
  patient) those next to a hazard, and `HardGatedOnly` classifies with `RescueGate.Stuck` (`Miss.Unsafe` counts;
  selftest rows in `DevTest.PeopleChecks`); `Where` gives the unmapped place for `HomeScope.RescueAcross` (an away
  treatment gets nothing across); `MedicalKnowledge.LiftRenewals` takes the hold marker's negative suitability off a
  renewal row that holds (VANILLA-NOTES: a negative suitability always counts; medrules `RenewOffered` runs before the
  gate); `Triage.HoldRound` says "gone" like "dead" (`care.roundhold.end.gone`) and debounces "stopped"
  (`clockStoppedSince`, `VanillaRepeats`); the end-line methods moved to `Triage.RoundEnds.cs`.
- Review round 9: `Triage.SayPendingEnds` keeps an entry's start time when it turns into "dead" or "gone", and a
  pending "gone" whose player is back in his character and down becomes an "up" (said with `Triage.Unheld`, or dropped
  after 30 seconds up); the doc comment no longer claims free cam is said as "gone" (any client in free cam stops
  vanilla's clock). The needle penalty above is -3000 at the renewal point, -2500 at 25 (it said -2500 at the point).
- New lines: `care.runner.across`, `care.bed.deadline`, `care.bed.deadline.min`, `care.bed.lapsed`, `care.bed.renew`,
  `care.bed.renew.lapsed`, `care.roundhold.start`, `care.roundhold.end.*` (round 8: `care.roundhold.end.gone`).

## [2.22.10] - 2026-12-21

Consolidation, the last 2.22 release. Two new behaviours: **the departure recall** works at any outpost and is board
work, and everyone not back aboard is named with a reason; and **docked chores** (`<BoardFixes dockscope>`) give the
sub's chores to the crew aboard while docked at your station. Everything else makes the 2.22 line one piece: every
cross-version rule has a check that can fail, the docs are rebuilt by ship system and partly generated from the code,
and the restore switches 2.22.9 kept are decided (kept to 2.23). **Players are counted but never assigned. Your orders
always win.**

**Tested: static checks only, never run in game.** A contract step (C0), four packages (K1-K4), an integration and a
review-fix step, each passing the pre-commit hook's selected checks; no full check-all run (the owner's rule), no test
server, no unit tests, no play. 2.22.8 and 2.22.9 have not been played either.

### Correction
- F-28 (the "D2 is still not met" sentences of 2.22.7 and 2.22.8) was already corrected in 2.22.9's "Correction"; those
  sections are now in `docs/history/CHANGELOG-2.22.md`, moved unchanged. Nothing else to correct.

### What you notice
- **Departure recall** (`<Departure recall="true" recallwait="90">`, new; it needs the board's job kind): after the
  round's first five minutes, once a player has held a crew sub's helm for `<Home recalldwell>` seconds counted from the
  docking, at any outpost or our station, every crew bot outside that can walk (wounded ones too) gets a pinned board
  job to come back aboard. A bot following a player's order, or on the crew's own sortie, is named but never moved; a
  downed one is named; a bot finishing a life-saving task gets its grace. After `recallwait` seconds the missing are
  named once with a reason (down, hurt, under orders, can't get there, too dangerous, saving someone, busy, still on the
  way). The recall keeps going while a player holds the helm, and ends when nobody has held it for
  15 s, everyone is aboard or the sub undocks. On undock, whoever was still outside is named once, also when no recall
  ran. At our station the bots first put the station's things away and pick up the sub's lent tanks (with
  `<Home enabled="false">` the recall runs there like at any outpost, without those). Off: no recall and no missing line,
  anywhere (vanilla). `<Departure enabled>` is only the safety check and its report.
- **Docked chores** (`<BoardFixes dockscope="true">`, new Feature): docked at your station and calm, the sub's upkeep
  and chores go to the crew aboard first; when nobody aboard can do one, the station bots bid again.
- **Reasons in your language.** Why nobody came (the board's refusals, the water party, surgery, the helm, the care plan)
  is said with line ids in English, 繁體中文 and 简体中文 instead of Traditional Chinese text; a reason the board cannot
  name falls back to the old generic line, never "unknown reason". The recall's "finishing first" line is translated too.
- **Batch B kept.** The owner has played no round on 2.22.8 or 2.22.9, so none of the 48 kept restore switches is
  retired; each has its reason in `Fixes.Retired.cs`, the tab is 進階（暫留，2.23 決定）, and ROADMAP 2.23 lists them.
  Five became Features, off = vanilla (`<HomeFixes stationadvice endtags widthfold stationpatient>`,
  `<CombatFixes armoryammo>`).
- **`cwp_config import`** no longer takes an old shipped default as your choice (matched by the file's `version`, or,
  since priorities.xml has none, by its content: a copy with a key 2.22.7 added counts as 2.22.7). So
  `<CareFixes outsideretry="false">` from a 2.22.6.x copy is not imported (2.22.7 changed the default), while the same
  value in a 2.22.7 or later copy is your choice and is imported.
- **`<Integrations neurotrauma>`** now turns off only the adapter's affliction name aliases. CWP's surgery, blood types,
  fractures, organs and consciousness under Neurotrauma follow Neurotrauma being loaded, in both positions; turn the
  care itself off with `<Medical enabled>`, `<Surgery enabled>` or `<BloodBank enabled>`.
- **Reports moved.** `catalog.txt`, `meditems.txt` and `medical.txt` are written to `ModConfigs/CrewWorkPriorities/reports/`
  on the host instead of the mod folder (a Workshop update no longer overwrites them).

### What to watch in F3
- `[CWP 出港]`: the recall (who is outside, who gets a grace, players only named), who did not come back and why, who
  was outside at undock; one orange line when the board's job kind is off and the departure is handed to vanilla; an
  orange line when a station item is stuck in a bot's hands and goes aboard with it.
- The round report gains 出港 (`召回 n 次、回船 a 人、沒回 m 人（…在路上 k、玩家 p…）、離港時在外面 l 人`), 效能 gains 計時器
  (staggered timers, the most due in one frame), 庫存 gains the recount time (the rows' count alone, then the whole
  ledger pass in brackets). RESULT gains `recalls recall_back
  recall_missing recall_left recall_unknown timers_peak why_none invariant_fail dock_scoped`.
- New self-check groups (print only on failure): 不變式 (every lease has a kind spec, no Rest lease past an unfilled Life
  offer, no grant over its risk cap, no lease on a player), 出港, 計時器 (timers with steps above 1 s only), 文字, and
  設定 (c): every `fix=` of the loaded medical XML names a live switch.

### For developers
- Docs: the README pair by ship system; `docs/generated/SETTINGS.md`, `MACHINES.md`, `F3-TAGS.md` written by
  `tools\inspect.ps1 docs` (never edited by hand); this CHANGELOG split into `docs/history/` (sections moved verbatim,
  Constitution v1.0.2 Art. 13); ARCHITECTURE with the full A-list, the layers, V1-V14, host files, single writers
  (helm and pumps added) and the departure machine.
- Four new pre-commit checks: DOCGEN (generated docs equal the code; settings named in hand docs exist and are not
  legacy keys; the A-list matches the code; integrations and references complete; selected by any mod file with a tag,
  a `Ref Rn` cite or a settings section), TEXTS, HISTORY (moved sections byte-identical to the tag; every version of the
  newest tag still somewhere; published sections in CHANGELOG unchanged), STEAM.
- Lint: R18, R20, R25, R26, R28, R30, R31, R33-R37 and R39 are hard rules now (no baseline); the departure step, the
  ship-mode gate, the reason lookup and the item back-off joined `hotpaths.txt` (R19 stays 12). SETTINGS also checks
  every medical `fix=`.
- `tools/digest.py` reads the 2.22.9 and 2.22.10 round lines and RESULT fields (`dock_scoped`, 在路上 included).
- D10 written down: Held states (player order, downed, docked, enemy vessel nearby) and one Ground state per machine are
  exempt from the state-timeout rule.
- The packages' notes (K1: invariants, inspect rules CWP121-123, reason ids, radio policy, perf; K2: Neurotrauma
  capabilities, typed reasons, 80 raw timers, four combat-assistance live checks, 18 dead members; K3: the departure
  machine, the allocation-free recount, recovery's tick in phase 4, 38 timers, `ShipMode.Gate` readers, 16 dead
  members; K4: docs, generated docs, doc checks, release texts) are summarised in the memory bank (decisionLog G25-G27).

### 2.22.10 review fixes (before release)
- The recall no longer ends 30 s after the missing line while a player still holds the helm (Missing is held by the
  player at the helm); it no longer restarts in a loop at our station (the station's work stays stopped for the whole
  departure); helm time from before docking no longer counts; an undock is read live, so crew left at the station is
  named; a station item stuck in a hand no longer recurses; a walking bot is "still on the way", not "unknown"; editing
  `recallwait` mid-departure no longer drops the run; the recall stops cleanly when the board's job kind is off.
- The timers self-check counts only staggered timers (it failed every round); the docked chores scope reruns the bid
  without the scope when nobody aboard can do it, and has its switch; the radio's crisis falls back to the 2.22.3 flags
  when the ship mode faults; the settings reference no longer gives a switch another section's note, and shows the
  shipped value of text keys.

### 2.22.10 recheck fixes (before release)
- When the ship mode faults, the ship-wide gates (chores, sidearm trips, medicine crafting, gun-watch rotation, the
  stock ledger, the care follow-ups) follow the old combat, boarding, damage and fire flags instead of freezing at their
  last answer.
- "Nobody went, it was not worth it" is said as "too dangerous" only when the bot's own risk was the main cost;
  otherwise as "everyone is busy".
- A bot whose first walk aboard stalled and who is walking again is named "still on the way", not "can't get there".
- At the undock second the station's work is no longer held shut for a second at sea.
- The station restock after an upkeep round starts at once again (it waited up to 10 s).
- The SETTINGS check reads `fix=` names case-sensitively, as the game does.

### 2.22.10 third recheck fixes (before release)
- "Nobody went, it was not worth it" names the cost that lost: "too dangerous" only when the bot's own risk tipped it
  (without it the job was worth doing); "can't get there" when the walk weighed most; "busy" when leaving a post did;
  the generic line when going now saves nothing over going later. No more "everyone is busy" while the crew stands idle.
- Docked chores: while the ship mode faults, "calm" follows the old flags, so a fire or boarding while docked lets the
  station bots bid again.
- The backlog line and a bot's "may I go?" question name the sub watch, home-port and player deliveries, jobs, the
  boarding party and dragging someone out in your language (the 文字 self-check no longer fails on them).
- The binding report names which feature lost what when a merged medical patch target is missing (one line per feature,
  not the same line three times), and the 相容 live check counts it once.

### 2.22.10 fourth recheck fixes (before release)
- "Nobody went, it was not worth it" no longer says "busy" or "nobody can go out" when the crew is free: it says "it isn't
  urgent yet" when going now saves nothing over going later, and "it would use up scarce supplies" when the stock weighed
  most; "too dangerous" also when the bot's own risk was the largest cost.
- The path cache's 30 s audit compares a route with the penalties it was searched with, so a route is no longer dropped
  and searched again all round because one bot's ID card opens fewer doors.
- The 相容 live check counts the two merged medical patches on one treatment method as two when the method is missing.
- Before the ship mode is live, a follow-up care job also waits for the damage and fire teams (stricter than 2.22.9;
  noted as an approximation).

### 2.22.10 fifth recheck fixes (before release)
- "Not worth it" no longer says "too dangerous" when the bot's risk is zero; a job that was worth doing but got no hand
  this time (a bot that just turned it down, is held on other work, or the hand-over limit) now says "busy", not a cost.
- The escort's ammo live check (escortammo) counts the rounds in the gun as well as spare ones and waits until the ammo
  fetch ends, so a drop whose stack went straight into the empty gun, or a long walk to the cabinet, is no longer
  reported as feeding nothing.

### 2.22.10 release audit fixes (before release)
- **Wounded bots come back aboard again.** The recall walks a wounded or off-duty bot aboard too (as 2.22.9 did); only
  a downed one, one under a player's order or one on the crew's own sortie stays.
- The recall works in an abandoned outpost (its walk aboard was given up at once there and the bot named "can't get there").
- A player, a bot under orders or a downed bot stepping out while the pilot waits at the helm no longer starts a new
  recall with a "we're casting off" call each time; once everyone was aboard, a new recall starts only for a bot it can
  send aboard.
- Undocking a second after the safety check found someone outside names them; a bot that died or was removed in the
  undock second is no longer named as left behind; no walk aboard is granted toward a sub that has left.
- The missing line's reasons: "too dangerous" when the walk was refused for risk (not "can't get there"); "busy" for a bot
  on ship work that outranks the walk, on station work (topping up, a station fire, leak or repair) or on the crew's own
  sortie (not "saving someone", "under orders" or "unknown"); a bot walking aboard is "still on the way" even when hurt;
  one called a few seconds ago and not dispatched yet is "still on the way", and is no 出港 (a) self-check failure.
  The 出港 round line counts players and the new reasons, so its numbers add up.
- The helm's "nobody can go" line no longer says "unknown reason" in English or Simplified Chinese when the reason text
  is known.
- The trace's incident log no longer counts in phase 7's budget and `phase_max`; the 庫存 line's 重算 times the rows'
  count alone (the no-allocation part; the sea plan's LINQ stays to 2.23); the docked chores' second bid asks only the
  station bots again.
- Texts: the dockscope note no longer calls the off state "vanilla bidding"; the settings reference shows the notes of
  keys whose note has a version prefix or a bracket (dockscope, armoryammo, stationpatient…) and toppriority's shipped
  value; TESTING describes the 2.22.10 recall; the sample player name and a user path are gone from comments and the
  2.22 design doc.

### 2.22.10 second release audit fixes (before release)
- **A wounded bot's walk aboard now really runs.** The first audit's fix did not take: the walk was ended a second after
  its grant as "hurt or unfit" and granted again, over and over. It now runs to the end; a downed bot is still only named.
- When only a downed bot, a bot under orders or a player is outside at the departure check, the recall starts again as in
  2.22.9: the "we're casting off" call, the recall line and, after `recallwait`, the missing line with each reason. Only
  after everyone was aboard does a new recall need a bot it can send.
- The helm's "nobody can go" line in English or Simplified Chinese says "unknown reason" again when the reason text is not
  recognised, instead of claiming everyone is busy.
- The settings reference no longer shows notes cut inside a bracket or taken from another setting's clause (Board
  backlog, ReactorFuel chain, Surgery stretcher and closeup, CloseCombat pierce and toolsdown, the Sites switches).

### Perf targets T1-T9 (§11)
No round on 2.22.9 or 2.22.10 exists, so the baseline is the 12-18 round on 2.22.6. 2.22.10 removed the measured worst
offenders (the trace log out of the AI patch, the chart debounce, the docked roster scope, the path cache anchor, the
allocation-free row count; the sea plan's LINQ stays to 2.23); none of that is measured yet.

| Target | Budget | 12-18 (2.22.6) | Verdict |
| --- | --- | --- | --- |
| T1 CWP average | < 1.5 % of server time | 3.75-4.44 % | not met (not promised in 2.22.10; → 2.23) |
| T2 single call | none > 16.7 ms | 79.9-97.9 ms (事件紀錄, trace on) | not met; the trace log left the patch, unmeasured |
| T3 phases | each within its budget | 情勢 slowest 16-32 ms | not met |
| T4 lazy world refreshes | 0 | no number | not measured (the patch refreshes are gone: R18 hard rule) |
| T5 MedBrief | ≤ 5 ms per call | no number | not measured |
| T6 console | ≤ 300 lines/min | no number | not measured |
| T7 board | average ≤ 1.0 ms, worst ≤ 8 ms | 1.0-2.0 ms average, 47.4 ms worst | not met |
| T8 settings menu | nothing while closed | no number | not measured |
| T9 evacuation + starved diagnosis | ≤ 0.5 ms/s | no number | not measured |

### Known issues and approximations (→ 2.23)
- The 48 kept restore switches and the code only they still run (ClaimBook, the 2.20.7 door jobs, `BoardJobs.Legacy`,
  `WeldWatch`, the reactor fuel errand) wait for an owner round.
- Acceptance S2 is not met: R38 = 9 untagged `AddObjective` sites (five kept-switch legacy paths; the husk cure dose and
  the CPR life-saver hand-over, which want Life board jobs; the gun-seat planner; the door patrol) and R23 = 2 (the
  gun seats and the errand sweep); ROADMAP 2.23 lists each with its reason.
- Cut to 2.23 with reasons in ROADMAP: Gun/Watch on the board (`gun.none`, A-9.1), item back-offs, the post-incident
  merge, the salvage single publisher, the Overhaul/Quartermaster trip-table fold, stock targets as one source, a reactor
  incident kind, board-2 and `evac.carry.suitlater`, deleting `Escort.ShadowHelp`, the private free tests of
  `MedicDuty.FreeFor` and `TablePrep.Idle`, the "why nobody does it" merge (`RescueGate.Missing`, the clock line).
- The departure safety check keeps its own trigger (it also runs at sea in the round's first 300 s).
- The priority registry, real vanilla orders for posts and the CombatGear wrap are 2.23 (not in 2.22).
- Screenshots and demo sections need the owner (the list is in `workshop/README.md`).
- A-10.1 to A-10.11 are the 2.22.10 approximations (ARCHITECTURE).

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
