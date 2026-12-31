// contract 2.22.7 C0 (SPEC-2.22.7 §3.7, §6, §11). Owner: the integrator; no package edits it (each source's body is its owner's).
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>2.22.7 (C0): the logistics board-job sources, each in its own try and perf slot.</summary>
    internal static partial class BoardKinds
    {
        /// <summary>
        /// 2.22.7 (SPEC-2.22.7 §6): the logistics board-job sources (BoardJobs wave 2 and the stock ledger's own moves and crafts),
        /// in publishing order; made once, so the second's loop allocates nothing.
        /// </summary>
        private static readonly Action<double>[] logisticsSources =
        {
            StockLedger.Publish,
            Storage.Publish,
            FloorSweep.Publish,
            Tidy.Publish,
            Empties.Publish,
            Upkeep.Publish,
            Ownership.Publish,
            Fabrication.Publish,
            Lending.Publish,
            Refuel.Publish,
            Recharge.Publish,
            Extinguishers.Publish,
            TurretAmmo.Publish,
            Sidearm.Publish,
            Armory.Publish,
            Husks.PublishCures,
            CombatGear.Publish,
            // 2.22.10 (K3, SPEC-2.22.10 §3.3, NOTES-K3 §2): the departure recall's pinned jobs (ErrandSource.Recall).
            Departure.Publish,
            // 2.23.0 (K3): burning out vent nests and covering the burner (ErrandSource.NestBurn, NestGuard).
            Nests.Publish,
            // 2.23.0 (K4): the hauls by crate (ErrandSource.BulkHaul).
            BulkHaul.Publish,
            DeconBins.OreJobs,
            // 2.25.0 (W3): hands back aboard from an outpost (ErrandSource.BackAboard).
            OutpostHands.Publish,
            Conversation.Publish,
        };

        /// <summary>The sources' names, in the same order (their error lines).</summary>
        private static readonly string[] logisticsNames =
        {
            "庫存帳工作",
            "收納工作",
            "掃地工作",
            "整理工作",
            "空瓶工作",
            "保養工作",
            "歸還工作",
            "製作工作",
            "借用工作",
            "換燃料工作",
            "換電池工作",
            "滅火器工作",
            "砲彈工作",
            "隨身武器工作",
            "軍械工作",
            "屍化解藥工作",
            "戰鬥裝備工作",
            "出港工作",
            "蟲巢工作",
            "大批搬運工作",
            "礦石加工",
            "據點派人回船",
            "當面交談",
        };

        /// <summary>2.22.7 (SPEC-2.22.7 §11): one own perf slot per source, so each one's cost reads on the 效能 line.</summary>
        private static readonly Perf.Slot[] logisticsPerf = OwnSlots(logisticsNames);

        /// <summary>
        /// 2.22.7 (C0, SPEC-2.22.7 §6): the logistics board jobs, once a second after the medical ones, each in its own try (one
        /// failing costs only its own jobs this second) and its own perf slot. Each source checks its own switch and
        /// &lt;BoardFixes jobswave2&gt;; with it off, the owners' 2.22.6 claims run as before.
        /// </summary>
        private static void LogisticsJobs(double now)
        {
            for (int i = 0; i < logisticsSources.Length; i++)
            {
                long started = Perf.Begin();
                try { logisticsSources[i](now); }
                catch (Exception e) { ModLog.Error(logisticsNames[i], e); }
                finally { Perf.End(logisticsPerf[i], started); }
            }
        }

        /// <summary>The quiet stock letters' key sub (WorkKind.Restock's Sub is a HomeTask, never negative).</summary>
        private const int StockLetterSub = -1;
        /// <summary>The ledger's letters this solve (reused).</summary>
        private static List<StockLetter> stockLetters => Mine.stockLetters;

        /// <summary>
        /// 2.22.8 (integrator, ROADMAP §2.22.8 "From 2.22.7 (review)", ARCHITECTURE 2.22.8 stock ledger; WorkBoard.QuietPosts): an Announce ledger row
        /// (a stock gap nobody can close) is a quiet board dead letter as well as its F3 line, keyed (restock, the stock's hash, -1).
        /// &lt;StockFixes ledger&gt; (AnnounceLetters is empty with it off); no allocation but the list's growth.
        /// </summary>
        internal static void StockQuietPosts(List<WorkBoard.QuietPost> into)
        {
            StockLedger.AnnounceLetters(stockLetters);
            foreach (var letter in stockLetters)
            {
                into.Add(new WorkBoard.QuietPost(new WorkKey(WorkKind.Restock, letter.Key.Stock.GetHashCode(), StockLetterSub), letter.Label, letter.Why, "庫存", letter.Since));
            }
        }

        /// <summary>An own perf slot per name (made once, at load).</summary>
        private static Perf.Slot[] OwnSlots(string[] names)
        {
            var slots = new Perf.Slot[names.Length];
            for (int i = 0; i < names.Length; i++) { slots[i] = Perf.Own(names[i]); }
            return slots;
        }
    }
}
