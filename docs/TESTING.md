# Testing

CWP has no unit tests: nearly everything depends on the running game. Instead, there are offline checks for mistakes
the compiler can't find, and scenarios on a dedicated server for the behaviour itself. [繁體中文](TESTING.zh-TW.md)

## Offline checks

`tools/check-all.ps1` runs everything and must end with `CHECK OK`:

| Step | Finds |
| --- | --- |
| Four builds: server and client, against LuaCs's references and the installed game | Code that only compiles with one of them |
| Binding check | Vanilla types and members that exist in LuaCs's references but not in the installed game (a `MissingMethodException` in play) |
| Patch check | Patched methods that don't exist, have different argument types, or have parameters with other names |
| `inspect.ps1 check` | Patches that don't match `patchlist.txt`, name the wrong class, or belong to a feature missing from `ModuleList`. Also calls to a higher layer, classes spread over several folders, wrong file names, files that are too long, missing or doubled summaries, and an outdated module index. |
| `lint_cwp.py` | Mistakes that once made it into a release |
| XML | Files that can't be read |

After a game update, first run `publicize.ps1`. While working, `inspect.ps1 check` is quicker (one build).

Each check exists because the compiler can't find that kind of mistake. When checking `inspect.ps1 check`, five mistakes
were added on purpose: a call upwards, a patch naming the wrong class, a feature missing from the list, a file named
after the wrong class, and a class in two folders. The build reported 0 errors. The check found all five.

## Checking a refactoring

When code only moves around, the compiled program must do the same thing. `inspect.ps1 compare` checks this method by
method:

```powershell
cd tools
.\check-all.ps1                       # builds the old version
Copy-Item work\cwp_*.dll C:\Temp\before\
# … refactor …
.\check-all.ps1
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
   `[CWP] 已載入設定 … 53/53 段模組設定、0 個警告` (2.18.0; equal numbers mean every section was
   found). If neither appears, the mod didn't load: look for `Compilation failed`.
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
| `cwp:selftest` | Checks the basics; every check must pass (the last line reads 失敗 0) |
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
  `foreignbody`), the medic beside them at medical 60 with the tools, two sutures, the implant or drain and painkillers.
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

### What these tests can't show

Real players, joining and leaving, lag, and most mod combinations. Hostile outposts, Thalamus and automatic turrets haven't
been tested at all. Say so when you report results.

## Reference values

Version 2.15.0, 1 December 2026, no players connected, full physics, submarine K-01 Nautilus, about 70 mods:

| What | Result |
| --- | --- |
| Loading | 44/44 settings sections, 0 warnings, 67 features without errors, 59 patched methods (2.15.0; 2.18.0 has 53 settings sections and 81 features, `cwp_status`: 模組：81 個，都正常) |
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
