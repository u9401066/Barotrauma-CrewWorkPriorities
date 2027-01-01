using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>The map of home: every cabinet of the sub (and of our station while it is joined) and its zone.</summary>
    internal static partial class Storage
    {
        /// <summary>The vessel the map is centred on, also used before the first map build for cargo stowage.</summary>
        internal static Submarine MapVessel => Submarine.MainSub;

        /// <summary>A cached cabinet may have been picked up since the map was built. A committed crate moves as a unit.</summary>
        internal static bool InTransit(Item cabinet)
        {
            if (cabinet == null) { return false; }
            if (cabinet.ParentInventory != null && cabinet.GetRootInventoryOwner() is Character) { return true; }
            return IsCrate(cabinet) && (BulkHaul.Claims(cabinet) || StockLedger.MoveLive(cabinet) || FloorSweep.Moving(cabinet) ||
                BoardJobs.Busy(new WorkKey(WorkKind.Job, cabinet.ID, (int)ErrandSource.Teamwork)));
        }

        internal static bool IsCrate(Item item) => item != null && item.HasTag(CrateTag);

        /// <summary>Keep the contents of a carried crate together, including a container inside it.</summary>
        internal static bool InMovingCrate(Item item)
        {
            if (item?.Container is not Item parent) { return false; }
            if (IsCrate(parent)) { return InTransit(parent); }
            var root = item.RootContainer;
            return root != parent && IsCrate(root) && InTransit(root);
        }

        private static bool Stationary(Box box) => box?.Item is { Removed: false } item && !InTransit(item);

        private static void EnsureMap(double now)
        {
            var sub = MapVessel;
            bool joined = HomeScope.Station != null && HomeScope.IsHome(HomeScope.Station);
            if (sub == mapSub && joined == mapJoined && now < mapUntil) { return; }
            // 2.21.1 (P2): the rebuild is a part of its own in cwp_perf (two passes over every item).
            long started = Perf.Begin();
            try { BuildMap(sub, joined, now); }
            finally { Perf.End(PMap, started); }
        }

        /// <summary>The map rebuild's share of whatever slot asked for it (cwp_perf).</summary>
        private static readonly Perf.Slot PMap = Perf.Part("收納：櫃子地圖重建");

        /// <summary>Rebuilds the map: the rooms' and devices' zones, the doors to the sea, every cabinet placed in a zone.</summary>
        private static void BuildMap(Submarine sub, bool joined, double now)
        {
            mapSub = sub;
            mapJoined = joined;
            mapUntil = now + MapInterval;
            boxes.Clear();
            anchors.Clear();
            plans.Clear();
            // Hotfix 2.22.6.1 (H9): the refrigerated containers with the map (Storage.Cold.cs).
            BuildCold(joined);
            if (sub == null) { return; }
            foreach (var hull in Hull.HullList)
            {
                if (!HomeScope.IsHome(hull.Submarine)) { continue; }
                var zone = RoomZone(hull);
                if (zone != Zone.None) { anchors.Add(new Anchor { Zone = zone, Hull = hull, Pos = hull.WorldPosition, Rank = 3, Name = HullName(hull) }); }
            }
            foreach (var item in Item.ItemList)
            {
                if (item.Removed || item.CurrentHull == null || item.ParentInventory != null || !HomeScope.IsHome(item.Submarine)) { continue; }
                var (zone, rank) = DeviceZone(item);
                if (zone != Zone.None) { anchors.Add(new Anchor { Zone = zone, Hull = item.CurrentHull, Pos = item.WorldPosition, Rank = rank, Name = AnchorName(item) }); }
            }
            foreach (var door in Door.DoorList)
            {
                if (door?.Item == null || door.Item.Removed || !HomeScope.IsHome(door.Item.Submarine)) { continue; }
                var gap = door.LinkedGap;
                if (gap == null || gap.IsRoomToRoom) { continue; }
                var hull = gap.linkedTo.OfType<Hull>().FirstOrDefault();
                if (hull != null) { anchors.Add(new Anchor { Zone = Zone.Airlock, Hull = hull, Pos = door.Item.WorldPosition, Rank = 1, Name = "通往海裡的門" }); }
            }
            foreach (var item in Item.ItemList)
            {
                bool kit = IsKit(item);
                if (!kit && !IsHomeStorage(item)) { continue; }
                bool mobile = IsMobile(item), aboard = Fixes.CraftSet.On && item.Submarine != sub && WorldState.IsCrewSub(item.Submarine);
                // The station's own craft isn't ours, though it hangs on us through the station: neither its cabinets nor its crates.
                if (aboard && !DockedToUs(item.Submarine, sub)) { continue; }
                bool sled = Fixes.CraftSet.On && mobile && item.ParentInventory == null && IsSled(item);
                var box = new Box
                {
                    Item = item,
                    Container = item.GetComponent<ItemContainer>(),
                    Place = HomeScope.PlaceOf(item.Submarine),
                    Mobile = mobile,
                    Kit = kit,
                    Craft = aboard || sled,
                    Sled = sled
                };
                Place(box);
                boxes[item] = box;
            }
            // Hotfix 2.22.6.1 (H9): cold things decaying where nobody may move them, named once per stay.
            ColdWatch();
            // FIXPLAN-1218 S7-1: a place whose cabinets changed drops its "no cabinet" memory (Storage.NoPlace.cs).
            NoPlaceMapBuilt();
            int count = boxes.Values.Count(b => b.Zone != Zone.None);
            if (count != zoned && Config.IsAuthority)
            {
                zoned = count;
                Log.Line($"[CWP 收納] 分區：{ZoneCounts()}（cwp_storage 看每個櫃子）", Color.LightBlue);
            }
        }

        /// <summary>
        /// A crate (on a crate shelf or on the floor) or anything else one can pick up and carry off: not furniture. One that
        /// is attached to the wall (some mods' cabinets are holdables fixed in place) is.
        /// </summary>
        private static bool IsMobile(Item item) => item.GetComponent<Pickable>() != null && item.GetComponent<Holdable>()?.Attached != true;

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
            // The workshop is the fabricator's corner, whatever the room is called (2.20.5: the fabricator stood in the
            // engine room, the room name won, and the workshop had no cabinet at all). Never the medbay's.
            if (Settings.Workshop > 0f && box.Zone != Zone.Medical && box.Zone != Zone.Workshop)
            {
                var bench = here
                    .Where(a => a.Zone == Zone.Workshop && a.Rank == 2 && Vector2.DistanceSquared(a.Pos, pos) <= Settings.Workshop * Settings.Workshop)
                    .OrderBy(a => Vector2.DistanceSquared(a.Pos, pos))
                    .FirstOrDefault();
                if (bench != null)
                {
                    box.Zone = Zone.Workshop;
                    box.Why = $"在{bench.Name}旁邊（{Vector2.Distance(bench.Pos, pos) / 100f:0.#} 公尺）";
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
                int n = boxes.Values.Count(b => b.Zone == zone && !b.Mobile);
                if (n > 0) { parts.Add($"{Name(zone)} {n}"); }
            }
            int none = boxes.Values.Count(b => b.Zone == Zone.None && !b.Mobile);
            parts.Add($"未分區 {none}");
            int crates = boxes.Values.Count(b => b.Mobile && !b.Kit);
            int station = boxes.Values.Count(b => b.Place == HomePlace.Station);
            return string.Join("、", parts) + " 個櫃子" + (crates > 0 ? $"，另有貨箱 {crates} 個" : "") + (station > 0 ? $"（其中哨站 {station} 個）" : "");
        }

        /// <summary>
        /// The nearest medbay (else medical fabricator or cabinet), on the sub unless a rescue supplies its own room filter.
        /// </summary>
        internal static Hull MedicalHull(Vector2 pos, Func<Hull, bool> allowed = null)
        {
            EnsureMap(GameClock.Now);
            return anchors
                .Where(a => a.Zone == Zone.Medical && a.Hull != null && !a.Hull.Removed &&
                    (allowed != null ? allowed(a.Hull) : WorldState.IsCrewSub(a.Hull.Submarine)))
                .OrderByDescending(a => a.Rank)
                .ThenBy(a => Vector2.DistanceSquared(a.Pos, pos))
                .Select(a => a.Hull)
                .FirstOrDefault();
        }
    }
}
