using Barotrauma;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 2.22.2 (SPEC §3.3, C3; switch &lt;RuntimeFixes snapshot&gt;): the same per-second walk also sorts every item by its
    /// prefab, so a count of one medicine or one fuel rod reads only that prefab's items instead of walking the whole item
    /// list (the 12-17 round: 102 ms in one departure check). <see cref="Tagged"/> keeps ItemIndex's rule (2.21.1 P2): an
    /// item carrying a tag its prefab lacks (set in the editor or added in play) is found under that tag too.
    /// APPROX: an item spawned since the last walk is seen within a game second, as with every bucket; a removed one stays
    /// listed until then and every reader checks Removed.
    /// </summary>
    internal static partial class ItemScan
    {
        /// <summary>The items of each prefab at the last walk.</summary>
        private static readonly Dictionary<Identifier, List<Item>> byPrefab = new Dictionary<Identifier, List<Item>>();
        /// <summary>Items with a tag their prefab doesn't have.</summary>
        private static readonly List<Item> extraTagged = new List<Item>();
        /// <summary>Tag → items, filled on demand for the current walk.</summary>
        private static readonly Dictionary<Identifier, List<Item>> tagged = new Dictionary<Identifier, List<Item>>();
        /// <summary>The last walk sorted by prefab (false with the switch off, or before the first walk).</summary>
        private static bool prefabsBuilt;

        /// <summary>The whole item list: the one direct access for what isn't converted yet and for the switch-off path (lint R17).</summary>
        public static List<Item> World => Item.ItemList;

        /// <summary>The snapshot is in use (&lt;RuntimeFixes snapshot&gt;).</summary>
        public static bool Snapshot => Fixes.Snapshot.On;

        /// <summary>The items of a prefab as of the last walk (rescanning when a game second has passed); empty with the switch off.</summary>
        public static IReadOnlyList<Item> ByPrefab(Identifier prefab)
        {
            if (!Fresh()) { return Array.Empty<Item>(); }
            return byPrefab.TryGetValue(prefab, out var list) ? list : (IReadOnlyList<Item>)Array.Empty<Item>();
        }

        /// <summary>The items of a prefab as of the last walk.</summary>
        public static IReadOnlyList<Item> ByPrefab(ItemPrefab prefab) => prefab == null ? Array.Empty<Item>() : ByPrefab(prefab.Identifier);

        /// <summary>
        /// The items carrying the tag as of the last walk: those whose prefab has it, and those given it on their own.
        /// Empty with the switch off.
        /// </summary>
        public static IReadOnlyList<Item> Tagged(Identifier tag)
        {
            if (!Fresh()) { return Array.Empty<Item>(); }
            if (tagged.TryGetValue(tag, out var list)) { return list; }
            list = new List<Item>();
            foreach (var pair in byPrefab)
            {
                if (pair.Value.Count > 0 && pair.Value[0].Prefab.Tags.Contains(tag)) { list.AddRange(pair.Value); }
            }
            foreach (var item in extraTagged)
            {
                if (!item.Prefab.Tags.Contains(tag) && item.HasTag(tag)) { list.Add(item); }
            }
            return tagged[tag] = list;
        }

        /// <summary>Copies the last walk into ItemIndex's own tables (its shim; one walk a second instead of two).</summary>
        internal static int CopyInto(Dictionary<ItemPrefab, List<Item>> into, List<Item> ownTagged)
        {
            Fresh();
            int count = 0;
            foreach (var list in into.Values) { list.Clear(); }
            foreach (var pair in byPrefab)
            {
                if (pair.Value.Count == 0) { continue; }
                var prefab = pair.Value[0].Prefab;
                if (!into.TryGetValue(prefab, out var target)) { into[prefab] = target = new List<Item>(); }
                target.AddRange(pair.Value);
                count += pair.Value.Count;
            }
            ownTagged.Clear();
            ownTagged.AddRange(extraTagged);
            return count;
        }

        /// <summary>The prefab tables are current (a walk this game second with the switch on); false with the switch off.</summary>
        private static bool Fresh()
        {
            if (!Snapshot) { return false; }
            double now = Timing.TotalTime;
            if (!prefabsBuilt || double.IsNaN(at) || now - at >= Interval || now < at) { Refresh(now); }
            return prefabsBuilt;
        }

        /// <summary>Starts a walk's prefab tables; false with the switch off (nothing sorted).</summary>
        private static bool BeginPrefabs()
        {
            foreach (var list in byPrefab.Values) { list.Clear(); }
            extraTagged.Clear();
            tagged.Clear();
            prefabsBuilt = Snapshot;
            return prefabsBuilt;
        }

        /// <summary>Sorts one item by its prefab and notes a tag of its own.</summary>
        private static void AddPrefab(Item item)
        {
            if (item.Prefab == null) { return; }
            if (!byPrefab.TryGetValue(item.Prefab.Identifier, out var list)) { byPrefab[item.Prefab.Identifier] = list = new List<Item>(); }
            list.Add(item);
            if (OwnTag(item)) { extraTagged.Add(item); }
        }

        /// <summary>The item carries a tag its prefab hasn't (then no prefab test may leave it out).</summary>
        private static bool OwnTag(Item item)
        {
            var tags = item.GetTags();
            if (tags == null) { return false; }
            var prefabTags = item.Prefab.Tags;
            foreach (var tag in tags)
            {
                if (!prefabTags.Contains(tag)) { return true; }
            }
            return false;
        }

        /// <summary>Round start: nothing kept from the last round's world.</summary>
        private static void ResetPrefabs()
        {
            byPrefab.Clear();
            extraTagged.Clear();
            tagged.Clear();
            prefabsBuilt = false;
        }
    }
}
