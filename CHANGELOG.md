# Changelog

This page covers the two latest releases for Barotrauma 1.15 with LuaCs.
See [2.25.2 through 2.26.1](docs/history/CHANGELOG-2.25-2.26.md) and
[older releases](docs/history/README.md) for earlier changes, including
[the 2.22 overview](docs/history/CHANGELOG-2.22.md).
[繁體中文](CHANGELOG.zh-TW.md)

## [2.27.0] - 2026-12-31

You can keep cargo racks clear without switching off zoned storage. The settings window helps you find the
right switch, and the emergency board shows who is treating each patient and where help is still needed.

### Added

- **Report care actions** lets the crewmate who actually treated, ventilated, started CPR, handed over supplies or moved a patient call it out. A cooldown limits repeats.
- A private **Yes / No / Skip** panel lets you decide whether to clear cargo racks, spend the last reserved dose on
  a specific passenger or break down a batch of ore. The question expires after 45 seconds. The server checks the
  situation again before acting. Your menu preferences stay unchanged. Install CWP on both client and server for the panel.
- In a round, open **ESC → CWP Settings**. Pick a category, filter with **Switches only** or turn on
  **Show descriptions** to read what each option does. Search across tabs by name, setting key or an explanation
  in your language. Cargo reminders and face-to-face reports also list the settings they need.
- **Logistics → Cargo and racks** has separate switches for diving suits, turret ammo boxes and the question at
  trading outposts. The crew keeps both kinds of gear off cargo racks by default. Suit lockers, ammunition storage
  and the rest of zoned storage still work.
- Use `!cargo status` to check free slots. At a trading outpost, `!cargo clear` lets idle crew spend up to five
  minutes moving eligible suits and ammo boxes to suitable storage. You can help. The crew asks first, leaves
  mission cargo and player belongings alone, and leaves gear in place if there is nowhere safe to put it. A
  successful clear reserves space until departure. `!cargo skip` cancels the job, reservation and reminders for
  this stop. Selecting a cargo mission can trigger one reminder.
- Open F3 and enter `cwp_board emergency`. For each emergency the board lists the lead rescuer, medicine delivery
  and transport when needed, and the time left when known. It shows who is waiting, what is blocked and why.
- **Your mods** and `cwp_mods` show how CWP handles your loaded mods. Options that require a missing mod are
  greyed out. Jobs from other mods without a profile can use the profile with the same main skill.
- Choose **Español (España)** with `!lang es` or **Español (Latinoamérica)** with `!lang latam`. Both cover crew
  dialogue, chat commands and settings. Spanish uses English for console messages with translations.

### Changed

- Emergency assignments weigh travel time, skill, likely retries and the time to hand a patient over to a medic.
  A nearby helper can still start first aid. A named medicine delivery takes precedence over a duplicate general
  supply run. Routine blood typing yields to urgent care, even on a quiet ship. Emergency blood bank checks continue.
- With Neurotrauma, the crew rechecks a sudden collapse, cardiac or respiratory arrest, stasis and key oxygen
  thresholds within the usual one-second interval. A rescuer in reach can start CPR between doses without giving
  the next dose early. Treatment refreshes that patient's assessment, including after a player gives an item.
- One rotating watch covers the ship in port and at sea. The watch can change fuel rods and help with leaks and
  fires, and takes a turret when free. A threat brings the watch back to the gun unless a life or the ship needs
  help that nobody else can give.
- An idle crewmate can walk up to you for a routine report. Alarms, calls for help and replies to your orders
  still go out immediately. The usual channel remains available when the speaker is busy or cannot reach you.
- Open a cabinet and type `!cabinet keep` to reserve it for players. The crew leaves its contents out of the
  stock count. At a Home & Harbor station the two sides keep what they need, send consumables where they are
  used and take raw materials aboard. A full station reports a lack of space.
- **Fold noise in F3** is optional and off by default. Repeated lines from the game and other mods can be folded
  when the full log is available. Errors and command replies stay visible. Check console files for account
  details before sharing them.
- The installed mod groups text files by language and leaves the test harness in the repository. Use
  `python -I tools/perf_compare.py before.log after.log --before 1 --after 1` to compare the first recorded
  performance tables from two sessions. The tool flags different ships, crew counts or time spans.

### Fixed

- Routine and directional Real Sonar pings no longer send crew to investigate an explosion. Actual explosions
  still raise alarms and crew still treat injuries from sonar.
- The treatment check and the assignment now agree on whom a bot can help. The crew avoids empty supplies and
  devices with too little charge, respects existing donor cards and recognises changes in treatment eligibility
  even when an affliction moves less than a point.
- The crew can use foam on clustered breaches again and weld small leaks from outside in calm conditions.
  A temporary threat or a moving ship can postpone a trip. The welder retries when conditions improve.
- Fuel changes can use an available rod even when another supply job is pending. Turret ammunition stocking can
  run independently of gunnery shifts and ammunition delivery. A crew change no longer strands a haul in progress.
- The final frame is counted before shutdown checks, keeping slow-frame counts and peak timing in agreement.

### Before you update

- Back up your save. For rack clearing, enable player requests, zoned storage, reshelving and work-board chores.
  A mission may need specific slots even when the free-slot count looks sufficient.
- Spanish, Japanese, Russian and Simplified Chinese still need native-speaker review. Some technical F3 output
  remains in Chinese. Use `cwp_board emergency` to inspect work in progress. The board does not issue player orders.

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
