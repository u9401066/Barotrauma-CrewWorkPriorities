// contract 2.22.7 C0 (SPEC-2.22.7 §3.11, W6): ItemIndex's question asked of the item snapshot itself. The owners convert their
// ItemIndex readers to these (K1 StockTargets, K2 Loadout, K4 Recharge and PlayerRequests; the integrator Dev), then the
// integrator deleted Work/Loadout/ItemIndex.cs at the K4 merge. Hot path (tools/hotpaths.txt): no lambda, no allocation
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
        /// <paramref name="prefabMay"/> passes, and every other item carrying a tag its prefab lacks. Returns the count. For a
        /// question asked once in a while; one asked again and again is a <see cref="PrefabFilter"/> (2.26.0).
        /// </summary>
        internal static int Candidates(Func<ItemPrefab, bool> prefabMay, List<Item> into)
        {
            if (into == null) { return 0; }
            into.Clear();
            if (prefabMay == null) { return 0; }
            if (Fresh())
            {
                foreach (var shelf in front.Shelves)
                {
                    if (shelf.Items.Count == 0 || !prefabMay(shelf.Prefab)) { continue; }
                    foreach (var item in shelf.Items)
                    {
                        if (!item.Removed) { into.Add(item); }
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
            // A settings load makes new entries: the old ones' filters go.
            if (entriesOf != Config.Version)
            {
                entriesOf = Config.Version;
                entryFilters.Clear();
                fillFilters.Clear();
            }
            var filters = fill ? fillFilters : entryFilters;
            if (!filters.TryGetValue(entry, out var filter))
            {
                filters[entry] = filter = fill ? new PrefabFilter(p => FillMay(entry, p), noBanned: false, entry.Fill)
                    : new PrefabFilter(p => EntryMay(entry, p), noBanned: true, entry.Items);
            }
            return Candidates(filter, into);
        }

        /// <summary>The loadout entries' filters (what they list, what fills them), and the settings version they are of.</summary>
        private static readonly Dictionary<GearEntry, PrefabFilter> entryFilters = new Dictionary<GearEntry, PrefabFilter>(), fillFilters = new Dictionary<GearEntry, PrefabFilter>();
        private static int entriesOf = -1;

        /// <summary>The prefab could be one of the entry's fills.</summary>
        private static bool FillMay(GearEntry entry, ItemPrefab prefab)
        {
            foreach (var id in entry.Fill)
            {
                if (prefab.Identifier == id || prefab.Tags.Contains(id)) { return true; }
            }
            return false;
        }

        /// <summary>The prefab could be the entry's: listed, or an equivalent treatment (a banned one is left out by the filter).</summary>
        private static bool EntryMay(GearEntry entry, ItemPrefab prefab)
        {
            foreach (var id in entry.Items)
            {
                if (prefab.Identifier == id || prefab.Tags.Contains(id)) { return true; }
            }
            return entry.Treats.Length > 0 && entry.Equivalents.ContainsKey(prefab.Identifier);
        }
    }
}
