# Notes on vanilla behaviour

Things about Barotrauma and LuaCs that have already caused bugs in CWP, or cost a lot of time. They come from the
decompiled game (1.15.33.2 unless noted otherwise; 1.15.34.1 changed none of the server code they're about) and from
tests. Vanilla can change at any time, so check the code
before relying on one of these. [繁體中文](VANILLA-NOTES.zh-TW.md)

To read a class yourself: `ilspycmd -t Barotrauma.AIObjectiveGoTo DedicatedServer.dll`

**Where do these notes come from, and where does CWP's code meet the game it describes?**

```mermaid
flowchart LR
    subgraph N["Where a note comes from"]
        OS["Official source<br/>FakeFishGames/Barotrauma (preferred)"]
        DC["Decompiled installed DLL<br/>(cross-check, not in the repo)"]
        TL["Live runs and play logs"]
    end
    OS --> VN["This page +<br/>REFERENCES rows"]
    DC --> VN
    TL --> VN
    VN --> CS["CSharp/Shared: every .cs,<br/>any folder depth"]
    CS --> LC["LuaCs compiles at game start<br/>against its own copy of the game"]
    LC -->|"call only in the installed game"| F1["Compilation failed:<br/>none of CWP loads"]
    LC -->|"call only in LuaCs's copy"| F2["MissingMethodException<br/>in play"]
    LC -->|"in both"| OK["Runs; Lua mods add their<br/>patches only at round start"]
    TB["build.ps1 against both reference sets,<br/>bindcheck.ps1, Compat for calls that differ"] -.->|"catch it offline"| LC
```

**Before relying on one of these notes, what do I check, and when do I stop?**

```mermaid
flowchart TD
    A["A note here says vanilla does X"] --> V["Note the game version it was read in"]
    V --> R["Read the class again: the official source,<br/>or ilspycmd on the installed DLL"]
    R --> S{"Still the same?"}
    S -->|"no"| U["Stop the code change: update the note<br/>(and its REFERENCES row) first"]
    U --> C
    S -->|"yes"| C["Write the code; cite the source (// Ref Rn)"]
    C --> G{"Seen in a round?"}
    G -->|"not yet"| NS["Say so in the note<br/>(as the 2.22.4 section does)"]
    G -->|"yes"| OK["The note stands"]
```

## LuaCs

- **Since 1.15.34.1 the game loads code mods itself.** LuaCs 1.0.121 is a Workshop plugin (`PluginInfo.xml`), and the
  game's files no longer contain LuaCs, so a game update doesn't remove it. After an update, run `publicize.ps1` before
  `check-all.ps1`, which fails while `tools/work/pub` is from another game version.
- **LuaCs compiles mods against its own copy of the game,** which can be older than the installed one (LuaCs 1.0.120
  had 1.15.24 with 1.15.33.2 installed; 1.0.121 has 1.15.33.2 with 1.15.34.1 installed). If a call exists only in the installed game, the mod doesn't compile, and then
  *none* of it loads (2.6.0). If it exists only in LuaCs's copy, you get a `MissingMethodException` in play. That's why
  everything is built against both, and the binding check is run. Use `Compat` for calls that differ.
- **Every `.cs` in `CSharp/Shared` is compiled, at any folder depth.** The order of the files isn't guaranteed, so a
  static initializer must not read another field in a different file.
- **Old files are compiled, too.** If moved or renamed files stay in the installed mod, their types are defined twice.
  `install-to-game.ps1` removes them.
- **LuaCs adds** `global using` lines for `Barotrauma`, `Barotrauma.LuaCs`, `Barotrauma.LuaCs.Compatibility` and
  `System.Reflection`, and replaces `GameMain.LuaCs` with `LuaCsSetup.Instance`. `build.ps1` does the same.
- **LuaCs compiles with its own Roslyn** (4.14 in LuaCs 1.0.125), not with the SDK's. The two can read the same line differently, so `build.ps1`
  compiles a second time with LuaCs's (`tools/luacsc`). Without that, 2.26.0 passed every check and did not load.
- **Lua mods install their patches when the round starts.** Before that, you can't see which methods they change.
- **Texts in a language other than the game's** are reachable through `TextManager.TextPacks[language]` (public), but
  reading `TextPack.Texts` of a pack that isn't loaded loads it on the spot, with a console line per file. Going through
  every pack of another language loads all of vanilla's text files for it. `Lines` (2.21.0) only looks at CWP's own packs
  and caches per language and id.

## Objectives and orders

- **One trip at a time:** `AddObjective` removes all other objectives of the same type (such as `ContainItem`). For types
  that allow several (such as `GetItem`), it removes the first one if `IsDuplicate` says it's the same, which by default
  only compares their option. So a second trip usually replaces the first. Always use `Executor.Trips` (2.22.7; `Managed`
  before): with `<BoardFixes jobswave2>` it refuses a trip that would silently drop another job's live objective (Ref R78).
- **Loading and cleaning up need no report:** `AIObjectiveLoop.RequireReports` is false in `AIObjectiveLoadItems`,
  `AIObjectiveCleanupItems`, `AIObjectiveChargeBatteries`, `AIObjectivePumpWater` and `AIObjectiveGardening`, and only
  `FindTargets` and `AddTarget` ever read `ReportedTargets` (IL of 1.15.41, server and client). What is put on that list, or
  left out of it, changes nothing for them; a target is refused in their `IsValidTarget`.
- **`AIObjectiveGoTo` clears `SelectedSecondaryItem` every frame** (unless it's a ladder), but not `SelectedCharacter`:
  a bot can walk anywhere while still dragging someone.
- **A parent waits for its sub-objective:** a non-concurrent objective with a sub-objective runs only that one; its own
  `Act` isn't called, and its `CheckObjectiveState` only runs once it has none. A sub-objective that can't be completed
  (`Abandon`) abandons its parent (`AbandonWhenCannotCompleteSubObjectives`, on by default). `OnSelected` calls `Reset`,
  which drops every sub-objective (a rescue also lets go of its patient).
- **Only the top-level objective hears that it was deselected:** `AIObjectiveManager` calls `OnDeselected` on the old
  top-level objective; loops such as first aid don't pass it on. A medic sent to a fire while dragging a patient keeps
  dragging them unless something else lets go.
- **But a loop swapping its own sub-objectives does:** `SortSubObjectives` calls `OnDeselected` on the sub-objective that
  lost first place. When first aid switches to a more urgent patient, `AIObjectiveRescue.OnDeselected` lets go of the
  one being dragged at once, on a ladder too (`Reset` and `OnAbandon` clear `SelectedCharacter` as well).
- **A loop's objectives have no `SourceObjective`:** `AIObjectiveLoop.CreateObjectives` (first aid's `RescueAll`, repairs,
  leaks…) adds them with `subObjectives.Add`; only `AddSubObjective` and `TryAddSubObjective` set `SourceObjective`. So
  `rescue.SourceObjective is AIObjectiveRescueAll` is never true: in 2.19.0 and 2.19.1 every bed hook on the rescue
  checked that, did nothing, and no transfer ever started (live run 132). A rescue some other objective added (an
  escort's) has that objective as its source.
- **The rescuer drags the patient off to fetch an item:** `GiveTreatment` adds its `GetItem`, then selects the patient for
  CPR; the `GetItem` walks to the cabinet with the patient in tow, by any way, flooded rooms included.
- **`GetItem` decides it's done by the inventory's own slots:** after taking the item, `CountItems` counts
  `Inventory.AllItems` (the slots, not what is inside a toolbelt or bag), while `CheckInventory` searches containers too
  (`FindItem(…, recursive: true)`). When the two disagree it starts over (`ResetInternal`) instead of completing. Three
  operations stood still behind a sub-objective in live run 132; that this was the one isn't proven (the log didn't show
  sub-objectives then). Don't wait for a vanilla fetch to finish: check what is carried yourself (`AIObjectiveOperate`
  does, with its fetches running alongside and a time limit).
- **First aid drags a patient to a cabinet:** with nothing to give but CPR useful, `AIObjectiveRescue.GiveTreatment` adds
  its item search and selects the patient for CPR; the next frame the search walks off, still holding them.
- **Dragging lets go across a wall or floor, and pulls hard only on a ladder** (`HumanoidAnimController.DragCharacter`):
  off a ladder, each frame and for each hand, `Submarine.CheckVisibility` from the hand to the patient's forearm (in the
  sub's own coordinates, platforms and open doors don't count): anything in between and it calls `DeselectCharacter`. It
  then pulls the patient by the forearms to its hands, and the patient ignores platforms only as the carrier does. While
  climbing it skips that test, pulls the torso and forearms to the carrier's torso with force 5000 and makes the patient
  ignore platforms. A bot climbing down a hatch faster than the body comes steps off the ladder and leaves it lying
  across the hatch (live run 133: 1.4 m above the carrier for 8 s, then dropped). `CanInteractWith(character)` is no
  guide: it measures 200 px and caches `CanSeeTarget` (any limb, from the head) for a second, so a grab from below the
  hatch succeeds and is undone the same frame. Unless it can run while dragging, the dragger can't walk away from the
  body either: moving away scales its movement by `1.5 − distance` (m).
- **Two ways to a priority:** main objectives are ranked through `CalculatePriority`, but the sub-objectives of loops
  (repairs, leaks) through `GetPriority`. A patch on only one of them misses half the cases.
- **A loop's priority stays below 60:** without an order, `AIObjectiveLoop.GetPriority` takes the larger of its target
  priority and its current sub-objective's and maps it (plus devotion) onto 0–59 (90 for first aid on oneself). First aid
  for a patient dying at 86 is about 56–59 as a whole. CWP's `PriorityRules` then sets a managed bot's whole first aid
  from its profile instead (the medic's first task: 59; 59.75 with someone down), so an automatic objective at 59 (the
  blood bank's emergency draw) only comes first while first aid is held below it (`BloodBank.HoldsFirstAid`).
- **Reports:** loop objectives without an order only work on reported targets. Vanilla bots report a damaged device only
  below half its repair threshold (usually about 40%), so worn devices were never repaired. They also skip targets they
  once failed to reach.
- **Orders made in code** need `.WithManualPriority(CharacterInfo.HighestManualOrderPriority)`. Otherwise their priority
  is 0, and they never run.
- **An order the bot finishes itself comes back next round:** `AIObjectiveManager.DismissSelf` takes the order off the
  manager and tells the clients, but `CharacterInfo.CurrentOrders` keeps it; `SaveOrderData` saves that list and
  `ApplyOrderData` gives it again at every round start. Only `Character.SetOrder` with the dismissal removes both (what a
  player's dismissal does; CWP: `Haul.OrderDone`).
- **A loop keeps a sub-objective for every target it knows** (`AIObjectiveLoop.CreateObjectives`), not only for the one it
  is on: "some objective of this bot targets the item" doesn't mean the bot is on it. Ask the `CurrentSubObjective` chain
  of its `CurrentObjective`.
- **Repeating an order:** `SetOrder` removes the old order *before* it calls `CreateObjective`. Don't look in
  `CurrentOrders` for the objective that's running.
- **Outside, `FindSafety` gets priority 80.** The exception is a bot with a diving suit (or immune to pressure, with
  enough oxygen) that has a go-to or return order, is rescuing someone, is fighting or is exploring. Our own orders that
  work outside aren't on that list, so they have to be handled (`Escort.KeepsOut`).
- **`AIObjectiveGoTo` counts a room as reached by distance alone,** even through a wall. Objectives can also allow extra
  distance when the bot is swimming or outside. If the bot really has to be inside, use `requiredCondition` to check
  `CurrentHull`.
- **Following takes shortcuts through hatches:** within 5 m of an opening, a following bot may use *any* submarine's. It can
  leave through a hatch and go straight back in (`SeekGaps`).
- **Interrupted tidying drops things:** `AIObjectiveCleanupItem` drops what it's carrying if it's interrupted, even in an
  airlock.
- **`AIObjectiveContainItem` takes any matching item,** including the oxygen tank from the suit the bot is wearing. Get
  the right item first, then move it.
- **Scooters:** on the way to anything more than 5 m away, go-to takes out the scooter, while combat keeps drawing the weapon
  again. Both run in the same frame, and the bot keeps switching.
- **The answer to an order has no id** (`AIObjectiveManager.SetOrder(Order, bool speak)`, at the end): when an objective
  was made, `speak` is true and the bot is on the player team, it says `TextManager.Get(IsAllowed ? "DialogAffirmative" :
  "DialogNegative")` with no identifier, picked at random (not by personality). So `Speech.Replaced`, which works on
  ids, can't catch it; the seam is a prefix (`speak = false`) and a postfix on `SetOrder`. A bot captain's orders add a
  second answer with the id `ReceiveOrder.<order>`.
- **Personality traits are saved.** `CharacterInfo.PersonalityTrait` is drawn once when the character is created
  (`NPCPersonalityTrait.GetRandom` on the name and head tags, weighted by `commonness`), saved as `personality="<id>"`
  and loaded back; an unknown id leaves it null. Its setter is public, so writing it changes the save: CWP only reads
  it (a round-only override lives in CWP). Eight traits in vanilla (professional, laid-back, rude, tough; joker, broken
  English, fearful, crazy at half the commonness); `DisplayName` is localized (zh-TW 放鬆 for laid-back). Broken English
  may only use conversations tagged `brokenenglish`.
- **Never change objective lists from code a vanilla loop can reach.** `WorldState.Refresh` is called from inside
  `AIObjectiveRescueAll.IsValidTargetForAI` (that is, inside `AIObjectiveLoop.UpdateTargets`), and `SortObjectives`
  re-enters every prefix on it. Adding or removing objectives there skips or doubles entries in vanilla's index loops or
  throws "collection was modified" outside any CWP catch. The board decides in `Compute` and applies in the
  `SortObjectives` prefix; to re-rank now, set `HumanAIController.SortTimer = 0`.
- **`AIObjective.OnDeselected`** runs when the current objective changes (a reflex, an order, a higher priority), from
  `AIObjectiveManager`; the warden uses it to swap a rod before it walks away.
- **An objective's `Selected`, `Deselected`, `Completed` and `Abandoned` events fire once** (`AIObjective`): vanilla
  clears the subscribers right after raising each one, so a listener has to subscribe again (2.21.3's leases do it once a
  second, outside vanilla's loops). They are raised inside `GetCurrentObjective`, `SortSubObjectives` and the
  `IsCompleted`/`Abandon` setters, so a handler must not change objective lists. `AIObjectiveManager` sets the new
  `CurrentObjective` before it calls `OnDeselected`/`OnSelected`: in a `Deselected` handler, `CurrentObjective` is
  already what replaced it.

- **A bot's AI doesn't run while it is out cold or stunned** (1.15.40.0, 2.22.0): `AICharacter.Update` returns before
  the AI controller when the bot is dead, unconscious, incapacitated (paralysed) or has `Stun > 0`. So
  `SortObjectives` and CWP's `Heartbeat` never run for it: anything CWP keeps per bot and steps from the module tick
  (the casualty machine) has to be dropped or paused from a per-second pass, or it times out unseen.

## Position, movement and doors

- **In a hatch, part of the position can be missing:** for a moment, `Submarine` is set while `CurrentHull` is `null`.
  `SimPosition` is then relative to the sub. Use `WorldPosition` for lines of sight and distances.
- **Characters far from all players** are switched off, and `CurrentHull` isn't updated. Use
  `CurrentHull ?? AnimController.CurrentHull`.
- **There's no path between submarines.** From inside a wreck, vanilla doesn't find a way to anything outside.
- **Corners:** vanilla counts a waypoint as reached when the bot is still half a body away, and then turns. In an opening,
  the body can press against the edge. This can last until something else moves it.
- **Level waypoints can be inside your submarine** where the sub is resting on them. When choosing a place outside, check
  that `Hull.FindHull` finds nothing there.
- **Buttons:** to open a door, vanilla uses the closest button connected to it in any way, even if it works a different
  door too. Most buttons toggle, so when two bots press the same one, they cancel each other out. If a hatch's motion
  sensor sends `set_state`, the hatch closes again as soon as nobody is in range. In an interlocked airlock every lever
  reaches both hatches through its logic gates, so "connected in any way" includes the other door's lever: pressing it
  opens one hatch and shuts the other.
- **Halfway through a hatch the character is in no sub:** `Ragdoll.FindHull` sets `Submarine` from the current hull,
  so `Submarine == null` as soon as `CurrentHull` is. It doesn't mean "clear of the sub".
- **Just out of a breach a character still counts as aboard** (1.15.40). When a character leaves its hull,
  `Ragdoll.FindHull` returns early, keeping `CurrentHull` and `Submarine`, while a gap of that sub is within 150 px
  (or a limb touches one of the room's gaps). A swimmer just outside a breach is therefore "in the sub". To tell who is
  really in the water, compare `WorldPosition` with the hull's `WorldRect` (2.22.0.2's `FiringLanes.Exposed`).
- **Loose items never block characters.** Their bodies don't collide. If a bot gets stuck where something is lying, the
  cause is something else, such as a gap or a trap.

## Simple physics

- A bot far from all players enters *simple physics* if it's conscious (`SimplePhysicsEnabled`). The default distance
  is 20 m indoors and 100 m outside.
- `HumanoidAnimController.UpdateAnim` then returns early. **Dragging does nothing,** and the bot moves as a simple
  collider.
- **On a server with no players, this applies to every conscious bot.** Movement, dragging and fight tests then don't show
  what players would see. See [TESTING](TESTING.md#which-physics).
- In the game, this affects bots rescuing someone far away from you. `<OutsideRescue fullphysics>` prevents it.
- **Dragging in water:** vanilla pulls only on a forearm and slows down the farther the body is behind: to half speed at
  1 m, and to a stop at 1.5 m. `<OutsideRescue grip>` also holds the torso, as vanilla does on ladders.

## Combat and weapons

- **Ammo requirements** may be written with `items=` or `tags=`. Only the requirement with `type="Contained"` is for
  ammo. Slots for flashlights or scopes aren't.
- **A blocked shot makes the bot move closer.** Several bots then end up in the same place. In `Engage` a ranged shot
  blocked by a friend shrinks the follow distance from 1000 px to `BlockedDistance` (300–390 px), so a held shooter walks
  up to the fight; 2.21.3's standoff keeps it at `standoffrange` instead.
- **A shot held by vanilla never reaches `UseWeapon`.** `AIObjectiveCombat.Attack` ray-tests (`PickBodies`) to the enemy;
  a friendly limb sets `isAimBlocked` and returns before `UseWeapon`, and `Update` clears the flag every frame. A
  prefix on `UseWeapon` never sees these holds; 2.21.3 records them in a postfix on `Attack` (`holdsee`). `Act` runs the
  weapon (→ `Attack`) before moving (→ `Engage`), so an `Engage` patch sees the same frame's flag.
- **A Retreat set from outside ends by itself.** `Mode` has a private setter; `AllowCoolDown` is true as soon as `Mode`
  differs from `initialMode` (and always for an objective born Defensive), then `coolDownTimer` (10 s) runs down and the
  objective completes. A fight loop's combat that ends this way drops the enemy from the loop's targets. And
  `AddCombatObjective` replaces the top-level combat when the old one isn't Offensive (or the new one is) and the old
  enemy is 3 m or more from the new one. So a "step aside" must be a latch per bot and enemy, applied again each frame,
  with the first mode given back when it ends (2.21.3's stand-aside).
- **Vanilla backs off on its own only in one case:** Offensive, a good ranged weapon, the enemy within 3 m and room on
  one side (`BackOff`, a local function the decompiler loses; read it in IL). Otherwise a held shooter stays put.
- **The combat follow is private.** `ConcurrentObjectives` is true; the follow is the private `followTargetObjective`,
  removed by the private `RemoveFollowTarget()`, and `Engage(float)` is private. With a player's go-to or wait order the
  combat follows the order; Defensive means Retreat.
- **Top-level combat ranks 91–100 by distance; an intruder fight loop is capped at 59 unless ordered.** One Offensive
  combat sub-objective per target, the highest first (`SortSubObjectives`, which calls `GetPriority` directly, so a
  `GetPriority` postfix sets both the result and `Priority`). `AIObjectiveFightIntruders.GetTargetPriority` is 0 for a
  non-security bot whenever any active crew member `IsSecurity`, players included. `AIObjectiveLoop.CreateObjectives`
  doesn't set `SourceObjective`: a loop's sub-objective is "not in the manager's objectives and not an order's".
- **Weapons are chosen again every second** (a constant). With no usable weapon a bot retreats, or on the offensive in
  its own sub goes to find one; `TryArm` sends an Offensive bot whose best weapon has a combat priority below 30 to fetch
  another when the enemy is more than 3 m away, so a weak melee weapon helps only up close.
- **A Team2 human in our sub isn't friendly.** `SpotEnemies` / `ReportProblems` add a combat on sight (Offensive or
  Defensive for every visible intruder when no combat runs).
- **`Submarine.MainSubs[1]` isn't only PvP** (1.15.40). `SubmarineEncounterMission` sets `Submarine.AnotherMainSub`
  (= `MainSubs[1]`) to its enemy sub when the slot is free, so "a second main sub" also means an enemy-sub mission. PvP is
  the game mode (`PvPMode`, internal; its preset `GameModePreset.PvP`).
- **A wall section stops a projectile until it is destroyed** (1.15.40). `Structure.SectionBodyDisabled` is
  `damage >= MaxHealth`; `UpdateSections` builds a collision body for every other section, so a leaking section (a gap
  from 10 % damage, `SectionIsLeaking`, open up to 0.75) still blocks shots. A projectile that touches the sub's body
  looks for a wall or item body at that point (`Projectile.ShouldIgnoreSubmarineCollision`) and flies on only where
  there is none: through a fully destroyed section, or outside the hull. The coilgun bolt removes itself on impact.
- **A suited bot's find safety may path outside.** `AIObjectiveFindSafety` gives its go-to `AllowGoingOutside` when the
  bot is protected from pressure (or in an airlock); every other go-to keeps inside nodes only when it starts inside.
  On 12-17 two welders took that way out and were shot by an enemy sub; 2.22.0.1 (`<CombatFixes stayinside>`) refuses
  outside nodes while an armed hostile craft is near.
- **Vanilla welds a hull breach from inside.** `AIObjectiveFixLeak`'s go-to ends on a waypoint in a room linked to the
  gap and requires the bot to be in such a room; only CWP's `AIObjectiveOutsideWeld` goes out.
- **A welder in water steers by hand, not along waypoints.** `RepairTool.CrewAIOperate`, in water, steers straight
  at the gap while it is farther than 0.75 × the beam's reach and sideways along it when close (`SteeringManual`, no path
  nodes). Through a section that is broken through this can carry the bot out of the hull, which a path-node rule never
  sees; 2.22.0.2 (`<CombatFixes stayholes>`) turns such a bot back to its room while the stay-inside window is open.
- **Vanilla's own check before a shot is one ray** (`AIObjectiveCombat.Attack`): from the weapon to the enemy's position,
  against friendly limbs, once the barrel points within 45° (plus the bot's inaccuracy) of the enemy. Nothing limits how
  many bots fire at one enemy, in whatever room. CWP's close combat tests the real cone and lets only a few fire at one
  hostile inside the sub (`<CloseCombat roomshooters>`).
- **Any item with a combat priority is a weapon to a bot, tools too:** `GetWeaponPriority` takes every `ItemComponent`
  whose `CombatPriority` is above 0, a `RepairTool` as well (a welder, a cutter; only its `UsableIn` is checked). A bot
  left with no weapon component at all says so and switches to `CombatMode.Retreat` (`TryArm`), unless it is on the
  offensive aboard its own team's sub (an intruder fight), where it goes to find a weapon instead. So a tool counted as
  no weapon makes an unarmed bot back away.
- **Fighting intruders ranks 100 or 0, then at most 59:** `AIObjectiveFightIntruders.GetTargetPriority` is 100 for
  security, for an order, or when no security officer is aboard, else 0 (CWP lets a profile that lists the fight join in);
  as an `AIObjectiveLoop` it is then capped at 59 for anything not ordered, so a CWP job at 59.15 (the damage-control
  dispatch) or 59.2 (battle stations) outranks it. The seal guard raises one armed bot's fight to 59.75.
- **Unconscious monsters usually aren't targets.** Vanilla's intruder objective drops them unless they regenerate by
  themselves, and `WorldState.IsHostile` doesn't count them either (except husks, which get back up). Monsters are often
  unconscious just before they die. To find out who killed what, decide in a prefix on `Character.Kill`.
- **Distant monsters are switched off.** On a server without players they don't move, so turrets hardly ever fire.
- **A turret's rotation limits are world angles.** `Turret.IsWithinAimingRadius` compares `-atan2(dy, dx)` (y up, so
  straight down is +90°) with `minRotation..maxRotation`. A flipped turret's limits are turned once when it loads
  (`FlipX`/`FlipY`); the item's own rotation isn't added. Top turrets are 180–360, flipped ones underneath 0–180.
- **A fixed turret hardly ever passes the arc test.** The depth charge tube has `rotationlimits="90,90"` (straight
  down), so `IsWithinAimingRadius(Vector2)` is only true exactly on that line (only the overload with a target size
  treats a fixed barrel as a line through a box). Gunnery's threat survey uses the first one, so it never counts depth
  charges; CWP's fields of fire use a cone instead.
- **Turret reach is `AIRange`:** 3500 px (35 m) by default, 2000 for the depth charge tube. That's where bots fire;
  the sonar sees much farther (about 100 m), so a contact on the sonar is usually far out of reach.
- **Some creatures never show on the sonar** (`CharacterParams.HideInSonar`). 2.21.3 doesn't count them as "seen on the
  sonar" (`<StationFixes sonarhide>`); the periscope, sight and hearing still see them. Only the member was checked (by
  reflection and the binding check): vanilla's `Sonar` wasn't in the decompiled set.
- **`AIRange` is neither saved nor synced** (`IsPropertySaveable.No`, not `[Editable]`): a change lives in memory only.
  Every other reader (battle stations, `WorldState.Threats` at `AIRange × 1.1`, the threat survey) sees whatever it is
  at that moment, so far fire raises it only inside one `CrewAIOperate` call and sets it back in a postfix and a
  finalizer.
- **`Turret.CrewAIOperate` drops a far target in the same call.** Its character loop picks targets within 100 m, but
  aims only within `AIRange × OffsetOnSelectedMultiplier`; beyond that (l.1720-1724) it sets `aiFindTargetTimer = 0.2`
  and calls `ResetTarget()` before returning, so the next prefix sees `currentTarget` null. The item loop uses the same
  range, the wall and ice-spire branch `AIRange + 1000`, and the firing ray reaches only that range too. A raised range
  therefore extends walls and target items as well: the far trigger holds everything that isn't the flagged hostile.
- **A round's speed is the turret's launch impulse plus the round's `launchimpulse`** (in m/s); its life is the
  shortest delayed status effect that removes it (or sets condition ≤ −100). Flak bursts within about 0.25 s. A turret's
  ammo box only spawns the projectile when it fires, so before the first shot the round is read from the content.
- **Every turret shot is launched on the server, in `Turret.TryLaunch`** (1.15.40). A player's trigger (`trigger_in`
  from the periscope or controller) calls `item.Use`, or `TryLaunch` directly for a turret that isn't character-usable
  (the pulse laser); a bot fires the same way through `CrewAIOperate` → `SetInput(Shoot)` → the controller. `TryLaunch`
  sets `tryingToCharge`, returns false at once on a client, then checks reload, charge and power before it takes ammo or
  power; `Launch` creates the network event. So a prefix that returns false on the server cancels the shot with nothing
  spent and nothing to sync, and keeping `tryingToCharge` true keeps the charge (2.22.0.2 `<CombatFixes playerguard
  turretlane>`).
- **The pulse laser is a hit-scan beam with a blast at the end.** `pulselaser.xml`: one charged shot (1 s),
  `MaxAngleOffset` 10° (a bot fires once the barrel is within 10° of its aim point), the bolt `hitscan="true"` (reach
  `HitScanMaxRange`, 50000 px by default) and an `Explosion` of range 150 px (1.5 m) on impact. A miss keeps going far
  past the target, so a gate that only looks from the turret to the target (plus a margin) leaves the rest of the beam
  open.
- **CWP's own auto reinforcement counts as an order.** `Escort.HasActiveOrders` includes a bot sent by CWP's
  reinforcement (`Escort.AutoOf`, not on standby). 2.22.0.1's stay-inside exemption therefore called it 「玩家的命令」;
  2.22.0.2 labels it as the crew's own sortie and holds it while the charge lies in an unguarded turret lane. 2.22.6.1
  (`<IncidentFixes ownsortie>`): the board's sweep parks a boarding or extract lease only on a real player order
  (`Escort.HasPlayerOrders`, which leaves the auto escort out); on 12-18 the old test parked the board's own cover as
  「玩家命令」 and pulled seven bots in 3 s. The same switch wires the roster's `Roster.Ordered` to `HasPlayerOrders` for
  the holder of a live boarding or extract lease (`Leases.HoldsOwnSortie`), so its row stays assignable and it still bids
  on its own key; the sweep alone left the next solve handing the cover on as 「沒出價」.
- **Waypoint IDs at runtime are not the file's.** On K-01 Nautilus (workshop 2777383405) runtime waypoint IDs were the
  `.sub` file's ID + 57 (matched through the gunnery-room nodes), so `#1262→#1263` in a log is file 1319→1320: an outside
  chain 0.1–0.4 m under the 25° shell plating, right under the lower-left pulse laser. Read a sub's file with this offset
  in mind (it depends on what was created before the sub loaded).

## Tools, suits and medicine

- **Cutting and welding:** the beam starts at `TransformedBarrelPos` and follows the direction the tool points, not the
  direction to the target. Check what it will hit before switching it on.
- **Minerals and plants:** tools only detach what requires one (`RequiredItems`). Plants don't require any and must be picked
  by hand, without holding the aim key. A detach time of `Infinity` or 999 means that the mineral can't be collected.
- **Plasma cutters use oxygen, ion cutters and drills use batteries.** Read the fuel from the tool, don't assume.
  A plasma cutter with welding fuel explodes.
- **Choosing a suit:** vanilla multiplies `BotPriority` by distance (up to 100 m) and ignores how much oxygen is left. A
  bot walked 33 m for a suit while a full one was 1.5 m away.
- **Repair speed** depends on the tool's type and the machine's quality, not on the tool's quality.
- **First aid:** vanilla's `GetVitalityFactor` counts bleeding twice and looks 10 seconds ahead, but stops at 0. Badly hurt
  patients can therefore score the same, even if one has much less time left. `Triage` uses the time left instead.
- **First aid priority is 100 minus the lowest vitality factor:** a patient at full vitality ranks 0 and nobody goes, so
  afflictions that take no vitality (Neurotrauma's organ damage) are never treated unless something else raises it.
- **First aid stops at 59 and refuses busy patients:** `AIObjectiveLoop` lerps first aid for others up to 59 (90 only for
  the bot itself), so a turret post at 59.2 beats it. `IsValidTargetForAI` refuses a bot patient whose own active
  objective is combat, "find safety" or first aid. With Neurotrauma a crewman in respiratory arrest wearing a suit runs
  "find safety" at 100 (`AIObjectiveFindSafety`: low on oxygen with a suit on), and one giving itself useless pills counts
  as treated: the medic never came (2.20.0's death analysis). CWP raises the medic's first aid with a serious patient to
  59.35 and keeps such patients valid (`NeurotraumaCare.FleesOnlyForBreath`, `SelfCareFutile`).
- **The treatment threshold defaults to 10** (`max(ActivationThreshold, 10)`): below it vanilla offers nothing, so
  Neurotrauma's abdominal infection, which one dose of antibiotics cures only up to 20, had a 10-to-20 window. medical.xml's
  `from` below 10 makes CWP offer it earlier.
- **`Inventory.EmptySlotCount` counts the slots that are not empty** (`slots.Count(i => !i.Empty())`). Count the items
  against the capacity instead.
- **How a rescuer picks what to use:** for each affliction it asks `GetSuitableTreatments` with that affliction's limb
  (one on no limb: no limb, so every affliction counts), multiplies each item's score by that affliction's own
  `GetTreatmentSuitability(item)`, and applies the best to that affliction's limb (none for one on no limb). An item
  allowed for a cut on the arm can so be picked "for" a stroke and applied to no limb, again every 2 seconds if it does
  nothing there (Neurotrauma's suture isn't used up then). CWP's suitability postfix only counts its entries whose
  conditions hold on the patient just asked about. `GetTreatmentSuitability(Item)` is called only there (and by CWP's
  `SelfAid`), each time right after its own question, so CWP's look-ups for other patients never change it.
- **An item is only given where it treats something:** nothing in vanilla gives an item for what it makes possible.
  Neurotrauma's cast needs the limb bandaged first, but the bandage only goes where something bleeds, so a broken limb
  was never treated. CWP's step engine (`MedicalKnowledge.Steps.cs`) gives such a first step.
- **Neurotrauma's skill checks are chances:** skill/required (its `NT_vanillaSkillCheck`: (100 − (required − skill))/100).
  A cast fails at 30 of 40 one time in four and is used up anyway; a wrench at 20 of 60 reduces a dislocation one time
  in three and breaks the limb otherwise. Only a sure check is a safe one.
- **An item's own `RequiredSkill` is a chance too:** `Item.ApplyTreatment` rolls `Rand(0, 0.5)` against
  `DegreeOfSuccess` = (skill − required + 100)/200 and applies `OnFailure` instead of `OnSuccess`, so below the requirement
  it can fail: it succeeds (skill − required + 100)/100 of the time. Neurotrauma's fentanyl (72) given at 45 fails one time
  in four, and a failed one overdoses by 40 instead of 25 (from 30 breathing gets shallow, from 60 it stops).
- **Trauma shears cut everything on that limb:** bandage, dirty bandage, tourniquet and cast. They're declared for a dirty
  bandage, so vanilla cut casts off with it; the diving knife takes the tourniquet the same way. Both check medical
  (10 and 30) as a chance, and failing cuts the patient (bleeding +15, lacerations +10).
- **Every Neurotrauma bandage gets dirty:** `bandaged` wears off (0.1 a second or faster) and turns into `bandageddirty`,
  which grows again; a dirty bandage still counts as a bandage for a fracture, a dislocation and the ribs. Only above 10,
  and only where there's a wound or an infection, does it make the infection worse. Each bandaged limb, clean or dirty,
  makes its wearer walk 10 % slower and a cast on a leg 20 % (multiplied; `slowdown` shows the sum), and neither ever comes off by itself.
- **The limb of a limb affliction is the first limb of that limb health:** `GetAfflictionLimb` walks `Limbs` in ID order,
  so an affliction on a leg comes back as the thigh (`LeftThigh`, ID 6, before `LeftLeg`, ID 7); an arm's comes back as
  the arm. Name limbs as Neurotrauma does (`HF.NormalizeLimbType`) when logging or comparing.
- **A condition on a limb affliction, from the character:** `<Conditional bandaged="eq 0">` on an affliction's effect
  reads the first `bandaged` found on any limb. Neurotrauma's broken ribs stop causing a pneumothorax (and a broken neck
  stops hurting the spine) with a bandage anywhere.
- **A rescuer with nothing to give an unconscious patient stays:** `GiveTreatment` only abandons a conscious patient. With
  the patient's oxygen below 0 it does CPR instead, else it just stands there, and `CheckObjectiveState` waits for the
  vitality threshold. For someone paused in Neurotrauma's stasis bag (cardiac and respiratory arrest added every update)
  that would last the whole stasis (whether its oxygen goes below 0 there isn't tested); Neurotrauma's failed CPR also adds blunt trauma and can break ribs. CWP doesn't make
  them a first-aid target meanwhile.
- **A bot's harmless "attack":** `RespondToAttack` ignores damage ≤ 0 from a bot (or the same team), so an affliction
  without vitality (Neurotrauma's blood loss from a blood draw) makes nobody hostile and costs no reputation.
- **Neurotrauma's blood draw** (an `emptybloodpack` used on someone, its `ApplyTreatment` prefix): only on a human with
  less than 31 blood loss and a pack above 0 condition; no consent, consciousness or interval check. It adds 30 blood loss
  (40 when the user fails a medical 30 check, a chance of skill/30: from 30 on never). `HF.AddAffliction` sets the old
  strength plus that, times max vitality / 100 / (1 − the torso's resistance to blood loss), but vanilla's
  `AddLimbAffliction` then multiplies it by 100 / max vitality × (1 − the resistance where it lands; blood loss is on no
  limb, so every resistance to it counts). Max vitality cancels out (a campaign's crew vitality, a job's or a talent's
  changes nothing): the draw is 30 × (1 − resistance anywhere) / (1 − resistance on the torso), 30 without any.
  The pack (`antibloodloss2` for O-, else `bloodpack` + type) is spawned 35 ms later through the spawn queue into
  the user's inventory (at their feet when it is full), tagged `acid:N`, `alkal:N` or `sepsis` when the donor
  had any of them above 0; tags don't stop it stacking with clean packs. Without Neurotrauma none of this exists.
- **A Neurotrauma device's condition is a cooldown, not what is left** (checked against 2.0.14h1): the AED drops to 0 when
  used and an `OnBroken` effect puts 100 back 5 s later (the bag valve mask after 1 s, the blood analyser after 5 s; the
  manual defibrillator and the antiseptic spray do the same in its C# code). The AutoPulse, worn in the outer clothes slot
  where Neurotrauma puts it on a patient, pulses: back at 100 it loses 100 after 0.3 s, then gets it back 3 s later, so it
  is at 0 for 3 s of every 3.3 s for as long as it is worn (no bot takes it off, a dead patient included; a player can, with a wrench on the wearer). Its
  `<Condition Condition="gte 99"/>` child is never read (vanilla only reads `Conditional`). At 0 condition
  `ItemComponent.ApplyStatusEffects` skips every effect but `OnBroken` and those allowed when broken; delayed effects still
  run. Neurotrauma sets these devices back to 100 when they spawn and when a round starts. CWP counts an item whose XML
  restores its own condition once broken as aboard whatever its condition.
- **Worn armour ignores its condition.** `Limb.AddDamage` takes the damage modifiers of `WearingItems` with no condition
  term, so a vest at 1 % protects like a new one; 2.21.3 uses condition only to break ties (and for a mod item whose
  status effects depend on it).
- **Putting on a worn item may drop the old one.** `AIController.TakeItem(wear, dropOtherIfCannotMove: true)` moves the
  item in the slot to an `Any` slot if it has one, else `Drop()`s it; vanilla's diving-gear fetch uses it, so a vest
  without an `Any` slot lands on the floor when a diving suit goes on.
- **One objective per type.** `AIObjectiveManager.AddObjective` removes every objective of the same type unless
  `AllowMultipleInstances`: a second `AIObjectiveChangeClothes` silently replaces the first.
- **`GodMode` blocks `ApplyAffliction`:** `CharacterHealth.ApplyAffliction` returns at once, so a scenario hurts an
  invulnerable bot with it off for that call.
- **Invulnerable (`GodMode`) also means immune to pressure:** the bot then doesn't look for a suit.
- **Beds work by range, not by lying on them.** An effect with `target="NearbyCharacters"` reaches everyone within its
  `range` of the item's position, as a circle through walls and ceilings, unless it has `onlysharedhull`
  (`StatusEffect.CheckDistance`). A Controller's effects are merged into `Item.statusEffectLists`, and `OnNotContained`
  keeps running while nobody uses the bed. Neurotrauma's hospital bed and operating table give safe surgery 70 and
  artificial ventilation 100 that way, every second, within 2 m.
- **Nobody incapacitated stays on a bed:** `Character.Update` clears an incapacitated character's selections every frame,
  and the hospital bed has neither `ForceUserToStayAttached` nor `AllowPuttingInOtherCharacters`. A dragger that selects
  the bed lets go of the patient and lies down itself.
- **Neurotrauma's surgical tools fail silently** (checked against 2.0.14h1, `NTItemsData.cs`): scalpel, hemostat,
  retractors, drill, implants and tweezers do nothing at all unless the patient has analgesia ≥ 1 or its
  `unconsciousness` symptom ≥ 0.1 (`HF.CanPerformSurgeryOn`), and each needs the previous state at 99 on that limb.
  Nothing is used up and nothing is said, so an operating bot must read the afflictions after every use. Each use rolls
  `clamp(skill / required)` (medical without NT Surgery Plus), and a failed roll hurts the patient: bots only operate
  at 100 %. The surgical states never close by themselves; only the suture closes them, and it also cures the arterial
  cut, aortic rupture or internal bleeding when that limb is retracted to 99. Drainage, needle and the organ tools
  compare the limb type exactly, so they must be given the real Torso or Head (not Waist or Jaw). A surgical kit's
  buttons run the same code with no item (`NTItemsLoader.Get(id)`), after the server checks the kit in the user's
  inventory and `CanInteractWith(target, 200)`.
- **Neurotrauma's abdominal wash** (checked against 2.0.14h1: `NTItemsData.cs` `antisepticspray`, `NTAfflictionsToAdd.cs`
  `caviclean` and `infectedcavity`, `Surgical.xml`): the antiseptic sprayer reads the item in its first slot. With saline
  (`antibloodloss1`) there, used on the real Torso of a patient with an abdominal infection of at least 1 and
  `retractedskin` at 99 (it asks for the first one found on any limb), it uses the saline up and adds `caviclean`
  (medical / 2, at least 10) to the torso; no skill check, no stasis, and the sprayer is at condition 0 for 2 s after any
  use. `caviclean` grows by 10 a second, and when it is exactly 100 Neurotrauma's update (every 2 s) sets it and the
  infection to 0. The suture clears `caviclean` whatever its strength, so closing before the infection is gone throws
  the wash away. With antiseptic in the slot the sprayer treats an infected wound instead. Above 20 the infection ignores
  antibiotics and keeps growing; from 70 it starts sepsis.
- **Lying down:** `TryInteract` on a secondary item that is already selected deselects it (the bot gets up again). A
  Controller with `UserPos` first walks its user into place in X, setting `TargetMovement` itself and returning before
  its `OnActive` effects, while AI steering writes `TargetMovement` too: reset the steering while lying. `Stun` clears
  `SelectedSecondaryItem` and `SelectedCharacter`.
- **Bots never take from a fabricator or a deconstructor:** a search by identifier or tag
  (`AIObjectiveGetItem.FindTargetItem`) skips every item whose direct container has the `donttakeitems` tag, and without
  `AllowStealing` also `donttakeitemsunlessemergency`. Every fabricator and deconstructor is tagged `donttakeitems`,
  and a fabricator makes into its own output (`Fabricator.Fabricate`). First aid (`AIObjectiveRescue`), restocking and
  the blood draw all search that way, so what is made stays out of their reach until someone takes it out; a get-item
  for one specific item (`MustBeSpecificItem`) doesn't run that search and takes it.
- **A mining mission is decided when the round ends:** `MineralMission.DetermineCompleted` counts
  (`EnoughHaveBeenCollected`) how many of its own ore items are in a crew member's inventory or aboard, and a removed
  item doesn't count (`HasBeenCollected`); no vanilla mission sets `CompleteOnCollection`. The ore has no mark (not
  `Illegitimate`, no `ignorebyai` tag), unlike a cargo mission's goods: deconstructing one for its materials fails the
  mission. `resourceAmounts` has the kinds asked for.
- **The deconstructor eats an item even when nothing comes out.** `Deconstructor.Update` removes the input when any
  output is listed for that machine (`list.Any() || !DeconstructItems.Any()`), but a product is only made when the
  item's condition share is within the output's `MinCondition..MaxCondition`. `DeconstructItem.MinCondition` defaults to
  −0.1 (anything), `RequiredItem.MinCondition` of a recipe ingredient to 1 (full). `SetActive` only refuses an empty
  input; it doesn't check power. The vanilla extinguisher (used up by `OnUse targettype="This" Condition="-2"`, no recipe
  takes it, nothing refills it) gives aluminium: the one item `<Empties scrap="safe">` scraps in vanilla.
- **Item tags are saved** (`Item.Tags`, `IsPropertySaveable.Yes`; `AddTag`/`RemoveTag` act on the instance), and vanilla
  ignores tags it doesn't know. CWP keeps `cwphome:`, `cwpemptybin`, `cwpplayerplaced` and `cwporigin_*` there.
- **A negative suitability always counts.** `AfflictionPrefab.RefreshTreatmentSuitabilities` copies every item's
  `SuitableTreatment` onto the affliction, and `CharacterHealth.GetSuitableTreatments` adds suitability × strength for
  every affliction on the patient, buffs included; the treatment thresholds only filter positive values. Neurotrauma's
  needle declares `needlec` −100 ("prevent bot overusing"), so while a needle is in (needlec 25) a new one scores about
  −2500 whatever the tamponade or pneumothorax adds, and vanilla's rescuer never gives it. 2.22.10.1 review round 8 takes
  that penalty off for a needle renewal that may be used now (`<CareFixes needlerenew>` and `<CareFixes wearoff>`).

## Fire, water and the reactor

Checked against 1.15.34.1 for the emergency repair core (2.18.0).

- **Fighting a fire, a bot ignores every room's fire:** while `AIObjectiveExtinguishFire` is in its current objective chain,
  or it has a fire order, hull safety leaves fire out for all rooms. It never flees the fire it fights, however big.
  Finding safety drops to 0 at once at 100 % safety (not 10 per second), and hull safety only counts fire in the room
  itself and the rooms linked to it in the editor, while a fire burns people in the next room too.
- **Vanilla's fire-fighting measures to the fire's left edge,** walks there (to 0.8 × the range), and stops to spray
  wherever it is once in range, inside the flames too. Coming from the right, it walks into the fire. Only the first
  fire of a room is aimed at.
- **Finding safety's simple escape** steers away from the fire's left edge, horizontally only, and stops 50 px from a wall:
  someone right of that edge runs through the fire. Below 31 % oxygen it first goes for diving gear.
- **A breach lets in 500 × size × open² per second, whatever the depth** (`Gap`); a full room takes no more. A wall hole is
  at most 0.75 open.
- **The sub holds its depth only while the water in it is below 7 % of its whole volume** (`SubmarineBody.CalculateBuoyancy`,
  ballast included). With more water than that in the dry rooms, no ballast pumping helps.
- **`Reactor.LastUser = null` sets the temperature ranges to the narrowest** (fire from 60, meltdown timer from 70), as
  they follow the last user's skill. Only `LastUserWasPlayer` keeps bots off a reactor. An AI user that lets go of the
  controls while still within reach switches the automatic control on (`ReactorBase.Update`).
- **A bot's own reactor job leaves the automatic control on:** `ReactorBase.CrewAIOperate` runs the controls by hand only
  when `objective.Override || !autoTemp`, and an autonomous job has `Override` false (its order giver is the bot itself;
  `IsCommanding` holds only for players and an AI captain). With the automatic control on, the bot only becomes the last
  user (the allowed range follows its skill) and speeds the control up `Lerp(0.5, 2, skill)` times while it stands
  there (`Reactor.UpdateAutoTemp`).
- **The meltdown timer runs with the reactor switched off:** `Reactor.Update` calls `UpdateFailures` either way, so the
  timer keeps rising until the temperature is back in its allowed range. Switched off, the fission rate falls to 1/e
  in about a second, the turbine faster. Back in range the timer only runs down 1 a second (it rose 1-2 a second), so
  lowering `MeltdownDelay` below what has built up melts the reactor down on its next hot frame.
- **Vents bring oxygen whatever the doors do:** the oxygen generator shares its output among the vents by room volume.
  A shut door stops a fire spreading (it only spreads through open gaps) and its air from the next room, not that.
- **`AnimController.GetCurrentSpeed` is in sim units per second,** fire positions and ranges in display units (100 times
  as large). Convert before dividing.
- **A bot re-ranks its work once a second** (`HumanAIController.Update`: `SortTimer = 1` after each `SortObjectives`;
  the 0.225–0.375 s timer is `reactTimer`, which only refreshes hull safety and reports). CWP's per-bot hook runs then,
  so anything it measures per bot lags up to a second; `FireSafety` lowers `SortTimer` near a fire, as vanilla's combat
  does. A `SortTimer` of 0.25 sorts every 17 frames (0.25 − 15/60 is a float hair above 0), `SortTimer = 0` on the next
  frame. An objective added in the `SortObjectives` prefix (CWP's per-bot hook) is ranked and made current in that same
  sort, and acts that frame.
- **A new path is searched only once the path timer has run out** (`IndoorsSteeringManager.CalculateSteeringSeek`:
  `findPathTimer < 0`, reset to 1.0-1.2 s after each search for a human). A new go-to doesn't reset it, and inside a room
  the bot follows the old path or stands still meanwhile.
- **A new flame sits 5 px right of the point it was made at, 10 px wide** (`FireSource` ctor), and the `Size` setter and
  vanilla's growth keep its centre (each edge moves half of the width's growth).
- **Finding safety runs** (`ForceRun`) and its priority climbs 100 × (1 − safety / 100) a second while the room's safety is
  at most 40: it overtakes a bot's work within about a second in a burning room.
- **Damaging a wall section blasts** (`Structure.AddDamage` → `SetDamage(createExplosionEffect: true)`): an outer gap
  opening by more than 0.25 at once calls `CreateWallDamageExplosion`: lacerations 5 × the opening (less near other open
  breaches), within 500 × the opening px, inside only, no falloff, a stun. A seabed impact (`SubmarineBody.ApplyImpact`)
  knocks everyone aboard back, gives blunt trauma from an impact of 5, and damages the walls within impact × 50 px, so
  every section it opens bursts too. Tests that make holes call `SetDamage(createExplosionEffect: false)`. The reactor's
  2000 px EMP carries radiation with falloff. Water coming in through a breach pushes inward, never out.
- **A breach makes vanilla want a suit** (corrected in 2.22.10; the note before said a breach alone never did):
  `HumanAIController.NeedsDivingGear` (v1.15.40.0 :1987-2017, Ref R52) counts an opening to the outside open more than
  0.55 (halfway between `Structure.SmallGapOpenness` 0.35 and `LargeGapOpenness` 0.75) in the room or a room joined to it
  within 5 hops through open gaps. Such an opening, water over 90 %, lethal pressure or no room at all needs a diving suit
  (for a character not immune to pressure); water over 60 % (a wet room over 10 %) or oxygen under 31 % needs any diving
  gear, and only for a character that needs air.
- **Autonomous repairs need a 0.4 chance of success**: `AIObjectiveRepairItems.GetTargetPriority` (the loop) and
  `AIObjectiveRepairItem.GetPriority` use `GetTargetPriority(item, character, 0.4)` unless ordered, and
  `DegreeOfSuccess` = (skill − required + 100) / 200, so a bot 20 below the requirement repairs nothing on its own.
  `IsValidTarget` doesn't check skill: the device sits in its `Targets` at priority 0.
- **Fixing a leak never gives up within twice the welder's reach** (`AIObjectiveFixLeak.Act`): out of reach but within
  twice it, the go-to (`CloseEnough` = reach) ends its path below the gap; a finished path counts as valid
  (`AIObjectiveGoTo`), and an abandoned go-to there is only replaced. `RepairTool.CrewAIOperate` gives up after 5 s,
  except behind a door stuck over 90 %, where it never starts. Autonomous `AIObjectiveFixLeaks` sends one bot per outer
  breach, and its ignore list is cleared only when it is selected again (`OnSelected` → `Reset`), never on a timer.
- **A welder's reach is 186 px for bots, and the beam goes about 245** (2.20.1). `RepairTool.CalculateReach` is
  `Range + BarrelPos.X + 2 × ArmLength`, and `ArmLength` is in metres, so the arms add 1 px: 150 + 35 + 1 for the welding
  tool. `AIObjectiveFixLeak.Act` starts welding only when the gap's middle is within that of `AimSourceWorldPos` (the top
  of the collider, 140 px above the floor for a standing human; 40 px higher in water) and gives its go-to that as
  `CloseEnough`; `RepairTool.CrewAIOperate` aims and fires only within it (or while climbing, whatever the distance),
  walks closer beyond three quarters of it (sideways only out of water, both ways in water: bots do swim up to a gap),
  and stops after 5 s of aiming. The beam itself (`RepairTool.Use`) starts at the item's position plus
  `TransformedBarrelPos` and runs `Range` along the item's direction; the item is held at `Holdable.AimPos` (60 px) from
  the shoulder. So a player standing under a breach reaches about 245 px from the shoulder, a bot 186: a ceiling 3.4 m
  up (222 px from the aim point) is welded by a player aiming up and never by a vanilla bot. `Repair` → `FixBody` mends
  the 96 px wall section the ray hits (`Structure.FindSectionIndex`), its neighbour at a wall's end or when that one is
  short, and walls overlapping within `MaxOverlappingWallDist` (100 px); it only has to touch the wall, and a wall gap's
  rectangle is the wall's body plus 10 px a side (`Structure.SetDamage`), so the near face is half the thickness nearer
  than the gap's middle. CWP tells a managed bot the beam's reach for the gap it stands under (`WeldReach`).
- **Vanilla bots never weld from outside the hull.** The leak's go-to needs `Leak.Submarine == character.Submarine` and
  the bot in the gap's room (or one joined to it), and `CrewAIOperate` ends when `gap.Submarine != character.Submarine`
  (a character in the water has no submarine). The tool itself works from out there: `Use` repairs along the ray on
  every sub within five times its range. CWP's own objective does it (`AIObjectiveOutsideWeld`).
- **A foam grenade mends every wall within 10 m, through anything** (`fixfoamgrenade`: an explosion with range 1000 and
  `structuredamage` −200; `Explosion.RangedStructureDamage` takes 200 × (1 − distance / 1000) off every wall section in
  range, no line of sight asked). Dropped on the floor it seals a breach in any ceiling above it.
- **Vanilla's limit on welders** (`AIObjectiveFixLeaks.GetTargetPriority`, not ordered): with other bots of the sub
  already on the leaks, 0 when there are as many of them as outer leaks among this bot's targets, when more than five
  are on them, or when they are over three quarters of the crew's bots. `AIObjectiveFixLeak.GetPriority` is 0 for a leak
  another bot's active fix is on, and a tenth when another bot works on a leak into the same room (`FlowTargetHull`).
  That is all: nothing looks at hostiles in the room or outside the breach, and a room-to-room count per room doesn't
  exist. Up to 2.19.1 CWP lifted the first rule for every bot the dispatch gave the sealing job, one per breach. The
  first rule counts the bot's own targets, so a bot whose targets are one room's breaches gets 0 once as many others weld
  anywhere: the seal guard's welders are exempt from it (the guard limits their number itself).
- **Whether a leak is a bot's target is asked about once a second** (`AIObjectiveLoop`: the target list is rebuilt every
  1 / priority modifier seconds through `IsValidTarget`, and sub-objectives for dropped targets go within another
  second). `AIObjectiveFixLeaks.IsValidTarget(gap, character, …)` is static and also what a bot asks before reporting a
  leak; a postfix on it is where CWP keeps a bot off a leak (held back, in the flames, not its room by the seal guard).
- **A fire burns only what it reaches through the rooms:** besides `IsInDamageRange`, `FireSource.DamageCharacters` needs
  `Hull.GetApproximateDistance` from the flame to be at most its width + range + flame height. Shut doors and gaps under
  75 % open block it, so the range alone wrongly counts people behind a wall or a shut door, or far up a shaft.
- **`Pump.CurrFlow` is the absolute flow** (0 when the pump is off). Whether it pumps out or in is the sign of
  `FlowPercentage`.
- **`Gap.IsHorizontal` is true for openings between rooms side by side** (doors and passages: taller than wide,
  `Gap.AutoOrient`); hatches in floors and ceilings are false.
- **Only a full room has pressure** (`Gap.cs`, `Hull.cs`): with water at Volume / 1.05 or more, each breach to the sea
  adds 15 (100 at the crush depth) × size / 100 × open a second; two full rooms open to each other even out at 15 × the
  opening a second, and once water overflows into a full room it copies a tenth of the pressure difference every frame
  (within a second); a room that isn't full loses it. A bot without pressure protection (`PressureProtection` below the
  depth: a suit still within 500 m of its limit protects, though vanilla's suit search already wants a deeper one) in a
  room at 80 or more builds its pressure timer by pressure / 5 a second, takes organ damage from a timer of 0.5
  (`PressureKillDelay` × 0.1, at once in practice), and is crushed at 100 (about 5 s at pressure 100); out of the room
  the timer is back to 0.
- **Vanilla's unsafe-room rule when walking** (`AIObjectiveGoTo.Act`): for a bot without orders whose current objective
  doesn't have `IgnoreUnsafeHulls`, a target room or any room on the way (its own included) in `UnsafeHulls` stops it
  where it is, and the go-to gives up after 3 s. Without a suit, a room about 75 % full or with any pressure is unsafe
  (`CalculateHullSafety`), and the safety of seen rooms is shared by the whole crew. `AIObjectiveFindDivingGear` doesn't
  override `IgnoreUnsafeHulls`, so the way to a suit stops and is given up on as soon as it floods; `AIObjectiveGetItem`
  then leaves that suit out and looks for another (live run 128: five suit targets in a row).
- **The crew's finding safety inside the sub never picks a safe room** (decompiled 1.15.34.1, `FindBestHull`: with
  `allowChangingSubmarine` true, every room in the sub scores 0, and `Act` passes true for the crew;
  not yet confirmed by a live probe). It only fetches diving gear (`AllowDangerousPressure`, its path check
  only needs `CurrentHull` not null, so pressure isn't looked at), or does the simple escape and wanders. With pressure
  in the room and no suit, its priority is 100, set before the checks for orders, so a player's order doesn't lower it.
- **A go-to told not to fetch diving gear gives up on a room that wants some** (`AIObjectiveGoTo.Act`,
  `getDivingGearIfNeeded: false`): if `NeedsDivingGear(target room)` (pressure, water over 90 % or an opening to the
  outside over 0.55 within 5 rooms: a suit; over 60 % water or under 31 % oxygen: any gear; see above) and the bot lacks it, it is abandoned on its first frame. CWP's postfix asks for a suit there too for a managed bot with no gear during a flood. A wait in such a
  room never starts, so CWP's rooms to wait in leave them out.
- **A wall takes a blast** (`Explosion.GetObstacleDamageMultiplier`): every intact wall section or shut door between
  the blast and a limb multiplies the damage by 0.01 (a leaking section by 0.1, anything else in the way by 0.1). A bot
  within a reactor's 750 px behind the reactor room's floor takes about a hundredth.
- **A duct block is a door too** (`doors.xml`), but `Impassable`: water and air pass, people don't. Vanilla's paths
  don't use openings narrower than `AIController.MinGapSize` either (`Gap.CanFitThrough`).
- **Idle bots stow what they hold** (`HumanAIController.UnequipUnnecessaryItems`, every reaction cycle): while the current
  and active objectives allow it (`AllowAutomaticItemUnequipping`: idle, pumping, charging, operating), a held item that
  fits neither a slot nor a bag goes into a cabinet through `AIObjectiveMoveItem`. The extinguisher fits only both hands
  (`Holdable` `RightHand+LeftHand`), so a fire team stood down puts it away at once. Items with `UnequipAutomatically`
  false (job gear) are skipped, and CWP sets it for a held extinguisher while a fire is known.
- **Overlapping flames merge** (`FireSource.UpdateAll`): the later flame is removed and the earlier one widened to cover
  both. Measuring each flame's width change reads a merge as growth or shrink; CWP measures the covered floor instead.
- **The extinguisher works along its ray** (`RepairTool`): it puts out every flame within 100 px of points spaced a tenth
  of the way along where it points, up to what the ray hits, so flames behind the sprayer aren't touched.
- **A fire spreads only through an open gap its body overlaps** (`FireSource.TrySpreadToNearbyHulls`): every 5 s, 15 %
  per such gap, a new flame 20 px into the next room. A shut door stops it; its reach still burns through an open one.
- **A flame grows 10 px a second on each side** at full oxygen (`FireSource.Update`), and burns items within
  √(its width) × 10 px (`DamageItems`), skipping items in a fireproof container. 2.21.3's fire clock is the distance to the
  nearest open gap, exploding item, burnable critical device or person, divided by that growth.
- **`DialogFindExtinguisher` is said with a 2 s delay** when the bot starts fetching an extinguisher
  (`AIObjectiveExtinguishFire`), so "得找個滅火器！" in the log comes 2 s after the fetch began, not when it sprays.
- **Every burning rod loses the same amount** (`ReactorBase`): each rod tagged `reactorfuel` with condition above 0
  loses `FissionRate / 100 × GetFuelConsumption()` condition points a second, however many rods there are and however
  worn; none while docked to a friendly outpost (`Level.IsLoadedOutpost`, our team, connected). `GetFuelConsumption()`
  is `FuelConsumptionRate` changed by the `ReactorFuelConsumption` talent stat. A rod's points: uranium 100, fulgurium
  150, thorium 200, +10 % per quality level; its heat while above 0: uranium 80, thorium 100, fulgurium 150. So seconds
  left must be counted in condition points, not percent (2.20.7 under-rated thorium and quality rods).
- **How fast fission can rise:** on automatic control it moves toward the balance `min(100, heat, 50 (load + 50) / heat)`
  by at most 5 a second (`Reactor.UpdateAutoTemp`); on manual or signal control anyone can set it up to
  `min(100, heat)` at once, so the safe clock there assumes the worst. When one of several rods dies, the balance raises
  fission for the others, which then burn faster.
- **The last burning rod at 0** means heat 0 at once and a blackout within about 5 s unless batteries carry the load; one
  frame at 0 is harmless.
- **Vanilla's reactor operator** (`AIObjectiveOperateItem` on the reactor) refuels only at about 0 (`NeedMoreFuel(0.5,
  ~0)`) and drops extra rods (`TooMuchFuel` → `DropFuel`), so a standing order on the reactor leaves it dark for its whole
  fetch. A skilled AI operator turns automatic control off while it sits there; `ReactorBase.Update` turns it back on
  when that bot walks away.

- **The autopilot drives the ballast** (1.15.40.0, 2.22.0, the ascend): `Steering.Update` returns before sending any
  signal without power. With the autopilot on and no `velocity_in` signal in the last second it runs `UpdateAutoPilot`;
  with a position to keep, `TargetVelocity` is lerped toward `GetSteeringVelocity(pos, 10)` (full length for a target
  more than 500 units away), then its length is clamped to `lerp(100, lerp(0.5, 1, helm skill of a seated user) × 100,
  the sub's speed toward the target / 100)`. Every frame it sends `velocity_y_out = lerp((neutral ballast × 100 − 50) × 2,
  −100 × sign(y), |y| / 100)`; a pump's `set_targetlevel` makes that its target level `InverseLerp(−100, 100, v) × 100`,
  so a full "up" is 0 %; a hijacked pump ignores the signals. Manual steering pulls `TargetVelocity` back to the player's
  input every frame, so writing `TargetVelocity` from outside is undone: write `AutoPilot`, `MaintainPos` and
  `PosToMaintain`. In multiplayer `unsentChanges` (both builds have the field) makes the terminal send a server event at
  most every 0.1 s with the autopilot, its user and the position; the pumps and the sub are simulated on the server. A
  client using the terminal overwrites the autopilot through `ServerEventRead`. Whether a sub's helm reaches its pumps
  depends on its wiring (`Item.GetConnectedComponentsRecursive<Pump>` from `velocity_y_out`).
- **An oxygen generator's output falls with its condition squared** (1.15.40.0): `OxygenGenerator.Update` multiplies
  the flow by `(Condition / MaxCondition)²`; at vanilla's repair threshold (80 %) it gives 64 %. It deteriorates only
  while it produces (`CurrFlow > 0.1`).

## Home port, fabricators and cleanup (2.22.1)

Read from the decompiled game 1.15.40.0 and its content XML.

- **Vanilla's oxygen tank recipe makes an empty tank.** `Content/Items/Tools/tools.xml`: the fabricator recipe of
  `oxygentank` has `displayname="OxygenTankEmpty" outcondition="0.0"` (2 aluminium). Crafting tanks never raises the
  count of usable (half full) tanks; they have to be refilled on a shelf. `batterycell`, `weldingfueltank`,
  `extinguisher`, `fuelrod` and `divingsuit` come out full.
- In 1.15.41, the fabricator refreshes ingredients at start and completion. Both
  `MoveIngredientsToInputContainer` and `Fabricate` call `GetSortedSuitableIngredients`.
  A copper piece qualifies for both core and jacket in the SMG magazine recipe. Sorting again can draw another
  copper from linked storage and strand a steel piece in the input. For a CWP order with start authorization,
  preserve the exact ordered pieces for one batch. End the reservation on cancellation, completion or handoff.
- **A fabricator locks its input and output while it runs.** `Fabricator.StartFabricating` sets
  `inputContainer.Inventory.Locked` and `outputContainer.Inventory.Locked`, and `CancelFabricating` clears them. Every
  output is announced through `OnItemFabricated(item, user)` with the run's user (`Fabricator.cs:682`); a deconstructor
  keeps its starter in `user`.
- **`AIObjectiveGetItem` for one specific item skips the container rules.** The `DontTakeItems` /
  `DontTakeItemsUnlessEmergency` and ignored-container tests sit in the search over candidates, which only runs with
  `IdentifiersOrTags`; with a target item given, a bot walks to it and takes it from wherever it is. Anything CWP sends
  for a specific item must check the container itself (the take gate does).
- **The vanilla deconstructor has a `Controller` that can't be selected** (`fabricators.xml:257`,
  `canbeselectedbycharacters="false"`). `Controller.Select` sets `User` only when it can be selected, but
  `GetConnectedComponents<Turret>(recursive: true)` follows the power wiring to the searchlight, a `Turret` tagged
  `searchlight`. A player at a deconstructor once looked like a player "at a turret".
- **The cleanup spin.** `AIObjectiveCleanupItems` runs unordered at priority 49.5. `AIObjectiveCleanupItem.Act` abandons
  when `FindSuitableContainer` finds nothing; `AIObjectiveLoop.CreateObjectives` puts an abandoned target in its ignore
  list, but that list is cleared on a timer and on `Reset` (which `OnSelected` calls), so the loop picks the same item
  again and again: pick up, drop, repeat.
- **Residents repair too.** `AIObjective` lets a `FriendlyNPC` work in a Team1 outpost, so a station resident may be on
  an `AIObjectiveRepairItem` for a device the crew wants to overhaul.
- **`RelatedItem.AllowBotRefills` is true by default**, so the ethanol generator's `refuelableitem` slot is one bots
  refill (it counts as a station fuel machine).

## Enemy vessels, paths and item effects (2.22.2)

Checked against 1.15.40.0 (the decompiled DedicatedServer and the official source at that tag, see `docs/REFERENCES.md`).

- **The respawn shuttle has no team.** `RespawnManager` creates it with `new Submarine(shuttleInfo, true)`
  (`Networking/RespawnManager.cs`) and never sets `TeamID`, so it stays `None`, like a sub no mission owns.
  `Submarine.IsRespawnShuttle` is the only reliable test; CWP's `Sides.PlaceOf` checks it before calling a sub with an
  unknown team hostile.
- **An enemy mission sub gets its team from the mission.** `SubmarineEncounterMission` sets `MissionSub.TeamID = Team`
  after positioning it, so the sub's team is the test for "enemy vessel", not its type.
- **`Turret.LastFiredTime`** is set from `Timing.TotalTimeUnpaused` each time a turret fires, for AI and players alike;
  CWP compares it with the same clock to tell a firing turret from a silent one.
- **An item used on someone else can hit the user.** `ItemComponent.ApplyStatusEffects` replaces the target with the
  user for an effect whose target is `Character` (and not `UseTarget`) when a user is given. A mod item written that way
  (UNSC Hemostatic Foam) heals the medic instead of the patient, so CWP's bots use it only on themselves.
- **`AIObjectiveMoveItem` drops what it carries when abandoned** (`OnAbandon`, `DropIfFails` defaults to true). A
  subclass or a replacement that doesn't must not be abandoned from outside while the bot holds the item, or the item
  stays in its pockets.
- **`PathFinder.GetNodePenalty`**: returning `null` makes the step impassable (+∞); a value adds to the cost, and a step
  outside a hull costs extra on top. The delegate is per finder, so a penalty written for one bot's walking (CWP's
  stay-inside barrier) also applies when that bot is used only to measure a route.

## Pause menu, settings sync, pressure, doors and power (2.22.3)

Read in the official source at v1.15.40.0 and the LuaCs 1.0.125 build (see `docs/REFERENCES.md` R22–R35); none of it has
been seen in the game yet.

- **The pause menu is built anew on every open.** `GUI.TogglePauseMenu()` returns early on the main menu and while
  `PreventPauseMenuToggle` is set (a postfix still runs, so a button must be added once per menu instance); child 0 of
  `PauseMenu` is the background blocker, child 1 the frame whose first `GUILayoutGroup` holds the buttons; after adding
  them vanilla normalises their text and recomputes the frame's height. `CreateButton` sets `PauseMenuOpen = false`
  without calling `TogglePauseMenu`.
- **LuaCs networking**: `Receive(id, callback)` stores `netReceives[id] = callback`, so binding the same id again replaces
  the handler instead of adding one; a handler's exception is caught by `HandleNetMessage`; on the server the sender is
  looked up in `ConnectedClients`, so it is never null.
- **The owner.** `GameServer.OwnerConnection` is the connection of the player who started a listen server; a dedicated
  server has none (CWP then takes a client with every permission, `ClientPermissions.All`). `GameClient.IsServerOwner` is the client's view.
- **Pressure.** A room crushes when it is full and its `LethalPressure` reaches the threshold; an unprotected character's
  `PressureTimer` then rises and kills after `PressureKillDelay`. `IsProtectedFromPressure` covers a sealed suit.
- **`Door.lastUser` is set only by `ToggleState` and the "toggle" input of `ReceiveSignal`.** "set_state" (many subs'
  panels, motion sensors) changes the door without touching it, so the last user can be stale. A closing door pushes
  whoever stands in the doorway (`PushCharactersAway`).
- **Power.** A grid is rebuilt with a new random id (`PropagateGrid`), so a grid id is no version. A dead or tripped item
  is left out of every grid (`ValidPowerConnection`: condition above 0, `CanTransfer`), so the first broken junction box
  on the way to a source is only found by walking the wires (`Connection.Recipients`). A relay's output always reports
  itself as a source; a battery's output is a source only while it has charge. `GridInfo.Load` and `GridInfo.Power` give
  the overload.

## The frame, fabricators, fire hoses and leaks (2.22.4)

Read in the official source at v1.15.40.0, the decompiled 1.15.40.0 server and the LuaCs 1.0.125 build (see
`docs/REFERENCES.md` R36–R47); none of it has been seen in the game yet.

- **One `think` per server tick, after that tick's bots.** The dedicated server's loop adds 1/60 s to `Timing.TotalTime`,
  updates the screen (the bots' AI) and then `CoroutineManager.Update`, whose LuaCs postfix publishes `think`. The round
  starts inside a coroutine (`GameServer.StartGame`) that yields before LuaCs's roundStart fires, so frames run before the
  round's reset. The frame driver arms itself only at the reset.
- **Bots re-sort their objectives once a second, staggered.** `HumanAIController.SortTimer` starts at `Rand.Range(0, 1)`
  and is set back to 1 s after each `SortObjectives()`. CWP's one-second cycle keeps that rate.
- **A finished fabrication is not in the item list at once.** `Fabricator` queues the output with
  `Entity.Spawner.AddItemToSpawnQueue(...)` and then calls `CancelFabricating()`, so `fabricatedItem` is null before the item
  exists. A before/after count must count live and allow for the spawn queue (CWP's medic batches count directly).
- **The extinguisher sprays from outside the room.** `AIObjectiveExtinguishFire.Act` sprays when the fire is within
  `extinguisher.Range` and the bot `CanSeeTarget(targetHull)`. Its `AIObjectiveGoTo` stops at `Range * 0.8`, often in the
  doorway or the next room. CWP counts a fire-team member on site in the burning room or a room joined to it by a gap.
- **A welded breach leaves the gap list.** `Structure.SetDamage` below the leak threshold sets the section's gap to Open 0
  and `Remove()`s it, so a sealed hole is gone from `Gap.GapList`, not just closed. Seal leases are per gap; a welder with
  several gaps in one room gets one lease after the other.

## Go-tos, wet rooms and the respawn shuttle (2.22.5)

- **A repeating go-to does complete.** `AIObjectiveGoTo.CheckObjectiveState` never completes a go-to built with
  `repeat: true`, but `Act` does: once `IsDoneFollowing()` holds (close enough, the target visible, not climbing) it calls
  `OnCompleted()`, which stops the movement and fires `Completed` (AIObjectiveGoTo.cs :517–521, :810–826, :1017). With no
  completion handler the go-to stays a sub-objective and holds the bot at the target; a handler that removes it makes the
  parent build a new one on its next `Act`. (Ref R62)
- **Some rooms are wet rooms by name.** A hull whose name holds ballast, bilge, airlock or dockingport is a wet room
  whatever the sub file says (`Hull.ForceAsWetRoom`). On the Humpback that is 9 of its 18 hulls. CWP's upkeep round never
  walks a wet room, so recovery does not ask it to. (Ref R63)
- **The respawn shuttle is nobody's sub.** It keeps TeamID None, so `IsCrewSub` is false and a player in it, docked or
  not, counts as "away"; `Submarine.IsRespawnShuttle` tells it apart (the respawn manager's list). (Ref R63)
- **Nobody takes an item out of a character's inventory.** A player who keeps the bracket's extinguisher holds it for
  good: vanilla's AI and CWP's swap only take items lying in containers or on the floor.

## Rescue targets, treating in place and fabricator output (2.22.6)

- **Vanilla's rescue skips a patient it can't help.** `AIObjectiveRescueAll.IsValidTarget` needs the vitality below the
  rescuer's threshold and a treatable affliction (AIObjectiveRescueAll.cs :149–176), so a patient left with only a
  temporary remedy's marker is no target: a bot sent to him would stand there. CWP's deferred follow-up asks it (with
  CWP's postfixes) before it offers the job. (Ref R79)
- **Treating in place looks like dragging.** `AIObjectiveRescue.GiveTreatment` selects the patient while it applies a
  treatment (`SelectCharacter`, AIObjectiveRescue.cs :257 ff.), and `Character.CanRunWhileDragging` is false for any
  selected character who is not incapacitated (Character.cs :2306–2312). "Can't run while dragging" is therefore true for
  a medic standing still; CWP's evacuation keeps a carry only for a downed patient on a path out of the room. (Ref R67, R68)
- **Nobody takes medicine out of a fabricator's output.** Vanilla's first aid looks in inventories and containers it may
  take from, not a fabricator's output slot, though the item already counts as aboard; CWP's crisis craft takes out what
  its batch made.
- **A lease ends after the actuator abandons its objective.** In CWP's executor the actuator's end (which abandons a
  still-running objective and notes a failure) runs before the kind's own end; a kind that wants to tell "pulled away"
  from "failed" reads the lease's end cause, not `Abandon`.

## Fire, doors, the reactor and death order (2.22.8)

- **A bot gives up a big fire far away by itself.** `AIObjectiveExtinguishFire.GetPriority` abandons, for a non-order bot,
  a hull with an active enemy and a severe fire (> 0.75) that is out of damage range and not close or visible, unless the
  room name holds reactor, engine or command (AIObjectiveExtinguishFire.cs :29–74). CWP's fire hand keeps the enemy rule
  and drops the far-fire abandon: the board priced the walk. (V1; Ref R100, R105)
- **"set_state" leaves no user on a door.** `Door.ReceiveSignal` sets `lastUser` for "toggle" (the sender) but not for
  "set_state"; a toggle-type `Controller` sends its state every frame with no sender; `Item.SendSignal` keeps the
  original `signal.source` along the wires; a motion sensor sends without a sender; `Item.TryInteract` calls each
  component's `Pick`/`Select` with the presser, players included. So who really moved a door is found by walking the wires
  back from the door within a second (Door.cs :368–394, :856–886; Controller.cs :343–353, :599–630, :725–748). (V5–V8;
  Ref R108, R109)
- **The reactor goes back to automatic when the AI user leaves.** `ReactorBase.Update` sets `AutoTemp = true` once the
  last AI user deselects it; `CrewAIOperate` refuels only with a skill success above 0.3, loads a rod itself
  (`NeedMoreFuel`), and hands off to a player's setting unless `Override` (ReactorBase.cs :168–180, :401–571). (V9, V10;
  Ref R110)
- **An operate objective's `Override` defaults to true, and an unsafe room gives 0 whatever it says.**
  `AIObjectiveOperateItem.GetPriority` zeroes a reactor whose last user was a player (not an order), a running reactor's
  autonomous power-up, and any target in the bot's `UnsafeHulls`, even with an `OverridePriority` (AIObjectiveOperateItem.cs
  :34, :113, :123–192). A fire in the reactor room therefore stops every bot at the controls unless CWP lifts it for the
  one owner. (V11; Ref R111, R127)
- **A circuit-driven reactor is not "manual".** With `set_fissionrate`/`set_turbineoutput` signals in the last second
  `CurrentlyControlledBySignals` is true and `Reactor.Update` pushes the targets toward the signal values every frame; an
  `AutoTemp` turned on as well fights them (Reactor.cs :115, :162–185). (Ref R126)
- **Batteries charge toward half.** `PowerContainer.CrewAIOperate` with option "charge" sets the recharge speed toward
  `aiRechargeTargetRatio` 0.5; tuning it while running marks `HasBeenTuned` (PowerContainer.cs :88–139, :314–344). (V12;
  Ref R112)
- **A breach never opens fully.** `Structure.SetDamage` opens a broken section's gap to at most `LargeGapOpenness` 0.75,
  while `AIObjectiveGoTo.SeekGaps` only takes a gap with `Open ≥ 1`: vanilla never swims through a breach (Structure.cs :63,
  :1389; AIObjectiveGoTo.cs :876–885). (Ref R116, R117)
- **`CurrentHull` lags at a gap.** `Ragdoll.FindHull` keeps the old hull while the character is within 150 px of a gap of
  its sub, so a diver just outside a breach still "is" in the room (Ragdoll.cs :1180, :1240). (Ref R128)
- **A death fires inside the damage call.** `CharacterHealth.ApplyDamage` → `KillIfOutOfVitality` → `Character.Kill`
  raises `OnDeath` before `Character.DamageLimb` returns, so a `DamageLimb` postfix runs after the death: a kill shot is
  recorded from the attack's prefix (Character.cs :5593–5706; CharacterHealth.cs :663, :1184–1191, :1231). (Ref R120)

## Objective deselection (2.22.9)

- **Only the top-level objective is deselected.** `AIObjectiveManager` calls `OnDeselected` on the previous current
  objective only (AIObjectiveManager.cs :263); a sub-objective hears `OnDeselected` only when its own parent re-sorts its
  sub-objectives and a sibling wins (AIObjective.cs :294), and the base `OnDeselected` (:556) does not pass it down. So
  when a CWP trip outranks `AIObjectiveRescueAll`, the `AIObjectiveRescue` under it is not told directly; whether the
  dragged patient is dropped then is unproven (2.22.9 review board-2; 2.22.10 left it for 2.23, it needs a round to
  observe). (Ref R136)

## Docking, departure and held items (2.22.10)

- **An undock is visible at once.** `DockingPort.Undock` removes both subs' `ConnectedDockingPorts` entries and calls
  `RefreshConnectedSubs` before it returns, and `Submarine.IsConnectedTo` reads that cached list (`GetConnectedSubs`
  returns it, no allocation). A once-a-second copy of "docked to our station" can be one second stale right after an
  undock, so the departure machine asks the station live (2.22.10 review departure-4). (Ref R150)
- **Some held items cannot be dropped.** `Item.Drop` returns at once for an item stuck in its hand slot
  (`IsStuckInHandSlot`: `CanBeUnheld` false and held; a prosthetic's holdable is set that way). Code that drops an item
  and expects it gone must check it really left the hands; the departure's put-away now carries such an item aboard
  instead of retrying (2.22.10 review cleanup-1). (Ref R149)
- **A search by name stays on its side of the dock; a fetch of one item walks across.** `AIObjectiveGetItem` with
  identifiers searches `Submarine.GetItems(alsoFromConnectedSubs: true)`, and `IsEntityFoundOnThisSub` keeps a connected
  sub only when its team **and its type** match: an outpost docked to the main sub is skipped. A bot in our station never
  finds the sub's medicine that way, and the reverse. The constructor for one given item has no such filter and goes to
  it; the docking hatch's waypoints are linked while docked (`DockingPort` connects them), so the walk crosses. Vanilla's
  rescue walks to the patient first and searches from there. 2.22.10.1 (`<CareFixes bringacross>`) brings a life-saver
  over as that one item instead of loosening the side rule. (Ref R151)

## Fetching, rescue, hand-overs and the clinic (2.22.10.2)

- **A fetch of one given item gives up when someone else takes it.** `AIObjectiveGetItem` built for one item keeps it as
  `originalTarget`; once another character holds it, the objective abandons and does not look for another copy. Two
  errands that pick the same copy therefore cost the slower one its whole trip, so the surgeon's pick is now claimed under
  the operation's key and table prep skips it (2.22.10.2 review medical-2, supply-5). (Ref R158)
- **Taking an item may drop what is in the hand.** `AIController.TakeItem` with equip moves what is in the hand slot to a
  free Any slot and drops it if there is none; a failed take retries with equip. A surgeon with full pockets can drop the
  tool it needs next, hence `<CareFixes makeroom>`; 2.23.1 refuses the take that would drop a planned tool. (Ref R160)
- **The rescuer waits while someone else holds the patient.** `AIObjectiveRescue.Act` returns early, or abandons, while
  the target is selected by another character. A patient being dragged gets no CPR from the medic walking beside them, so
  a carry ends as soon as the patient needs CPR and a medic is within reach (2.22.10.2 review medical-1). CPR itself is
  the rescuer selecting the patient with the CPR animation; no item is needed. (Ref R162, R167)
- **A hand-over can fail both ways.** `CharacterInventory.TryPutItem` returns false when no slot takes the item, and
  `Item.Drop` leaves the item at the dropper's position. The hand-over puts it into a cabinet in the recipient's room
  first. (Ref R165)
- **A started clean-up attempt is not re-checked.** `AIObjectiveCleanupItems` keeps an attempt after its target filter
  turns false, and `AIObjectiveCleanupItem` abandons only on `IgnoreByAI`, deconstruction or another holder: a kept
  surgery tool must be stopped from outside. (Ref R166)
- **The clinic's list and prices are the server's.** `MedicalClinic.PendingHeals` lives on the server; a price is the
  first instance's at the rounded-up strength, adjusted by `Location.GetAdjustedHealCost` (reputation and the price
  multiplier), and `int.MaxValue` where the location has no outpost. CWP only reads it: it never heals or pays.
  (Ref R168, R169)

## Dirt, sprayers and vent nests (2.23.0)

- **A bot's sprayer cleans nothing.** The server's `Sprayer.Use` only returns true; the client applies colour or cleaning
  only for the character it controls and sends the changed sections. The liquid is still used up on the server (the use
  effect: ethanol 0.75 per second). CWP therefore calls `Hull.CleanSection` on the server. (Ref R232)
- **`Hull.CleanSection` also wears down stains.** Every decal over the section loses strength / (its size in 10,000 px,
  1 to 25); at 0.001 or less the hull drops it at its next update, so `DecalCount` falls. It takes paint off too, whatever
  the colour. (Ref R232)
- **What it costs.** Each call walks all sections of the hull for its mean dirtiness. Changed sections go out in groups of
  16, one event a group, at most every 0.5 s and only with a client near; all decals of a hull in one event. (Ref R232)
- **`Hull.AverageDirtiness` counts only sections in the wall's own dirt colour,** so a painted section is never dirty.
- **Home & Harbor dirties and infests only the station,** never the docked sub: `Submarine.GetItems(true)` and
  `GetHulls(true)` leave out connected subs of another type. Both happen on arrival: dirt when the outpost is entered, nests
  when the round starts, so what is clean at departure starts the next visit clean. (Ref R230)
- **A repair tool's flame reaches a vent only while a nest is in it** (the component then adds a wall-category body). Any
  repair tool with FireDamage counts; a tool cutting structures would damage the wall behind. A tick fails when a throw of
  0 to 0.5 is above the user's degree of success: a hand below the tool's skill burns slower. (Ref R231, R233)
- **Vanilla's flame tools take oxygen tanks as fuel, and explode.** Their required contained item lists `oxygensource`, and
  a use effect blows the tank up one second later: never load one for a bot. (Ref R233)
## Buying and rewiring from code (2.23.0)

- **On a server a purchase needs a client, and that client pays first.** `MultiPlayerCampaign.GetWallet(null)` throws.
  `TryDeductFunds` takes the client's own wallet, then, if `AllowedToManageWallets` (ManageMoney, ManageCampaign, the owner;
  anyone when nobody able to act has it), the bank for the rest. In single player there is one bank and no client. (Ref R251)
- **`CargoManager.PurchaseItems` checks little.** It takes the store's price, pays line by line and drops unpaid lines from the
  list it was given; it checks neither the stock, the reputation, an unlock nor the merchant: the store menu and
  `ServerRead` do. The menu's purchases also need the buyer within 250 px of the merchant, unless the server allows remote
  campaign interactions. (Ref R250)
- **Bought goods come at the next round's start**, in crates in the main sub's cargo room (`CreatePurchasedItems` in
  `StartGame`), unless the buyer may have and asks for immediate delivery. (Ref R250)
- **A rewiring is three writes and three events.** The server takes a player's change with `Wire.TryConnect` (its end, a node at
  the item, a wire event), then `Connection.TryAddLink`, per end, and one event per panel. With both ends on, the wire
  leaves the inventory by itself. A junction box's power pin is declared as an output, and takes either direction. A bot
  that has the panel's skill can't be shocked: `DegreeOfSuccess` is then at least 0.5. (Ref R253)
## Crates, the deconstructor and residents (2.23.0)

- **A crate holds far fewer tanks than its slots suggest.** `ItemPrefab.GetMaxStackSize(Inventory)` uses
  `maxstacksizeholdableorwearableinventory` for a container that is a (not attachable) holdable or a wearable; an oxygen tank has 1
  there, so a metal crate (20 slots of up to 32) takes 20. In a cabinet or a machine it is 8. (Ref R241)
- **A deconstructor works its whole input off by itself:** one piece at a time from the last slot, the rest moves up
  (`MoveInputQueue`). While it runs its input is `Locked`, which only `Character.CanAccessInventory` asks: a player can't add
  pieces, code that calls `TryPutItem` can. (Ref R240, R242)
- **Deconstructing a container doesn't scrap what is in it:** the contents go to the output (or the floor), the container is
  removed. (Ref R240)
- **Vanilla's cleanup empties every standing crate tagged `allowcleanup`** (metal, explosive, chemical and medic crates), one item
  per trip; `AIObjectiveCleanupItems.IsValidTarget` is also what the deconstruct order's own target test calls. (Ref R240)
- **Both hands full doesn't stop a character from climbing or opening doors:** `BothHandsDisabled` is locked or lost hands. (Ref R243)
- **An idle Home & Harbor resident ranks idling at 1** and its weakest autonomous objective at about 1.5 (59 × 49.5 % × 0.05); an
  assigned workstation is an order on top. (Ref R244)

## Modes and the end of a round (2.25.1)

- **LuaCs runs a mod only from a lobby, a round or an editor on** (LuaCs 1.0.125 `LuaCsSetup.OnScreenSelected`). A tutorial
  and the quick start call `StartRound` first and select the game screen after, so a mod gets no `roundStart` for that
  round; a new or loaded single-player campaign starts the mods before its round.
- **A single-player round can end without `EndRound`.** Save & Quit and Quit go through `GameMain.QuitToMainMenu(bool)`,
  which saves and drops the session; no `roundEnd`. A lost round fires it twice: `EndRound` at the game over, then
  `LoadPreviousSave`.
- **When the campaign is saved.** After `EndRound` on the way to the next level with someone alive, by single player's Save &
  Quit, and by the server's `SaveAndQuitRound` (the pause menu's "Save & Quit to lobby", friendly outpost only). Never by
  the menu's plain End Round, a lost round, Quit, or closing the game. The server also saves while a round starts
  (`StartGame`, when it has just made the crew's bots), and loading a campaign writes it once (`isSavingOnLoading`).
- **A hosting player who quits or closes the game ends no round.** `GameClient.OnClientPeerDisconnect` asks the server
  process to shut down (`ChildServerRelay.AttemptGracefulShutDown`), waits 2 s and kills it; the server's next update calls
  `GameMain.CloseServer` → `GameServer.Quit`, without `EndRound` and without a save. "exit" and "restart" go the same way.
- **Single player's chat box drops what stands before a ";"** (`CrewManager`'s `OnEnterMessage`, `GetChatMessageCommand`: a
  radio or private-message command), so a line reaches LuaCs's `chatMessage` without the name in front; the typed line is
  the newest in `ChatBox.ChatManager.messageList` (index 1). There the event has no client, and it fires for every line
  put into the box, the bots' too.
- **`Timing.TotalTime` runs on while a single-player game is paused** (pause menu, F3, the window without focus with
  `PauseOnFocusLost`), and LuaCs's `think` still fires; `Timing.TotalTimeUnpaused` stands still. On the server both advance
  together. A client counts as paused in a multiplayer lobby with a menu open.
- **`GameSession.StartRound` refreshes every affliction's treatment list** (`AfflictionPrefab.
  LoadAllEffectsAndTreatmentSuitabilities`) and places the items; what a patch adds there stays for the whole round, so a
  round without CWP has to be decided before it.

## Server

- **When every player is down and nobody can respawn, the round ends after 120 seconds.** "Down" is vanilla's
  `IsIncapacitated` (out cold counts, not only dead); any connected client in free cam keeps the round going (the
  clock does not run: vanilla's test is "every client not in free cam and down or dead"). While that holds,
  `GameServer.Update` adds to `EndRoundTimer` and ends the round at `EndRoundDelay`, taken from the first branch that
  applies, in this order:
  1. Permadeath (`RespawnMode.Permadeath`): 120 s, whether the players are down or dead ("did not acquire new characters
     in time").
  2. `AutoRestart`: 120 s while one of them is down but alive, 5 s once all are dead.
  3. (Outside a campaign, the sub at the exit or the end outpost reached: 5 s, players down or not.)
  4. Nobody can respawn (no `RespawnManager`, or `CanRespawnAgain` false for both teams): 120 s with the chat line
     `CrewDeadNoRespawns`, also once all are dead, in a campaign too (the 12-21 round).
  5. A campaign where respawning is still possible: 120 s while one of them is down but alive, 2 s once all are dead.
  6. Otherwise the timer goes back to 0, as it does as soon as one player is up again.

  An empty server counts as well; the test harness prevents that. `EndRoundTimeRemaining` is public. Since 2.22.10.1
  CWP prices a downed player by it (`<CareFixes roundclock>`, only the 120 s branches) and holds it at 45 s while a bot
  works on him (`<CareFixes holdround>`, 300 s a round). (Ref R152)
- **Characters whose AI is switched off no longer count as bots** (`IsBot`). Far from all players they're switched
  off completely, and their health isn't updated.
- **Stations can get damaged on their own:** from 60 s into the round, walls that can't withstand the depth are
  damaged at random (`SubmarineBody.UpdateDepthDamage`). It hasn't been confirmed that this is why the beacon station in
  the tests kept flooding. It did so even with no bots there, so check that before blaming them.
