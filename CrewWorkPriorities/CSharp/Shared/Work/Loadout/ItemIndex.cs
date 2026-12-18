using Barotrauma;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The world's items by prefab, built at most once a second and shared by the restock pass's scans (2.21.1, P2,
    /// &lt;StationFixes perf&gt;). The 2.20.7 log had single calls of 47-165 ms in 「工作排程與補貨」: every loadout entry, its
    /// stock count and every upgrade search walked the whole item list, and a bot's entries fell due in the same call.
    /// Here a scan for one entry walks only the items whose prefab could match it (by identifier, tag, affliction
    /// equivalent or fill), plus every item that carries a tag its prefab hasn't (set in the editor or added in play), so the
    /// caller's own test still decides and the answer is the same as the full walk's. An item spawned since the last
    /// build is seen within a second; the callers' own answers are cached for 10-15 s anyway.
    /// </summary>
    internal static class ItemIndex
    {
        /// <summary>The index is rebuilt at most this often (game seconds).</summary>
        private const double Interval = 1.0;

        /// <summary>The items of each prefab at the last build (removed ones dropped then).</summary>
        private static readonly Dictionary<ItemPrefab, List<Item>> byPrefab = new Dictionary<ItemPrefab, List<Item>>();
        /// <summary>Items with a tag their prefab doesn't have: a candidate for every scan.</summary>
        private static readonly List<Item> extraTagged = new List<Item>();
        /// <summary>The candidates of each scan key since the last build.</summary>
        private static readonly Dictionary<(object Key, bool Fill), List<Item>> candidates = new Dictionary<(object, bool), List<Item>>();
        /// <summary>When it was last built (game seconds).</summary>
        private static double builtAt = double.NegativeInfinity;
        /// <summary>The item snapshot's walk copied at the last build (0: none; 2.22.4: an unchanged walk isn't copied again).</summary>
        private static int builtVersion;
        /// <summary>Items at the last build (for cwp_perf's sub-part line and the smoke check).</summary>
        internal static int Count { get; private set; }

        /// <summary>The build's own share of 「工作排程與補貨」 (cwp_perf).</summary>
        private static readonly Perf.Slot PBuild = Perf.Part("補貨：物品索引重建");

        /// <summary>Round start: nothing kept from the last round's world.</summary>
        internal static void Reset()
        {
            byPrefab.Clear();
            extraTagged.Clear();
            candidates.Clear();
            builtAt = double.NegativeInfinity;
            builtVersion = 0;
            Count = 0;
        }

        /// <summary>For the smoke check: rebuilt now, so it is compared with the item list as it is this frame.</summary>
        internal static void Fresh()
        {
            // 2.22.4: the sliced snapshot may be a couple of seconds old; the check compares with this frame's list.
            if (ItemScan.Snapshot) { ItemScan.Refresh(Timing.TotalTime); }
            builtAt = double.NegativeInfinity;
            Build(Timing.TotalTime);
        }

        /// <summary>
        /// The items a scan for <paramref name="key"/> has to look at: those of every prefab <paramref name="prefabMay"/>
        /// passes, and every other item with a tag of its own. A superset, each item once (a count such as the stock's
        /// "Free" counts every candidate, so a tagged item of a passing prefab must not come twice): the caller still tests
        /// each item as before.
        /// </summary>
        internal static List<Item> Candidates(object key, bool fill, Func<ItemPrefab, bool> prefabMay)
        {
            Build(Timing.TotalTime);
            if (candidates.TryGetValue((key, fill), out var list)) { return list; }
            list = new List<Item>();
            var passed = new HashSet<ItemPrefab>();
            foreach (var pair in byPrefab)
            {
                if (!prefabMay(pair.Key)) { continue; }
                passed.Add(pair.Key);
                list.AddRange(pair.Value);
            }
            // The tagged items whose prefab didn't pass (the ones of a passing prefab are in its list already).
            foreach (var item in extraTagged)
            {
                if (!passed.Contains(item.Prefab)) { list.Add(item); }
            }
            candidates[(key, fill)] = list;
            return list;
        }

        /// <summary>The candidates of a loadout entry (<see cref="GearEntry.Matches"/>) or of its fill (<see cref="GearEntry.IsFill"/>).</summary>
        internal static List<Item> For(GearEntry entry, bool fill) =>
            Candidates(entry, fill, fill ? p => FillMay(entry, p) : p => EntryMay(entry, p));

        /// <summary>The prefab could be the entry's (listed by identifier or tag, or an equivalent treatment), not banned.</summary>
        private static bool EntryMay(GearEntry entry, ItemPrefab prefab)
        {
            if (ItemBans.Banned(prefab)) { return false; }
            foreach (var id in entry.Items)
            {
                if (prefab.Identifier == id || prefab.Tags.Contains(id)) { return true; }
            }
            return entry.Treats.Length > 0 && entry.Equivalents.ContainsKey(prefab.Identifier);
        }

        /// <summary>The prefab could be one of the entry's fills (by identifier or tag).</summary>
        private static bool FillMay(GearEntry entry, ItemPrefab prefab)
        {
            foreach (var id in entry.Fill)
            {
                if (prefab.Identifier == id || prefab.Tags.Contains(id)) { return true; }
            }
            return false;
        }

        /// <summary>One pass over the item list, at most once per <see cref="Interval"/>.</summary>
        private static void Build(double now)
        {
            if (now - builtAt < Interval && now >= builtAt) { return; }
            long started = Perf.Begin();
            builtAt = now;
            candidates.Clear();
            // 2.22.2 (snapshot, SPEC §3.3 C3): a shim over the per-second item snapshot, which walks the list once for everyone.
            if (ItemScan.Snapshot)
            {
                // 2.22.4 (K1, §3.6 cut item 3): the sliced snapshot swaps a walk in every pass (about 1-2 s); a walk already
                // copied isn't copied again (the same lists), the scans' candidates are still made afresh.
                if (builtVersion != 0 && ItemScan.Current(builtVersion))
                {
                    Perf.End(PBuild, started);
                    return;
                }
                Count = ItemScan.CopyInto(byPrefab, extraTagged);
                builtVersion = ItemScan.Version;
                Perf.End(PBuild, started);
                return;
            }
            foreach (var list in byPrefab.Values) { list.Clear(); }
            extraTagged.Clear();
            int count = 0;
            foreach (var item in ItemScan.World)
            {
                if (item == null || item.Removed || item.Prefab == null) { continue; }
                count++;
                if (!byPrefab.TryGetValue(item.Prefab, out var list)) { byPrefab[item.Prefab] = list = new List<Item>(); }
                list.Add(item);
                if (OwnTag(item)) { extraTagged.Add(item); }
            }
            Count = count;
            Perf.End(PBuild, started);
        }

        /// <summary>The item carries a tag its prefab hasn't (then no prefab test may leave it out).</summary>
        private static bool OwnTag(Item item)
        {
            var tags = item.GetTags();
            if (tags == null || tags.Count == 0) { return false; }
            var prefabTags = item.Prefab.Tags;
            foreach (var tag in tags)
            {
                if (!prefabTags.Contains(tag)) { return true; }
            }
            return false;
        }
    }
}
