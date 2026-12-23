using Barotrauma;
using Barotrauma.Items.Components;
using FarseerPhysics;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>The right button, and no hatch shut on anyone.</summary>
    internal static partial class Doorways
    {
        public static void SetStatePrefix(Door __instance, out bool __state) => __state = __instance.IsOpen;

        /// <summary>Door.SetState postfix: every way a door opens or closes goes through it.</summary>
        public static void SetStatePostfix(Door __instance, bool __state)
        {
            if (__instance.IsOpen == __state) { return; }
            try
            {
                if (!HomeScope.IsHome(__instance.Item.Submarine)) { return; }
                Changes++;
                // 2.22.8 (K2, §3.4): who really moved it (only on a change; no allocation).
                if (Config.IsAuthority) { DoorTouch.Saw(__instance, __instance.IsOpen, GameClock.Now); }
                // 2.22.2 (ADDENDUM §7.2): a door of home opened or closed (the path cache and the board's re-solve hear it).
                // Review fix: only a door the crew couldn't open again when closed (stuck, jammed, no access): an ordinary door
                // costs vanilla's path no penalty open or closed, and every toggle re-solved the board and dropped the cached
                // routes through its room (DoorSeconds absorbs it). 2.22.9: <BoardFixes events> is retired (always so).
                if (Config.IsAuthority && Restricts(__instance)) { ShipEvents.Publish(ShipEventKind.DoorChanged, __instance.Item.ID, __instance.Item.CurrentHull?.ID ?? 0, __instance.IsOpen ? 1f : 0f); }
                waitSince.Remove(__instance);
                var by = __instance.lastUser;
                if (__instance.IsOpen) { opened[__instance] = (by, by == null ? 0 : Side(__instance, by), GameClock.Now); }
                else { opened.Remove(__instance); }
                if (Trace)
                {
                    string who = by == null ? "?" : $"{by.Name}（{(__instance.IsHorizontal ? $"高 {by.WorldPosition.Y - __instance.Item.WorldPosition.Y:0}" : $"右 {by.WorldPosition.X - __instance.Item.WorldPosition.X:0}")}{(by.IsClimbing ? "、梯子上" : "")}{(by.InWater ? "、水中" : "")}）";
                    Log.Line($"[CWP 艙門] {(IsWayOut(__instance) ? "對外" : "")}{Label(__instance)} {(__instance.IsOpen ? "打開" : "關上")}：{who}", Color.Gray);
                }
            }
            catch (Exception e) { ModLog.Error("Doorways.SetState", e); }
        }

        /// <summary>Whether each home door could be opened again by the crew when it was last seen closed.</summary>
        private static Dictionary<Door, bool> openable => Mine.openable;

        /// <summary>
        /// A door whose state changes the crew's routes: stuck or jammed, or one a crew bot can't open when closed (vanilla's
        /// IndoorsSteeringManager.CanAccessDoor, as the path's GetSingleNodePenalty asks; APPROX: without the button side). An
        /// opened door is judged by its last closed state (unknown: restricts). A sea hatch nobody can open always does: vanilla passes it, the
        /// path's cost doesn't (<see cref="DoorControl.NodePenaltyPostfix"/>).
        /// </summary>
        private static bool Restricts(Door door)
        {
            if (door.IsStuck || door.IsJammed || (IsWayOut(door) && !DoorControl.HandWorked(door))) { return true; }
            if (door.IsOpen) { return !(openable.TryGetValue(door, out bool was) && was); }
            bool can = CrewCanOpen(door);
            openable[door] = can;
            return !can;
        }

        /// <summary>A crew bot that can act (input, hands) can open this closed door.</summary>
        private static bool CrewCanOpen(Door door)
        {
            foreach (var c in Character.CharacterList)
            {
                if (c == null || c.Removed || c.IsDead || !c.IsBot || !c.AllowInput || c.BothHandsDisabled || !Sides.IsCrew(c)) { continue; }
                if ((c.AIController as HumanAIController)?.PathSteering is IndoorsSteeringManager s) { return s.CanAccessDoor(door); }
            }
            return false;
        }

        public static void CheckDoorsPrefix(IndoorsSteeringManager __instance, out SteeringPath __state) =>
            __state = __instance.CurrentPath is { Unreachable: false } path ? path : null;

        /// <summary>IndoorsSteeringManager.CheckDoorsInPath postfix: the path was given up over a door only out of reach so far.</summary>
        public static void CheckDoorsPostfix(IndoorsSteeringManager __instance, SteeringPath __state, Character ___character)
        {
            if (__state == null || !__state.Unreachable || __instance.CurrentPath != __state) { return; }
            try
            {
                if (!Settings.Enabled || !Config.Enabled || !Config.IsAuthority || ___character == null || !___character.IsBot || !___character.OnOurTeam()) { return; }
                var door = __state.NextNode?.ConnectedDoor ?? __state.CurrentNode?.ConnectedDoor;
                if (door?.Item == null || door.IsOpen || door.HasIntegratedButtons || !HomeScope.IsHome(door.Item.Submarine)) { return; }
                if (Vector2.DistanceSquared(___character.WorldPosition, door.Item.WorldPosition) < NotThereYet * NotThereYet) { return; }
                if (!__instance.CanAccessDoor(door)) { return; }
                __state.Unreachable = false;
                tooFar++;
            }
            catch (Exception e) { ModLog.Error("Doorways.CheckDoors", e); }
        }

        /// <summary>
        /// Item.TryInteract prefix: a bot about to press a door or its button. Only programmatic presses by bots get past
        /// the first line; players are never held up. 2.22.8 (K2, §3.4): first, a real press of a door or a button (a key hit
        /// or a forced press; vanilla calls this every frame for a player's focused item and checks the keys inside) is
        /// recorded for DoorTouch. Ref R109: Item.TryInteract, Character.Update's focused-item call @ v1.15.40.0 (idea only).
        /// </summary>
        public static bool InteractPrefix(Item __instance, Character user, bool forceSelectKey, bool forceUseKey, ref bool __result)
        {
            if (user != null && (forceSelectKey || forceUseKey || user.IsKeyHit(InputType.Select) || user.IsKeyHit(InputType.Use)) &&
                (__instance.GetComponent<Controller>() != null || __instance.GetComponent<Door>() != null))
            {
                DoorTouch.Pressed(__instance, user, GameClock.Now);
            }
            if (!forceSelectKey || user == null || !user.IsBot) { return true; }
            try
            {
                if (!Settings.Enabled || !Settings.Courtesy || !Config.Enabled || !Config.IsAuthority || !user.OnOurTeam()) { return true; }
                var door = DoorOf(__instance);
                if (door == null || door.IsBroken || !HomeScope.IsHome(door.Item.Submarine)) { return true; }
                string wrong = DoorGate.Pressing ? null : door.IsOpen ? WrongButton(door, __instance, user) : DontOpen(door, __instance, user);
                string why = wrong ?? (door.IsOpen ? HoldOpen(door, user) : DoorGate.Pressing ? null : OutOfSensor(door, user));
                if (Trace)
                {
                    var p = Path(user);
                    Log.Line($"[CWP 艙門] {GameClock.Now:0.0} {user.Name} 按 {__instance.Name}#{__instance.ID}（{Label(door)} {(door.IsOpen ? "開著" : "關著")}{(DoorGate.Pressing ? "，CWP" : "")}）" +
                        $"高 {user.WorldPosition.Y - door.Item.WorldPosition.Y:0}，{(p == null ? "沒有路線" : $"目前 #{p.CurrentNode.ID}，下一點 #{p.NextNode?.ID}")} → {why ?? "可以"}", Color.Gray);
                }
                if (why == null) { return true; }
                // Only refused, the door it does need stayed shut: between the two hatches of a docking shaft the nearest
                // lever is the outer one's, and the bot stood there until it gave up.
                if (wrong != null && RightButton(user, door, out var wanted) is Item right)
                {
                    redirected++;
                    if (Trace || !notes.TryGetValue(wanted, out double nextNote) || GameClock.Now >= nextNote)
                    {
                        notes[wanted] = GameClock.Now + 30.0;
                        Log.Line($"[CWP 艙門] {user.Name} 不按 {Label(door)} 的 {__instance.Name}#{__instance.ID}，改按 {Label(wanted)} 的 {right.Name}#{right.ID}", Color.LightGray);
                    }
                    __result = DoorGate.Press(right, user, DoorWriter.Traversal);
                    return false;
                }
                if (door.IsOpen) { held++; }
                if (!notes.TryGetValue(door, out double next) || GameClock.Now >= next || Trace)
                {
                    notes[door] = GameClock.Now + 30.0;
                    Log.Line($"[CWP 艙門] {user.Name} 先不{(door.IsOpen ? "關" : "開")} {Label(door)}：{why}", Color.LightGray);
                }
                __result = false;
                return false;
            }
            catch (Exception e) { ModLog.Error("Doorways.Interact", e); return true; }
        }

        /// <summary>Why a bot walking its path shouldn't open this door (vanilla's choice of button); null: go ahead.</summary>
        private static string DontOpen(Door door, Item pressed, Character user)
        {
            // Caught in the closed hatch itself: opening it is the only way off it.
            if (InOwnHatch(door, user))
            {
                wedged++;
                return null;
            }
            if (IsWayOut(door) && user.CurrentHull != null && !IsDocked(door) && !GoingOut(user, door))
            {
                seaDoor++;
                return "要去的地方在船內，不打開通海的門";
            }
            // Shut on a fire the crew can't win: not opened again by someone only walking past (FireSafety.KeepsShut).
            if (FireSafety.KeepsShut(door, user)) { return "圍堵中的火場，門關著隔火"; }
            return WrongButton(door, pressed, user);
        }

        /// <summary>A sensor that doesn't open its door after all: pressed as usual after this long.</summary>
        private const double SensorWait = 4.0;
        /// <summary>Tests only: off, doors on a sensor are pressed from anywhere.</summary>
        internal static bool SensorRule = true;
        private static Dictionary<(Door, Character), (double Since, double Last)> sensorWait => Mine.sensorWait;

        /// <summary>
        /// The door's own motion sensor sets its state: pressed from outside the sensor's range it opens and shuts again
        /// at once, and vanilla stands still for a second after each press (half a minute on the ladder below it). Not
        /// pressed, the bot walks on into the range.
        /// </summary>
        private static string OutOfSensor(Door door, Character user)
        {
            if (!SensorRule) { return null; }
            var sensor = door.Item.GetDirectlyConnectedComponent<MotionSensor>();
            if (sensor?.Item == null || sensor.Item.Removed || !sensor.TriggersOn(user)) { return null; }
            Vector2 d = user.WorldPosition - (sensor.Item.WorldPosition + sensor.TransformedDetectOffset);
            if (Math.Abs(d.X) <= sensor.RangeX && Math.Abs(d.Y) <= sensor.RangeY) { return null; }
            double now = GameClock.Now;
            var key = (door, user);
            if (!sensorWait.TryGetValue(key, out var wait) || now - wait.Last > 2.0) { wait.Since = now; }
            sensorWait[key] = (wait.Since, now);
            return now - wait.Since < SensorWait ? "感應門，再靠近一點就會開" : null;
        }

        /// <summary>
        /// The button works a door that isn't in the bot's way (nor one it just went through): vanilla meant another door
        /// wired to the same circuit.
        /// </summary>
        private static string WrongButton(Door door, Item pressed, Character user)
        {
            if (pressed == door.Item || Path(user) is not SteeringPath path || InTheWay(door, user, path)) { return null; }
            if (door.IsOpen)
            {
                if (passed.TryGetValue((door.Item, user), out double at) && GameClock.Now - at < BehindTime) { return null; }
                // Closing behind itself: one of the nodes it passed last.
                for (int i = Math.Max(path.CurrentIndex - 4, 0); i < path.CurrentIndex && i < path.Nodes.Count; i++)
                {
                    if (path.Nodes[i].ConnectedDoor == door) { return null; }
                }
            }
            wrongButton++;
            return "這個按鈕是別扇門的（電路接在一起），不是要走的那扇";
        }

        /// <summary>
        /// The button of the closed door on the bot's path, if it can press it from where it is (vanilla's own rule for
        /// buttons: within reach and in sight). A door to the sea only for a bot on its way out.
        /// </summary>
        private static Item RightButton(Character user, Door not, out Door wanted)
        {
            wanted = null;
            if (Path(user) is not SteeringPath path) { return null; }
            foreach (var door in new[] { path.NextNode?.ConnectedDoor, path.CurrentNode.ConnectedDoor })
            {
                if (door?.Item == null || door == not || door.IsOpen || door.IsBroken || door.HasIntegratedButtons) { continue; }
                if (IsWayOut(door) && user.CurrentHull != null && !IsDocked(door) && !GoingOut(user, door)) { continue; }
                if (FireSafety.KeepsShut(door, user)) { continue; }
                var best = Buttons(door).Where(b => !b.Removed && CanPress(user, b)).OrderBy(b => Vector2.DistanceSquared(b.WorldPosition, user.WorldPosition)).FirstOrDefault();
                if (best == null || OutOfSensor(door, user) != null) { continue; }
                wanted = door;
                return best;
            }
            return null;
        }

        private static bool CanPress(Character user, Item button)
        {
            float reach = button.InteractDistance + ConvertUnits.ToDisplayUnits(user.AnimController.Collider.GetMaxExtent());
            return Vector2.DistanceSquared(button.WorldPosition, user.WorldPosition) < reach * reach && button.IsInteractable(user) && user.CanSeeTarget(button);
        }

        /// <summary>The buttons that work this door (see <see cref="DoorOf"/>).</summary>
        private static List<Item> Buttons(Door door)
        {
            if (!doorButtons.TryGetValue(door, out var list))
            {
                doorButtons[door] = list = Item.ItemList.Where(i => i.Submarine == door.Item.Submarine && i.GetComponent<Controller>() != null &&
                    Vector2.DistanceSquared(i.WorldPosition, door.Item.WorldPosition) < ButtonRange * ButtonRange && DoorOf(i) == door).ToList();
            }
            return list;
        }

        private static SteeringPath Path(Character c)
        {
            var path = (c.AIController as HumanAIController)?.PathSteering?.CurrentPath;
            return path == null || path.Finished || path.Unreachable || path.CurrentNode == null ? null : path;
        }

        /// <summary>The door is the path's current or next one, or lies between the bot and the node it's heading for.</summary>
        private static bool InTheWay(Door door, Character c, SteeringPath path) =>
            path.CurrentNode.ConnectedDoor == door || path.NextNode?.ConnectedDoor == door || Between(door, c.WorldPosition, path.CurrentNode.WorldPosition);

        /// <summary>The bot isn't through yet: it's on one side of the door, the node it's heading for on the other.</summary>
        private static bool Between(Door door, Vector2 from, Vector2 to)
        {
            Vector2 at = door.Item.WorldPosition;
            Vector2 a = from - at, b = to - at;
            return door.IsHorizontal
                ? Math.Sign(a.Y) != Math.Sign(b.Y) && Math.Abs(a.X) < 200f && Math.Abs(b.X) < 200f
                : Math.Sign(a.X) != Math.Sign(b.X) && Math.Abs(a.Y) < 250f && Math.Abs(b.Y) < 250f;
        }

        /// <summary>
        /// What the bot is walking to is out in the water (a person, an item, another sub); for something on the outside
        /// of our own sub it needs a suit, and never for a door itself (reached from inside). Not walking anywhere: its
        /// own business. Our own station joined to the sub is home (2.20.6): walked to through the docking hatch, never
        /// through a sea door.
        /// </summary>
        private static bool GoingOut(Character user, Door door)
        {
            if (user.AIController is not HumanAIController ai || ai.ObjectiveManager.GetActiveObjective() is not AIObjectiveGoTo goTo || goTo.Target == null) { return true; }
            var target = goTo.Target;
            if (target is Hull hull) { return Elsewhere(hull.Submarine, user); }
            if (target is Item item)
            {
                if (item.GetComponent<Door>() != null && item.Submarine == user.Submarine) { return false; }
                return item.CurrentHull == null && (Elsewhere(item.Submarine, user) || HumanAIController.HasDivingSuit(user));
            }
            if (target is Character other) { return other.CurrentHull == null || Elsewhere(other.Submarine, user); }
            return Elsewhere(target.Submarine, user);
        }

        /// <summary>A sub other than the bot's, and not the other half of home joined to it (the sub and our station while docked).</summary>
        private static bool Elsewhere(Submarine sub, Character user) =>
            sub != user.Submarine && !(sub != null && user.Submarine != null && HomeScope.IsHome(sub) && HomeScope.IsHome(user.Submarine) && sub.IsConnectedTo(user.Submarine));

        /// <summary>
        /// Why <paramref name="closer"/> shouldn't close this door right now; null: go ahead. <paramref name="harmless"/>
        /// (2.22.3 recheck r5a-1, a pressure close): someone in the doorway it says the push can't harm isn't waited for.
        /// </summary>
        internal static string HoldOpen(Door door, Character closer, bool onPurpose = false, Func<Character, bool> harmless = null)
        {
            onPurpose |= DoorGate.Pressing;
            if (!Settings.Enabled || !Settings.Courtesy || door.IsBroken || !Narrow(door)) { return null; }
            double now = GameClock.Now;
            foreach (var c in Character.CharacterList)
            {
                if (c != closer && Counts(c) && InDoorway(door, c) && harmless?.Invoke(c) != true) { return $"{c.Name} 在門口"; }
            }
            if (InOwnHatch(door, closer)) { return "自己還在艙口裡"; }
            if (!onPurpose && Path(closer) is SteeringPath path && Between(door, closer.WorldPosition, path.CurrentNode.WorldPosition)) { return "自己還沒過去"; }
            if (!onPurpose && opened.TryGetValue(door, out var last) && last.By == closer && last.Side != 0 && now - last.At < ThroughTime && Side(door, closer) == last.Side)
            {
                return "自己剛打開，還沒過去";
            }
            // Water behind it: nobody else is worth waiting for.
            if (DoorControl.HoldsWater(door)) { return null; }
            var coming = Character.CharacterList.FirstOrDefault(c => c != closer && Counts(c) && !c.IsIncapacitated && Coming(door, c));
            if (coming == null)
            {
                waitSince.Remove(door);
                return null;
            }
            if (!waitSince.TryGetValue(door, out double since)) { waitSince[door] = since = now; }
            return now - since < (door.IsHorizontal ? MaxWaitHatch : MaxWait) ? $"{coming.Name} 正要通過" : null;
        }

        /// <summary>
        /// 2.22.3 recheck (r4a-2): <paramref name="c"/> is one <see cref="HoldOpen"/> waits for before any press: in the opening of
        /// a hatch or other narrow door, with the courtesy rule on (PressureDoors offers no close while this holds).
        /// </summary>
        internal static bool InTheWay(Door door, Character c) =>
            door != null && c != null && Settings.Enabled && Settings.Courtesy && !door.IsBroken && Narrow(door) && Counts(c) && InDoorway(door, c);

        /// <summary>
        /// Upright in a hatch (on the ladder or swimming up or down the shaft): half a body to either side. Closed on
        /// itself the hatch holds it there. On foot it's only the floor it stands next to.
        /// </summary>
        private static bool InOwnHatch(Door door, Character c)
        {
            if (!door.IsHorizontal || !(c.IsClimbing || c.AnimController.InWater)) { return false; }
            Vector2 d = c.WorldPosition - door.Item.WorldPosition;
            return Math.Abs(d.Y) < OwnHatchHalf && Math.Abs(d.X) < AcrossHalf;
        }

        /// <summary>Which side of the door someone is on: 1 above or to the right, -1 below or to the left.</summary>
        private static int Side(Door door, Character c)
        {
            Vector2 d = c.WorldPosition - door.Item.WorldPosition;
            return Math.Sign(door.IsHorizontal ? d.Y : d.X);
        }

        /// <summary>Hatches, doors to the sea and airlock doors: where vanilla's closing goes wrong. Ordinary doors are fine.</summary>
        private static bool Narrow(Door door) => door.IsHorizontal || IsWayOut(door) || IsInnerDoor(door);

        private static bool Counts(Character c) =>
            c != null && !c.Removed && !c.IsDead && c.IsHuman && (c.OnOurTeam() || Passengers.IsPassenger(c));

        /// <summary>Any part of the body in the opening (a closing hatch pushes whoever is in it back).</summary>
        private static bool InDoorway(Door door, Character c)
        {
            Vector2 d = c.WorldPosition - door.Item.WorldPosition;
            return door.IsHorizontal
                ? InOwnHatch(door, c) || (Math.Abs(d.Y) < HatchHalf && Math.Abs(d.X) < AcrossHalf)
                : Math.Abs(d.X) < (c.AnimController.InWater ? SwimHalf : DoorHalf) && Math.Abs(d.Y) < AcrossHalf;
        }

        /// <summary>A player close by or heading for it, a bot whose path goes through it next.</summary>
        private static bool Coming(Door door, Character c)
        {
            Vector2 toDoor = door.Item.WorldPosition - c.WorldPosition;
            float distance = toDoor.Length();
            if (!c.IsBot)
            {
                if (distance < PlayerNear) { return true; }
                if (distance > PlayerComing) { return false; }
                Vector2 velocity = c.AnimController?.Collider?.LinearVelocity ?? Vector2.Zero;
                float speed = velocity.Length();
                return speed > 0.5f && Vector2.Dot(velocity, toDoor) > 0.5f * speed * distance;
            }
            return distance < BotComing && OnPath(door, c);
        }

        private static bool OnPath(Door door, Character c)
        {
            var path = (c.AIController as HumanAIController)?.PathSteering?.CurrentPath;
            if (path == null || path.Finished || path.Unreachable) { return false; }
            for (int i = path.CurrentIndex; i < path.Nodes.Count && i <= path.CurrentIndex + NodesAhead; i++)
            {
                if (i >= 0 && path.Nodes[i].ConnectedDoor == door) { return true; }
            }
            return false;
        }
    }
}
