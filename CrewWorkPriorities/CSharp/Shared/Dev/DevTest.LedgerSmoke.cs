// 2.22.0 P2: the live check's group "帳本" (LiveCheck). Smoke and edge checks on this round's real state: the ledger against
// the clocks it was copied from, the item scan against a direct count, the measured cost. Only failures print.
using Barotrauma;
using Barotrauma.Items.Components;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>The live check's group "帳本" (2.22.0 P2): the ledger = the old clocks, the item scan = a direct count, the board tick's cost.</summary>
    internal static partial class DevTest
    {
        /// <summary>The 2.21.3 board tick measured in the 12-10 round (ms): the ledger must not make the second's decisions dearer than that.</summary>
        private const double LedgerCostBaseline = 0.761;
        /// <summary>Run-to-run noise allowed on the board tick against the baseline (a 2.21.3 round itself varies by about this much).</summary>
        private const double LedgerCostNoise = 1.25;
        /// <summary>The ledger is a copy: the same second's values agree within this many seconds (plus the ledger's age).</summary>
        private const float LedgerTolerance = 1f;
        /// <summary>A ledger older than this (seconds) next to the clocks means the host stopped copying.</summary>
        private const double LedgerStale = 2.0;
        /// <summary>2.22.6.1 (R1, selfcheck-14): clocks beyond this many seconds (or none) on both sides agree (a far clock, not a running one).</summary>
        private const float LedgerFar = 600f;

        /// <summary>
        /// The group "帳本" (read-only; only failures print). 2.22.10 review (spec-13, SPEC-2.22.10 §3.8 selfcheck-10): it runs
        /// only while a ship domain is on the host, since the domains' adapters are what fill the ledger; without one there
        /// is nothing of theirs to compare, and the item walk and the cost sample are skipped too.
        /// </summary>
        private static void LedgerSmoke()
        {
            if (DomainHost.All.Count == 0) { return; }
            LedgerClockCheck();
            ItemScanCheck();
            LedgerCostCheck();
        }

        /// <summary>
        /// "帳本 = 舊時鐘": every running countdown the ledger holds of the kinds damage control and the suit run write (the
        /// soonest of each) agrees with the property it was copied from, read now, the ledger's age taken off; and the
        /// other way round, a running clock has its countdown (an absent one reads infinite, and infinite agrees only with
        /// infinite). Only what a writer copied in the ledger's own second is compared; with domains on the host and a writer
        /// that didn't run that second, the adapter doesn't call it (or its cell is out): a failure. Nothing to check before
        /// the host's first tick, or while no domain is on the host (the adapters are what call the writers).
        /// </summary>
        private static void LedgerClockCheck()
        {
            double at = ShipLedger.At;
            if (double.IsNaN(at) || DomainHost.All.Count == 0) { return; }
            double now = Timing.TotalTime;
            double clocksAge = DamageControl.ClocksAt - at;
            var bad = new List<string>();
            var compared = new List<string>();
            void Compare(string what, StockKind kind, bool wrote, float old, double age, bool comparable = true)
            {
                if (!wrote)
                {
                    bad.Add($"{what}：這一秒沒寫進帳本（轉接層沒呼叫，或那一格出錯停用了）");
                    return;
                }
                if (!comparable) { return; }
                if (double.IsNaN(age) || Math.Abs(age) > LedgerStale)
                {
                    bad.Add($"{what}：帳本和時鐘差 {age:0.0} 秒（帳本沒跟上）");
                    return;
                }
                float copied = ShipLedger.TrySoonest(kind, false, out var soonest) ? Math.Max(0f, soonest.Seconds - (float)age) : float.PositiveInfinity;
                compared.Add(what);
                // 2.22.6.1 (R1, selfcheck-14): a clock far off (over LedgerFar s, or none) on both sides agrees: across the
                // sample gap one side may just have crossed into "none" (938 s against ∞ was a false failure).
                if (Far(copied) && Far(old)) { return; }
                if (!StockMath.Agrees(copied, old, LedgerTolerance + (float)Math.Abs(age)))
                {
                    bad.Add($"{what}：帳本 {DamageControl.Seconds(copied)}、時鐘 {DamageControl.Seconds(old)}");
                }
            }
            bool Wrote(DamageControl.LedgerPart part) => DamageControl.LedgerRan(part) == at;
            static bool Far(float seconds) => float.IsInfinity(seconds) || float.IsNaN(seconds) || seconds > LedgerFar;
            Compare("過重", StockKind.Buoyancy, Wrote(DamageControl.LedgerPart.Hull), DamageControl.BuoyancyClock, clocksAge);
            Compare("壓壞深度", StockKind.DepthMargin, Wrote(DamageControl.LedgerPart.Hull), DamageControl.CrushClock, clocksAge);
            Compare("電池", StockKind.Battery, Wrote(DamageControl.LedgerPart.Power), DamageControl.PowerClock, clocksAge);
            Compare("空氣（最短的房間）", StockKind.Air, Wrote(DamageControl.LedgerPart.Air), DamageControl.AirClock, clocksAge);
            Compare("淹滿（最快的水池）", StockKind.DryVolume, Wrote(DamageControl.LedgerPart.Flood), DamageControl.SoonestPool(), clocksAge);
            // The forecast counts down from its sample by itself: read now, its age is the time since the copy.
            float lethal = SuitRun.SoonestLethal(at, out bool sameSample);
            Compare("致命水壓（最快的房間）", StockKind.Pressure, SuitRun.LedgerRan == at, lethal, now - at, sameSample);
            if (bad.Count == 0 && compared.Count == 0) { return; }
            Check($"帳本 = 舊時鐘（誤差 {LedgerTolerance:0} 秒加帳本的 {now - at:0.0} 秒）：{string.Join("、", compared)}", bad.Count == 0, string.Join("；", bad));
        }

        /// <summary>
        /// The item scan's buckets against a direct count over Item.ItemList (the check's own walk, through
        /// Item.GetComponent's type index instead of the scan's walk over each item's components). A scan from earlier this
        /// second may have missed an item spawned since: on a difference the scan is redone once before it counts.
        /// </summary>
        private static void ItemScanCheck()
        {
            var buckets = (ScanBucket[])Enum.GetValues(typeof(ScanBucket));
            var scanned = buckets.Select(b => ItemScan.Of(b).Count).ToArray();
            var direct = DirectCounts(buckets);
            if (!scanned.SequenceEqual(direct))
            {
                ItemScan.Refresh(Timing.TotalTime);
                scanned = buckets.Select(b => ItemScan.Of(b).Count).ToArray();
                direct = DirectCounts(buckets);
            }
            var bad = buckets.Where((b, i) => scanned[i] != direct[i]).Select(b => $"{b} 掃描 {scanned[(int)b]}、直接數 {direct[(int)b]}").ToList();
            Check($"物品掃描：每一桶都等於直接數（泵浦 {direct[(int)ScanBucket.Pump]}、製氧機 {direct[(int)ScanBucket.OxygenGenerator]}，共掃 {ItemScan.Scanned} 件）", bad.Count == 0, string.Join("；", bad));
        }

        /// <summary>A direct count per bucket: non-removed items with a component of the bucket's kind.</summary>
        private static int[] DirectCounts(ScanBucket[] buckets)
        {
            var counts = new int[buckets.Length];
            foreach (var item in Item.ItemList)
            {
                if (item == null || item.Removed) { continue; }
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
            return counts;
        }

        /// <summary>
        /// The cost of the second's decisions after Perf's warm-up, each part on its own budget (design §3.8): the board's tick
        /// stays at the 2.21.3 board tick (0.761 ms in the 12-10 round, plus run-to-run noise), and the ship's domains, which
        /// run once a second on top of it, cost no more than that baseline. Their sum isn't compared: the baseline was the
        /// board alone, so with a large crew any domain cost turned the sum red without a regression. Not measured during the warm-up.
        /// </summary>
        private static void LedgerCostCheck()
        {
            if (!Perf.Warm) { return; }
            double perTick = 1000.0 / System.Diagnostics.Stopwatch.Frequency;
            var board = Perf.Of(WorkBoard.PerfTick);
            // DomainHost's own perf part ("全船領域", the name it times itself under).
            var host = Perf.Part("全船領域");
            double boardMs = board.Calls == 0 ? 0 : board.Ticks * perTick / board.Calls;
            double hostMs = host.Calls == 0 ? 0 : host.Ticks * perTick / host.Calls;
            double boardLimit = LedgerCostBaseline * LedgerCostNoise;
            Check($"帳本：工作板每拍 ≤ {boardLimit:0.000} 毫秒（2.21.3 的 {LedgerCostBaseline} 加誤差）、全船領域每秒 ≤ {LedgerCostBaseline} 毫秒",
                boardMs <= boardLimit && hostMs <= LedgerCostBaseline,
                $"工作板 {boardMs:0.000}（{board.Calls} 拍）、全船領域 {hostMs:0.000}（{host.Calls} 次）毫秒");
        }
    }
}
