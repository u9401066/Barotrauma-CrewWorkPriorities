// contract 2.22.7 C0 (SPEC-2.22.7 §3.11, W6): ItemIndex's question asked of the item snapshot itself. The owners convert their
// ItemIndex readers to these (K1 StockTargets, K2 Loadout, K4 Recharge and PlayerRequests; the integrator Dev), then the
// integrator deletes Work/Loadout/ItemIndex.cs at the settle step. Hot path (tools/hotpaths.txt): no lambda, no allocation
// of its own; the caller passes the list it reuses.
using Barotrauma;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 2.22.7 (W6): the candidates of a scan by prefab, without ItemIndex's own copy of the world. With the snapshot on, the
    /// items of every prefab the test passes (the snapshot's prefab buckets) plus every item with a tag of its own whose
    /// prefab didn't pass; with it off, the same set from one walk of the item list, as ItemIndex builds it with the snapshot
    /// off. A superset, each item once: the caller still tests each item. Removed items are left out.
    /// </summary>
    internal static partial class ItemScan
    {
        /// <summary>
        /// Clears <paramref name="into"/> and fills it with the items a scan has to look at: those of every prefab
        /// <paramref name="prefabMay"/> passes, and every other item carrying a tag its prefab lacks. Returns the count.
        /// </summary>
        internal static int Candidates(Func<ItemPrefab, bool> prefabMay, List<Item> into)
        {
            if (into == null) { return 0; }
            into.Clear();
            if (prefabMay == null) { return 0; }
            if (Fresh())
            {
                foreach (var pair in front.ByPrefab)
                {
                    var list = pair.Value;
                    if (list.Count == 0 || !prefabMay(list[0].Prefab)) { continue; }
                    for (int i = 0; i < list.Count; i++)
                    {
                        if (!list[i].Removed) { into.Add(list[i]); }
                    }
                }
                foreach (var item in front.ExtraTagged)
                {
                    if (!item.Removed && !prefabMay(item.Prefab)) { into.Add(item); }
                }
                return into.Count;
            }
            foreach (var item in World)
            {
                if (item == null || item.Removed || item.Prefab == null) { continue; }
                if (prefabMay(item.Prefab) || OwnTag(item)) { into.Add(item); }
            }
            return into.Count;
        }

        /// <summary>
        /// The candidates of a loadout entry (<see cref="GearEntry.Matches"/>: listed by identifier or tag, or an equivalent
        /// treatment, not banned) or, with <paramref name="fill"/>, of its fill (<see cref="GearEntry.IsFill"/>), into
        /// <paramref name="into"/> (cleared first). Returns the count.
        /// </summary>
        internal static int For(GearEntry entry, bool fill, List<Item> into)
        {
            if (into == null) { return 0; }
            into.Clear();
            if (entry == null) { return 0; }
            if (Fresh())
            {
                foreach (var pair in front.ByPrefab)
                {
                    var list = pair.Value;
                    if (list.Count == 0 || !EntryOrFill(entry, fill, list[0].Prefab)) { continue; }
                    for (int i = 0; i < list.Count; i++)
                    {
                        if (!list[i].Removed) { into.Add(list[i]); }
                    }
                }
                foreach (var item in front.ExtraTagged)
                {
                    if (!item.Removed && !EntryOrFill(entry, fill, item.Prefab)) { into.Add(item); }
                }
                return into.Count;
            }
            foreach (var item in World)
            {
                if (item == null || item.Removed || item.Prefab == null) { continue; }
                if (EntryOrFill(entry, fill, item.Prefab) || OwnTag(item)) { into.Add(item); }
            }
            return into.Count;
        }

        /// <summary>The prefab could be the entry's (or, with <paramref name="fill"/>, one of its fills): ItemIndex's EntryMay and FillMay.</summary>
        private static bool EntryOrFill(GearEntry entry, bool fill, ItemPrefab prefab)
        {
            if (prefab == null) { return false; }
            if (fill)
            {
                foreach (var id in entry.Fill)
                {
                    if (prefab.Identifier == id || prefab.Tags.Contains(id)) { return true; }
                }
                return false;
            }
            if (ItemBans.Banned(prefab)) { return false; }
            foreach (var id in entry.Items)
            {
                if (prefab.Identifier == id || prefab.Tags.Contains(id)) { return true; }
            }
            return entry.Treats.Length > 0 && entry.Equivalents.ContainsKey(prefab.Identifier);
        }
    }
}
