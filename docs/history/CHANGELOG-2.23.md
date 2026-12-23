# Changelog: 2.23.0 to 2.23.0.1

Moved verbatim from `CHANGELOG.md` at the `v2.25.2` tag in 2.26.0 (Constitution Art. 13: a published section is never rewritten, only moved
verbatim to docs/history/; the pre-commit hook's HISTORY check compares every section with that tag). 2.23.1, 2.24.0, 2.25.0 and 2.25.1 were
never released on their own: they are in 2.25.2. [What is where](README.md). [繁體中文](CHANGELOG-2.23.zh-TW.md)
Links inside the moved sections are relative to the repository root (they were written for `CHANGELOG.md`): from
this folder, read `docs/X.md` as `../X.md`.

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
