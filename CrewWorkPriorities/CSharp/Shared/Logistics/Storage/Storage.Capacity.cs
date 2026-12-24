// FIXPLAN-1218 S7-6 (2.22.7 F1, inside <StockFixes storage>, L10 §3.6): the capacity count behind the Storage rows. 2.22.7's
// first count took every empty slot of every fixed cabinet as room: the refill shelves (slots only for tanks or cells), a
// NonInteractable prop cabinet (the station's 儲存倉 #1114 of the 12-18 rounds), an ID-locked or burning cabinet. Now a zone's
// room is its usable general room, the full line says how many slots to free (not a percentage), how much more fits on
// the part stacks already there (HowManyCanBePut) and what the biggest hoard is. (The "nowhere" memory, S7-1, no longer reads
// the whole place's room: since the 2.22.7 review, storage-1, a "full" entry asks the cabinets that take its kind.)
using Barotrauma;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>S7-6: usable room per zone, stack room and the biggest hoard.</summary>
    internal static partial class Storage
    {
        /// <summary>Room on the part stacks per (place, zone) of the last count (units, not slots).</summary>
        private static Dictionary<(HomePlace, Zone), int> roomMerge => Mine.roomMerge;
        /// <summary>The hoard count of the full line: slots and units by kind (reused).</summary>
        private static readonly Dictionary<ItemPrefab, (int Slots, int Units)> hoard = new Dictionary<ItemPrefab, (int, int)>();
        /// <summary>The sale pile's tiers (SaleTier) and the least condition it takes (percent).</summary>
        private const int SaleTiers = 4;
        private const float SaleCondition = 90f;

        /// <summary>
        /// Every usable fixed cabinet (not the sale pile or the decon bin) counted once: <see cref="roomCount"/> (free, total) and
        /// <see cref="roomMerge"/> per zone. No LINQ.
        /// </summary>
        private static void CountRoom()
        {
            roomCount.Clear();
            roomMerge.Clear();
            foreach (var box in boxes.Values)
            {
                if (box.Mobile || !RoomOf(box, out int free, out int total, out int merge) || !Usable(box)) { continue; }
                var key = (box.Place, box.Zone);
                roomCount.TryGetValue(key, out var c);
                roomCount[key] = (c.Free + free, c.Total + total);
                roomMerge.TryGetValue(key, out int m);
                roomMerge[key] = m + merge;
            }
        }

        /// <summary>
        /// A cabinet's room: how many of its slots are for ordinary things (<see cref="Ordinary"/>; 2.26.0, until then its slots for
        /// bags and whole pallets and shell racks counted too), how many of those are empty, and the room on its part stacks. What
        /// belongs to a mission isn't counted, nor its slot (<see cref="HomeScope.NotOurs"/>). False: not counted at all: the sale pile, the bin, one nobody touches.
        /// </summary>
        private static bool RoomOf(Box box, out int free, out int total, out int merge)
        {
            free = total = merge = 0;
            if (box.Item.Removed || box.Container?.Inventory == null || IsSalePile(box.Item) || DeconBins.IsBin(box.Item) || Kept(box.Item)) { return false; }
            var inv = box.Container.Inventory;
            for (int i = 0; i < inv.Capacity; i++)
            {
                if (!Ordinary(box.Container, i)) { continue; }
                var it = inv.GetItemAt(i);
                if (it != null && HomeScope.NotOurs(it)) { continue; }
                total++;
                if (it == null) { free++; }
                else { merge += inv.HowManyCanBePut(it.Prefab, i, null); }
            }
            return true;
        }

        /// <summary>
        /// The cabinet's slots are general room the crew can use: not a refill shelf or dock (their slots only top things up),
        /// not a cold box, not NonInteractable, not burning, and some bot of ours may open it, out of a radiation source's reach
        /// (2.26.0: until then one bot's keys stood for everybody's, and the armory's cabinets behind the guard's key weren't counted).
        /// </summary>
        private static bool Usable(Box box)
        {
            var item = box.Item;
            if (item.NonInteractable || IsRefillerKind(item, false) || IsRefillerKind(item, true) || IsColdBox(item)) { return false; }
            var hull = item.CurrentHull;
            if (hull == null || hull.FireSources.Count > 0) { return false; }
            bool anyone = false;
            foreach (var c in Character.CharacterList)
            {
                if (c.Removed || c.IsDead || !Config.IsManagedBot(c)) { continue; }
                anyone |= HomeScope.IsHome(c.Submarine);
                if (Opens(c, item) && !Hazards.KeepsOut(c, item.WorldPosition, hull)) { return true; }
            }
            // No bot at home to ask: counted as it stands.
            return !anyone;
        }

        /// <summary>A managed bot at home, standing in for the crew's access (null: none).</summary>
        private static Character SampleBot()
        {
            foreach (var c in Character.CharacterList)
            {
                if (!c.Removed && !c.IsDead && c.CurrentHull != null && Config.IsManagedBot(c) && HomeScope.IsHome(c.Submarine)) { return c; }
            }
            return null;
        }

        /// <summary>
        /// The full line's numbers: usable free of all, the slots still to free to reach <paramref name="share"/>, the room on
        /// part stacks, and the biggest hoard of the zone ("可用空格 1/40，還差 3 格；同種疊上還放得下 12 件；最多的是 氧氣罐 ×94").
        /// </summary>
        private static string FullWords(HomePlace place, Zone zone, int free, int total, float share)
        {
            int need = Math.Max(1, (int)Math.Ceiling(share * total) - free);
            roomMerge.TryGetValue((place, zone), out int merge);
            string most = Hoard(place, zone);
            return $"可用空格 {free}/{total}，還差 {need} 格" + (merge > 0 ? $"；同種疊上還放得下 {merge} 件" : "") + (most.Length > 0 ? $"；最多的是 {most}" : "");
        }

        /// <summary>
        /// The kind that takes the most of the zone's room at the place ("氧氣罐 ×94"); "" when empty. 2.26.0: by slots, which are what
        /// is short (100 units in one stack are no hoard), and never what belongs to a mission.
        /// </summary>
        private static string Hoard(HomePlace place, Zone zone)
        {
            hoard.Clear();
            foreach (var box in boxes.Values)
            {
                if (box.Mobile || box.Place != place || box.Zone != zone || box.Item.Removed || box.Container?.Inventory == null || IsSalePile(box.Item)) { continue; }
                var inv = box.Container.Inventory;
                for (int i = 0; i < inv.Capacity; i++)
                {
                    var it = inv.GetItemAt(i);
                    if (it == null || HomeScope.NotOurs(it) || !Ordinary(box.Container, i)) { continue; }
                    hoard.TryGetValue(it.Prefab, out var n);
                    hoard[it.Prefab] = (n.Slots + 1, n.Units + inv.slots[i].Items.Count);
                }
            }
            ItemPrefab top = null;
            var most = (Slots: 0, Units: 0);
            foreach (var pair in hoard)
            {
                if (pair.Value.CompareTo(most) > 0) { top = pair.Key; most = pair.Value; }
            }
            hoard.Clear();
            return top == null ? "" : $"{top.Name} ×{most.Units}";
        }

        /// <summary>
        /// The sale pile's order (S7-6 tiers): 0 loot and clothes (salvage, other), 1 materials, 2 work items (tools, welding
        /// fuel, parts, cells, food), 3 a life-saving kind's surplus (diving gear, fuel rods); never-sold kinds are ForSale's.
        /// </summary>
        private static int SaleTier(Item item) => KindOf(item.Prefab) switch
        {
            StoreKind.Salvage or StoreKind.Other => 0,
            StoreKind.Material => 1,
            StoreKind.Diving or StoreKind.ReactorFuel => 3,
            _ => 2
        };
    }
}
