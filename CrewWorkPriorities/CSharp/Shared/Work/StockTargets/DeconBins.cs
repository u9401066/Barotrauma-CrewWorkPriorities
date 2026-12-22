// 2.22.1 P3: the deconstruct bin (SPEC §6.3, design D6): cwp_storage decon designates a fixed container with the tag cwpdecon
// (kept with the item in the save, like cwphome); TakeGate.InDeconBin is wired to Holds (App/Wiring.cs). The Decon jobs are
// DeconBins.Jobs.cs.
using Barotrauma;
using Barotrauma.Items.Components;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 指定拆解箱 (2.22.1, SPEC §6.3, design D6): a container the players designate (cwp_storage decon &lt;id&gt;, a tag on the
    /// container like cwphome) whose contents a bot takes to the deconstructor. Nothing else is ever deconstructed at
    /// home except by the existing empties rules (Empties scrap); never a player's or a resident's thing.
    /// </summary>
    internal static partial class DeconBins
    {
        /// <summary>The tag a bin carries (saved with the container).</summary>
        internal static readonly Identifier BinTag = "cwpdecon".ToIdentifier();
        /// <summary>The bins at home and the items waiting in them, as of the last look.</summary>
        private static readonly List<Item> bins = new List<Item>(), waiting = new List<Item>();
        /// <summary>Items no deconstructor of ours can take apart (said once, left in the bin).</summary>
        private static readonly HashSet<Item> cannot = new HashSet<Item>();
        /// <summary>Game seconds of the last look (at most once a second).</summary>
        private static double lookedAt = double.NegativeInfinity;

        /// <summary>The container is a designated deconstruct bin.</summary>
        public static bool IsBin(Item container) => container != null && !container.Removed && container.HasTag(BinTag);

        /// <summary>The item lies in a designated bin (wired to TakeGate.InDeconBin); never with &lt;HomeFixes deconbin&gt; off.</summary>
        public static bool Holds(Item item) => Fixes.DeconBin.On && item?.Container is Item holder && IsBin(holder);

        /// <summary>Items waiting in the bins at home that a deconstructor of ours can take apart (the backlog and the docked summary).</summary>
        public static int Waiting
        {
            get
            {
                Look(Timing.TotalTime);
                return waiting.Count;
            }
        }

        /// <summary>2.23.0 (K4): what waits in the bins at home (BulkHaul: a full bin goes to the machine by crate).</summary>
        internal static IReadOnlyList<Item> Items
        {
            get
            {
                Look(Timing.TotalTime);
                return waiting;
            }
        }

        /// <summary>The bins at home as of the last look (the live check).</summary>
        internal static IReadOnlyList<Item> Bins
        {
            get
            {
                Look(Timing.TotalTime);
                return bins;
            }
        }

        /// <summary>Round start: forgets the bins and what can't be taken apart (StockTargets.Reset calls it).</summary>
        internal static void Reset()
        {
            bins.Clear();
            waiting.Clear();
            cannot.Clear();
            lookedAt = double.NegativeInfinity;
        }

        /// <summary>
        /// At most once a second: the bins among the fixed containers at home (ItemScan) and what lies in them that can be
        /// taken apart. Off, or away from home: none.
        /// </summary>
        private static void Look(double now)
        {
            if (now - lookedAt < 1.0 && now >= lookedAt) { return; }
            lookedAt = now;
            bins.Clear();
            waiting.Clear();
            if (!Fixes.DeconBin.On || !Config.IsAuthority) { return; }
            foreach (var item in ItemScan.Of(ScanBucket.FixedContainer))
            {
                if (IsBin(item) && HomeScope.IsHome(item.Submarine)) { bins.Add(item); }
            }
            foreach (var bin in bins)
            {
                foreach (var item in bin.OwnInventory?.AllItems ?? Enumerable.Empty<Item>())
                {
                    if (!item.Removed && item.AllowDeconstruct && item.Prefab.DeconstructItems.Length > 0 && !cannot.Contains(item)) { waiting.Add(item); }
                }
            }
        }

        /// <summary>A container may be a bin: a fixed one (not carried), not a machine, not a resident's workstation, at home.</summary>
        internal static string WhyNotBin(Item item)
        {
            if (item == null || item.Removed) { return "找不到這個 ID 的東西"; }
            if (item.GetComponent<ItemContainer>() == null) { return $"{item.Name} 不是容器"; }
            if (item.GetComponent<Pickable>() != null) { return $"{item.Name} 是拿得起來的東西（要固定的櫃子）"; }
            if (item.GetComponent<Fabricator>() != null || item.GetComponent<Deconstructor>() != null || item.GetComponent<Reactor>() != null) { return $"{item.Name} 是機器"; }
            if (HomeScope.IsHarborMachine(item)) { return $"{item.Name} 是居民的工作站"; }
            if (HomeScope.PlaceOf(item.Submarine) == HomePlace.Away) { return $"{item.Name} 不在船上也不在自己的哨站"; }
            return null;
        }

        /// <summary>
        /// cwp_storage decon [&lt;container id&gt; | off &lt;container id&gt;]: lists the bins, designates one, or clears one
        /// (Storage.Command hands the words after "decon" here). The ids are the ones cwp_storage lists (#id).
        /// </summary>
        public static string Command(string args)
        {
            if (!Config.IsAuthority) { return "[CWP] 只有主機端能指定拆解箱（請在 server 主控台執行）"; }
            if (!Fixes.DeconBin.On) { return "[CWP] 拆解箱沒開（<HomeFixes deconbin=\"false\">）"; }
            var parts = (args ?? "").Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 0) { return List(); }
            bool off = parts[0].Equals("off", StringComparison.OrdinalIgnoreCase);
            string idText = (off ? parts.ElementAtOrDefault(1) : parts[0])?.TrimStart('#');
            if (!int.TryParse(idText, out int id) || id <= 0 || id > ushort.MaxValue) { return "[CWP] 用法：cwp_storage decon（列出）｜cwp_storage decon <櫃子 ID>｜cwp_storage decon off <櫃子 ID>（ID 是 cwp_storage 列出的 #數字）"; }
            var item = Entity.FindEntityByID((ushort)id) as Item;
            if (off)
            {
                if (item == null || !IsBin(item)) { return $"[CWP] #{id} 不是拆解箱"; }
                item.RemoveTag(BinTag);
                lookedAt = double.NegativeInfinity;
                return $"[CWP] {item.Name}（#{id}）不再是拆解箱";
            }
            if (WhyNotBin(item) is string why) { return $"[CWP] #{id} 不能當拆解箱：{why}"; }
            if (!item.HasTag(BinTag)) { item.AddTag(BinTag); }
            lookedAt = double.NegativeInfinity;
            return $"[CWP] {item.Name}（#{id}）@ {Storage.HullName(item.CurrentHull)}（{HomeScope.PlaceName(HomeScope.PlaceOf(item.Submarine))}）是拆解箱了：" +
                "放進去的東西，停靠在家時 bot 會拿去解構儀拆（只拆這裡面的；拆出來的收進櫃子）";
        }

        /// <summary>The bins at home and what waits in each.</summary>
        private static string List()
        {
            Look(Timing.TotalTime);
            if (bins.Count == 0) { return "[CWP] 還沒有拆解箱（cwp_storage decon <櫃子 ID> 指定；ID 是 cwp_storage 列出的 #數字）"; }
            var lines = bins.Select(b =>
            {
                var inside = b.OwnInventory?.AllItems.ToList() ?? new List<Item>();
                int stuck = inside.Count(i => !waiting.Contains(i));
                return $"  #{b.ID} {b.Name} @ {Storage.HullName(b.CurrentHull)}（{HomeScope.PlaceName(HomeScope.PlaceOf(b.Submarine))}）：等著拆 {inside.Count - stuck}" +
                    (stuck > 0 ? $"、拆不了 {stuck}" : "");
            });
            return $"[CWP] 拆解箱 {bins.Count} 個：\n{string.Join("\n", lines)}";
        }
    }
}
