using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>The map of the sub: every cabinet and its zone.</summary>
    internal static partial class Storage
    {
        private static void EnsureMap(double now)
        {
            var sub = Submarine.MainSub;
            if (sub == mapSub && now < mapUntil) { return; }
            mapSub = sub;
            mapUntil = now + MapInterval;
            boxes.Clear();
            anchors.Clear();
            if (sub == null) { return; }
            foreach (var hull in Hull.HullList)
            {
                if (!WorldState.IsCrewSub(hull.Submarine)) { continue; }
                var zone = RoomZone(hull);
                if (zone != Zone.None) { anchors.Add(new Anchor { Zone = zone, Hull = hull, Pos = hull.WorldPosition, Rank = 3, Name = HullName(hull) }); }
            }
            foreach (var item in Item.ItemList)
            {
                if (item.Removed || item.CurrentHull == null || item.ParentInventory != null || !WorldState.IsCrewSub(item.Submarine)) { continue; }
                var (zone, rank) = DeviceZone(item);
                if (zone != Zone.None) { anchors.Add(new Anchor { Zone = zone, Hull = item.CurrentHull, Pos = item.WorldPosition, Rank = rank, Name = AnchorName(item) }); }
            }
            foreach (var door in Door.DoorList)
            {
                if (door?.Item == null || door.Item.Removed || !WorldState.IsCrewSub(door.Item.Submarine)) { continue; }
                var gap = door.LinkedGap;
                if (gap == null || gap.IsRoomToRoom) { continue; }
                var hull = gap.linkedTo.OfType<Hull>().FirstOrDefault();
                if (hull != null) { anchors.Add(new Anchor { Zone = Zone.Airlock, Hull = hull, Pos = door.Item.WorldPosition, Rank = 1, Name = "通往海裡的門" }); }
            }
            foreach (var item in Item.ItemList)
            {
                if (!IsStorage(item)) { continue; }
                var box = new Box
                {
                    Item = item,
                    Container = item.GetComponent<ItemContainer>(),
                    // A crate on a shelf stays put like a cabinet.
                    Mobile = item.GetComponent<Pickable>() != null && item.ParentInventory == null
                };
                Place(box);
                boxes[item] = box;
            }
            int count = boxes.Values.Count(b => b.Zone != Zone.None);
            if (count != zoned && Config.IsAuthority)
            {
                zoned = count;
                DebugConsole.NewMessage($"[CWP 收納] 分區：{ZoneCounts()}（cwp_storage 看每個櫃子）", Color.LightBlue);
            }
        }

        private static void Place(Box box)
        {
            var hull = box.Item.CurrentHull;
            var pos = box.Item.WorldPosition;
            var here = anchors.Where(a => a.Hull == hull).ToList();
            Anchor best = here
                .OrderByDescending(a => a.Rank)
                .ThenBy(a => Vector2.DistanceSquared(a.Pos, pos))
                .FirstOrDefault();
            if (best != null)
            {
                box.Zone = best.Zone;
                box.Why = best.Rank == 3 ? $"房間：{best.Name}" : $"同房間有{best.Name}";
            }
            else if (Settings.Range > 0f)
            {
                // A room without zone: the nearest device (not a whole room) close by.
                best = anchors
                    .Where(a => a.Rank < 3 && a.Hull?.Submarine == hull.Submarine && Vector2.DistanceSquared(a.Pos, pos) <= Settings.Range * Settings.Range)
                    .OrderBy(a => Vector2.DistanceSquared(a.Pos, pos))
                    .FirstOrDefault();
                if (best != null)
                {
                    box.Zone = best.Zone;
                    box.Why = $"靠近{best.Name}（{Vector2.Distance(best.Pos, pos) / 100f:0} 公尺）";
                }
            }
            if (box.Zone == Zone.None) { return; }
            var device = anchors
                .Where(a => a.Zone == box.Zone && a.Rank < 3 && a.Hull?.Submarine == hull.Submarine)
                .Select(a => Vector2.Distance(a.Pos, pos))
                .DefaultIfEmpty(0f)
                .Min();
            box.Near = MathHelper.Clamp(1f - Math.Max(0f, device - 200f) / 1500f, 0.7f, 1f);
        }

        private static string ZoneCounts()
        {
            var parts = new List<string>();
            for (var zone = Zone.Medical; zone <= Zone.Cargo; zone++)
            {
                int n = boxes.Values.Count(b => b.Zone == zone);
                if (n > 0) { parts.Add($"{Name(zone)} {n}"); }
            }
            int none = boxes.Values.Count(b => b.Zone == Zone.None);
            parts.Add($"未分區 {none}");
            return string.Join("、", parts) + " 個櫃子";
        }

        /// <summary>The medbay (else the room with the medical fabricator or medicine cabinet) nearest to <paramref name="pos"/>.</summary>
        internal static Hull MedicalHull(Vector2 pos)
        {
            EnsureMap(Timing.TotalTime);
            return anchors
                .Where(a => a.Zone == Zone.Medical && a.Hull != null && !a.Hull.Removed)
                .OrderByDescending(a => a.Rank)
                .ThenBy(a => Vector2.DistanceSquared(a.Pos, pos))
                .Select(a => a.Hull)
                .FirstOrDefault();
        }
    }
}
