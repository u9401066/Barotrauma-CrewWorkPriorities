using Barotrauma;
using Barotrauma.Items.Components;
using Barotrauma.Networking;
using FarseerPhysics;
using FarseerPhysics.Dynamics;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Escalation for a bot that keeps getting stuck at the same spot (called by <see cref="Unstuck"/>). Vanilla only
    /// presses a door button on the bot's own side and has no way past a door its circuit keeps shut, a hatch that
    /// needs a crowbar or a missing waypoint link. Inside the sub the stuck stretch of path is closed for this bot so
    /// the pathfinder takes another route; if it keeps happening at a closed door, the bot cuts the door open with a
    /// plasma cutter (its own or the nearest one aboard). Stuck outside, it cuts the door at once, or the hull into
    /// an airlock. A cut never floods a drier room, unless the bot outside is running out of air. Never at an outpost.
    /// Repairs and leak fixing restore the door/wall afterwards. No cutter: radio for help.
    /// </summary>
    internal static class SelfRescue
    {
        /// <summary>&lt;SelfRescue&gt;: stuck bots reroute, cut blocking doors (or the hull from outside), or radio for help.</summary>
        internal static class Settings
        {
            public static bool Enabled = true;
            public static bool CutDoors = true;
            public static bool CutWalls = true;
            /// <summary>Inside the sub: cut a door only after this many stuck events at the same spot.</summary>
            public static int BreachAfter = 3;
            public static float BlockSeconds = 90f;
            /// <summary>Something lying in the way (a crate, an ammo box, a diving suit): the stuck bot carries it off.</summary>
            public static bool ClearItems = true;
            /// <summary>Last resort for a spot that keeps catching bots: put the bot on the next path node when it's close and no wall is between.</summary>
            public static bool Nudge = true;

            public static void Load(SectionReader r)
            {
                Enabled = r.Bool("enabled", true);
                CutDoors = r.Bool("cutdoors", true);
                CutWalls = r.Bool("cutwalls", true);
                BreachAfter = r.Int("breachafter", 3, 2, 10);
                BlockSeconds = r.Float("blockseconds", 90f, 0f, 600f);
                ClearItems = r.Bool("clearitems", true);
                Nudge = r.Bool("nudge", true);
            }
        }

        public const float Priority = AIObjectiveManager.EmergencyObjectivePriority - 5f;
        private const float DoorRange = 300f;
        private const float WallRange = 400f;
        private const float FetchRange = 2500f;
        private const double FailCooldown = 60.0;
        /// <summary>Outside with less air than this (or none) the bot may flood a dry room to get in.</summary>
        private const float UrgentTank = 30f;
        /// <summary>Stuck this often at the same spot outside: just as urgent.</summary>
        private const int UrgentCount = 4;

        private sealed class Block
        {
            public WayPoint From, To;
            public double Until;
        }

        private static readonly Dictionary<Character, List<Block>> blocks = new Dictionary<Character, List<Block>>();
        private static readonly Dictionary<Character, AIObjectiveBreach> breaches = new Dictionary<Character, AIObjectiveBreach>();
        private static readonly Dictionary<Character, double> cooldowns = new Dictionary<Character, double>();
        private static readonly Dictionary<Hull, bool> walkable = new Dictionary<Hull, bool>();

        public static void Reset()
        {
            blocks.Clear();
            breaches.Clear();
            cooldowns.Clear();
            walkable.Clear();
        }

        public static bool IsBreaching(Character character) =>
            breaches.TryGetValue(character, out var breach) && !breach.IsCompleted && !breach.Abandon &&
            character.AIController is HumanAIController ai && ai.ObjectiveManager.Objectives.Contains(breach);

        /// <summary>A crewmate opened the way: drop the bot's detours and let it re-plan.</summary>
        internal static void Unblock(Character character)
        {
            blocks.Remove(character);
            (character.AIController as HumanAIController)?.PathSteering?.ResetPath();
        }

        /// <summary>What was done (for the log), or null to just re-plan. <paramref name="count"/> = stuck events at this spot.</summary>
        private const float ObstacleReach = 180f;
        private const float LaneWidth = 90f;
        private const float NudgeReach = 260f;
        private const float NudgeRise = 150f;

        /// <summary>
        /// A loose item in the bot's way that really stops it: its body collides with the bot's collider (vanilla items
        /// don't, only those made "itemblocking", which mods use for barricades, cover and furniture), within reach of the
        /// bot or on the stretch to the node it's walking to (ahead, not behind). The heaviest, nearest one is carried off
        /// by the stuck bot (<see cref="FloorSweep.Clear"/>) or a crewmate.
        /// </summary>
        internal static Item FindObstacle(Character character, HumanAIController ai, out float distance)
        {
            distance = 0f;
            var hull = character.CurrentHull;
            if (hull == null) { return null; }
            Vector2 from = character.WorldPosition;
            var path = ai.PathSteering?.CurrentPath;
            Vector2? to = path?.CurrentNode?.WorldPosition;
            var collider = character.AnimController?.Collider;
            if (collider == null) { return null; }
            Item best = null;
            float bestScore = 0f;
            foreach (var item in Item.ItemList)
            {
                if (item.Removed || item.ParentInventory != null || item.body == null || !item.body.Enabled) { continue; }
                if ((item.body.CollisionCategories & collider.CollidesWith) == 0 || (collider.CollisionCategories & item.body.CollidesWith) == 0) { continue; }
                Vector2 pos = item.WorldPosition;
                if (Math.Abs(pos.X - from.X) > ObstacleReach + NudgeReach || Math.Abs(pos.Y - from.Y) > ObstacleReach) { continue; }
                float d = Vector2.Distance(pos, from);
                float lane = to is Vector2 t ? SegmentDistance(pos, from, t) : float.MaxValue;
                // Behind the bot doesn't block it.
                if (to is Vector2 ahead && Vector2.Dot(pos - from, ahead - from) < 0f && d > 60f) { continue; }
                if (d > ObstacleReach && lane > LaneWidth) { continue; }
                if (item.NonInteractable || item.HiddenInGame || item.Illegitimate || item.GetComponent<Door>() != null) { continue; }
                if (item.GetComponent<Holdable>() is Holdable holdable && holdable.Attached) { continue; }
                if (!item.GetComponents<Pickable>().Any(p => p is not Door && p.CanBePicked)) { continue; }
                if (item.GetComponent<Wire>() is Wire wire && wire.Connections.Any(c => c != null)) { continue; }
                float score = (1f + item.body.Mass) / (1f + Math.Min(d, lane) / 50f);
                if (score > bestScore)
                {
                    bestScore = score;
                    best = item;
                    distance = d;
                }
            }
            return best;
        }

        private static float SegmentDistance(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 ab = b - a;
            float len = ab.LengthSquared();
            if (len < 1f) { return Vector2.Distance(p, a); }
            float t = MathHelper.Clamp(Vector2.Dot(p - a, ab) / len, 0f, 1f);
            return Vector2.Distance(p, a + ab * t);
        }

        /// <summary>First thing tried when a bot is stuck: something lying in its way is carried off. Null: nothing found.</summary>
        internal static string ClearObstacle(Character character, HumanAIController ai)
        {
            if (!Config.Enabled || !Settings.Enabled || !Settings.ClearItems || IsBreaching(character)) { return null; }
            var item = FindObstacle(character, ai, out _);
            if (item == null) { return null; }
            // Can't pick it up itself (hands full, no room): a crewmate comes and carries it off.
            return FloorSweep.Clear(character, item, Timing.TotalTime) ?? Teamwork.RequestClear(character, item);
        }

        /// <summary>
        /// Last resort at a spot that keeps catching bots (rerouting didn't help, nothing to carry off): the bot is put on
        /// the node it can't reach, if that's close (a step or two), on its floor or a ladder, in the same room or one
        /// behind an open gap, with no wall or closed door between. A physics snag (a ragdoll caught on a railing, a
        /// bot wedged against a cabinet) costs nothing but this; vanilla would push against it until the task is dropped.
        /// </summary>
        internal static string TryNudge(Character character, HumanAIController ai)
        {
            if (!Config.Enabled || !Settings.Enabled || !Settings.Nudge || IsBreaching(character)) { return null; }
            var hull = character.CurrentHull;
            if (hull == null || character.IsIncapacitated) { return null; }
            var path = ai.PathSteering?.CurrentPath;
            if (path == null || path.Unreachable) { return null; }
            var node = path.CurrentNode;
            if (node != null && Vector2.Distance(node.WorldPosition, character.WorldPosition) < 60f) { node = path.NextNode; }
            if (node == null || node.CurrentHull == null || node.Submarine != character.Submarine) { return null; }
            Vector2 delta = node.WorldPosition - character.WorldPosition;
            float rise = node.Ladders != null ? NudgeReach : NudgeRise;
            if (delta.Length() > NudgeReach || Math.Abs(delta.Y) > rise) { return null; }
            if (node.ConnectedDoor is Door door && !door.IsOpen && !door.IsBroken) { return null; }
            if (node.CurrentHull != hull && !hull.ConnectedGaps.Any(g => g.Open >= 0.9f && g.linkedTo.Contains(node.CurrentHull))) { return null; }
            if (node.CurrentHull.WaterPercentage > 80f || node.CurrentHull.FireSources.Count > 0) { return null; }
            // No wall between (doors and hatches are walls to the physics too).
            if (Submarine.PickBody(character.SimPosition, node.SimPosition, collisionCategory: Physics.CollisionWall) != null) { return null; }
            character.TeleportTo(node.WorldPosition + new Vector2(0f, 30f));
            ai.PathSteering?.ResetPath();
            ai.SteeringManager?.Reset();
            return $"推到下一個路點 #{node.ID}（{delta.Length() / 100f:0.#} m，中間沒有牆，物理卡住）";
        }

        /// <param name="target">Where it's going: from the water only a bot on its way into a sub may cut its way in.</param>
        public static string OnStuck(Character character, HumanAIController ai, int count, int crewCount = 0, ISpatialEntity target = null)
        {
            if (!Config.Enabled || !Settings.Enabled || IsBreaching(character)) { return null; }
            bool outside = character.CurrentHull == null;
            // Out to something in the water (a mineral, an item, someone out there): a hole in our hull gets it nowhere.
            // A hauler stuck under the sub cut open the ballast tank from outside on its way to a mineral.
            if (outside && target != null && target.Submarine == null) { return null; }
            var path = ai.PathSteering?.CurrentPath;
            var door = BlockingDoor(character, path);
            // Running out of air outside (or stuck there again and again): flooding a dry room is the lesser evil.
            bool urgent = outside && (count >= UrgentCount || OutOfAir(character));
            // Outside the air (or the pressure) runs out: a door it may cut right there is reason enough.
            int breachAfter = outside ? (door != null && Settings.CutDoors && CanCut(door, character, urgent) ? 1 : 2) : Settings.BreachAfter;
            bool cooling = cooldowns.TryGetValue(character, out double until) && Timing.TotalTime < until;
            if (!cooling && count >= breachAfter && TryBreach(character, ai.ObjectiveManager, door, path, outside, urgent) is string started) { return started; }
            var actions = new List<string>();
            if (!outside && (count >= 2 || crewCount >= 2) && BlockEdge(character, path, out string edge)) { actions.Add($"{edge} 對他封鎖 {Settings.BlockSeconds:0} 秒，改走別條路"); }
            if (count >= breachAfter) { actions.Add(CallForHelp(character, door)); }
            return actions.Count > 0 ? string.Join("；", actions) : null;
        }

        /// <summary>Held up there again: the stretch of path is closed for this bot for a while. Null: no path.</summary>
        internal static string Detour(Character character, HumanAIController ai) =>
            Config.Enabled && Settings.Enabled && BlockEdge(character, ai.PathSteering?.CurrentPath, out string edge) ? $"{edge} 對他封鎖 {Settings.BlockSeconds:0} 秒，改走別條路" : null;

        public static void NodePenaltyPostfix(Character ___character, PathNode node, PathNode nextNode, ref float? __result)
        {
            if (!Config.Enabled || __result == null || ___character == null) { return; }
            var a = node?.Waypoint;
            var b = nextNode?.Waypoint;
            if (Travel.KeepsOutOf(___character, b))
            {
                __result = null;
                return;
            }
            if (blocks.Count > 0 && blocks.TryGetValue(___character, out var list))
            {
                foreach (var block in list)
                {
                    if ((block.From == a && block.To == b) || (block.From == b && block.To == a))
                    {
                        if (Timing.TotalTime >= block.Until) { break; }
                        __result = null;
                        return;
                    }
                }
            }
            if (Hazards.Any) { __result += Hazards.Cost(___character, a, b); }
        }

        internal static void Finished(Character character, AIObjectiveBreach breach, bool success, string text)
        {
            if (success)
            {
                blocks.Remove(character);
                cooldowns.Remove(character);
            }
            else
            {
                cooldowns[character] = Timing.TotalTime + FailCooldown;
            }
            (character.AIController as HumanAIController)?.PathSteering?.ResetPath();
            DebugConsole.NewMessage($"[CWP 自救] {character.Name}：{text}", success ? Color.LightGreen : Color.Orange);
            if (!success) { DebugConsole.NewMessage($"[CWP 自救] {character.Name}：{CallForHelp(character, breach.Door)}", Color.Orange); }
        }

        internal static string Name(Door door) => $"{door.Item.Name}#{door.Item.ID}";

        private static Door BlockingDoor(Character character, SteeringPath path)
        {
            if (path != null && !path.Unreachable)
            {
                // The door may be the node just passed: vanilla counts it as reached once the bot is level with it.
                for (int i = path.CurrentIndex - 1; i <= path.CurrentIndex + 1; i++)
                {
                    if (i >= 0 && i < path.Nodes.Count && path.Nodes[i].ConnectedDoor is Door door && Blocks(door, character, DoorRange)) { return door; }
                }
                return null;
            }
            // No usable path: only a closed door of the bot's own room (outside: one to the sea) right next to it.
            var hull = character.CurrentHull;
            Door best = null;
            float bestDist = float.MaxValue;
            foreach (var door in Door.DoorList)
            {
                var gap = door.LinkedGap;
                if (gap == null || (hull == null ? gap.IsRoomToRoom : !gap.linkedTo.Contains(hull))) { continue; }
                float dist = Vector2.DistanceSquared(door.Item.WorldPosition, character.WorldPosition);
                if (dist < bestDist && Blocks(door, character, 200f)) { best = door; bestDist = dist; }
            }
            return best;
        }

        private static bool Blocks(Door door, Character character, float range) =>
            !door.Item.Removed && !door.CanBeTraversed &&
            Vector2.DistanceSquared(door.Item.WorldPosition, character.WorldPosition) < range * range;

        /// <summary>The door can be cut and opening it floods no dry room (see <see cref="SafeToOpen"/>). Never at an outpost.</summary>
        internal static bool CanCut(Door door, Character character, bool urgent)
        {
            var item = door.Item;
            if (door.IsBroken || door.Impassable || !item.Prefab.DamagedByRepairTools || item.InvulnerableToDamage || !item.IsInteractable(character)) { return false; }
            if (item.Submarine?.Info?.IsOutpost == true) { return false; }
            return SafeToOpen(door, urgent);
        }

        /// <summary>
        /// Opening the door lets no water into a drier room: room to room the door-closing rule of damage control, to
        /// the sea only from an airlock (wet room), or into any room when <paramref name="urgent"/>.
        /// </summary>
        internal static bool SafeToOpen(Door door, bool urgent)
        {
            var gap = door.LinkedGap;
            if (gap == null) { return true; }
            if (gap.IsRoomToRoom) { return !DoorControl.HoldsWater(door); }
            var inner = gap.linkedTo.OfType<Hull>().FirstOrDefault();
            return inner == null || inner.IsWetRoom || urgent;
        }

        /// <summary>Outside without diving gear or with its tank running low.</summary>
        internal static bool OutOfAir(Character character) =>
            character.CurrentHull == null && character.NeedsAir &&
            (DivingGear.WornDivingGear(character, out float tank) == null || tank < UrgentTank);

        private static string TryBreach(Character character, AIObjectiveManager manager, Door door, SteeringPath path, bool outside, bool urgent)
        {
            if (door != null && Settings.CutDoors && CanCut(door, character, urgent))
            {
                var cutter = FindCutter(character, fetch: !outside);
                if (cutter == null) { return null; }
                Start(character, manager, new AIObjectiveBreach(character, manager, cutter, door) { Urgent = urgent });
                Speech.Say(character, Talk.Report, Topic.SelfRescue, $"{door.Item.Name}打不開，我用{cutter.Item.Name}把它切開，之後要修！", "cwpbreachdoor", 60f);
                return $"用 {cutter.Item.Name} 切開 {Name(door)}（之後由修理工作修好）";
            }
            if (!outside || !Settings.CutWalls) { return null; }
            var tool = FindCutter(character, fetch: false);
            var sub = path?.CurrentNode?.Submarine ?? path?.NextNode?.Submarine ?? Submarine.MainSub;
            if (tool == null || !FindWall(character, sub, urgent, out var wall, out int[] sections, out var entry)) { return null; }
            Start(character, manager, new AIObjectiveBreach(character, manager, tool, wall, sections, entry));
            Speech.Say(character, Talk.Report, Topic.SelfRescue, $"我被困在艙外進不去，從{entry.DisplayName.Value}切開船殼進去，之後要補洞！", "cwpbreachwall", 60f);
            return $"從艙外用 {tool.Item.Name} 切開 {entry.DisplayName.Value} 的船殼（{sections.Length} 段，之後由補洞工作焊回）";
        }

        /// <summary>
        /// Following someone in a wreck or ruin it came to a door that won't open: cuts it with the cutter it carries,
        /// unless a drier room would flood. Someone else at it already: true too. False: <paramref name="why"/> says why.
        /// </summary>
        internal static bool CutThrough(Character bot, HumanAIController ai, Door door, out string why)
        {
            why = null;
            if (IsBreaching(bot) || breaches.Any(b => b.Key != bot && b.Value.Door == door && IsBreaching(b.Key))) { return true; }
            if (!Config.Enabled || !Settings.Enabled || !Settings.CutDoors) { why = "切門的功能關著"; }
            else if (!SafeToOpen(door, false)) { why = "切開會淹到乾的房間"; }
            else if (!CanCut(door, bot, false)) { why = "這扇門切不開"; }
            else if (FindCutter(bot, fetch: false) is not RepairTool cutter) { why = "身上沒有能用的切割器"; }
            else if (cooldowns.TryGetValue(bot, out double until) && Timing.TotalTime < until) { why = "剛剛沒切開"; }
            else
            {
                Start(bot, ai.ObjectiveManager, new AIObjectiveBreach(bot, ai.ObjectiveManager, cutter, door));
                Speech.Say(bot, Talk.Report, Topic.SelfRescue, $"{door.Item.Name}焊死了，我用{cutter.Item.Name}切開！", "cwpbreachdoor", 60f);
                return true;
            }
            return false;
        }

        /// <summary>A crewmate close by could cut it (it's on its way to the same door).</summary>
        internal static bool OtherCutter(Character bot, Door door) =>
            Settings.Enabled && Settings.CutDoors && SafeToOpen(door, false) && Character.CharacterList.Any(c => c != bot && Config.IsManagedBot(c) && WorldState.IsAvailable(c) &&
                c.Submarine == door.Item.Submarine && Vector2.DistanceSquared(c.WorldPosition, door.Item.WorldPosition) < 1500f * 1500f &&
                !(cooldowns.TryGetValue(c, out double until) && Timing.TotalTime < until) && FindCutter(c, fetch: false) != null);

        private static void Start(Character character, AIObjectiveManager manager, AIObjectiveBreach breach)
        {
            breaches[character] = breach;
            manager.AddObjective(breach);
        }

        private static string CallForHelp(Character character, Door door)
        {
            string place = character.CurrentHull?.DisplayName.Value ?? "艙外";
            Speech.Say(character, Talk.Help, Topic.SelfRescue, door != null ? $"我卡在{place}，{door.Item.Name}打不開，誰來幫我開一下？" : $"我卡在{place}過不去，需要幫忙！", "cwpstuckhelp", 60f);
            if (door != null) { BuddyAid.RequestDoor(character, door); }
            return FindCutter(character, fetch: false) == null ? "身上沒有能用的電漿切割器（要裝氧氣罐），無線電求救" : "無線電求救";
        }

        private static bool BlockEdge(Character character, SteeringPath path, out string edge)
        {
            edge = null;
            if (Settings.BlockSeconds <= 0f || path == null || path.CurrentIndex < 1 || path.CurrentNode == null) { return false; }
            var from = path.Nodes[path.CurrentIndex - 1];
            var to = path.CurrentNode;
            if (!blocks.TryGetValue(character, out var list)) { blocks[character] = list = new List<Block>(); }
            double now = Timing.TotalTime;
            list.RemoveAll(b => b.Until < now || (b.From == from && b.To == to));
            list.Add(new Block { From = from, To = to, Until = now + Settings.BlockSeconds });
            edge = $"路段 #{from.ID}→#{to.ID}";
            return true;
        }

        /// <summary>A cutter in the bot's inventory, else (inside) the nearest free one aboard.</summary>
        internal static RepairTool FindCutter(Character character, bool fetch)
        {
            var own = character.Inventory?.FindAllItems(IsReadyCutter, recursive: true)?.FirstOrDefault();
            if (own != null) { return own.GetComponent<RepairTool>(); }
            if (!fetch || character.Submarine == null) { return null; }
            Item best = null;
            float bestDist = FetchRange * FetchRange;
            foreach (var item in Item.ItemList)
            {
                if (item.Submarine != character.Submarine || !IsReadyCutter(item)) { continue; }
                // Our own sub, nobody else's hands, and no precious tool.
                if (!TaskSpawner.IsRestockSource(item, character) || Precious.IsPrecious(item)) { continue; }
                float dist = Vector2.DistanceSquared(item.WorldPosition, character.WorldPosition);
                if (dist < bestDist) { best = item; bestDist = dist; }
            }
            return best?.GetComponent<RepairTool>();
        }

        internal static bool IsReadyCutter(Item item) => Cutters.CutsHull(item) && Cutters.Ready(item);

        /// <summary>
        /// The hull section closest to the bot with open water on its side and a walkable room behind it: an airlock
        /// (wet room), any room only when <paramref name="allowDry"/>. Never an outpost.
        /// </summary>
        private static bool FindWall(Character character, Submarine sub, bool allowDry, out Structure wall, out int[] sections, out Hull entry)
        {
            wall = null;
            sections = null;
            entry = null;
            if (sub == null || sub.Info?.IsOutpost == true) { return false; }
            Vector2 pos = character.WorldPosition;
            float best = float.MaxValue;
            int bestIndex = -1;
            foreach (var s in Structure.WallList)
            {
                if (s.Submarine != sub || s.Removed || !s.HasBody || s.IsPlatform || s.Indestructible) { continue; }
                var r = s.WorldRect;
                if (pos.X < r.X - WallRange || pos.X > r.Right + WallRange || pos.Y > r.Y + WallRange || pos.Y < r.Y - r.Height - WallRange) { continue; }
                float half = (s.IsHorizontal ? s.Rect.Height : s.Rect.Width) / 2f + 48f;
                for (int i = 0; i < s.SectionCount; i++)
                {
                    Vector2 p = s.SectionPosition(i, world: true);
                    float dist = Vector2.Distance(p, pos);
                    if (dist > WallRange) { continue; }
                    Vector2 dir = s.IsHorizontal ? new Vector2(0f, Math.Sign(p.Y - pos.Y)) : new Vector2(Math.Sign(p.X - pos.X), 0f);
                    if (dir == Vector2.Zero || Hull.FindHull(p - dir * half, null, true) != null) { continue; }
                    var hull = Hull.FindHull(p + dir * half, null, true);
                    if (hull == null || hull.Submarine != sub || !Walkable(hull) || (!allowDry && !hull.IsWetRoom)) { continue; }
                    float cost = dist + (hull.IsWetRoom ? 0f : 200f) - (s.SectionBodyDisabled(i) ? 300f : 0f);
                    if (cost < best)
                    {
                        best = cost;
                        wall = s;
                        bestIndex = i;
                        entry = hull;
                    }
                }
            }
            if (wall == null) { return false; }
            // Two sections side by side: one is barely wider than a diver.
            var w = wall;
            int other = new[] { bestIndex - 1, bestIndex + 1 }
                .Where(j => j >= 0 && j < w.SectionCount)
                .OrderBy(j => Vector2.DistanceSquared(w.SectionPosition(j, world: true), pos))
                .DefaultIfEmpty(-1).First();
            sections = other < 0 ? new[] { bestIndex } : new[] { bestIndex, other };
            return true;
        }

        // Ballast tanks and voids have no path waypoints.
        private static bool Walkable(Hull hull)
        {
            if (!walkable.TryGetValue(hull, out bool result))
            {
                result = WayPoint.WayPointList.Any(w => w.CurrentHull == hull && w.SpawnType == SpawnType.Path);
                walkable[hull] = result;
            }
            return result;
        }
    }

    /// <summary>Equips the cutter, aims and cuts like vanilla's leak fixing does, then (wall) swims in through the hole.</summary>
    internal sealed class AIObjectiveBreach : AIObjective
    {
        private const float StallTime = 10f;
        private const float DoorTime = 45f;
        private const float WallTime = 90f;
        private const float EnterTime = 15f;
        private const float FriendlyClearance = 60f;
        private const float BlockedTime = 12f;
        private const float AimGain = 3f;
        private const float MaxAim = 120f;

        public override Identifier Identifier { get; set; } = "cwp breach".ToIdentifier();
        public override bool ForceRun => true;
        public override bool ConcurrentObjectives => true;
        public override bool AllowOutsideSubmarine => true;
        public override bool AllowInAnySub => true;
        public override bool KeepDivingGearOn => true;

        public readonly Door Door;
        public readonly Structure Wall;
        /// <summary>Cutting the door open for a crewmate stuck on the other side (see <see cref="BuddyAid"/>).</summary>
        public Character Helping;
        public float HelpPriority;
        /// <summary>Started out of air (or stuck again and again) outside: may flood a dry room.</summary>
        public bool Urgent;
        private readonly int[] sections;
        private readonly Hull entry;
        private readonly RepairTool tool;
        private readonly double started = Timing.TotalTime;
        /// <summary>The player order at the start; a new one ends self-rescue (which outranks orders).</summary>
        private readonly AIObjective startOrder;
        private AIObjectiveGetItem getTool;
        private AIObjectiveGoTo goTo;
        private float elapsed;
        private float sinceProgress;
        private float sinceFree;
        private Vector2 aimOffset;
        private float enterTimer;
        private float lastValue = float.NaN;
        private bool entering;
        private bool finished;

        public AIObjectiveBreach(Character character, AIObjectiveManager objectiveManager, RepairTool tool, Door door)
            : base(character, objectiveManager, 1f)
        {
            AbandonWhenCannotCompleteSubObjectives = false;
            this.tool = tool;
            Door = door;
            startOrder = objectiveManager.CurrentOrder;
        }

        public AIObjectiveBreach(Character character, AIObjectiveManager objectiveManager, RepairTool tool, Structure wall, int[] sections, Hull entry)
            : base(character, objectiveManager, 1f)
        {
            AbandonWhenCannotCompleteSubObjectives = false;
            this.tool = tool;
            Wall = wall;
            this.sections = sections;
            this.entry = entry;
            startOrder = objectiveManager.CurrentOrder;
        }

        private string TargetName => Door != null ? SelfRescue.Name(Door) : $"{entry.DisplayName.Value} 的船殼";

        /// <summary>Act-time limit; preempted for long, the wall clock ends it at twice that.</summary>
        private float Limit => (Door != null ? DoorTime : WallTime) + EnterTime;

        public override float GetPriority()
        {
            if (!IsAllowed)
            {
                HandleDisallowed();
                return Priority;
            }
            if (finished && !Abandon)
            {
                IsCompleted = true;
                Priority = 0f;
            }
            else if (!Config.Enabled || (Helping == null ? !SelfRescue.Settings.Enabled : !BuddyAid.Settings.Enabled || Helping.IsDead || Helping.Removed))
            {
                Priority = 0f;
                Abandon = true;
            }
            else if (Timing.TotalTime - started > Limit * 2f)
            {
                Fail("超時（一直被更急的事打斷）");
                Priority = 0f;
            }
            else if (Helping == null && objectiveManager.CurrentOrder is AIObjective order && order != startOrder)
            {
                Stop("收到新的玩家指令");
                Priority = 0f;
            }
            else if (Helping != null && Door != null &&
                Vector2.DistanceSquared(Helping.WorldPosition, Door.Item.WorldPosition) > BuddyAid.StuckRange * BuddyAid.StuckRange)
            {
                Stop($"{Helping.Name} 已經離開門口，不用切了");
                Priority = 0f;
            }
            else if (Door != null && !SelfRescue.SafeToOpen(Door, Urgent || SelfRescue.OutOfAir(Helping ?? character)))
            {
                Stop("水位變了，切開會讓水灌進較乾的艙房");
                Priority = 0f;
            }
            else
            {
                Priority = Abandon ? 0f : Helping != null ? HelpPriority : SelfRescue.Priority;
            }
            return Priority;
        }

        public override bool CheckObjectiveState() => finished && !Abandon;

        public override void Act(float deltaTime)
        {
            if (finished) { return; }
            elapsed += deltaTime;
            if (Door != null)
            {
                if (Door.Item.Removed || Door.IsBroken || Door.CanBeTraversed)
                {
                    Succeed(Door.IsBroken ? $"切開了 {TargetName}" : $"{TargetName} 已經開了");
                    return;
                }
            }
            else if (character.CurrentHull != null)
            {
                Succeed($"從 {TargetName} 的破口進到船內（記得補洞）");
                return;
            }
            else if (Wall.Removed)
            {
                Fail("船殼不見了");
                return;
            }
            if (elapsed > (Door != null ? DoorTime : WallTime) + (entering ? EnterTime : 0f))
            {
                Fail("超時");
                return;
            }
            var item = tool.Item;
            if (!SelfRescue.IsReadyCutter(item))
            {
                Fail($"{item.Name} 壞了或氧氣罐用完");
                return;
            }
            if (!character.HeldItems.Contains(item))
            {
                if (character.CurrentHull == null && item.GetRootInventoryOwner() != character)
                {
                    Fail($"{item.Name} 不在身上");
                    return;
                }
                RemoveSubObjective(ref goTo);
                TryAddSubObjective(ref getTool,
                    () => new AIObjectiveGetItem(character, item, objectiveManager, equip: true) { SpeakIfFails = false },
                    onCompleted: () => RemoveSubObjective(ref getTool),
                    onAbandon: () => Fail($"拿不到 {item.Name}"));
                return;
            }
            RemoveSubObjective(ref getTool);
            if (Wall != null && sections.All(Wall.SectionBodyDisabled)) { entering = true; }
            if (entering)
            {
                Enter(deltaTime);
                return;
            }
            int section = Wall == null ? -1 : sections.First(i => !Wall.SectionBodyDisabled(i));
            Vector2 target = Door != null ? Door.Item.WorldPosition : Wall.SectionPosition(section, world: true);
            Vector2 toTarget = target - character.AnimController.AimSourceWorldPos;
            float dist = toTarget.Length();
            float reach = tool.CalculateReach(character);
            // Back to the door first (the cutter may have been fetched from elsewhere).
            if (Door != null && character.CurrentHull != null && dist > reach * 2f)
            {
                TryAddSubObjective(ref goTo,
                    () => new AIObjectiveGoTo(Door.Item, character, objectiveManager, repeat: false, getDivingGearIfNeeded: true, priorityModifier: 1f, minimumCloseEnoughDistance: reach * 0.7f)
                    {
                        SpeakIfFails = false
                    },
                    onCompleted: () => RemoveSubObjective(ref goTo),
                    onAbandon: () => Fail($"走不回 {TargetName}"));
                return;
            }
            RemoveSubObjective(ref goTo);
            SteeringManager.Reset();
            if (SteeringManager is IndoorsSteeringManager indoors) { indoors.ResetPath(); }
            if (dist > 1f && dist > reach * 0.8f)
            {
                Vector2 velocity = Vector2.Normalize(toTarget);
                if (character.IsClimbing) { velocity.X = 0f; }
                else if (!character.InWater) { velocity.Y = 0f; }
                SteeringManager.SteeringManual(deltaTime, velocity);
            }
            else if (dist > 1f && dist < reach * 0.25f && !character.IsClimbing)
            {
                SteeringManager.SteeringManual(deltaTime, -Vector2.Normalize(toTarget));
            }
            if (dist > reach && !character.IsClimbing) { return; }
            // Like the mining cutter: by how much the beam misses is measured, and aimed that much the other way.
            Vector2 muzzle = item.WorldPosition + tool.TransformedBarrelPos;
            Vector2 forward = item.body == null ? Vector2.Normalize(toTarget) : new Vector2(MathF.Cos(item.body.TransformedRotation), MathF.Sin(item.body.TransformedRotation));
            Vector2 toBeam = target - muzzle;
            aimOffset += (toBeam - forward * Vector2.Dot(toBeam, forward)) * Math.Min(1f, AimGain * deltaTime);
            if (aimOffset.LengthSquared() > MaxAim * MaxAim) { aimOffset = Vector2.Normalize(aimOffset) * MaxAim; }
            Aim(target + aimOffset);
            // Only with the beam on the target itself. It used to start anywhere within 45 degrees of it, and a plasma
            // cutter damages hull walls: next to a hatch overhead it could cut the hull open instead.
            string held = !BeamOnTarget(muzzle, forward, out string hits) ? $"光束會打到{hits}" : FriendlyInLine(item.WorldPosition, target) ? "隊友在射線上" : null;
            if (held == null)
            {
                sinceFree = 0f;
                character.SetInput(InputType.Shoot, hit: false, held: true);
                tool.Use(deltaTime, character);
            }
            else if ((sinceFree += deltaTime) > BlockedTime)
            {
                Fail($"{held}，{BlockedTime:0} 秒都沒辦法切");
                return;
            }
            // Door: condition and weld both drop while cutting; wall: section damage rises.
            float value = Door != null ? Door.Item.Condition + Door.Stuck : -Wall.SectionDamage(section);
            if (!float.IsNaN(lastValue) && value < lastValue - 0.01f) { sinceProgress = 0f; }
            // Not lined up: no reason to call it uncuttable.
            else if (held == null && (sinceProgress += deltaTime) > StallTime)
            {
                Fail($"切不動（{StallTime:0} 秒沒有進展）");
                return;
            }
            lastValue = value;
        }

        /// <summary>
        /// The first solid thing the beam meets is what is to be cut: on its line and at both edges of its spread (vanilla
        /// sways it by skill). With a wall between hand and muzzle vanilla starts the beam at that wall.
        /// </summary>
        private bool BeamOnTarget(Vector2 muzzle, Vector2 forward, out string hits)
        {
            hits = "別的東西";
            var sub = Door != null ? Door.Item.Submarine : Wall.Submarine;
            if (sub == null) { return false; }
            // Walls and doors are in their own sub's frame, from outside as well.
            Body Pick(Vector2 a, Vector2 b) => Submarine.PickBody(ConvertUnits.ToSimUnits(a - sub.Position), ConvertUnits.ToSimUnits(b - sub.Position), collisionCategory: Physics.CollisionWall);
            if (Pick(character.AnimController.AimSourceWorldPos, muzzle) is Body wall && !IsTarget(wall))
            {
                hits = $"槍口前的{Solid(wall)}";
                return false;
            }
            float spread = MathHelper.ToRadians(MathHelper.Lerp(tool.UnskilledSpread, tool.Spread, tool.DegreeOfSuccess(character))) / 2f;
            foreach (float side in new[] { 0f, -spread, spread })
            {
                var direction = new Vector2(forward.X * MathF.Cos(side) - forward.Y * MathF.Sin(side), forward.X * MathF.Sin(side) + forward.Y * MathF.Cos(side));
                var hit = Pick(muzzle, muzzle + direction * tool.Range);
                if (hit != null && !IsTarget(hit))
                {
                    hits = Solid(hit);
                    return false;
                }
                // Straight ahead it has to reach it; beside it nothing is fine.
                if (side == 0f && hit == null)
                {
                    hits = "空的地方（沒對準）";
                    return false;
                }
            }
            return true;
        }

        private bool IsTarget(Body body) => Door != null ? body.UserData == Door.Item : body.UserData == Wall;

        private static string Solid(Body body) => body.UserData switch
        {
            Structure s => $"牆 {s.Prefab.Identifier}#{s.ID}",
            Item i => i.Name,
            Submarine => "船殼",
            null => "別的東西",
            var other => other.GetType().Name
        };

        private void Aim(Vector2 target)
        {
            character.CursorPosition = target;
            if (character.Submarine != null) { character.CursorPosition -= character.Submarine.Position; }
            if (character.AnimController.InWater && character.AnimController.GetLimb(LimbType.Torso) is Limb torso)
            {
                Vector2 local = (ConvertUnits.ToSimUnits(character.CursorPosition) - torso.SimPosition) * character.AnimController.Dir;
                character.AnimController.Collider.SmoothRotate(MathUtils.VectorToAngle(local), 5f);
            }
            if (tool.Item.RequireAimToUse) { character.SetInput(InputType.Aim, hit: false, held: true); }
        }

        /// <summary>Line up with the hole from outside, then swim straight through it.</summary>
        private void Enter(float deltaTime)
        {
            enterTimer += deltaTime;
            if (enterTimer > EnterTime)
            {
                Fail("切開了但游不進去");
                return;
            }
            Vector2 hole = Vector2.Zero;
            foreach (int i in sections) { hole += Wall.SectionPosition(i, world: true); }
            hole /= sections.Length;
            Vector2 pos = character.WorldPosition;
            Vector2 inward = Wall.IsHorizontal ? new Vector2(0f, Math.Sign(entry.WorldPosition.Y - hole.Y)) : new Vector2(Math.Sign(entry.WorldPosition.X - hole.X), 0f);
            float offset = Wall.IsHorizontal ? Math.Abs(pos.X - hole.X) : Math.Abs(pos.Y - hole.Y);
            Vector2 goal = offset > 40f ? hole - inward * 60f : hole + inward * 150f;
            SteeringManager.Reset();
            Vector2 diff = goal - pos;
            if (diff.LengthSquared() > 1f) { SteeringManager.SteeringManual(deltaTime, Vector2.Normalize(diff)); }
        }

        private bool FriendlyInLine(Vector2 from, Vector2 to)
        {
            Vector2 dir = to - from;
            if (dir.LengthSquared() > 0.0001f) { dir.Normalize(); }
            foreach (var other in Character.CharacterList)
            {
                if (other == character || other.Removed || other.IsDead || !HumanAIController.IsFriendly(character, other)) { continue; }
                // Behind the door or wall: the beam stops at the target (often the very crewmate being helped).
                if (Vector2.Dot(other.WorldPosition - to, dir) > -10f) { continue; }
                if (DistanceToSegment(other.WorldPosition, from, to) < FriendlyClearance) { return true; }
            }
            return false;
        }

        private static float DistanceToSegment(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 ab = b - a;
            float length = ab.LengthSquared();
            float t = length < 0.0001f ? 0f : MathHelper.Clamp(Vector2.Dot(p - a, ab) / length, 0f, 1f);
            return Vector2.Distance(p, a + ab * t);
        }

        private void Succeed(string text)
        {
            if (finished) { return; }
            finished = true;
            IsCompleted = true;
            if (Helping != null) { BuddyAid.BreachDone(character, Helping, true, text); return; }
            SelfRescue.Finished(character, this, true, text);
        }

        private void Fail(string reason)
        {
            if (finished) { return; }
            finished = true;
            Abandon = true;
            if (Helping != null) { BuddyAid.BreachDone(character, Helping, false, $"{TargetName}：{reason}"); return; }
            SelfRescue.Finished(character, this, false, $"{TargetName}：{reason}");
        }

        /// <summary>Called off (not a failure): no cooldown, no call for help.</summary>
        private void Stop(string reason)
        {
            if (finished) { return; }
            finished = true;
            Abandon = true;
            DebugConsole.NewMessage($"[CWP 自救] {character.Name}：不切 {TargetName} 了（{reason}）", Color.LightBlue);
        }

        public override void Reset()
        {
            base.Reset();
            getTool = null;
            goTo = null;
        }
    }
}
