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
        /// <summary>
        /// The ship picture may take this much of a second's tick on average (ms). 2.26.2: twice what they take (0.67 to 0.81 in three rounds of
        /// 12-24). It was 0.761, another part's figure from 12-10, and one of those rounds failed by 0.007.
        /// </summary>
        private const double LedgerCostLimit = 1.5;
        /// <summary>The ledger is a copy: the same second's values agree within this many seconds (plus the ledger's age).</summary>
        private const float LedgerTolerance = 1f;
        /// <summary>A ledger older than this (seconds) next to the clocks means nobody copies any more.</summary>
        private const double LedgerStale = 2.0;
        /// <summary>2.22.6.1 (R1, selfcheck-14): clocks beyond this many seconds (or none) on both sides agree (a far clock, not a running one).</summary>
        private const float LedgerFar = 600f;

        /// <summary>
        /// The group "帳本" (read-only; only failures print).
        /// </summary>
        private static void LedgerSmoke()
        {
            LedgerRunsCheck();
            LedgerClockCheck();
            ItemScanCheck();
            LedgerCostCheck();
        }

        /// <summary>
        /// "帳本：每秒都有在跑": while the board's roster is fresh, the ledger, written just before it in the same second, is as
        /// new (one that was never written has no clock to compare below), and none of the ship picture's calls is out for the round.
        /// </summary>
        private static void LedgerRunsCheck()
        {
            if (GameClock.Now - Roster.RefreshedAt > LedgerStale) { return; }
            double behind = Roster.RefreshedAt - ShipLedger.At;
            string stopped = string.Join("、", ShipPicture.Out);
            Check("帳本：每秒都有在跑", behind <= LedgerStale && stopped.Length == 0,
                $"{(double.IsNaN(behind) ? "這一回合一次都沒跑" : $"比名冊早 {behind:0.0} 秒")}；停用的：{stopped}");
        }

        /// <summary>
        /// "帳本 = 舊時鐘": every running countdown the ledger holds of the kinds damage control and the suit run write (the
        /// soonest of each) agrees with the property it was copied from, read now with age taken off or at publication for air; and the
        /// other way round, a running clock has its countdown (an absent one reads infinite, and infinite agrees only with
        /// infinite). Only what a writer copied in the ledger's own second is compared; a writer that didn't run that
        /// second isn't called (or is out for the round): a failure. Nothing to check before the first tick.
        /// </summary>
        private static void LedgerClockCheck()
        {
            double at = ShipLedger.At;
            if (double.IsNaN(at)) { return; }
            double now = GameClock.Now;
            double clocksAge = DamageControl.ClocksAt - at;
            var bad = new List<string>();
            var compared = new List<string>();
            void Compare(string what, StockKind kind, bool wrote, float old, double age, bool comparable = true, double? sampledAt = null)
            {
                if (!wrote)
                {
                    bad.Add($"{what}：這一秒沒寫進帳本（沒有呼叫，或出錯停用了）");
                    return;
                }
                if (!comparable) { return; }
                if (double.IsNaN(age) || Math.Abs(age) > LedgerStale)
                {
                    bad.Add($"{what}：帳本和時鐘差 {age:0.0} 秒（帳本沒跟上）");
                    return;
                }
                float raw = ShipLedger.TrySoonest(kind, false, out var soonest) ? soonest.Seconds : float.PositiveInfinity;
                compared.Add(what);
                if (sampledAt is double sourceAt)
                {
                    if (!LedgerSampleAgrees(raw, at, (sourceAt, old)))
                    {
                        bad.Add($"{what}：帳本 {DamageControl.Seconds(raw)}、寫入時鐘 {DamageControl.Seconds(old)}（取樣差 {sourceAt - at:0.0} 秒）");
                    }
                    return;
                }
                float copied = Math.Max(0f, raw - (float)age);
                if (!LedgerValuesAgree(copied, old, LedgerTolerance + (float)Math.Abs(age)))
                {
                    bad.Add($"{what}：帳本 {DamageControl.Seconds(copied)}、時鐘 {DamageControl.Seconds(old)}");
                }
            }
            bool Wrote(DamageControl.LedgerPart part) => DamageControl.LedgerRan(part) == at;
            Compare("過重", StockKind.Buoyancy, Wrote(DamageControl.LedgerPart.Hull), DamageControl.BuoyancyClock, clocksAge);
            Compare("壓壞深度", StockKind.DepthMargin, Wrote(DamageControl.LedgerPart.Hull), DamageControl.CrushClock, clocksAge);
            Compare("電池", StockKind.Battery, Wrote(DamageControl.LedgerPart.Power), DamageControl.PowerClock, clocksAge);
            var air = DamageControl.LedgerAirSample;
            Compare("空氣（最短的房間）", StockKind.Air, Wrote(DamageControl.LedgerPart.Air), air.Seconds, clocksAge, sampledAt: air.At);
            Compare("淹滿（最快的水池）", StockKind.DryVolume, Wrote(DamageControl.LedgerPart.Flood), DamageControl.SoonestPool(), clocksAge);
            // The forecast counts down from its sample by itself: read now, its age is the time since the copy.
            float lethal = SuitRun.SoonestLethal(at, out bool sameSample);
            Compare("致命水壓（最快的房間）", StockKind.Pressure, SuitRun.LedgerRan == at, lethal, now - at, sameSample);
            if (bad.Count == 0 && compared.Count == 0) { return; }
            Check($"帳本 = 舊時鐘（誤差 {LedgerTolerance:0} 秒加帳本的 {now - at:0.0} 秒）：{string.Join("、", compared)}", bad.Count == 0, string.Join("；", bad));
        }

        // The oxygen slope can change on every world refresh. Compare the room minimum to the aggregate from that sample.
        private static bool LedgerSampleAgrees(float raw, double at, (double At, float Seconds) sample)
            => Math.Abs(sample.At - at) <= LedgerStale && LedgerValuesAgree(raw, sample.Seconds, LedgerTolerance);

        private static bool LedgerValuesAgree(float copied, float old, float tolerance)
        {
            // 2.22.6.1 (R1, selfcheck-14): a far clock may have just crossed into "none" (938 s against ∞).
            static bool Far(float seconds) => float.IsInfinity(seconds) || float.IsNaN(seconds) || seconds > LedgerFar;
            return (Far(copied) && Far(old)) || StockMath.Agrees(copied, old, tolerance);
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
                ItemScan.Refresh(GameClock.Now);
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
        /// The cost of the ship picture after Perf's warm-up (design §3.8): once a second, no more than <see cref="LedgerCostLimit"/>.
        /// Not measured during the warm-up. 2.23.1: the board's own tick, which
        /// was compared with the same figure here, has its check in 工作板 only (BoardPerfCheck).
        /// </summary>
        private static void LedgerCostCheck()
        {
            if (!Perf.Warm) { return; }
            double perTick = 1000.0 / System.Diagnostics.Stopwatch.Frequency;
            // ShipPicture's own perf part ("全船領域", the name it times itself under).
            var host = Perf.Part("全船領域");
            double hostMs = host.Calls == 0 ? 0 : host.Ticks * perTick / host.Calls;
            Check($"帳本：全船領域每秒 ≤ {LedgerCostLimit} 毫秒", hostMs <= LedgerCostLimit, $"平均 {hostMs:0.000} 毫秒（{host.Calls} 次）");
        }
    }
}
