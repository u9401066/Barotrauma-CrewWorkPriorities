// 2.22.4 (K1; SPEC-2.22.4 §10.3): the live check's group "效能" (DevTest.LiveCheck). Smoke and edge checks on this round's
// real state, read-only, only failures print. Each check runs only where it applies (the slicer on and the frame driver
// running, Perf's warm-up over), so with the slicer off the group reports 沒對象.
using Barotrauma;
using Barotrauma.Items.Components;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>The live check's group "效能" (2.22.4, K1).</summary>
    internal static partial class DevTest
    {
        /// <summary>A phase counts as running when it ran within this many game seconds (§10.3).</summary>
        private const double PhaseFresh = 2.0;
        /// <summary>The frame mark against the Perf time inside its spans: this share of the span time...</summary>
        private const double FrameMarkShare = 0.10;
        /// <summary>...plus this much per span (ms): the untimed glue of a span (the Heartbeat's settings poll, the driver's own tests).</summary>
        private const double FrameMarkPerSpan = 0.01;

        /// <summary>
        /// The group "效能" (§10.3): 8/8 phases ran within the last 2 s; no lazy run while the driver is alive; the sliced item
        /// scan against a direct count of the same items; the frame mark against the Perf time inside its spans.
        /// </summary>
        private static void PerfSmoke()
        {
            if (!FrameDriver.Alive) { return; }
            double now = GameClock.Now;
            PhasesRan(now);
            // With the slicer on, every lazy run is a fallback (the slicer switched on mid-round: the runs before are not).
            Check($"畫格驅動這回合沒有停過（舊的每秒一次跑了 {FrameDriver.LazyRuns} 次）", FrameDriver.Fallbacks == 0,
                $"畫格驅動停了 {FrameDriver.Fallbacks} 回，見上面的 [CWP 效能]");
            SlicedScanCheck();
            FrameMarkCheck();
        }

        /// <summary>
        /// Every phase the wiring set ran within the last 2 s, once the driver has run that long (a deferred phase within its
        /// every-5th-cycle window).
        /// </summary>
        private static void PhasesRan(double now)
        {
            double since = FrameDriver.DrivenSince;
            if (double.IsNaN(since) || now - since < PhaseFresh + 1.0) { return; }
            var late = new List<string>();
            int set = 0;
            for (int i = 0; i < Phases.Count; i++)
            {
                var p = (Phase)i;
                if (Phases.Run(p) == null) { continue; }
                set++;
                double last = Phases.LastRun(p);
                double window = Phases.Deferred(p) ? Phases.DeferEvery + PhaseFresh : PhaseFresh;
                if (double.IsNaN(last) || now - last > window)
                {
                    late.Add(double.IsNaN(last) ? $"「{Phases.Name(p)}」沒跑過" : $"「{Phases.Name(p)}」{now - last:0.0} 秒前");
                }
            }
            Check($"相位：{set - late.Count}/{set} 個在 {PhaseFresh:0} 秒內跑過", set == Phases.Count && late.Count == 0,
                set < Phases.Count ? $"只設了 {set} 個相位" : string.Join("、", late));
        }

        /// <summary>
        /// The sliced item scan's front buffer against a direct count of the same copied items (Item.GetComponent's type
        /// index instead of the walk's switch over each item's components). An item removed since the walk was counted by it
        /// and not here: each such item is allowed once.
        /// </summary>
        private static void SlicedScanCheck()
        {
            var buckets = (ScanBucket[])Enum.GetValues(typeof(ScanBucket));
            var scanned = buckets.Select(b => ItemScan.Of(b).Count).ToArray();
            var (items, count) = ItemScan.FrontSource;
            if (items == null || count == 0) { return; }
            var direct = new int[buckets.Length];
            int gone = 0;
            for (int n = 0; n < count && n < items.Length; n++)
            {
                var item = items[n];
                if (item == null) { continue; }
                if (item.Removed) { gone++; continue; }
                CountDirect(item, direct);
            }
            var bad = new List<string>();
            for (int i = 0; i < buckets.Length; i++)
            {
                // The walk skipped what was removed then; what was removed after it is in its buckets but not in the count.
                if (direct[i] > scanned[i] || scanned[i] - direct[i] > gone) { bad.Add($"{buckets[i]} 快照 {scanned[i]}、直接數 {direct[i]}"); }
            }
            Check($"分段物品快照：每一桶都等於同一份清單的直接數（{count} 件，之後移除 {gone} 件）", bad.Count == 0, string.Join("；", bad.Take(4)));
        }

        /// <summary>One item into the direct per-bucket count (the bucket rules of ItemScan, through GetComponent).</summary>
        private static void CountDirect(Item item, int[] counts)
        {
            if (item.GetComponent<Pump>() != null) { counts[(int)ScanBucket.Pump]++; }
            if (item.GetComponent<OxygenGenerator>() != null) { counts[(int)ScanBucket.OxygenGenerator]++; }
            if (item.GetComponent<PowerContainer>() != null) { counts[(int)ScanBucket.PowerContainer]++; }
            if (item.GetComponent<Reactor>() != null) { counts[(int)ScanBucket.Reactor]++; }
            if (item.GetComponent<Steering>() != null) { counts[(int)ScanBucket.Steering]++; }
            if (item.GetComponent<PowerTransfer>() != null) { counts[(int)ScanBucket.PowerTransfer]++; }
            if (item.GetComponent<Door>() != null) { counts[(int)ScanBucket.Door]++; }
            if (item.GetComponent<Fabricator>() != null) { counts[(int)ScanBucket.Fabricator]++; }
            if (item.GetComponent<Deconstructor>() != null) { counts[(int)ScanBucket.Deconstructor]++; }
            if (item.GetComponent<ItemContainer>() != null && item.GetComponent<Pickable>() == null) { counts[(int)ScanBucket.FixedContainer]++; }
        }

        /// <summary>
        /// The frame mark's span clock against the Perf time pushed inside its spans by the top-level slots (two paths to the
        /// same time): the Perf time never exceeds the span clock, and covers it within 10 % plus the untimed glue per span.
        /// </summary>
        private static void FrameMarkCheck()
        {
            if (!Perf.Warm) { return; }
            var stats = Perf.FrameMark.Round;
            double peak = Perf.FrameMark.WorstMs;
            Check("畫格計時：最高值與慢格、遺失畫格統計一致",
                (peak > 8.0) == (stats.Over8 > 0) && (peak > 1000.0 / 60.0) == (stats.Over16 > 0)
                && (peak > Timing.AccumulatorMax * 1000.0) == (stats.Lost > 0) && stats.Slowest.Count == Math.Min(3, stats.Over8),
                $"最高 {peak:0.00} 毫秒，慢格 {stats.Over8}、{stats.Over16}、{stats.Lost}，列出 {stats.Slowest.Count} 格");
            var (spans, spanMs, timedMs) = Perf.FrameMark.Check;
            if (spans == 0) { return; }
            double slack = spanMs * FrameMarkShare + spans * FrameMarkPerSpan;
            bool ok = timedMs <= spanMs * (1.0 + FrameMarkShare) && spanMs - timedMs <= slack;
            Check($"畫格計時 ≈ 頂層計時（{spans} 段，畫格 {spanMs:0.0} 毫秒、頂層 {timedMs:0.0} 毫秒）", ok,
                ok ? "" : timedMs > spanMs ? "頂層計時比畫格還多（重複算了）" : $"差 {spanMs - timedMs:0.0} 毫秒，超過容許的 {slack:0.0}");
        }
    }
}
