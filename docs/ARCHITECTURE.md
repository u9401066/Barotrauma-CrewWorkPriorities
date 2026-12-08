# Architecture

How Crew Work Priorities (CWP) is put together, and why. What each class does, what it registers and which submodules
use it is in the generated [module index](MODULES.md); how to change things is in
[CONTRIBUTING](../CONTRIBUTING.md). [繁體中文](ARCHITECTURE.zh-TW.md)

## The short version

- CWP is a C# plugin. LuaCs compiles every `.cs` under `CrewWorkPriorities/CSharp/Shared` when the game starts; there is
  no build step for players.
- It only acts where the bots are simulated: on the server, or in single player (`Config.IsAuthority`).
- It changes bot behaviour through [Harmony](https://harmony.pardeike.net/) patches on vanilla methods (65 patches on 59
  methods in 2.15.0) and by giving bots vanilla objectives, some of them its own subclasses. It doesn't override any
  game content.
- Everything is a **feature** that registers itself: its patches, its hook, what it forgets between rounds and its
  settings. Features are isolated: one failing doesn't stop the others.
- The source has **four layers**. A folder uses its own layer and the ones below it, never the ones above.
  `tools/check-all.ps1` checks this.

## Layers

| Layer | Folders | What's in it |
| --- | --- | --- |
| 4. App | `App`, `Dev` | `App` puts everything together: the plugin, the list of features and their order, the calls from lower to upper layers, reports and the incident log. `Dev` is the test harness. |
| 3. Features | `Work`, `Teamwork`, `Combat`, `Medical`, `DamageControl`, `Logistics`, `Escort`, `Hauling`, `Exploration`, `Navigation` | What the bots do. Features may use each other. |
| 2. Crew | `Crew` | What the features share: the situation (`WorldState`, `ShipFacts`), who knows what (`Awareness`), and how the crew talks (`Speech`). |
| 1. Foundation | `Foundation` | What everything stands on: the module engine, settings and profiles, what items are good for, compatibility, measuring. It knows no feature. |

Inside an area, each subfolder is one **submodule**, for example `Combat/Turrets` or `Medical/Triage`.

**Why not finer rules between the features?** They really do depend on each other: an escort needs weapons, air, first
aid and doors, and first aid needs to know whether someone is escorting. Forbidding those uses would only hide them
behind interfaces with a single implementation. Instead, the module index lists who uses whom. It's checked on every
run, so a new dependency shows up in the diff.

**Why one namespace?** Several classes have the same name as their folder (`Escort`, `Hazards`, `Supplies`…). In C#, a
namespace with that name would get in the way wherever the class is used. The boundaries are the folders plus the check.

## What happens when

### At start-up

`CrewWorkPrioritiesPlugin.Initialize`:

1. `Wiring.Connect` hands the list of features (`ModuleList`) to the engine (`Modules`) and connects the calls from lower
   to upper layers.
2. `Modules.PatchAll` installs every feature's patches. If a vanilla method is missing in this version of the game, only
   that one patch is skipped, with a line in the console.
3. The console commands (`cwp_status`…) and the round-start hook are added, and the test harness starts if its flag file
   exists.

Once all mods have loaded, `Config.Load` reads `priorities.xml` and builds the item catalog.

### At the start of each round

`Modules.ResetAll` clears what every feature remembers. After that, the compatibility report lists other mods that patch
the same methods. It waits until then because Lua mods only install their patches at that point.

### While playing

```text
vanilla: AIObjectiveManager.SortObjectives   whenever vanilla re-ranks one bot's objectives (once a second)
 ├─ Heartbeat (prefix)
 │   ├─ Config.PollForChanges                priorities.xml was saved? Load it again
 │   └─ Modules.Tick                         each feature's hook in ModuleList's order, errors caught one by one
 │        TaskSpawner → SelfAid → PriorityRules → Armory → Gunnery → Husks → Escort → …
 └─ vanilla sorts by priority
      └─ PriorityRules (postfix on AIObjective.CalculatePriority), RepairRules, FirstAidRules, …
```

- **The order matters.** What comes first gets the bot first, so `ModuleList.cs` is the only place that decides it.
  Two patches on the same method normally have an explicit `priority`. The exception is `AIObjectiveGoTo.Act`, where
  `Travel` has to come before `Scooters`; that's noted in the list.
- **Hooks are called for every bot.** Most of them still do their work for the whole crew at once, every second or so
  (`Update()` with its own timer). Those that take the bot as a parameter work on that bot.
- **The situation** (`WorldState`) is refreshed once a second, on the first request. When that's done, `Refreshed` runs damage
  control, then the seal guard (who may seal which breached room), then the fire teams, then the damage-control dispatch.

## Main ideas

**Priorities.** A profile in `priorities.xml` lists a bot's jobs. The higher one is on the list, the higher its
priority. Vanilla still decides who does what from those priorities, so player orders and emergencies always win:

| Priority | What |
| --- | --- |
| 90 and up | Vanilla emergencies: fleeing, own wounds, being attacked |
| 60–70 | Player orders, up to three |
| 1–59 | Automatic work |

**Awareness.** Bots only react to what the crew knows: what they saw, heard, were told over the radio, read from an alarm
or noticed through skill. Anything that looks for a target should ask `Awareness.Known` or `Awareness.Knows` first;
otherwise bots become all-knowing again. `ShipFacts` holds the plain facts, known or not. Use it to detect things, not to
decide what a bot does.

**What items are good for.** `ItemCatalog` and `Weapons` classify items, modded ones included, from their components and
data, never by name. `cwp_catalog` writes out the result. Where recognition gets something wrong, `<Weapon>` in
`priorities.xml` overrides it.

**One trip at a time.** Vanilla keeps only one fetch job (`GetItem`) and one put-away job (`ContainItem`) per bot, and a
new one replaces the old one. So every trip CWP creates goes through `Managed`: it knows what the trip is for and how
important it is, and drops it when the reason is gone. How a trip ended (done, interrupted, replaced, pre-empted, timed
out) is `Managed.EndOf`; take one off a bot with `Managed.Drop`, never by removing it, so the ending isn't guessed.

**Shared owners (2.20.7).** Things every feature touches have one owner each; ask it instead of deciding yourself.
What a bot carries: `CarryLedger` (`Claim` what you hand a bot, `Release` it after; tidying gives back what nobody
claims). Where an item belongs: `Storage.HomeFor`. Where an empty or spent item goes: `Empties.Stow`. Who sits at which
turret: the gunnery planner (`Gunnery.Move` is the only way to reassign). Who is a patient and who is urgent:
`Patients.KindOf`, `InCare`, `IsUrgent` (never `TeamID`; lint R12).

**Speech.** Every line goes through `Speech.Say`, with a kind (`Talk`) and a topic (`Topic`). It handles repeats, queues
and the user's speech level.

**Settings.** Each feature's `Settings.Load(SectionReader)` reads its own element. Missing values use defaults, numbers
stay within their limits, and any attribute nobody reads is reported as a typo. Elements registered by no feature are
reported too. Saving the file reloads it within a few seconds, and `Config.Loaded` makes the bots' work start over.

**Errors.** There are three safeguards:

1. **Hooks:** the engine catches exceptions per feature. `cwp_status` shows how many there were, and the console prints the
   first three in full, then every hundredth.
2. **Patch methods:** 59 of the 70 catch their own exceptions (`ModLog.Error`) and let vanilla carry on, because an
   exception there would break vanilla code, not just CWP. The other 11 are mostly checks of a few lines. New ones
   should catch theirs.
3. **Missing vanilla methods** switch off only their own patch, and `cwp_status` reports it.

**Performance.** `Perf` times every hook and the busiest patches. `cwp_perf` shows the cost per second and the longest
single run.

## Calls from a lower to an upper layer

Sometimes a lower layer needs something from a feature. It then declares a delegate with a safe default, and
`App/Wiring.cs` connects it. The main ones (`Wiring.cs` has them all):

| Declared in | Connected to | Why |
| --- | --- | --- |
| `Config.Loaded` | `TaskSpawner.Reset` | New settings: plan the bots' work again |
| `WorldState.Refreshed` | `DamageControl.Refresh`, then `SealGuard.Refresh`, `FireFighting.Refresh`, `Dispatch.Refresh` | All are worked out from the new situation, in this order (the seal guard needs damage control's clocks, the dispatch gives its sealing job to the seal guard's welders, the fire teams read last second's damage-control jobs) |
| `WorldState.StaysHostile` | `Husks.StaysHostile` | An unconscious husk gets back up |
| `Awareness.CareThreshold` | `Patients.CareThreshold` | From which vitality on someone needs care |
| `Awareness.CaredPatient` | `Patients.KindOf`, `Passengers.Reported` | Which passengers and dwellers the crew knows of as patients (2.20.7) |
| `HomeScope.CwpStationJob` | `OnTrip`/`OnStationJob` of `Ownership`, `Refuel`, `Upkeep`, `Empties` | CWP's own trips into our station count against `stationhands` |
| `Speech.Replaced` | `Kills.Replaces` | Our kill line replaces vanilla's |

Add one only if moving the shared part down doesn't make sense. A fact usually belongs in `Crew`, and a decision in the
feature that makes it. That's how `ShipFacts` was split off from `DamageControl`, and `MedicDuty` from `WorldState`.

## Files

- **Names:** `Type.cs` is a class's main file, and `Type.Part.cs` holds one part of it. All parts are in the same folder.
  In classes split over several files, settings are usually in `Type.Settings.cs`. Small related types can share a file
  named after one of them.
- **Length:** at most 400 lines. If a file grows beyond that, split it by what its parts do. For an exception, add
  the file and the reason to `tools/structure.txt`.
- **Summaries:** every class has a `/// <summary>` saying what it's for, and so does each part of a split class. The
  module index is built from them.
- **Static fields:** don't let a static initializer read another field in a different file. LuaCs doesn't guarantee the
  order of the files, so the other field might not be set yet.

## Where do I find…?

| To change | Look in |
| --- | --- |
| what a bot does next, and how important each job is | `Work/Scheduling`, `Work/Priorities` |
| what a bot carries and wears | `Work/Loadout`, `Logistics/Equipment`, `Logistics/Outfit` |
| which weapon a bot chooses | `Combat/Armory`; recognising weapons: `Foundation/Items/Weapons.cs` |
| who goes to the turrets, battle stations, boss fights | `Combat/Turrets`; who sits where: `Gunnery.Planner.cs` (the seat assignment, pure), `Gunnery.Lead.cs` (the lead enemy, "can aim"), `Gunnery.Sector.cs` (the watch's turret, the second gunner), `Gunnery.Plan.cs` (battle stations), `Gunnery.Fight.cs` (`Move`) |
| what the turrets cover outside (fields of fire, weapon kinds), before a hostile keeps someone aboard | `Combat/Turrets/FieldsOfFire*.cs` |
| who treats whom, and in which order | `Medical/FirstAid`, `Medical/Triage` |
| who is a patient, who is urgent (crew, players, passengers, dwellers, a mission's people) | `Medical/FirstAid/Patients.Kinds.cs`, `Patients.Urgency.cs`, `Patients.Mission.cs` |
| CPR, life-savers first, saying why nobody treats, the rescue-mission reminder, the medic kept from the guns | `Medical/FirstAid/Resuscitation*.cs`; an arrest in the forecast: `Medical/Triage/Triage.Arrest.cs`; surgery for passengers: `Medical/Surgery/Surgery.Outsiders.cs` |
| who is seriously ill whatever the vitality (Neurotrauma's vital signs), who is taken off duty | `Medical/Triage/Triage.Neurotrauma.cs` (the classifier), `Medical/Casualty` |
| the medic's health scanner and its battery | `Medical/Supplies/HealthScanner*.cs`, `Logistics/Recharge` |
| what the medic tells the crew (diagnosis, the crew report, missing medicine), standing by with nothing to give | `Medical/Briefing` (`MedBrief`, `AIObjectiveStandBy`); one patient's line: `Medical/Knowledge/MedicalKnowledge.Brief.cs` |
| radiation sources aboard our own sub (who keeps out, who may go in) | `Exploration/Hazards/Hazards.Aboard.cs`, `AIObjectiveLeaveHazard` |
| what CWP expects of Neurotrauma (checked every round) | `Medical/Neurotrauma/NtContract.cs`, `NtBridge.Probe` |
| who hurt whom (the injury log, friendly fire) | `Combat/Kills/InjuryLog.cs` |
| how many bots fire at one hostile inside the sub, the line of fire in a crowded room | `Combat/CloseCombat/CloseCombat.Shooters.cs` (with `Lanes`, `Risk`) |
| treatment beds, surgery (Neurotrauma) | `Medical/Surgery`; the data: `medical.xml` `<Station>`, `<Bed>`; who goes: `Surgery.Needs.cs` (`Decide`), `Surgery.InPlace.cs` (what is done first); the drag: `AIObjectiveToBed`, `Surgery.Grip.cs` (keeping hold by vanilla's drag rules, hatches, ladders); operating: `Surgery.Planner.cs` (what), `Surgery.Steps.cs` (the step machine), `Surgery.Operate.cs` (who, gates, close-up), `Surgery.Operating.cs` (using and loading the items), `AIObjectiveOperate`; the data: `<SurgeryRules>`, `<Open>`, `<Operation>` (`<Do loaded>`, `awake`) |
| leaks, repairs, the reactor | `DamageControl` |
| which fuel rod goes in (leftovers first, beside the old one), burning leftovers up, putting pulled rods away | `DamageControl/Reactor`: `ReactorFuel.Pick.cs`, `ReactorFuel.Burn.cs` (`WantsToBurn`), `ReactorFuel.BurnUp.cs`, `ReactorFuel.Stow.cs` |
| who is sent to seal which breached room, and how many (hostiles in or at the room, welders per room, ballast that waits) | `DamageControl/SealGuard` (`SealGuard.Rules.cs`: the pure rules; enforced in `TaskSpawner.FixLeaksValidPostfix` and `RepairRules`) |
| a breach the welders don't reach (the beam's real reach, water, foam, welding from outside, telling the crew) | `DamageControl/Repairs`: `WeldReach.Rules.cs` (the arithmetic and the choice), `WeldReach.cs` (the reach a bot is told), `WeldReach.Verdicts.cs` (what is decided and held), `AIObjectiveOutsideWeld`; a weld that makes no progress: `WeldWatch` |
| where things are stored | `Logistics/Storage`: `Storage.Plan.cs` (each kind's main cabinet), `Storage.Home.cs` (`HomeFor`, asked by every put-away path), `Storage.Gather.cs` (gathering), `Storage.Refill.cs` (does a shelf really refill) |
| what a bot carries and who wants it, what tidying gives back | `Logistics/Equipment/CarryLedger*.cs` (entries, claims, orphans, freeing a slot); the fallback reasons: `Logistics/Storage/Tidy.Kept.cs` (`KeptWhy`); the locked sidearm: `Combat/Armory/Sidearm.Lock.cs` |
| where spent tanks, cells, rods and fuel tanks go (refill, recycle, the empties bin) | `Logistics/Empties`: `Empties.Plan.cs` (the one decision), `Empties.Routine.cs` (the daily pass), `Empties.Bin.cs`, `Empties.Recycle.cs` |
| home upkeep: the overhaul while docked, the upkeep round, the station's restock | `Logistics/Upkeep`; machine swaps: `Logistics/Refuel`; the overhaul's repair hook: `DamageControl/Repairs/RepairRules.Overhaul.cs` |
| escorts: getting ready, following, fighting outside | `Escort/Objective` (the states), `Escort/Order` (the order itself) |
| wrecks, ruins, beacon stations | `Exploration` |
| doors, getting stuck, the way back to the sub | `Navigation`; coming aboard from a wreck or ruin: `Navigation/Return/Stranded.cs`; following into a site from the water: `Exploration/Travel/Travel.Outside.cs` |
| how a managed trip ended | `Work/Scheduling/Managed.Endings.cs` (`EndOf`, `Drop`) |
| what bots know | `Crew/Awareness` |
| what bots say | `Crew/Speech`, and the feature that says it |
| a setting | the feature's `Settings` class, and its notes in `priorities.xml` |
| which methods are patched | the feature's `Register()`; all of them: `tools/patchlist.txt` |
| a test scenario | `Dev/DevTest.Scenarios.cs` (the list) and the file named there |

## More decisions, and why

- **Objectives instead of direct control.** Bots get vanilla objectives (or subclasses of them) rather than being steered
  directly. Vanilla then still handles interruptions, player orders and emergencies.
- **Text patches have their limits.** Patches mostly find their target by name, so the compiler doesn't notice when it's
  missing or its signature has changed. That's why `check-all.ps1` compares every target, its argument types and the
  names of the injected parameters with the installed game.
- **Two sets of references.** LuaCs compiles mods against the game version it ships, which can be older than the
  installed one. Every check builds against both. Where a signature differs, the call goes through reflection in
  `Foundation/Compatibility/Compat.cs`.
- **Reading what the mod registers.** `patchlist.txt` used to be maintained by hand, and a patch could name the wrong
  class without anyone noticing. Now it's generated from the `Register()` methods, and the check also finds a patch
  whose class and method don't belong together. The compiler accepts that mistake, and the patch then fails to load.
- **Refactoring is checked in the compiled code.** `inspect.ps1 compare` checks whether two builds do the same thing,
  method by method (see [TESTING](TESTING.md#checking-a-refactoring)). The split into submodules in 2.15.0 was checked
  this way: 2361 of 2385 methods were identical, and each of the other 24 is a deliberate change.
