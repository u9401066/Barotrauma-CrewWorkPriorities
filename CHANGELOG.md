# Changelog

All notable changes, newest first: this release and the one before it. Older ones are in [`docs/history/`](docs/history/README.md), moved
there word for word, with [the 2.22 line in one page](docs/history/CHANGELOG-2.22.md). For Barotrauma 1.15 with the LuaCs plugin (versions
before 2.6.0: Barotrauma 1.13). What every setting does is in the game's settings window and in `priorities.xml` (Traditional Chinese).
[繁體中文](CHANGELOG.zh-TW.md)

## [2.26.2] - 2026-12-24

The first evening with 2.26.1 and about 77 mods: three rounds, no exception, no failed self-check in the first two, and CWP took 2.7 to 3.8 % of
the server's time. What went wrong in them is repaired here, together with functions that older versions had and later ones lost: every promise of
the changelogs since 2.1 was checked against the code.

### Fixed

**Guns and rounds**

- Bots no longer collect guns: at most one everyday gun, plus one heavy gun while there is a reason for it. A heavy gun that runs low gets
  rounds instead of a second gun being fetched.
- **The crew leaves you alone while you change a bot's gear.** While you have it open, and for 120 seconds after a change (`playerhold`) in the calm,
  nobody fetches replacements, re-dresses it or hands it clothes, and nobody takes the gun or rounds you laid down. The exception is a bot with
  nothing at all while enemies are inside. A pistol you give a bot becomes the one it wears, and one you hand something and then order along still
  fetches the rest of its kit.
- Rounds only for guns a bot has: a cartridge inside a magazine is no spare round, and rifles are supplied with bullets, not with grenades.
- A gun that is replaced or handed back goes into the same cabinet on the spot, with the rounds that fit nothing any more. The battery in its
  flashlight no longer keeps a surplus gun on a bot. No trip for rounds with full pockets.

**Your station (Home & Harbor)**

- A creature outside that doesn't get in no longer stops the station. The alarm needs a wall it really broke, an open breach it is coming in by,
  or the creature inside, and it really ends. On 12-24 one crawler that hurt nothing stopped every chore for 16.7 minutes.
- During an alarm, generators and oxygen dispensers still get their fuel and tanks when they are due, unless an enemy is in that room.
- When every crate in the station was full of empties, nothing could be hauled. Now the full crate itself is carried off.
- While the station is only being cleared (wounded, breaches), nobody is sent for a rifle any more.
- The docked summary and the departure checklist no longer ask you to do what the crew does by itself.
- A station without a reactor no longer holds back eight fuel rods because its ethanol generators want fuel.

**In danger**

- A welder sent to a breach keeps it while he walks and welds, instead of losing it after 12 seconds. Crewmates bring him welding fuel.
- Guns no longer stand empty for a patient nobody can help. CPR, air and a drag out of danger still go at once.
- In a crisis, the hand sent to weld or repair goes through a radiation or other harmful source aboard to do it (the dose limit is unchanged).
- In a fight, somebody who hasn't long and for whom no blood aboard fits gets a pack from a crewmate without a post, or from a passenger.
- With your own shuttle or drone docked, the sub no longer counts as being in port: somebody holds the helm at sea, a sinking sub goes up, the guns
  are watched and the doors close for a fight.

**Aboard**

- In port with everybody ashore, somebody comes back to overhaul the helm, engine or ballast pump the departure list names as worn.
- A knock in a narrow gap of the bow is looked into once, from the room beside it.
- One loan for one need: three crewmates no longer bring the same person a cutter each.
- Nearly empty oxygen tanks and cells you put into a cabinet in an earlier round are taken to be refilled.
- The red line of 12-24's third round ("the ship's domains") compared a time with the wrong figure and was no fault.
- Places where bots got stuck start a new round open for tidying.

### Back again

- **Crates are storage:** on a shelf or pallet they take what the full cabinets can't, and it is carried back when a cabinet has room. Bought cargo on
  a pallet is sorted too. Boxes lying in a cabinet take medicine, tools or materials. Spare tanks and fuel in them are found. A crate on the floor
  is still left out, because the game's own tidying empties it. Lost in 2.20.7 and 2.22.7.
- **Diving suits on the small craft:** once the boat has a suit for everybody and one more, spare ones are hung in a cargo sled that takes them (the Crate
  Transport Mule, for example) or in a docked shuttle, and stay there. Lost in 2.20.7. Switch: `<StockFixes craftset>`.
- **Gear for a crewmate:** what he can use better reaches him. It is no longer refused to everybody because it "would be kept for the front line".

### New

- **Two bots swap what they wear, backpacks included,** each keeping his own things: the medical backpack goes to the medic. They swap only if everything
  fits, and the giver never ends up much worse off. What you gave a bot to wear is changed too when there is a real need, once two minutes have
  passed since you last changed his gear, and he tells you why; give it to him again and he keeps it. `cwp_status` names each bot's bag and why he hasn't got a better one.
- **Your station is the crew's supply home:** docked there in calm, bots change into better clothes, armour, bags and tools lying in it and fill their everyday
  kit there. They leave alone what residents have, what you marked or just put down, and the station's reserve. Switch: `<HomeFixes stationgear>`.
- **Boat and station supply each other** by need, each side keeping its own first: oxygen, energy, food and arms to a young station, ores and materials to
  where things are made. Module crates are carried into the station. Switch: `<HomeFixes balance>`.
- **The people of your station work beside the crew:** tanks and generator fuel, tidying, cleaning, hauling by the crate, as many at once as there is
  work, and they are asked first. Their own desks, you talking to them and any danger come first.
- **Used-up things of the station are taken apart** by the crate; refillable ones are kept and refilled up to the need first. Anything useful, valuable or
  placed by you is left alone. Switch: `<HomeFixes stationscrap>`.
- **The station's manager reports to you:** once after docking, in at most three sentences, at once when power, air or somebody's life is in danger, and
  when you ask with `!status`.

### Not tested

- The merged version was started on a test server (K-01 Nautilus and Dugong, eight bots, Neurotrauma): five short rounds without an exception, ore
  mined and stowed. **Nothing about the station, the residents, the swaps or the balance has been seen in a game**: a campaign with a station
  can't be run there. The rules were proved offline where possible, partly on a saved station. Please back up your save.
- The first stay may bring a lot of aluminium, titanium and carbon out of the old empties. With full cabinets on both sides the machine waits.
- Deconstructing without a deconstructor in the station needs the crew and the boat's machine.

## [2.26.1] - 2026-12-24

What the first rounds in the real game showed, on a test server with the Typhon, six bots and no other gameplay mods: a miner never got out,
and when it did, never got home. Then what a review of these repairs found, in the code, the logs and the files of 250 boats.

### Fixed

**Mining and everybody outside the boat**

- A miner sent out by the airlock no longer turns straight round, goes back in and starts again, every 30 seconds without an end. It swims clear
  of the hatch first. The same mistake was in outside welding and in the rescue of somebody outside, and is repaired there too.
- **The way home no longer leads to a hatch nobody can open.** The hatch of a docking port has no button; the game takes it for a way in all
  the same, and a bot hung under it with the ore until its air ran low. This holds for every bot that comes home from the water, whatever took
  it out: mining, rescue, guard duty, the recall before departure. It holds too where the room is called an airlock.
- **Bots leave a Dugong again, and other boats like it.** Its only airlock has a docking hatch beside the door; bots looked at the hatch, found no
  button and stayed aboard. They take the door now. An outer door that has no button of its own because it opens when the inner one shuts (the
  Royal Honk 2 and others) counts as one they can open.
- Some boats have a shut hatch on the way home that their waypoints don't tell of, so nobody presses its button. Bots take another way in if there
  is one.
- Ore that sits half in the rock is cut at once. The miner looked for the middle of the piece, which the rock hides, and waited beside it for
  two minutes. It now goes to the side that faces the water.
- When it finds no way to one piece from afar, it takes those beside it first and comes back to that one, instead of leaving it. The same when it
  got stuck on the way: before, it gave up the whole deposit after half a minute and went home with nothing. Now it tries three times.
- A loose piece that fell into a crack is left after 25 seconds, not 90.
- "The deposit is mined out" is only said when it is. With pieces left the miner says how many it couldn't get.
- A bot in a wreck that is low on air or has a hostile near really leaves the wreck. It chose its way out anew all the time and never set off.
- Once outside it goes on, and doesn't turn back to the button of the door that has just shut behind it.
- Whoever leaves a wreck by an airlock with linked doors shuts the outer one for those still inside. Miners and haulers didn't.
- A bot that wants to leave no longer walks to a hatch it can't open to find that out there.
- A bot hanging under a hatch from outside forces it open only when it is on its way in, and never a docking port's. On some boats that could have
  let the sea into a dry room.
- When a bot ordered back can't open any way in, it still waits at its own boat. It never swims off to the level's outpost.

**In caves**

- **Bots swim round the crystals and ice spikes on a cave's walls.** These burst at a touch and cut, and miners came home at half their health. In a
  tight passage, or right beside the ore, a bot can still brush one.
- What a miner put away to have room for the ore is due again as soon as the order is over. The mod's log says what came back, and what didn't and
  why.

**First aid**

- A bot whose only serious problem is bleeding takes the bandage first, and no morphine. Before, it could take morphine for a scratch and the bandage
  18 seconds later. A bot that is badly hurt or short of air still takes what helps it most.
- Somebody who waits for treatment isn't sent to fetch medicine for the medic any more.
- The medic's report in the chat no longer has a Chinese word in it for players of other languages.

**Aboard**

- **The emergency cabinets keep what is in them.** Idle bots carried the diving masks, tanks and medicine from all over the boat to one cabinet by the
  dock. Things the game has placed on purpose now stay there, and nothing is carried from one cabinet to another in the same room without a reason.
- Guards stop changing helmets back and forth, and no longer swap one body armour for another just like it.
- At the start of a round a bot finishes restocking and then fetches its sidearm. The orange "refused" lines in F3 are gone.

**Guns and hatches**

- A gunner holds fire for somebody right beside the end of the barrel. Half of the round already reaches behind the muzzle when it leaves, and the
  check only looked ahead.
- A bot caught in a docking port's hatch no longer cuts at another door or calls four crewmates from their guns. It takes another way in; if its air
  runs out, it cuts through the hull.

**The crew aboard**

- While the only mechanic is out on your order (mining, guarding), the engineer repairs the oxygen generator and the other machines. Nobody did: it
  ran down to 8 % with four hands idle.
- The helm: dismiss the bot that steers, and somebody takes over at once, not a minute later. And while nobody can get there, nobody says "I'll do
  it" every few seconds any more.

**The F3 console**

- For players who don't read Chinese: many red, orange and key lines were half English, half Chinese though their translation was there.
- No orange warning at every start for not having EK Mods, no red failures at the round's end for what the game itself doesn't treat (only without
  Neurotrauma), and no "the air is running out, nobody sent" while a bot is just starting the reactor.

### Seen in the test rounds

- Mining, from the order to the last piece in the cabinet: under two minutes, four pieces of four, 45 m from the boat. Before: none.
- A crewmate went down in engineering; the nearest one carried them up to the medbay and treated them, and they stood up 24 seconds later.
- Two guards went out with the player, with suits, guns and lamps they fetched themselves. When crawlers came, the turret and a guard fired.
- After the review, mining again on three boats: K-01 Nautilus (7 pieces of 8, out and in by the hatch with levers), Dugong (8 of 8, by the airlock)
  and Royal Honk 2 (4 of 4, by the airlock whose doors work against each other; no water came in). No exception.
- The finished version on the K-01 with Neurotrauma and eight bots: 8 pieces of 8, from the order to the cabinet in 80 seconds. A bleeding crewmate
  was treated meanwhile. No exception.
- With Neurotrauma, a medic at CPR called for adrenaline, and a crewmate fetched it in four seconds.
- **Not tested:** the game with a full set of mods, and a long round with a player who plays. The three tries, leaving a wreck, the line of fire, and most
  of "The crew aboard" and "The F3 console" were checked against the game's code only. The numbers in the rules are estimates.

## [2.26.0.1] - 2026-12-24

**2.26.0 does not start in the game. Take this version.** It has everything listed under 2.26.0 below.

### Fixed

- With 2.26.0 the crew worked as if the mod were not there: LuaCs could not compile one line of it and left the whole mod out ("Compilation
  failed for assembly" in the console). Saves are not affected.
- The self-check at the round's end no longer reports two of our patches on one method that are there on purpose.

### For developers

- The offline build now compiles a second time with the compiler LuaCs itself ships (`tools/luacsc`, run by `tools/build.ps1`, so by the
  pre-commit hook too). LuaCs 1.0.125 uses Roslyn 4.14, the build used the SDK's older one. In a tuple the two read
  `load < TurretAmmo.LowShare * slots` differently: one as a comparison, the other as a declaration.

### Tested

- Started in a separate copy of the game, on a test server with LuaCs and CWP and no other gameplay mod: it loads on the server and on the
  client, and a round of 13 minutes with six bots ran and ended without an exception. CWP took 0.5 % of the server's time in it; it was a quiet
  round without other mods, so that says little about a full evening. **Nobody has played it yet**, and it has not run with other mods.

## [2.26.0] - 2026-12-24

Two rounds of 2.25.2 were played on 12-23, one player with ten bots. Nobody died or went down and nothing crashed, but many small things went
wrong. 2.26.0 repairs 53 of them (the rest is planned for [2.27.0](ROADMAP.md)), keeps the good turret rounds for the big targets, and should
make the game stop less. Inside, what the crew remembers of a round is kept in a new way, so that a second crew (an enemy's, or the other PvP
team's) can have its own later.

**2.26.0 itself has not been played.** How it was checked instead is under [What was not tested](#what-was-not-tested). Back up your save
before the first round.

### What you notice

**Wounded and medicine** (bones and bandages: with Neurotrauma)

- Broken ribs or a broken neck under a bandage are no longer "nothing wrong": the medic says it only holds for now, what has to follow and what is missing.
- New: docked and in calm, broken ribs, neck and skull are operated on, one bot at a time. No bot is called for it at sea; what saves a life is still done anywhere. About your own you are only told, about once a round and only when you need nothing more urgent: walk to the bed when you want it done. When nobody aboard can operate, you hear that the clinic in port doesn't treat it and that somebody with medical skill has to be hired. When the round ends during such an operation, the wound is closed first.
- New: old bandages and the casts of healed limbs come off on the ward round, yours too, and you are told. The medic needs something to cut them with, a surgical kit for one. They slowed people for good: 10 % per bandage, 20 % for a cast on a leg.
- Wounds that only need time no longer raise "life in danger, nothing usable". You hear about yours when they matter, and again when they get clearly worse.
- The rescue brief comes only when somebody has to be brought in, says how many of each thing are aboard and names only blood that fits. On an escort the medic says which passengers travel with you.
- The ward round sees the hurt first, then those a mission needs alive, and goes on when a threat is only in sight.

**Guns and fights**

- New: the good turret rounds (physicorium and other alien material, and very expensive ones) are kept for bosses and enemy vessels. With no plain round left on the shelves, a good one fills an empty slot in calm, and in a fight is brought once the gun is less than half full. A gun about to run dry takes whatever is nearest: killing comes before saving. When a boss or an enemy vessel is worth them, the runner tells you at your gun that he is bringing them.
- A gunner goes to the gun at once when something comes in, and finishes tidying later.
- A gun that reaches the enemy no longer stands empty while another gunner sits at one with no target. "I'm on my way" is said only when the seat is really his.
- "Our guns can't hit it" is called only for an attacker somebody sees, and only when it lasts. The crew stays ready for 20 s after the last new hole.
- One sighting is one call. Battle stations names what is close, and something far away only when nothing closer is known.
- New: an armed passenger holds his fire while one of us is in the way. A hit on you by a passenger counts as friendly fire.
- No more rifles handed out after the last boarder is dead (unless an enemy vessel lies alongside or is closing in), no rifle swapped for a nearly empty pistol, no two guards after the same gun.
- When what threatened you outside is dead, your cover is called off, and a bot that hasn't left the boat yet says that it stays in. "I'm with you" from a bot that comes without your order now means that it really is out there.
- The radio no longer calls for the rescue of a passenger who isn't hurt, or passes a gunshot on as an explosion.

**Breaches and the ship**

- New: in the quiet part of a fight one bot welds the holes in ballast tanks and airlocks, when nothing hostile was near for 10 s, others are free and there is a way back out. Nobody goes in when a creature the crew knows of can be at the hull within 25 s, and the welder comes out at 12 s.
- "No power, nobody sent" and "nobody can repair this" come only when it is so, no longer in the first second.
- Every ten minutes in calm somebody really walks the ship and looks for worn devices. Until now that round was usually over as soon as it began.

**Stores**

- In a fight nobody tidies up, and what you have just put down stays there for 20 s. Whoever has a job does the job first.
- A place in a cabinet is promised only once, so it should hardly ever be full when somebody gets there. A diving suit keeps its place in the locker for ten minutes while somebody wears it.
- "The lockers are full" counts only room that takes ordinary things, and never the mission's own cargo. "Sell or scrap?" is asked in port only.
- A new box of turret ammunition waits in the fabricator until there is a place for it; a gun that needs one gets it straight from there. When something else has to be made in that machine, it is taken out first.
- The mission's cargo is no recipe part, restock or crew material any more. Until now a bot that fetched materials for you could take them out of a mission's crate. At your own station a few jobs still can ([which](ROADMAP.md#left-for-later-by-2260)).
- A guard no longer gives away the best uniform, and diving suits lying about count as aboard.
- Medicine with no room in the medbay goes into a cabinet the medic can open, and into the weapon safe only when no such cabinet has room.

**Help at the fabricator**

- The missing parts really go into the machine. In 2.25.2 the bot stopped a step away and kept them in its pocket (11 requests, no delivery).
- When what is aboard can't complete your recipe, nobody runs for half of it. You hear what is missing, and whether the store here sells it. `!need` still brings what there is.
- Any kind of empty ammunition box is found, what lies in the linked cabinet counts as there, and a second `!need` doesn't bring a second set.
- For a locked cabinet somebody goes who can open it. If nobody can, you hear where the things are locked up.
- Nobody makes ammunition or medicine for the stock, or recycles anything, at a fabricator you have open, nor with the parts just brought to you. Only what a life hangs on goes ahead.
- Parts the crew brought you and you left in the machine don't block it: after about two minutes they are materials like any other.

**Talk and F3**

- Three untrue lines are gone: "I can't get through" while carrying the thing there, "I'll get the batteries" after you moved on, "I know this device better" about a repair just being finished.
- When turret ammunition is short and you are using the only fabricator, the crew says that the machine is in use, not that it can't make any or lacks the blueprint.
- Small talk that was waiting for its turn isn't said once a fight has started.
- In F3 orange and red are only for what you should look at. The round report no longer calls a breach the crew left for later "nobody took care of it".

**Speed**

- The freeze about a minute into every round should be gone (1.6 and 0.4 s on 12-23). It was CWP checking itself; that now happens when the round ends.
- The first round of an evening should stutter less: CWP is compiled in the background while you are in the lobby and the round loads.
- Counting the stock, finding a place for things and checking the power are much less work. What that saves in play is not measured yet.
- A new round starts with new memory, so what the crew forgot to clear no longer follows you into it, but for [three small things](ROADMAP.md#left-for-later-by-2260).

### New switches

All on as shipped, in the settings window (ESC). Off is what 2.25.2 did.

| Tab | Name in the window | Key | What it decides |
| --- | --- | --- | --- |
| Combat | Keep the good rounds: Enabled | `<PreciousRounds enabled>` | Off: vanilla, the best round first, whatever is outside |
| Combat | Keep the good rounds: Put them back in calm | `<PreciousRounds putback>` | In calm (a minute after a boss or an enemy vessel has gone) good rounds the crew loaded go back to the shelf; without a plain one aboard or a place on a shelf they stay in the gun. Yours always stay |
| Combat | Passengers watch their line of fire too | `<CloseCombat guests>` | Armed passengers |
| Damage control | Weld ballast holes in the quiet part of a fight | `<SealGuard calmballast>` | Off: they wait until the fight is over |
| Medical | Operations that can wait | `<Surgery elective>` | Broken ribs, neck, skull, in port |
| Medical | Old bandages and casts | `<Medical dressings>` | On the ward round |
| Medical | Carry on in an alert | `<Rounds alert>` | The ward round when a threat is only in sight |
| Logistics | Only whole recipes | `<HomeFixes fabwhole>` | Off: the crew always brings what there is |
| Logistics | The game's tidying keeps our rules | `<FloorSweep vanillawaits>` | Off: the game's own way, in a fight too |
| Work board | Automatic self-check | `<Board livecheck>` | `end` (as shipped), `spread`: also in play, a part at a time, `start`: as before |
| Comms | Prepare CWP before the round | `<RuntimeFixes warmup>` | The compiling ahead, from the next lobby or game start. Switch it off if another mod seems to have no effect on the bots |

### For modders

- A mod that patches the game **while it loads** works as before. One that patches later may find that CWP no longer sees its change in very
  small methods, because .NET has built them into CWP's own. `cwp_compat` names them; without **Prepare CWP before the round** all is as before.
- Whether a turret round counts as a good one is read from its recipe and price, never from its name, and nothing in your prefabs is
  changed. A `botpriority` of 0.5 or less, like the nuclear shell's, still means "last" ([how CWP reads items](docs/MOD-ITEMS.md)).

### For developers

- The crew's state is out of the static fields: 3,041 fields of 200 classes went into state objects (`Class.CrewState.cs`), moved and compared
  with the old build by a tool, `inspect.ps1 crews`. A new round makes the objects anew; about 2,700 hand-written lines that set fields back
  are gone, and CWP130 (a crew's state in a static field) is 0 and stays there. Why and how: [2.26-CREWS](docs/design/2.26-CREWS.md).
- What a round starts with changed in small ways on purpose, and three values 2.25.2 forgot to clear still go on into the next round
  ([which](ROADMAP.md#left-for-later-by-2260)).
- 101 patches on 98 game methods on the server (99 on 97 before the good rounds). `cwp_status` counts 127 modules on a server, 145 in 2.25.2: 19 had
  nothing left to register, one is new.
- `[CWP RESULT]` keeps its fields and gets new ones, two of them in the middle, so read it by name: `frame_16`, `frame_lost`, `start_16`, `start_max`, `gc_ms`, `mb_s`, `jit_ms`,
  `patch_avg`, `trace_avg`, `warm`, `perf_max_jit`, `perf_max_gc`. The log file has a time table, `[CWP 量測]`, every 10 minutes and at the round's end.
- New tools: `inspect.ps1 sim` plays simulated evenings to try other values of the board's numbers (first result: the shipped ones stay),
  `tools/talk.py` measures how the crew talks, `tools/make-scenes.py` draws the picture stories. Lint R42 counts the places that name the game's
  one main sub.

### What was not tested

- **Nothing of 2.26.0 has run in a game.** Each repair was read by a second reader against the log of the two rounds and the decompiled game, and at
  the end all of them together: where they got in each other's way is fixed too. The seconds, metres and prices behind the new rules are estimates.
- That the crew's new memory works like the old was checked outside the game: 15,271 of 15,280 compiled methods were identical right after the
  move and the other nine were read; a new round kept none of 3,014 values filled with nonsense but those meant to outlive it.
- **Speed.** Measured in play: 2.25.2 took 3.6 % of the server's time in the first round (at sea, with fights) and 3.8 % in the second (docked, while other
  programs were busy on the same PC), with ten bots. The goal is under 1.5 % and was not reached. For 2.26.0 there are only offline
  figures, on made-up stores: the stock count 0.1 ms instead of 5 to 10, the look for things to gather 6 to 13 ms over about ten
  frames instead of 33 to 42 in one.
- No native speaker has read the new Japanese and Russian lines.
- **Known, not repaired yet:** the crew has hardly ever thrown a foam grenade since 2.22.8, and since 2.22.9 nobody goes for a hole that only an outside weld
  reaches while the ship is calm. The three settings about restocking the outpost (`<Upkeep restock restockextra restockpriority>`) change nothing. All of it is
  planned for [2.27.0](ROADMAP.md#2270-the-improved-edition).

**Happens once, when you update**

- Good rounds that already are in the guns are swapped out in the first calm minutes, yours too: CWP can't see who loaded them before 2.26.0.
  Load them again and they stay.
- Half the crew or more may wear old bandages: the medic is busy with them on the first ward rounds.
- In port, those with broken bones are called to the bed one after another.
- A few kinds of things get another home cabinet, because slots that take only bags no longer count as room.

What to look at in the first round: [TESTING](docs/TESTING.md#what-to-look-at-in-the-first-2260-round). Something odd that only shows in the
second round of an evening is what we want to hear about most: please send the log.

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
