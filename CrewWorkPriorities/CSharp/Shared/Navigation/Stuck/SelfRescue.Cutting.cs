using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>Cutting a way through a door or, from outside, the hull.</summary>
    internal static partial class SelfRescue
    {
        internal static string Name(Door door) => $"{door.Item.Name}#{door.Item.ID}";

        private static Door BlockingDoor(Character character, SteeringPath path)
        {
            // 2.26.1: the one its body is in, before the next one on its path (no waypoint names a docking port's hatch).
            if (Doorways.HatchAround(character) is Door around && !around.CanBeTraversed) { return around; }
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
            else if (cooldowns.TryGetValue(bot, out double until) && GameClock.Now < until) { why = "剛剛沒切開"; }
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
                !(cooldowns.TryGetValue(c, out double until) && GameClock.Now < until) && FindCutter(c, fetch: false) != null);

        private static void Start(Character character, AIObjectiveManager manager, AIObjectiveBreach breach)
        {
            breaches[character] = breach;
            // V1 reflex: cut out of a trap (self-rescue, 2.22.10 C0 tag)
            manager.AddObjective(breach);
        }

        private static string CallForHelp(Character character, Door door)
        {
            // Open by now: it isn't what holds the bot up, and nobody has to come and press its button.
            if (door != null && door.CanBeTraversed) { door = null; }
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
            double now = GameClock.Now;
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
                if (!Loadout.IsRestockSource(item, character) || Precious.IsPrecious(item)) { continue; }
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
}
