// 2.26.0 (speed, no change of behaviour): what the walk works out about an item, kept between walks. The played evening of
// 12-22 named 物品快照 as the largest share of CWP's time in 5 of its 13 performance lines (工作排程與補貨 in 6). The walk asked each
// item's components for eleven types and each of its tags whether the prefab has it, once a second, for answers that change a
// few times a round: in a benchmark that was half of the walk with 4,000 items, and more with 8,000.
// Exact, not approximate: an item's tags change only with Item.TagsVersion (vanilla counts every change there for this use), and
// components are only ever added to an item (Item.AddComponent), so their count tells.
using Barotrauma;
using Barotrauma.Items.Components;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>What the walk knows about each item: its buckets and the tags of its own.</summary>
    internal static partial class ItemScan
    {
        /// <summary>One item's answers, and what they were worked out from.</summary>
        private struct Known
        {
            /// <summary>The item the entry is about (another item with the same id: worked out anew).</summary>
            public Item Item;
            /// <summary>Its tags' version then.</summary>
            public int TagsVersion;
            /// <summary>How many components it had then.</summary>
            public int Components;
            /// <summary>One bit per <see cref="ScanBucket"/> it belongs to.</summary>
            public int Buckets;
            /// <summary>The tags it carries that its prefab hasn't (null: none).</summary>
            public Identifier[] OwnTags;
        }

        /// <summary>By entity id (vanilla's ids are 16 bits and used again after a removal: the owner is checked).</summary>
        private static readonly Known[] known = new Known[ushort.MaxValue + 1];

        /// <summary>The item's answers, worked out again only when its tags or components changed (or it is new).</summary>
        private static ref readonly Known Look(Item item)
        {
            ref var k = ref known[item.ID];
            if (k.Item != item || k.TagsVersion != item.TagsVersion || k.Components != item.Components.Count)
            {
                k = new Known
                {
                    Item = item,
                    TagsVersion = item.TagsVersion,
                    Components = item.Components.Count,
                    Buckets = BucketsOf(item),
                    OwnTags = OwnTagsOf(item),
                };
            }
            return ref k;
        }

        /// <summary>
        /// The item belongs to one of the buckets of <paramref name="mask"/> (<see cref="MaskOf"/>), as it is now: for a look through the
        /// item list itself that wants a few kinds of device out of thousands of items (about 10 ns an item).
        /// </summary>
        internal static bool Is(Item item, int mask) => (Look(item).Buckets & mask) != 0;

        /// <summary>Several buckets as one mask for <see cref="Is"/>.</summary>
        internal static int MaskOf(params ScanBucket[] buckets)
        {
            int mask = 0;
            foreach (var bucket in buckets) { mask |= 1 << (int)bucket; }
            return mask;
        }

        /// <summary>The tags the item carries that its prefab hasn't; null: none.</summary>
        private static Identifier[] OwnTagsOf(Item item)
        {
            if (item.Prefab == null || !OwnTag(item)) { return null; }
            var own = new List<Identifier>();
            foreach (var tag in item.GetTags()) { if (!item.Prefab.Tags.Contains(tag)) { own.Add(tag); } }
            return own.ToArray();
        }

        /// <summary>The buckets the item belongs to by its components, one bit each.</summary>
        private static int BucketsOf(Item item)
        {
            static int Bit(ScanBucket bucket) => 1 << (int)bucket;
            int buckets = 0;
            bool container = false, pickable = false;
            foreach (var component in item.Components)
            {
                switch (component)
                {
                    case Pump: buckets |= Bit(ScanBucket.Pump); break;
                    case OxygenGenerator: buckets |= Bit(ScanBucket.OxygenGenerator); break;
                    case PowerContainer: buckets |= Bit(ScanBucket.PowerContainer); break;
                    case Reactor: buckets |= Bit(ScanBucket.Reactor); break;
                    case Steering: buckets |= Bit(ScanBucket.Steering); break;
                    case PowerTransfer: buckets |= Bit(ScanBucket.PowerTransfer); break;
                    case Door: buckets |= Bit(ScanBucket.Door); break;
                    case Fabricator: buckets |= Bit(ScanBucket.Fabricator); break;
                    case Deconstructor: buckets |= Bit(ScanBucket.Deconstructor); break;
                    case ItemContainer: container = true; break;
                    case Pickable: pickable = true; break;
                }
            }
            return container && !pickable ? buckets | Bit(ScanBucket.FixedContainer) : buckets;
        }

        /// <summary>Round start: no item of the last round is kept.</summary>
        private static void ResetKnown() => Array.Clear(known, 0, known.Length);
    }
}
