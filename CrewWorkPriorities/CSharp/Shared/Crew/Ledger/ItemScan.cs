// contract 2.22.0 (base commit). Owner after fan-out: P2 ledger (more buckets are appended to ScanBucket; readers are moved
// to it one feature at a time, each proven with inspect compare). The read API (Of, At, Scanned) is frozen.
// 2.22.4 K1 (SPEC-2.22.4 §3.6 phase 0, task 5; <RuntimeFixes slicer>): double-buffered. While the frame driver runs, the walk
// is a spread job over a copy of the item list (an item removed between frames shifts nothing), filling the back buffer, which
// is swapped in as soon as the pass ends (2.22.4 review runtime-1: not at the next phase 0, which made it 1-2 s old; the spread
// jobs run in the think hook, never inside a reader's loop); phase 0 (物品快照) starts the next pass. Readers always read the
// front buffer, a complete walk about 1 s old at most plus the pass (a pass longer than 2 s is counted stale; a front older
// than 10 s is refreshed at once). Slicer off or driver not running: the 2.22.3 lazy walk (the first read in a new second
// walks now), through the same buffers.
// 2.26.0: the walk itself was CWP's largest single cost (played 12-22): what it works out about an item (its buckets, a tag of
// its own) is kept until the item's tags or components change (ItemScan.Known.cs).
using Barotrauma;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Numerics;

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
    /// Lazy: the first <see cref="Of"/> in a new second rescans; 2.22.4: with the slicer the walk is spread over frames into a
    /// back buffer and swapped in at phase 0. Removed items are left out; which sub an item is on is the reader's question
    /// (the lists hold every sub's and station's items).
    /// </summary>
    internal static partial class ItemScan
    {
        /// <summary>One walk's results: the buckets, the prefab tables, and the list it walked (the self-check's direct count).</summary>
        private sealed class Buffer
        {
            /// <summary>Which of the two buffers it is (0 or 1): a <see cref="PrefabFilter"/> keeps its answers per buffer.</summary>
            public readonly int Index;
            /// <summary>One list per bucket.</summary>
            public readonly List<Item>[] Buckets = NewBuckets();
            /// <summary>The items of each prefab, and the same shelves in the order the round first saw them.</summary>
            public readonly Dictionary<Identifier, Shelf> ByPrefab = new Dictionary<Identifier, Shelf>();
            /// <summary>The shelves of <see cref="ByPrefab"/> in order; only added to within a round.</summary>
            public readonly List<Shelf> Shelves = new List<Shelf>();
            /// <summary>Items with a tag their prefab doesn't have.</summary>
            public readonly List<Item> ExtraTagged = new List<Item>();
            /// <summary>The tags those items have on their own (2.26.0).</summary>
            public readonly HashSet<Identifier> OwnTags = new HashSet<Identifier>();
            /// <summary>The walk sorted by prefab (false with the snapshot switch off).</summary>
            public bool PrefabsBuilt;
            /// <summary>Game seconds the walk's copy of the item list was taken (NaN: none).</summary>
            public double At = double.NaN;
            /// <summary>How many items the walk looked at.</summary>
            public int Scanned;
            /// <summary>The copy of the item list the walk went over (reused), and how many of it are this walk's.</summary>
            public Item[] Source = Array.Empty<Item>();
            /// <summary>How many entries of <see cref="Source"/> are this walk's.</summary>
            public int Count;
            /// <summary>The highest creation number among its items (2.26.0: a later one was made after the walk's copy).</summary>
            public ulong Newest;

            /// <summary>An empty buffer.</summary>
            public Buffer(int index) { Index = index; }
        }

        /// <summary>One prefab's items as of a walk (emptied and filled again by each one).</summary>
        internal sealed class Shelf
        {
            /// <summary>The prefab.</summary>
            public readonly ItemPrefab Prefab;
            /// <summary>Its items, in the item list's order.</summary>
            public readonly List<Item> Items = new List<Item>();

            /// <summary>The prefab's shelf, empty.</summary>
            public Shelf(ItemPrefab prefab) { Prefab = prefab; }
        }

        /// <summary>The job's name (its time counts under the ledger's item snapshot).</summary>
        internal const string JobName = "物品快照";
        /// <summary>Items sorted between two looks at the job's clock.</summary>
        private const int Slice = 128;
        /// <summary>A pass longer than this (s) is counted stale.</summary>
        private const double PassFresh = 2.0;
        /// <summary>With the slicer, a front older than this (s) is walked again at once (the job stalled).</summary>
        private const double FrontCeiling = 10.0;

        /// <summary>What readers see.</summary>
        private static Buffer front = new Buffer(0);
        /// <summary>What the next walk fills.</summary>
        private static Buffer back = new Buffer(1);

        /// <summary>A rescan is due after this many game seconds.</summary>
        private const double Interval = 1.0;

        /// <summary>Game seconds of the last scan (NaN: none this round).</summary>
        public static double At => front.At;

        /// <summary>How many items the last scan walked.</summary>
        public static int Scanned => front.Scanned;

        /// <summary>2.22.4: walks swapped in so far, never reset (ItemIndex copies only a new one).</summary>
        internal static int Version { get; private set; }

        /// <summary>The walk is the frame driver's job now (&lt;RuntimeFixes slicer&gt; on and the driver running).</summary>
        private static bool Sliced => Spread.Active;

        /// <summary>The items of a bucket as of the last scan, rescanning first when it is due (a game second; sliced: none yet, or stalled).</summary>
        public static IReadOnlyList<Item> Of(ScanBucket bucket)
        {
            EnsureFront(GameClock.Now);
            int i = (int)bucket;
            return i >= 0 && i < front.Buckets.Length ? front.Buckets[i] : (IReadOnlyList<Item>)Array.Empty<Item>();
        }

        /// <summary>The front is walked again now when it is due: lazily once a game second; sliced only when missing or stalled.</summary>
        private static void EnsureFront(double now)
        {
            double at = front.At;
            bool due = double.IsNaN(at) || now < at || now - at >= (Sliced ? FrontCeiling : Interval);
            if (due) { Refresh(now); }
        }

        /// <summary>Walks Item.ItemList once now and sorts every item into its buckets (a sliced pass in progress is dropped).</summary>
        internal static void Refresh(double now)
        {
            Spread.Drop(JobName);
            var b = back;
            Begin(b, now);
            Walk(b, 0, b.Count);
            b.Scanned = b.Count;
            SwapIn();
        }

        /// <summary>
        /// Phase 0 (物品快照, the frame driver): the next pass starts when none runs (its walk becomes the front when it ends).
        /// Nothing with the slicer off (the reads walk lazily).
        /// </summary>
        internal static void Swap()
        {
            if (!Sliced) { return; }
            if (!Spread.Running(JobName)) { Spread.Add(JobName, Pass, 0f, PassFresh); }
        }

        /// <summary>
        /// The sliced walk: the copy, then <see cref="Slice"/> items per step; at the end the back buffer becomes the front at
        /// once (from the think hook, between two frames' readers).
        /// </summary>
        private static IEnumerator Pass()
        {
            var b = back;
            Begin(b, GameClock.Now);
            for (int from = 0; from < b.Count; from += Slice)
            {
                Walk(b, from, Math.Min(b.Count, from + Slice));
                yield return null;
            }
            b.Scanned = b.Count;
            SwapIn();
        }

        /// <summary>Starts a walk into <paramref name="b"/>: its lists emptied, the item list copied.</summary>
        private static void Begin(Buffer b, double now)
        {
            foreach (var list in b.Buckets) { list.Clear(); }
            BeginPrefabs(b);
            var items = World;
            if (b.Source.Length < items.Count) { b.Source = new Item[items.Count + items.Count / 4 + 16]; }
            items.CopyTo(b.Source);
            b.Count = items.Count;
            b.At = now;
            b.Scanned = 0;
            b.Newest = 0;
        }

        /// <summary>Sorts the copied items [from, to) of a walk into the buckets (and by prefab).</summary>
        private static void Walk(Buffer b, int from, int to)
        {
            for (int n = from; n < to; n++)
            {
                var item = b.Source[n];
                if (item == null || item.Removed) { continue; }
                if (item.CreationIndex > b.Newest) { b.Newest = item.CreationIndex; }
                ref readonly var known = ref Look(item);
                if (b.PrefabsBuilt) { AddPrefab(b, item, known.OwnTags); }
                for (int left = known.Buckets; left != 0; left &= left - 1) { b.Buckets[BitOperations.TrailingZeroCount(left)].Add(item); }
            }
        }

        /// <summary>The back buffer becomes the front (the old front is the next walk's back).</summary>
        private static void SwapIn()
        {
            (front, back) = (back, front);
            tagged.Clear();
            Version++;
        }

        /// <summary>
        /// 2.22.4 (K1, §10.3): the front walk's copy of the item list (the self-check counts it directly, through another path
        /// than the walk's), and how many of it are the walk's.
        /// </summary>
        internal static (Item[] Items, int Count) FrontSource => (front.Source, front.Count);

        /// <summary>Round start: the next read scans afresh.</summary>
        internal static void Reset()
        {
            Spread.Drop(JobName);
            // Version keeps counting (never reused across rounds: a copy of last round's walk never looks current).
            foreach (var b in new[] { front, back })
            {
                foreach (var list in b.Buckets) { list.Clear(); }
                b.At = double.NaN;
                b.Scanned = 0;
                b.Count = 0;
                Array.Clear(b.Source, 0, b.Source.Length);
            }
            ResetKnown();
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
