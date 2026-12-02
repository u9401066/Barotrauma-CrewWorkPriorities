# Notes on vanilla behaviour

Things about Barotrauma and LuaCs that have already caused bugs in CWP, or cost a lot of time. They come from the
decompiled game (1.15.33.2 unless noted otherwise; 1.15.34.1 changed none of the server code they're about) and from
tests. Vanilla can change at any time, so check the code
before relying on one of these. [繁體中文](VANILLA-NOTES.zh-TW.md)

To read a class yourself: `ilspycmd -t Barotrauma.AIObjectiveGoTo DedicatedServer.dll`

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
- **Lua mods install their patches when the round starts.** Before that, you can't see which methods they change.

## Objectives and orders

- **One trip at a time:** `AddObjective` removes all other objectives of the same type (such as `ContainItem`). For types
  that allow several (such as `GetItem`), it removes the first one if `IsDuplicate` says it's the same, which by default
  only compares their option. So a second trip usually replaces the first. Always use `Managed`.
- **Two ways to a priority:** main objectives are ranked through `CalculatePriority`, but the sub-objectives of loops
  (repairs, leaks) through `GetPriority`. A patch on only one of them misses half the cases.
- **Reports:** loop objectives without an order only work on reported targets. Vanilla bots report a damaged device only
  below half its repair threshold (usually about 40%), so worn devices were never repaired. They also skip targets they
  once failed to reach.
- **Orders made in code** need `.WithManualPriority(CharacterInfo.HighestManualOrderPriority)`. Otherwise their priority
  is 0, and they never run.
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
- **A blocked shot makes the bot move closer.** Several bots then end up in the same place.
- **Unconscious monsters usually aren't targets.** Vanilla's intruder objective drops them unless they regenerate by
  themselves, and `WorldState.IsHostile` doesn't count them either (except husks, which get back up). Monsters are often
  unconscious just before they die. To find out who killed what, decide in a prefix on `Character.Kill`.
- **Distant monsters are switched off.** On a server without players they don't move, so turrets hardly ever fire.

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
- **A bot's harmless "attack":** `RespondToAttack` ignores damage ≤ 0 from a bot (or the same team), so an affliction
  without vitality (Neurotrauma's blood loss from a blood draw) makes nobody hostile and costs no reputation.
- **Invulnerable (`GodMode`) also means immune to pressure:** the bot then doesn't look for a suit.

## Server

- **When no player is alive and nobody can respawn, the round ends after 120 seconds.** An empty server counts as well.
  The test harness prevents that.
- **Characters whose AI is switched off no longer count as bots** (`IsBot`). Far from all players they're switched
  off completely, and their health isn't updated.
- **Stations can get damaged on their own:** from 60 s into the round, walls that can't withstand the depth are
  damaged at random (`SubmarineBody.UpdateDepthDamage`). It hasn't been confirmed that this is why the beacon station in
  the tests kept flooding. It did so even with no bots there, so check that before blaming them.
