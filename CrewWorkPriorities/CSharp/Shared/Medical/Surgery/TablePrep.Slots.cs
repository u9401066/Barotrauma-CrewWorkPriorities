// contract 2.22.10.2 C0 (SPEC-2.22.10.2 §2 K2.7, K5.1): the operating table's own slots, read once for both packages. Signature
// frozen at C0; owner after C0: K2, which reads them from the table's SubContainer/Containable with vanilla's CanBeContained
// (Neurotrauma's first slot also takes welding fuel, its third is the organ crate). K5's surgical stock rows call it: one row
// per stocked slot per table. 2.22.10.2 K2: a slot is stocked when its containables include Medical-category prefabs (the
// analgesic tank, the dialyzer and the tox filter; not the welding fuel, not the organ crate), read with vanilla's per-slot
// test: the SubContainer slots follow the main container's in the definition's order (Ref R163). Cached per table prefab.
using Barotrauma;
using Barotrauma.Items.Components;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>TablePrep's slot reader (2.22.10.2 C0 contract, K2 fills, K5 calls).</summary>
    internal static partial class TablePrep
    {
        /// <summary>One slot CWP stocks: its index in the table's inventory and the Medical prefabs that fill it.</summary>
        private sealed class Slot
        {
            /// <summary>The slot's index (a SubContainer's, after the main container's capacity).</summary>
            public int Index;
            /// <summary>The prefab identifiers that fill it, in the order vanilla keeps the table's containables.</summary>
            public Identifier[] Ids;
        }

        /// <summary>The stocked slots by table prefab (read once a round).</summary>
        private static readonly Dictionary<Identifier, Slot[]> slotsByPrefab = new Dictionary<Identifier, Slot[]>();
        /// <summary>Every identifier some table's stocked slot takes (Staged reads it).</summary>
        private static readonly HashSet<Identifier> stockedIds = new HashSet<Identifier>();

        /// <summary>
        /// The table's slots CWP stocks, into <paramref name="into"/> (cleared first): per slot the identifiers or tags that
        /// fill it, best first (the gas: analgesictank; the filter: dialyzer, toxfilter); the count. None for a non-table.
        /// 2.22.10.2 K2: read from the table's own definition (<see cref="SlotsOf"/>).
        /// </summary>
        internal static int Stocked(Item table, List<Identifier[]> into)
        {
            if (into == null) { return 0; }
            into.Clear();
            if (table == null || table.Removed || !table.HasTag(TableTag)) { return 0; }
            foreach (var slot in SlotsOf(table)) { into.Add(slot.Ids); }
            return into.Count;
        }

        /// <summary>
        /// The table's stocked slots: each SubContainer slot (index from ItemContainer.MainContainerCapacity on) whose containables
        /// resolve (an identifier, else a tag) to Medical-category prefabs that vanilla's CanBeContained(prefab, index) accepts there.
        /// </summary>
        private static Slot[] SlotsOf(Item table)
        {
            if (table?.Prefab == null) { return Array.Empty<Slot>(); }
            if (slotsByPrefab.TryGetValue(table.Prefab.Identifier, out var known)) { return known; }
            var box = table.GetComponent<ItemContainer>();
            var list = new List<Slot>();
            if (box?.Inventory != null && box.AllSubContainableItems != null)
            {
                var candidates = Candidates(box);
                for (int i = box.MainContainerCapacity; i < box.Inventory.Capacity; i++)
                {
                    var ids = new List<Identifier>();
                    foreach (var prefab in candidates)
                    {
                        if (prefab.Category.HasFlag(MapEntityCategory.Medical) && box.CanBeContained(prefab, i) && !ids.Contains(prefab.Identifier)) { ids.Add(prefab.Identifier); }
                    }
                    if (ids.Count == 0) { continue; }
                    list.Add(new Slot { Index = i, Ids = ids.ToArray() });
                    foreach (var id in ids) { stockedIds.Add(id); }
                }
            }
            var slots = list.ToArray();
            slotsByPrefab[table.Prefab.Identifier] = slots;
            return slots;
        }

        /// <summary>The prefabs the SubContainers name (an identifier, else every prefab with that tag), in their order.</summary>
        private static List<ItemPrefab> Candidates(ItemContainer box)
        {
            var candidates = new List<ItemPrefab>();
            foreach (var related in box.AllSubContainableItems)
            {
                foreach (var id in related.Identifiers)
                {
                    if (ItemPrefab.Prefabs.TryGet(id, out var exact))
                    {
                        if (!candidates.Contains(exact)) { candidates.Add(exact); }
                        continue;
                    }
                    foreach (var prefab in ItemPrefab.Prefabs)
                    {
                        if (prefab.Tags.Contains(id) && !candidates.Contains(prefab)) { candidates.Add(prefab); }
                    }
                }
            }
            return candidates;
        }

        /// <summary>The item fills a slot of <paramref name="ids"/> (its identifier, or a tag of them).</summary>
        private static bool Fills(Item item, Identifier[] ids)
        {
            foreach (var id in ids)
            {
                if (item.Prefab.Identifier == id || item.HasTag(id)) { return true; }
            }
            return false;
        }

        /// <summary>Round start: the slots are read again (content packages may have changed).</summary>
        private static void ResetSlots()
        {
            slotsByPrefab.Clear();
            stockedIds.Clear();
        }
    }
}
