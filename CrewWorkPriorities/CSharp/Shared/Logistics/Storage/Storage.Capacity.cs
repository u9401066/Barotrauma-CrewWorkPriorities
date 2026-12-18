// FIXPLAN-1218 S7-6 (2.22.7 F1, inside <StockFixes storage>, L10 §3.6): the capacity count behind the Storage rows. 2.22.7's
// first count took every empty slot of every fixed cabinet as room: the refill shelves (slots only for tanks or cells), a
// NonInteractable prop cabinet (the station's 儲存倉 #1114 of the 12-18 rounds), an ID-locked or burning cabinet. Now a zone's
// room is its usable general room, the full line says how many slots to free (not a percentage), how much more fits on
// the part stacks already there (HowManyCanBePut) and what the biggest hoard is; the same 30 s count gives each home place's
// room for the "nowhere" memory (S7-1: empty slots plus stack room, so a take is seen).
using Barotrauma;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>S7-6: usable room per zone, stack room, the biggest hoard, and each place's room for the S7-1 memory.</summary>
    internal static partial class Storage
    {
        /// <summary>Room on the part stacks per (place, zone) of the last count (units, not slots).</summary>
        private static readonly Dictionary<(HomePlace, Zone), int> roomMerge = new Dictionary<(HomePlace, Zone), int>();
        /// <summary>Each home place's room at the last count: empty slots plus stack room of every cabinet and crate (index = HomePlace).</summary>
        private static readonly int[] placeRoomNow = new int[3];
        /// <summary>The hoard count of the full line (reused).</summary>
        private static readonly Dictionary<ItemPrefab, int> hoard = new Dictionary<ItemPrefab, int>();
        /// <summary>The sale pile's tiers (SaleTier) and the least condition it takes (percent).</summary>
        private const int SaleTiers = 4;
        private const float SaleCondition = 90f;

        /// <summary>
        /// Every cabinet and crate (not the sale pile or the decon bin) counted once: <see cref="placeRoomNow"/> for every one;
        /// <see cref="roomCount"/> (free, total) and <see cref="roomMerge"/> per zone for the usable fixed ones only. No LINQ.
        /// </summary>
        private static void CountRoom()
        {
            roomCount.Clear();
            roomMerge.Clear();
            Array.Clear(placeRoomNow, 0, placeRoomNow.Length);
            var sample = SampleBot();
            foreach (var box in boxes.Values)
            {
                if (!RoomOf(box, out int free, out int merge)) { continue; }
                placeRoomNow[(int)box.Place] += free + merge;
                if (box.Mobile || !Usable(box, sample)) { continue; }
                var key = (box.Place, box.Zone);
                roomCount.TryGetValue(key, out var c);
                roomCount[key] = (c.Free + free, c.Total + box.Container.Inventory.Capacity);
                roomMerge.TryGetValue(key, out int m);
                roomMerge[key] = m + merge;
            }
        }

        /// <summary>
        /// A cabinet's or crate's empty slots and the room on its part stacks (false: not counted: the sale pile, the decon bin).
        /// The crates count for a place's room (HomeFor's last overflow is a crate holding the same thing), not for a zone's.
        /// </summary>
        private static bool RoomOf(Box box, out int free, out int merge)
        {
            free = merge = 0;
            if (box.Item.Removed || box.Container?.Inventory == null || IsSalePile(box.Item) || DeconBins.IsBin(box.Item)) { return false; }
            var inv = box.Container.Inventory;
            for (int i = 0; i < inv.Capacity; i++)
            {
                var it = inv.GetItemAt(i);
                if (it == null) { free++; }
                else { merge += inv.HowManyCanBePut(it.Prefab, i, null); }
            }
            return true;
        }

        /// <summary>A home place's room now, counted as the 30 s count does (the S7-1 self-check's "has the count seen it yet").</summary>
        private static int PlaceRoom(HomePlace place)
        {
            int room = 0;
            foreach (var box in boxes.Values)
            {
                if (box.Place == place && RoomOf(box, out int free, out int merge)) { room += free + merge; }
            }
            return room;
        }

        /// <summary>
        /// The cabinet's slots are general room the crew can use: not a refill shelf or dock (their slots only top things up),
        /// not a cold box, not NonInteractable, not burning, and for a bot at home (<paramref name="sample"/>, when there is one)
        /// open to it (no ID lock it lacks) and out of a radiation source's reach.
        /// </summary>
        private static bool Usable(Box box, Character sample)
        {
            var item = box.Item;
            if (item.NonInteractable || IsRefillerKind(item, false) || IsRefillerKind(item, true) || IsColdBox(item)) { return false; }
            var hull = item.CurrentHull;
            if (hull == null || hull.FireSources.Count > 0) { return false; }
            return sample == null || (item.HasAccess(sample) && !Hazards.KeepsOut(sample, item.WorldPosition, hull));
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

        /// <summary>The kind with the most units in the zone's fixed cabinets at the place ("氧氣罐 ×94"); "" when empty.</summary>
        private static string Hoard(HomePlace place, Zone zone)
        {
            hoard.Clear();
            foreach (var box in boxes.Values)
            {
                if (box.Mobile || box.Place != place || box.Zone != zone || box.Item.Removed || box.Container?.Inventory == null || IsSalePile(box.Item)) { continue; }
                foreach (var it in box.Container.Inventory.AllItems)
                {
                    hoard.TryGetValue(it.Prefab, out int n);
                    hoard[it.Prefab] = n + 1;
                }
            }
            ItemPrefab top = null;
            int most = 0;
            foreach (var pair in hoard)
            {
                if (pair.Value > most) { top = pair.Key; most = pair.Value; }
            }
            hoard.Clear();
            return top == null ? "" : $"{top.Name} ×{most}";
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
