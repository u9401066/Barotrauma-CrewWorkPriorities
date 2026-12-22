// 2.22.10.2 K1 (SPEC-2.22.10.2 K1 "Hot path: reuse RescueGate.Cache timing"): the per-prefab index of usable items, moved here
// from RescueGate (its RefreshAboard/Aboard, 2.20.1; the snapshot path of 2.22.2). The walk happens at most once per
// IndexSeconds, or (snapshot on) one prefab's items are read from ItemScan's per-second snapshot when first asked. APPROX with the
// snapshot: up to a game second older than the walk alone. Asked under the hot path (tools/hotpaths.txt: RescueGate.AllowsCached):
// the index itself has no LINQ and no lambda, and a prefab's list is allocated once per index period.
using Barotrauma;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>2.22.10.2 K1: the items of one prefab, usable (not removed, condition above 0), kept for <see cref="IndexSeconds"/>.</summary>
    internal static partial class SupplySource
    {
        /// <summary>How long the index holds (RescueGate's cache time since 2.20.1; RescueGate reads this one).</summary>
        internal const double IndexSeconds = 2.0;

        /// <summary>Items by identifier, rebuilt every <see cref="IndexSeconds"/> (one pass instead of one per question).</summary>
        private static readonly Dictionary<Identifier, List<Item>> index = new Dictionary<Identifier, List<Item>>();
        /// <summary>When the index was last built (NegativeInfinity: next question).</summary>
        private static double indexAt = double.NegativeInfinity;
        /// <summary>The empty answer (no allocation).</summary>
        private static readonly List<Item> none = new List<Item>();

        /// <summary>Round start (RescueGate.Reset): the index, the claims and the self-check's memory.</summary>
        internal static void Reset()
        {
            index.Clear();
            indexAt = double.NegativeInfinity;
            ResetClaims();
        }

        /// <summary>Look through the sub again on the next question (the test harness adds items within the second).</summary>
        internal static void Forget()
        {
            indexAt = double.NegativeInfinity;
            if (ItemScan.Snapshot) { ItemScan.Refresh(Timing.TotalTime); }
        }

        /// <summary>The usable items of <paramref name="id"/> anywhere (callers judge them); never null.</summary>
        internal static IReadOnlyList<Item> Copies(Identifier id)
        {
            Refresh();
            if (index.TryGetValue(id, out var items)) { return items; }
            if (!ItemScan.Snapshot) { return none; }
            items = new List<Item>();
            var all = ItemScan.ByPrefab(id);
            for (int i = 0; i < all.Count; i++)
            {
                var item = all[i];
                if (!item.Removed && item.Condition > 0f) { items.Add(item); }
            }
            index[id] = items;
            return items;
        }

        /// <summary>The index is cleared (snapshot) or rebuilt from the whole list (no snapshot) once it is older than <see cref="IndexSeconds"/>.</summary>
        private static void Refresh()
        {
            double now = Timing.TotalTime;
            if (now >= indexAt && now - indexAt < IndexSeconds) { return; }
            indexAt = now;
            index.Clear();
            // 2.22.2 (snapshot): filled per prefab when asked (Copies), from the per-second snapshot, not by walking every item.
            if (ItemScan.Snapshot) { return; }
            var world = ItemScan.World;
            for (int i = 0; i < world.Count; i++)
            {
                var item = world[i];
                if (item.Removed || item.Condition <= 0f) { continue; }
                if (!index.TryGetValue(item.Prefab.Identifier, out var list)) { index[item.Prefab.Identifier] = list = new List<Item>(); }
                list.Add(item);
            }
        }

        /// <summary>How many usable ones of <paramref name="id"/> <paramref name="who"/> carries (stops at <paramref name="atMost"/>).</summary>
        private static int CarriedCount(Character who, Identifier id, int atMost = int.MaxValue)
        {
            if (who?.Inventory == null || atMost <= 0) { return 0; }
            if (atMost == 1) { return who.Inventory.FindItem(i => i.Prefab.Identifier == id && i.Condition > 0f, recursive: true) != null ? 1 : 0; }
            return System.Math.Min(atMost, who.Inventory.FindAllItems(i => i.Prefab.Identifier == id && i.Condition > 0f, recursive: true).Count);
        }
    }
}
