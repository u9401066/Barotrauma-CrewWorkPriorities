# Changelog

All notable changes. Versions before 2.6.0 targeted Barotrauma 1.13; from 2.6.0 on, Barotrauma 1.15 with the LuaCs
plugin. The in-game documentation (`priorities.xml`, Traditional Chinese) has the full notes per version.
[繁體中文](CHANGELOG.zh-TW.md)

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
