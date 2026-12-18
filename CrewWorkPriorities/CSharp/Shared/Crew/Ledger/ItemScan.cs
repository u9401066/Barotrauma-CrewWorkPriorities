// contract 2.22.0 (base commit). Owner after fan-out: P2 ledger (more buckets are appended to ScanBucket; readers are moved
// to it one feature at a time, each proven with inspect compare). The read API (Of, At, Scanned) is frozen.
using Barotrauma;
using Barotrauma.Items.Components;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>The groups of items <see cref="ItemScan"/> keeps, recognised by their components (what they do), never by name.</summary>
    internal enum ScanBucket
    {
        /// <summary>Items with a Pump.</summary>
        Pump = 0,
        /// <summary>Items with an OxygenGenerator.</summary>
        OxygenGenerator,
        /// <summary>Items with a PowerContainer (batteries, supercapacitors).</summary>
        PowerContainer,
        /// <summary>Items with a Reactor.</summary>
        Reactor,
        /// <summary>Items with a Steering (navigation terminals).</summary>
        Steering,
        /// <summary>Items with a PowerTransfer (junction boxes, relays).</summary>
        PowerTransfer,
        /// <summary>Items with a Door (doors and hatches).</summary>
        Door,
        /// <summary>2.22.1: items with a Fabricator (fabricators, medical fabricators, the station's workstations that craft).</summary>
        Fabricator,
        /// <summary>2.22.1: items with a Deconstructor.</summary>
        Deconstructor,
        /// <summary>2.22.1: fixed containers: an ItemContainer and nothing to pick it up by (cabinets, lockers, crates bolted down), machines with a container included.</summary>
        FixedContainer,
    }

    /// <summary>
    /// 物品掃描 (2.22 design §3.8): every item in the world is walked at most once per game second and sorted into
    /// <see cref="ScanBucket"/>s, so the features stop walking Item.ItemList each on their own (213 places in 2.21.3).
    /// Lazy: the first <see cref="Of"/> in a new second rescans. Removed items are left out; which sub an item is on is the
    /// reader's question (the lists hold every sub's and station's items).
    /// </summary>
    internal static partial class ItemScan
    {
        /// <summary>One list per bucket.</summary>
        private static readonly List<Item>[] buckets = NewBuckets();
        /// <summary>Game seconds of the last scan (NaN: none this round).</summary>
        private static double at = double.NaN;

        /// <summary>A rescan is due after this many game seconds.</summary>
        private const double Interval = 1.0;

        /// <summary>Game seconds of the last scan (NaN: none this round).</summary>
        public static double At => at;

        /// <summary>How many items the last scan walked.</summary>
        public static int Scanned { get; private set; }

        /// <summary>The items of a bucket as of the last scan, rescanning first when a game second has passed.</summary>
        public static IReadOnlyList<Item> Of(ScanBucket bucket)
        {
            double now = Timing.TotalTime;
            if (double.IsNaN(at) || now - at >= Interval || now < at) { Refresh(now); }
            int i = (int)bucket;
            return i >= 0 && i < buckets.Length ? buckets[i] : (IReadOnlyList<Item>)Array.Empty<Item>();
        }

        /// <summary>Walks Item.ItemList once and sorts every item into its buckets.</summary>
        internal static void Refresh(double now)
        {
            foreach (var list in buckets) { list.Clear(); }
            bool prefabs = BeginPrefabs();
            int n = 0;
            foreach (var item in Item.ItemList)
            {
                n++;
                if (item == null || item.Removed) { continue; }
                if (prefabs) { AddPrefab(item); }
                bool container = false, pickable = false;
                foreach (var component in item.Components)
                {
                    switch (component)
                    {
                        case Pump: Add(ScanBucket.Pump, item); break;
                        case OxygenGenerator: Add(ScanBucket.OxygenGenerator, item); break;
                        case PowerContainer: Add(ScanBucket.PowerContainer, item); break;
                        case Reactor: Add(ScanBucket.Reactor, item); break;
                        case Steering: Add(ScanBucket.Steering, item); break;
                        case PowerTransfer: Add(ScanBucket.PowerTransfer, item); break;
                        case Door: Add(ScanBucket.Door, item); break;
                        case Fabricator: Add(ScanBucket.Fabricator, item); break;
                        case Deconstructor: Add(ScanBucket.Deconstructor, item); break;
                        case ItemContainer: container = true; break;
                        case Pickable: pickable = true; break;
                    }
                }
                if (container && !pickable) { Add(ScanBucket.FixedContainer, item); }
            }
            Scanned = n;
            at = now;
        }

        /// <summary>Adds an item to a bucket once (an item with two components of one bucket is listed once).</summary>
        private static void Add(ScanBucket bucket, Item item)
        {
            var list = buckets[(int)bucket];
            if (list.Count == 0 || list[list.Count - 1] != item) { list.Add(item); }
        }

        /// <summary>
        /// 2.22.4 C0 contract (SPEC-2.22.4 §3.6 phase 0, 物品快照): the sliced scan's buffer swap. C0: nothing, the reads still
        /// scan on demand; K1 makes the scan a spread job filling a back buffer and swaps it here.
        /// </summary>
        internal static void Swap()
        {
        }

        /// <summary>Round start: the next read scans afresh.</summary>
        internal static void Reset()
        {
            foreach (var list in buckets) { list.Clear(); }
            at = double.NaN;
            Scanned = 0;
            ResetPrefabs();
        }

        /// <summary>One empty list per bucket.</summary>
        private static List<Item>[] NewBuckets()
        {
            var values = (ScanBucket[])Enum.GetValues(typeof(ScanBucket));
            var lists = new List<Item>[values.Length];
            for (int i = 0; i < lists.Length; i++) { lists[i] = new List<Item>(); }
            return lists;
        }
    }
}
