// 2.26.0 (speed, no change of behaviour): the stock count asked every prefab in the world "could you be this target's?" for each
// target every 5 s, and each loadout scan the same for its entry, although the answer is the same all round.
using Barotrauma;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>Standing questions about prefabs: each prefab is asked once a round, and a scan reads only the shelves that passed.</summary>
    internal static partial class ItemScan
    {
        /// <summary>
        /// "Could an item of this prefab be one of mine?", asked again and again with the same answer (a stock target, a loadout
        /// entry, a tag). A buffer's shelves are only added to within a round, so a look asks the ones that are new since the last
        /// look and keeps those that passed, in the shelves' order: a scan gives the same items in the same order as asking all.
        /// A new round or a rebuilt item catalog starts it over. The ban list may change in a round: it is never part of the
        /// kept answer.
        /// </summary>
        internal sealed class PrefabFilter
        {
            /// <summary>The question (the same answer for a prefab as long as the round and the catalog are the same).</summary>
            private readonly Func<ItemPrefab, bool> may;
            /// <summary>A banned prefab doesn't pass (<see cref="ItemBans"/>, asked at every scan).</summary>
            private readonly bool noBanned;
            /// <summary>Per buffer: the shelves that passed, and how many of its shelves were asked.</summary>
            private readonly List<Shelf>[] passed = { new List<Shelf>(), new List<Shelf>() };
            private readonly int[] asked = new int[2];
            /// <summary>The prefabs that passed.</summary>
            private readonly HashSet<ItemPrefab> yes = new HashSet<ItemPrefab>();
            /// <summary>The round and the catalog the answers are from.</summary>
            private int round = -1, catalog = -1;

            /// <summary>A filter for one question; <paramref name="noBanned"/>: what is banned at the time of a scan doesn't pass.</summary>
            public PrefabFilter(Func<ItemPrefab, bool> may, bool noBanned)
            {
                this.may = may;
                this.noBanned = noBanned;
            }

            /// <summary>The prefab passes now, asked directly.</summary>
            public bool Passes(ItemPrefab prefab) => Allowed(prefab) && may(prefab);

            /// <summary>Not banned now, or bans are not this filter's matter.</summary>
            private bool Allowed(ItemPrefab prefab) => !noBanned || !ItemBans.Banned(prefab);

            /// <summary>The front walk's items of every prefab that passes, added to <paramref name="into"/>; removed ones left out.</summary>
            public void AddItems(List<Item> into)
            {
                foreach (var shelf in Shelves())
                {
                    if (shelf.Items.Count == 0 || !Allowed(shelf.Prefab)) { continue; }
                    foreach (var item in shelf.Items)
                    {
                        if (!item.Removed) { into.Add(item); }
                    }
                }
            }

            /// <summary>The prefab has a shelf whose items <see cref="AddItems"/> takes now (asked right after it).</summary>
            public bool Taken(ItemPrefab prefab) => yes.Contains(prefab) && Allowed(prefab);

            /// <summary>The front walk's shelves that pass the question, bans aside; the ones not asked yet are asked first.</summary>
            public List<Shelf> Shelves()
            {
                if (round != rounds || catalog != ItemCatalog.Version)
                {
                    foreach (var list in passed) { list.Clear(); }
                    Array.Clear(asked, 0, asked.Length);
                    yes.Clear();
                    round = rounds;
                    catalog = ItemCatalog.Version;
                }
                for (int b = front.Index; asked[b] < front.Shelves.Count; asked[b]++)
                {
                    var shelf = front.Shelves[asked[b]];
                    if (!yes.Contains(shelf.Prefab) && !may(shelf.Prefab)) { continue; }
                    yes.Add(shelf.Prefab);
                    passed[b].Add(shelf);
                }
                return passed[front.Index];
            }
        }

        /// <summary>Counts the rounds (<see cref="Reset"/>), so a filter kept over a round's end starts over.</summary>
        private static int rounds;

        /// <summary>
        /// Clears <paramref name="into"/> and fills it with the items whose prefab passes the filter, in the order
        /// <see cref="Candidates(PrefabFilter, List{Item})"/> gives them, without the others with a tag of their own: for a caller
        /// whose own test asks the prefab only. Returns the count.
        /// </summary>
        internal static int OfPrefabs(PrefabFilter filter, List<Item> into)
        {
            into.Clear();
            if (Fresh())
            {
                filter.AddItems(into);
                return into.Count;
            }
            foreach (var item in World)
            {
                if (item != null && !item.Removed && item.Prefab != null && filter.Passes(item.Prefab)) { into.Add(item); }
            }
            return into.Count;
        }

        /// <summary>
        /// Clears <paramref name="into"/> and fills it with the items of one prefab: the snapshot's own list (2.26.0; before, every
        /// prefab was asked), or with the snapshot off one walk of the world. Returns the count.
        /// </summary>
        internal static int OfPrefab(Identifier prefab, List<Item> into)
        {
            into.Clear();
            var all = Snapshot ? ByPrefab(prefab) : World;
            for (int i = 0; i < all.Count; i++)
            {
                if (all[i]?.Removed == false && all[i].Prefab?.Identifier == prefab) { into.Add(all[i]); }
            }
            return into.Count;
        }

        /// <summary>
        /// <see cref="Candidates(Func{ItemPrefab, bool}, List{Item})"/> for a standing question: the items whose prefab passes, and
        /// every other item carrying a tag its prefab lacks.
        /// </summary>
        internal static int Candidates(PrefabFilter filter, List<Item> into)
        {
            into.Clear();
            if (Fresh())
            {
                filter.AddItems(into);
                foreach (var item in front.ExtraTagged)
                {
                    if (!item.Removed && !filter.Taken(item.Prefab)) { into.Add(item); }
                }
                return into.Count;
            }
            foreach (var item in World)
            {
                if (item == null || item.Removed || item.Prefab == null) { continue; }
                if (filter.Passes(item.Prefab) || OwnTag(item)) { into.Add(item); }
            }
            return into.Count;
        }
    }
}
