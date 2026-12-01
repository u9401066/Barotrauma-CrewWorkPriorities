using Barotrauma;
using Barotrauma.Items.Components;
using FarseerPhysics;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 門口禮讓與巡艙口 (doorways).
    ///
    /// Buttons: to open a door, a vanilla bot presses the nearest button connected to it in any way, through logic
    /// gates and backwards too. On a sub whose inner and outer hatches are wired together (an interlock) that's the
    /// INNER hatch's lever: wanting the outer one open, the bot opened and closed the inner one every second, shut it
    /// on itself and hung on the ladder for minutes, with everyone else behind it. A bot's press on a button that works
    /// another door than the one in its way is skipped. Nor does a bot open a door to the sea on the way to something
    /// aboard (repairing the outer hatch itself, a hatch marked "bots keep open").
    ///
    /// Out of reach: a closed door ahead whose button isn't within arm's reach at that moment makes vanilla give up the
    /// whole path ("can't get there!"). On a ladder the path jumps ahead to the hatch as soon as the bot grabs it, two
    /// metres below the lever, so it hung there for good. If the bot can work the door and is merely too far away, the
    /// path stays and it presses the lever once it's there (or the stuck detection takes over).
    ///
    /// Courtesy: a vanilla bot closes doors behind itself, and in airlocks and docking hatches ("wet rooms") it doesn't
    /// look whether anyone else is coming: escorts shut the hatch in the player's face. At hatches, doors to the sea
    /// and airlock doors a bot doesn't close what it isn't through yet, nor on someone in the doorway, nor (for a few
    /// seconds) while someone else is about to come through. A door holding water back only waits for whoever is in
    /// the doorway. Not more than that: a hatch is the floor of the room above, whoever just came up through it falls
    /// back down while it stays open.
    ///
    /// Closing behind: whether a bot has gone through a hatch, a door to the sea or an airlock door is seen from where it
    /// is, not from its path (that's planned anew on the way in, and no longer knew the hatch just passed: miners left
    /// the outer hatch open). The last one through closes it: coming in from inside, going out with the lever outside,
    /// if there is one.
    ///
    /// Patrol: leaving through one way out and coming back through another leaves the first one open. A door or hatch to
    /// the sea (or an airlock's inner door) open with nobody using it gets closed by a free crewmate; not while someone
    /// out there may still come back through it, nor one that can't be opened again from outside, nor (with people out)
    /// the outer door of a flooded airlock whose inner door is shut: to get there it would have to let the water in.
    /// </summary>
    internal static class Doorways
    {
        /// <summary>&lt;Doorways&gt;: bots wait for others at hatches, and close ways out left open.</summary>
        internal static class Settings
        {
            public static bool Enabled = true;
            public static bool Courtesy = true;
            public static bool Patrol = true;
            /// <summary>The last bot through closes it.</summary>
            public static bool CloseBehind = true;
            /// <summary>Open with nobody using it this long: someone goes and closes it.</summary>
            public static float Delay = 20f;
            public static float Priority = 45f;

            public static void Load(SectionReader r)
            {
                Enabled = r.Bool("enabled", true);
                Courtesy = r.Bool("courtesy", true);
                Patrol = r.Bool("patrol", true);
                CloseBehind = r.Bool("closebehind", true);
                Delay = r.Float("delay", 20f, 3f, 600f);
                Priority = r.Priority("priority", 45f);
            }
        }

        // ---------- courtesy ----------

        /// <summary>A bot that opened it and is still on the same side doesn't close it again for this long.</summary>
        private const double ThroughTime = 5.0;
        /// <summary>Waiting for someone who is coming, at most this long per opening (a hatch: see the class comment).</summary>
        private const double MaxWait = 6.0;
        private const double MaxWaitHatch = 3.0;
        /// <summary>A body crossing the opening: along the passage (swimming bodies lie flat) and across it.</summary>
        private const float HatchHalf = 50f;
        /// <summary>The closer's own body (vanilla closes behind itself only farther off than this; a wrong button doesn't).</summary>
        private const float OwnHatchHalf = 90f;
        private const float SwimHalf = 90f;
        private const float DoorHalf = 45f;
        private const float AcrossHalf = 110f;
        private const float PlayerNear = 220f;
        private const float PlayerComing = 450f;
        private const float BotComing = 600f;
        private const int NodesAhead = 3;

        /// <summary>Who opened it when, and on which side of it they were.</summary>
        private static readonly Dictionary<Door, (Character By, int Side, double At)> opened = new Dictionary<Door, (Character, int, double)>();
        private static readonly Dictionary<Door, double> waitSince = new Dictionary<Door, double>();
        private static readonly Dictionary<Item, Door> buttonDoors = new Dictionary<Item, Door>();
        private static readonly Dictionary<Door, double> notes = new Dictionary<Door, double>();
        private static int held, wrongButton, seaDoor, tooFar, redirected, wedged;
        private static readonly Dictionary<Door, List<Item>> doorButtons = new Dictionary<Door, List<Item>>();
        /// <summary>Farther than this from the door, its button may well be out of reach yet.</summary>
        private const float NotThereYet = 130f;
        /// <summary>CWP's own errand presses the button: it means this very door.</summary>
        private static bool direct;
        /// <summary>A button farther than this from a door it's wired to (a bridge panel) doesn't count as that door's.</summary>
        private const float ButtonRange = 500f;

        /// <summary>Every opening or closing of a door of our subs this round (for the tests).</summary>
        internal static int Changes { get; private set; }
        /// <summary>Tests: every change goes to the console.</summary>
        internal static bool Trace;

        // ---------- patrol ----------

        private const double UpdateInterval = 2.0;
        private const double FailCooldown = 60.0;
        private const float PatrolRange = 4000f;
        /// <summary>Someone out in the water this close may come back through it.</summary>
        private const float ReturnRange = 1500f;
        /// <summary>A hostile outside this close to an open way out: it's closed at once (unless someone is right there).</summary>
        private const float ThreatRange = 3000f;
        private const float RightThere = 500f;
        private const double UrgentDelay = 4.0;

        private sealed class Job
        {
            public Character Bot;
            public AIObjectiveCloseDoor Objective;
            public bool Urgent;
        }

        private static readonly Dictionary<Door, double> unusedSince = new Dictionary<Door, double>();
        private static readonly Dictionary<Door, Job> jobs = new Dictionary<Door, Job>();
        private static readonly Dictionary<Door, double> cooldown = new Dictionary<Door, double>();
        private static double nextUpdate;
        private static int closed, failed;

        public static void Reset()
        {
            opened.Clear();
            Trace = false;
            waitSince.Clear();
            buttonDoors.Clear();
            lastPress.Clear();
            doorButtons.Clear();
            notes.Clear();
            unusedSince.Clear();
            jobs.Clear();
            cooldown.Clear();
            sides.Clear();
            passed.Clear();
            behind.Clear();
            nextLook.Clear();
            narrow.Clear();
            caught.Clear();
            sensorWait.Clear();
            nextUpdate = closeNowUntil = nextNarrow = 0;
            closedBehind = wedged = 0;
            held = wrongButton = seaDoor = tooFar = redirected = closed = failed = Changes = 0;
        }

        // ---------------------------------------------------------------- courtesy

        public static void SetStatePrefix(Door __instance, out bool __state) => __state = __instance.IsOpen;

        /// <summary>Door.SetState postfix: every way a door opens or closes goes through it.</summary>
        public static void SetStatePostfix(Door __instance, bool __state)
        {
            if (__instance.IsOpen == __state) { return; }
            try
            {
                if (!WorldState.IsCrewSub(__instance.Item.Submarine)) { return; }
                Changes++;
                waitSince.Remove(__instance);
                var by = __instance.lastUser;
                if (__instance.IsOpen) { opened[__instance] = (by, by == null ? 0 : Side(__instance, by), Timing.TotalTime); }
                else { opened.Remove(__instance); }
                if (Trace)
                {
                    string who = by == null ? "?" : $"{by.Name}（{(__instance.IsHorizontal ? $"高 {by.WorldPosition.Y - __instance.Item.WorldPosition.Y:0}" : $"右 {by.WorldPosition.X - __instance.Item.WorldPosition.X:0}")}{(by.IsClimbing ? "、梯子上" : "")}{(by.InWater ? "、水中" : "")}）";
                    DebugConsole.NewMessage($"[CWP 艙門] {(IsWayOut(__instance) ? "對外" : "")}{Label(__instance)} {(__instance.IsOpen ? "打開" : "關上")}：{who}", Color.Gray);
                }
            }
            catch (Exception e) { Patches.Log("Doorways.SetState", e); }
        }

        public static void CheckDoorsPrefix(IndoorsSteeringManager __instance, out SteeringPath __state) =>
            __state = __instance.CurrentPath is { Unreachable: false } path ? path : null;

        /// <summary>IndoorsSteeringManager.CheckDoorsInPath postfix: the path was given up over a door only out of reach so far.</summary>
        public static void CheckDoorsPostfix(IndoorsSteeringManager __instance, SteeringPath __state, Character ___character)
        {
            if (__state == null || !__state.Unreachable || __instance.CurrentPath != __state) { return; }
            try
            {
                if (!Settings.Enabled || !Config.Enabled || !Config.IsAuthority || ___character == null || !___character.IsBot || !___character.IsOnPlayerTeam) { return; }
                var door = __state.NextNode?.ConnectedDoor ?? __state.CurrentNode?.ConnectedDoor;
                if (door?.Item == null || door.IsOpen || door.HasIntegratedButtons || !WorldState.IsCrewSub(door.Item.Submarine)) { return; }
                if (Vector2.DistanceSquared(___character.WorldPosition, door.Item.WorldPosition) < NotThereYet * NotThereYet) { return; }
                if (!__instance.CanAccessDoor(door)) { return; }
                __state.Unreachable = false;
                tooFar++;
            }
            catch (Exception e) { Patches.Log("Doorways.CheckDoors", e); }
        }

        private const double PressGap = 1.5;
        private static readonly Dictionary<Item, (Character Who, double At)> lastPress = new Dictionary<Item, (Character, double)>();

        /// <summary>
        /// Presses a door (or its button) on purpose: no second-guessing which door is meant. Not right after someone
        /// else did: most buttons toggle, and two bots "shutting" the same airlock behind them left it open.
        /// </summary>
        internal static bool Press(Item button, Character character)
        {
            var key = DoorOf(button)?.Item ?? button;
            double now = Timing.TotalTime;
            if (lastPress.TryGetValue(key, out var last) && last.Who != character && now - last.At < PressGap) { return false; }
            if (lastPress.Count > 64) { lastPress.Clear(); }
            lastPress[key] = (character, now);
            direct = true;
            try { return button.TryInteract(character, ignoreRequiredItems: false, forceSelectKey: true, forceUseKey: false); }
            finally { direct = false; }
        }

        /// <summary>
        /// Item.TryInteract prefix: a bot about to press a door or its button. Only programmatic presses by bots get past
        /// the first line; players are never held up.
        /// </summary>
        public static bool InteractPrefix(Item __instance, Character user, bool forceSelectKey, ref bool __result)
        {
            if (!forceSelectKey || user == null || !user.IsBot) { return true; }
            try
            {
                if (!Settings.Enabled || !Settings.Courtesy || !Config.Enabled || !Config.IsAuthority || !user.IsOnPlayerTeam) { return true; }
                var door = DoorOf(__instance);
                if (door == null || door.IsBroken || !WorldState.IsCrewSub(door.Item.Submarine)) { return true; }
                string wrong = direct ? null : door.IsOpen ? WrongButton(door, __instance, user) : DontOpen(door, __instance, user);
                string why = wrong ?? (door.IsOpen ? HoldOpen(door, user) : direct ? null : OutOfSensor(door, user));
                if (Trace)
                {
                    var p = Path(user);
                    DebugConsole.NewMessage($"[CWP 艙門] {Timing.TotalTime:0.0} {user.Name} 按 {__instance.Name}#{__instance.ID}（{Label(door)} {(door.IsOpen ? "開著" : "關著")}{(direct ? "，CWP" : "")}）" +
                        $"高 {user.WorldPosition.Y - door.Item.WorldPosition.Y:0}，{(p == null ? "沒有路線" : $"目前 #{p.CurrentNode.ID}，下一點 #{p.NextNode?.ID}")} → {why ?? "可以"}", Color.Gray);
                }
                if (why == null) { return true; }
                // Only refused, the door it does need stayed shut: between the two hatches of a docking shaft the nearest
                // lever is the outer one's, and the bot stood there until it gave up.
                if (wrong != null && RightButton(user, door, out var wanted) is Item right)
                {
                    redirected++;
                    if (Trace || !notes.TryGetValue(wanted, out double nextNote) || Timing.TotalTime >= nextNote)
                    {
                        notes[wanted] = Timing.TotalTime + 30.0;
                        DebugConsole.NewMessage($"[CWP 艙門] {user.Name} 不按 {Label(door)} 的 {__instance.Name}#{__instance.ID}，改按 {Label(wanted)} 的 {right.Name}#{right.ID}", Color.LightGray);
                    }
                    __result = Press(right, user);
                    return false;
                }
                if (door.IsOpen) { held++; }
                if (!notes.TryGetValue(door, out double next) || Timing.TotalTime >= next || Trace)
                {
                    notes[door] = Timing.TotalTime + 30.0;
                    DebugConsole.NewMessage($"[CWP 艙門] {user.Name} 先不{(door.IsOpen ? "關" : "開")} {Label(door)}：{why}", Color.LightGray);
                }
                __result = false;
                return false;
            }
            catch (Exception e) { Patches.Log("Doorways.Interact", e); return true; }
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
            return WrongButton(door, pressed, user);
        }

        /// <summary>A sensor that doesn't open its door after all: pressed as usual after this long.</summary>
        private const double SensorWait = 4.0;
        /// <summary>Tests only: off, doors on a sensor are pressed from anywhere.</summary>
        internal static bool SensorRule = true;
        private static readonly Dictionary<(Door, Character), (double Since, double Last)> sensorWait = new Dictionary<(Door, Character), (double, double)>();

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
            double now = Timing.TotalTime;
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
                if (passed.TryGetValue((door, user), out double at) && Timing.TotalTime - at < BehindTime) { return null; }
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
        /// own business.
        /// </summary>
        private static bool GoingOut(Character user, Door door)
        {
            if (user.AIController is not HumanAIController ai || ai.ObjectiveManager.GetActiveObjective() is not AIObjectiveGoTo goTo || goTo.Target == null) { return true; }
            var target = goTo.Target;
            if (target is Hull hull) { return hull.Submarine != user.Submarine; }
            if (target is Item item)
            {
                if (item.GetComponent<Door>() != null && item.Submarine == user.Submarine) { return false; }
                return item.CurrentHull == null && (item.Submarine != user.Submarine || HumanAIController.HasDivingSuit(user));
            }
            if (target is Character other) { return other.CurrentHull == null || other.Submarine != user.Submarine; }
            return target.Submarine != user.Submarine;
        }

        /// <summary>Why <paramref name="closer"/> shouldn't close this door right now; null: go ahead.</summary>
        internal static string HoldOpen(Door door, Character closer, bool onPurpose = false)
        {
            onPurpose |= direct;
            if (!Settings.Enabled || !Settings.Courtesy || door.IsBroken || !Narrow(door)) { return null; }
            double now = Timing.TotalTime;
            foreach (var c in Character.CharacterList)
            {
                if (c != closer && Counts(c) && InDoorway(door, c)) { return $"{c.Name} 在門口"; }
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
            c != null && !c.Removed && !c.IsDead && c.IsHuman && (c.IsOnPlayerTeam || Passengers.IsPassenger(c));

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

        /// <summary>The door itself, or the one this button works (the nearest if it works several).</summary>
        private static Door DoorOf(Item item)
        {
            if (item.GetComponent<Door>() is Door own) { return own; }
            if (item.GetComponent<Controller>() == null) { return null; }
            if (buttonDoors.TryGetValue(item, out var known)) { return known; }
            var doors = item.GetConnectedComponents<Door>(recursive: true);
            foreach (var linked in item.linkedTo)
            {
                if (linked is Item other && other.GetComponent<Door>() is Door door && !doors.Contains(door)) { doors.Add(door); }
            }
            var nearest = doors.Where(d => d?.Item != null && !d.Item.Removed && Vector2.DistanceSquared(d.Item.WorldPosition, item.WorldPosition) < ButtonRange * ButtonRange)
                .OrderBy(d => Vector2.DistanceSquared(d.Item.WorldPosition, item.WorldPosition)).FirstOrDefault();
            buttonDoors[item] = nearest;
            return nearest;
        }

        // ---------------------------------------------------------------- closing behind

        private const double LookInterval = 0.1;
        private const double NarrowInterval = 5.0;
        /// <summary>Through it this long ago: still its to close.</summary>
        private const double BehindTime = 8.0;
        private const double PressInterval = 1.0;
        private const int MaxPresses = 2;
        private const float PassAlong = 300f;

        private sealed class Passage
        {
            public Door Door;
            public double Until, NextPress;
            public int Presses;
        }

        private static readonly Dictionary<(Door, Character), int> sides = new Dictionary<(Door, Character), int>();
        private static readonly Dictionary<(Door, Character), double> passed = new Dictionary<(Door, Character), double>();
        private static readonly Dictionary<Character, Passage> behind = new Dictionary<Character, Passage>();
        private static readonly Dictionary<Character, double> nextLook = new Dictionary<Character, double>();
        private static readonly List<Door> narrow = new List<Door>();
        private static double nextNarrow;
        private static int closedBehind;

        /// <summary>HumanAIController.Update postfix: did the bot just go through one, and is it time to close it?</summary>
        public static void BotUpdatePostfix(HumanAIController __instance)
        {
            var bot = __instance.Character;
            if (!Settings.CloseBehind || !Settings.Enabled || !Config.Enabled || !Config.IsAuthority || bot == null) { return; }
            double now = Timing.TotalTime;
            if (nextLook.TryGetValue(bot, out double next) && now < next) { return; }
            nextLook[bot] = now + LookInterval;
            try
            {
                if (!Config.IsManagedBot(bot) || bot.IsIncapacitated) { return; }
                if (now >= nextNarrow)
                {
                    nextNarrow = now + NarrowInterval;
                    narrow.Clear();
                    narrow.AddRange(Door.DoorList.Where(d => d?.Item != null && !d.Item.Removed && WorldState.IsCrewSub(d.Item.Submarine) && (IsWayOut(d) || IsInnerDoor(d))));
                }
                foreach (var door in narrow)
                {
                    var key = (door, bot);
                    Vector2 d = bot.WorldPosition - door.Item.WorldPosition;
                    if (Math.Abs(door.IsHorizontal ? d.Y : d.X) > PassAlong || Math.Abs(door.IsHorizontal ? d.X : d.Y) > AcrossHalf)
                    {
                        sides.Remove(key);
                        continue;
                    }
                    int side = Side(door, bot);
                    if (sides.TryGetValue(key, out int before) && before != 0 && side != 0 && before != side && (door.IsOpen || door.IsBroken))
                    {
                        passed[key] = now;
                        behind[bot] = new Passage { Door = door, Until = now + BehindTime };
                    }
                    sides[key] = side;
                }
                if (behind.TryGetValue(bot, out var passage)) { CloseBehind(bot, passage, now); }
                FreeFromHatch(bot, now);
            }
            catch (Exception e) { Patches.Log("Doorways.BotUpdate", e); }
        }

        /// <summary>The middle of the body this close to a closed hatch: the hatch is through it (just below one it's farther off).</summary>
        private const float CaughtHalf = 60f;
        private const float CaughtSpeed = 0.5f;
        private const double CaughtTime = 1.0;
        private const double CaughtForce = 5.0;
        private static readonly Dictionary<Character, (Door Door, double Since, double Next)> caught = new Dictionary<Character, (Door, double, double)>();

        /// <summary>
        /// Held fast by a hatch that shut on it (a motion sensor shuts its hatch on whoever stands still in it). Vanilla
        /// only opens the next door on its path, not the one around its waist: that one's own button is pressed, and if
        /// none is in reach it's opened anyway after a while.
        /// </summary>
        private static void FreeFromHatch(Character bot, double now)
        {
            Door hatch = null;
            if (bot.IsClimbing || bot.AnimController.InWater)
            {
                foreach (var d in narrow)
                {
                    if (d?.Item == null || d.Item.Removed || !d.IsHorizontal || !d.IsClosed || d.IsBroken || d.IsStuck || d.IsJammed) { continue; }
                    Vector2 off = bot.WorldPosition - d.Item.WorldPosition;
                    if (Math.Abs(off.Y) < CaughtHalf && Math.Abs(off.X) < AcrossHalf) { hatch = d; break; }
                }
            }
            if (hatch == null || (bot.AnimController.Collider?.LinearVelocity.Length() ?? 0f) > CaughtSpeed)
            {
                caught.Remove(bot);
                return;
            }
            if (!caught.TryGetValue(bot, out var state) || state.Door != hatch)
            {
                caught[bot] = (hatch, now, now + CaughtTime);
                return;
            }
            if (now < state.Next) { return; }
            caught[bot] = (hatch, state.Since, now + PressInterval);
            var button = Buttons(hatch).Where(b => !b.Removed && CanPress(bot, b)).OrderBy(b => Vector2.DistanceSquared(b.WorldPosition, bot.WorldPosition)).FirstOrDefault();
            if (button != null && !bot.LockHands) { Press(button, bot); }
            else if (now - state.Since >= CaughtForce) { hatch.TrySetState(true, false, true); }
            else { return; }
            wedged++;
            DebugConsole.NewMessage($"[CWP 艙門] {bot.Name} 被 {Label(hatch)} 夾住 → {(button != null ? $"按 {button.Name}#{button.ID} 打開" : "碰不到按鈕，直接打開")}脫身", Color.Orange);
        }

        private static void CloseBehind(Character bot, Passage passage, double now)
        {
            var door = passage.Door;
            if (now > passage.Until || door.Item.Removed || door.IsClosed || door.IsBroken || door.IsJammed || door.IsStuck || passage.Presses >= MaxPresses)
            {
                behind.Remove(bot);
                return;
            }
            if (now < passage.NextPress || bot.LockHands || !ShouldCloseBehind(door, bot) || InDoorway(door, bot) || HoldOpen(door, bot, onPurpose: true) != null) { return; }
            var button = door.HasIntegratedButtons ? (bot.CanInteractWith(door.Item) ? door.Item : null)
                : Buttons(door).Where(b => !b.Removed && CanPress(bot, b)).OrderBy(b => Vector2.DistanceSquared(b.WorldPosition, bot.WorldPosition)).FirstOrDefault();
            if (button == null) { return; }
            passage.NextPress = now + PressInterval;
            passage.Presses++;
            Press(button, bot);
            if (!door.IsClosed && door.IsOpen) { return; }
            behind.Remove(bot);
            closedBehind++;
            DebugConsole.NewMessage($"[CWP 艙門] {bot.Name} {(bot.CurrentHull == null ? "出去" : "進來")}後隨手關上 {Label(door)}", Color.LightGreen);
        }

        /// <summary>
        /// Not on a docked sub or at an outpost (people walk in and out). A door to the sea: nobody who'd be shut out,
        /// whoever is right outside is let in first.
        /// </summary>
        private static bool ShouldCloseBehind(Door door, Character bot)
        {
            bool wayOut = IsWayOut(door);
            if ((door.BotsShouldKeepOpen && !wayOut) || IsDocked(door) || (WorldState.Docked && WorldState.AtOutpost)) { return false; }
            if (!wayOut) { return true; }
            bool opens = OpensFromOutside(door);
            if (bot.CurrentHull == null && !opens) { return false; }
            foreach (var c in Character.CharacterList)
            {
                if (c == bot || !Counts(c) || c.CurrentHull != null || c.Submarine != null) { continue; }
                // Back inside: the others out there open it themselves, unless they are at the door already (or can't).
                if (!opens || (bot.CurrentHull != null && Vector2.DistanceSquared(c.WorldPosition, door.Item.WorldPosition) < PlayerComing * PlayerComing && Heading(door, c))) { return false; }
            }
            return true;
        }

        /// <summary>On its way to the door (a bot by its path, anyone by the way they move).</summary>
        private static bool Heading(Door door, Character c)
        {
            if (c.IsBot && OnPath(door, c)) { return true; }
            Vector2 toDoor = door.Item.WorldPosition - c.WorldPosition;
            Vector2 velocity = c.AnimController?.Collider?.LinearVelocity ?? Vector2.Zero;
            return velocity.Length() > 0.5f && Vector2.Dot(velocity, toDoor) > 0.5f * velocity.Length() * toDoor.Length();
        }

        /// <summary>
        /// A flooded airlock or hatch chamber shut off from the rest of the sub: going in to its outer door lets the
        /// water through.
        /// </summary>
        private static bool SealedFlooded(Hull room) =>
            room != null && Escort.IsExit(room) && room.WaterPercentage > 40f &&
            room.ConnectedGaps.Where(g => g.IsRoomToRoom).All(g => g.ConnectedDoor is Door d ? d.IsClosed && !d.IsBroken : g.Open < 0.1f);

        // ---------------------------------------------------------------- ways out

        /// <summary>A door or hatch between a room of ours and the sea.</summary>
        internal static bool IsWayOut(Door door) => door?.LinkedGap is Gap gap && !gap.IsRoomToRoom;

        /// <summary>Between a way out's room (an airlock, a docking hatch) and the rest of the sub.</summary>
        private static bool IsInnerDoor(Door door)
        {
            if (door?.LinkedGap is not Gap gap || !gap.IsRoomToRoom) { return false; }
            var hulls = gap.linkedTo.OfType<Hull>().ToList();
            return hulls.Count == 2 && Escort.IsExit(hulls[0]) != Escort.IsExit(hulls[1]);
        }

        /// <summary>A docking port in use: people walk through it, and the port works the door itself.</summary>
        private static bool IsDocked(Door door) => DockingPort.List.Any(p => p != null && p.Docked && (p.Door == door ||
            (p.Item.Submarine == door.Item.Submarine && Vector2.DistanceSquared(p.Item.WorldPosition, door.Item.WorldPosition) < 300f * 300f)));

        private static Hull Inside(Door door) => door.LinkedGap?.linkedTo.OfType<Hull>().OrderBy(h => Escort.IsExit(h) ? 1 : 0).FirstOrDefault();

        internal static string Label(Door door) => $"{Storage.HullName(Inside(door) ?? door.Item.CurrentHull)}的{door.Item.Name}#{door.Item.ID}";

        /// <summary>Doors to the sea standing open with nobody in them (the safety check lists them).</summary>
        internal static List<Door> OpenWaysOut() =>
            Door.DoorList.Where(d => d?.Item != null && !d.Item.Removed && WorldState.IsCrewSub(d.Item.Submarine) && IsWayOut(d) && !d.IsBroken && d.IsOpen && !IsDocked(d)).ToList();

        /// <summary>Broken ones can't be closed at all.</summary>
        internal static List<Door> BrokenWaysOut() =>
            Door.DoorList.Where(d => d?.Item != null && !d.Item.Removed && WorldState.IsCrewSub(d.Item.Submarine) && IsWayOut(d) && d.IsBroken && !IsDocked(d)).ToList();

        // ---------------------------------------------------------------- patrol

        private const double CloseNowTime = 60.0;
        private static double closeNowUntil;

        /// <summary>About to leave: open ways out are closed at once, at an outpost too (nobody walks in and out anymore).</summary>
        internal static void CloseNow(double now)
        {
            closeNowUntil = now + CloseNowTime;
            nextUpdate = 0;
        }

        public static void Update()
        {
            if (!Settings.Enabled || !Settings.Patrol || !Config.Enabled || !Config.IsAuthority) { return; }
            double now = Timing.TotalTime;
            if (now < nextUpdate) { return; }
            nextUpdate = now + UpdateInterval;
            var mainSub = Submarine.MainSub;
            if (mainSub == null) { return; }
            Follow(now);
            bool leaving = now < closeNowUntil;
            bool port = WorldState.Docked && WorldState.AtOutpost && !leaving;
            foreach (var door in Door.DoorList)
            {
                if (door?.Item == null || door.Item.Removed || jobs.ContainsKey(door)) { continue; }
                if (port || !ShouldClose(door, out bool urgent))
                {
                    unusedSince.Remove(door);
                    continue;
                }
                if (!unusedSince.TryGetValue(door, out double since)) { unusedSince[door] = since = now; }
                if (now - since < (leaving ? 0f : urgent ? UrgentDelay : Settings.Delay) || (cooldown.TryGetValue(door, out double until) && now < until)) { continue; }
                Send(door, urgent, now - since);
            }
        }

        private static bool ShouldClose(Door door, out bool urgent) => WhyLeave(door, out urgent) == null;

        /// <summary>
        /// Why an open way out (or airlock door) is left as it is; null: it should be closed. Urgent: the sea runs into a
        /// room that isn't meant to be wet, or a hostile is out there.
        /// </summary>
        internal static string WhyLeave(Door door, out bool urgent)
        {
            urgent = false;
            if (!door.IsOpen) { return "關著"; }
            if (door.IsBroken || door.IsJammed || door.IsStuck) { return "壞了或卡死"; }
            if (!WorldState.IsCrewSub(door.Item.Submarine)) { return "不是我們的船"; }
            bool wayOut = IsWayOut(door);
            // Subs mark their docking hatches so that nobody shuts them on a docked sub; to the open sea that doesn't hold.
            if (door.BotsShouldKeepOpen && !wayOut) { return "設定成保持打開"; }
            if (!wayOut && !IsInnerDoor(door)) { return "一般的門"; }
            if (IsDocked(door)) { return "對接中"; }
            foreach (var c in Character.CharacterList)
            {
                if (!Counts(c)) { continue; }
                if (InDoorway(door, c)) { return $"{c.Name} 在門口"; }
                if (!c.IsIncapacitated && Coming(door, c)) { return $"{c.Name} 正要通過"; }
            }
            if (!wayOut) { return null; }
            Vector2 at = door.Item.WorldPosition;
            float nearest = float.MaxValue;
            Character outside = null;
            foreach (var c in Character.CharacterList)
            {
                if (!Counts(c) || c.CurrentHull != null || c.Submarine != null) { continue; }
                float d = Vector2.Distance(c.WorldPosition, at);
                if (d >= nearest) { continue; }
                nearest = d;
                outside = c;
            }
            bool threat = Character.CharacterList.Any(c => WorldState.IsHostile(c) && !c.IsIncapacitated && c.Enabled && c.CurrentHull == null &&
                Vector2.DistanceSquared(c.WorldPosition, at) < ThreatRange * ThreatRange);
            var room = Inside(door);
            urgent = threat || (room != null && !room.IsWetRoom && !Escort.IsExit(room));
            if (outside == null) { return null; }
            if (SealedFlooded(room)) { return $"過渡艙淹滿、內門關著，派人進去會讓水灌進來，等 {outside.Name} 回來再關"; }
            // They may be on their way back to this one; with a hostile about only whoever is right there counts.
            if (nearest < (threat ? RightThere : ReturnRange)) { return $"{outside.Name} 在外面 {nearest / 100f:0} 公尺，可能從這裡回來"; }
            return OpensFromOutside(door) ? null : $"{outside.Name} 在外面，這扇門從外面打不開";
        }

        /// <summary>A hatch or door worked by hand, or with a switch on the outside.</summary>
        private static bool OpensFromOutside(Door door)
        {
            if (door.HasIntegratedButtons) { return true; }
            var room = Inside(door);
            return door.Item.GetConnectedComponents<Controller>(recursive: true, connectionFilter: c => c.Name is "toggle" or "set_state")
                .Any(b => b?.Item != null && !b.Item.Removed && b.Item.CurrentHull == null && b.Item.ParentInventory == null && room != null);
        }

        private static void Send(Door door, bool urgent, double open)
        {
            float priority = urgent ? DoorControl.Priority : Settings.Priority;
            var bot = PickBot(door, priority);
            if (bot?.AIController is not HumanAIController ai) { return; }
            var job = new Job { Bot = bot, Urgent = urgent };
            var objective = new AIObjectiveCloseDoor(bot, door, Inside(door), ai.ObjectiveManager,
                stillNeeded: () => Settings.Enabled && Settings.Patrol && door.IsOpen && (InUseBy(door, bot) || ShouldClose(door, out _)),
                priority: () => priority);
            ai.ObjectiveManager.AddObjective(objective);
            if (!ai.ObjectiveManager.Objectives.Contains(objective)) { return; }
            job.Objective = objective;
            jobs[door] = job;
            string why = urgent ? "（外面有敵人或海水會灌進來）" : "";
            DebugConsole.NewMessage($"[CWP 艙門] {Label(door)} 開著 {open:0} 秒沒人用{why} → {bot.Name} 去關", urgent ? Color.Orange : Color.LightBlue);
            Speech.Say(bot, urgent ? Talk.Report : Talk.Chatter, Topic.Doors, $"{Storage.HullName(Inside(door))}的{door.Item.Name}沒關，我去關上。", $"cwphatch{door.Item.ID}", 60f);
        }

        /// <summary>The bot on its way to close it is the only one at the door.</summary>
        private static bool InUseBy(Door door, Character bot) =>
            !Character.CharacterList.Any(c => c != bot && Counts(c) && (InDoorway(door, c) || (!c.IsIncapacitated && Coming(door, c))));

        private static void Follow(double now)
        {
            foreach (var (door, job) in jobs.ToList())
            {
                if (door.Item.Removed || door.IsClosed)
                {
                    jobs.Remove(door);
                    unusedSince.Remove(door);
                    if (!door.Item.Removed)
                    {
                        closed++;
                        DebugConsole.NewMessage($"[CWP 艙門] {job.Bot.Name} 關好了 {Label(door)}", Color.LightGreen);
                    }
                    continue;
                }
                bool alive = !job.Objective.Abandon && job.Bot.IsBot && WorldState.IsAvailable(job.Bot) &&
                    job.Bot.AIController is HumanAIController ai && ai.ObjectiveManager.Objectives.Contains(job.Objective);
                if (alive) { continue; }
                bool needed = ShouldClose(door, out _);
                job.Objective.Abandon = true;
                jobs.Remove(door);
                unusedSince.Remove(door);
                if (!needed) { continue; }
                failed++;
                cooldown[door] = now + FailCooldown;
                DebugConsole.NewMessage($"[CWP 艙門] {job.Bot.Name} 沒關成 {Label(door)}（{job.Objective.Failure ?? "被別的事打斷"}）→ {FailCooldown:0} 秒後再看", Color.Orange);
            }
        }

        /// <summary>The nearest managed bot doing nothing that ranks higher; climbing counts double.</summary>
        private static Character PickBot(Door door, float priority)
        {
            Character best = null;
            float bestScore = PatrolRange;
            foreach (var c in Character.CharacterList)
            {
                if (!Config.IsManagedBot(c) || !WorldState.IsAvailable(c) || c.CurrentHull == null || !WorldState.IsCrewSub(c.Submarine) || c.LockHands) { continue; }
                if (c.AIController is not HumanAIController ai || jobs.Values.Any(j => j.Bot == c)) { continue; }
                if (Escort.HasActiveOrders(ai.ObjectiveManager) || Casualty.IsWounded(c) || FireFighting.IsAssigned(c) || Gunnery.HoldsPost(c) ||
                    OutsideRescue.IsRescuer(c) || SelfRescue.IsBreaching(c) || ReactorFuel.IsRefueling(c)) { continue; }
                var current = ai.ObjectiveManager.CurrentObjective;
                if (current != null && current.Priority >= priority) { continue; }
                Vector2 d = door.Item.WorldPosition - c.WorldPosition;
                float score = Math.Abs(d.X) + Math.Abs(d.Y) * 2f;
                if (score >= bestScore) { continue; }
                bestScore = score;
                best = c;
            }
            return best;
        }

        public static string Summary()
        {
            if (!Settings.Enabled) { return "艙門：關閉"; }
            var open = OpenWaysOut();
            string now = open.Count == 0 ? "對外的門都關著" : $"對外開著：{string.Join("、", open.Take(4).Select(Label))}";
            string running = jobs.Count == 0 ? "" : $"｜{string.Join("、", jobs.Select(j => $"{j.Value.Bot.Name} 去關 {Label(j.Key)}"))}";
            return $"艙門：{now}{running}｜先不關 {held} 次、擋下按錯門 {wrongButton} 次、改按對的 {redirected} 次、擋下亂開通海門 {seaDoor} 次、夾在艙口裡開門脫身 {wedged} 次、還太遠先別放棄 {tooFar} 次、隨手關上 {closedBehind} 次、派人關好 {closed} 扇、沒關成 {failed} 次";
        }
    }
}
