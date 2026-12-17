// 2.22.0 P1 matrix. Called by LiveCheck's group "全船矩陣": smoke and edge checks on this round's real answers, never the
// rules restated.
using Barotrauma;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The live check's group "全船矩陣" (2.22.0): the domains the host runs are the design's fourteen, the list Wiring handed
    /// it, and each answered all five stages this round without a fault; the host ticks in the same 1 Hz chain as the board;
    /// what the Detect cells say they wrote is what the ledger holds. Nothing is checked before the host's first tick.
    /// </summary>
    internal static partial class DevTest
    {
        /// <summary>The design's domain count (2.22 design §2).</summary>
        private const int MatrixDomains = 14;
        /// <summary>The host and the board's roster run in the same WorldState.Refreshed; more apart than this (s) means the host stopped.</summary>
        private const double MatrixLag = 3.0;

        /// <summary>The group "全船矩陣" (read-only; only failures print).</summary>
        private static void MatrixSmoke()
        {
            MatrixDeclared();
            MatrixTicking();
            MatrixLedger();
        }

        /// <summary>
        /// "全船矩陣：14 個領域 × 5 格都有宣告": after the host's first tick this round, its list is the 14 domains of
        /// DomainList (the same names in the same order: Wiring handed it that list), no name twice, every cell answered
        /// (a state, and a note where one is needed) and none faulted. The detail names every bad cell.
        /// </summary>
        private static void MatrixDeclared()
        {
            if (double.IsNegativeInfinity(DomainHost.LastTick)) { return; }
            var all = DomainHost.All;
            var made = DomainList.Create();
            var bad = new List<string>();
            if (all.Count != MatrixDomains) { bad.Add($"有 {all.Count} 個領域，設計是 {MatrixDomains} 個"); }
            if (made.Count != all.Count) { bad.Add($"DomainList 有 {made.Count} 個，執行器拿到 {all.Count} 個"); }
            var names = new HashSet<string>();
            for (int i = 0; i < all.Count; i++)
            {
                string name = all[i]?.Name;
                if (string.IsNullOrWhiteSpace(name)) { bad.Add($"第 {i + 1} 個領域沒有名字"); continue; }
                if (!names.Add(name)) { bad.Add($"「{name}」重複"); }
                if (i < made.Count && made[i].Name != name) { bad.Add($"第 {i + 1} 個是「{name}」，DomainList 是「{made[i].Name}」"); }
                for (int s = 0; s < 5; s++)
                {
                    var answer = DomainHost.Last(i, (ShipStage)s);
                    if (answer.State == StageState.Faulted) { bad.Add($"{name}．{Stage.Words((ShipStage)s)} 故障（{answer.Note}）"); }
                    else if (!answer.Answered) { bad.Add($"{name}．{Stage.Words((ShipStage)s)} 沒有回答"); }
                }
            }
            Check($"全船矩陣：{MatrixDomains} 個領域 × 5 格都有宣告", bad.Count == 0,
                bad.Count == 0 ? $"{all.Count * 5} 格" : string.Join("；", bad.GetRange(0, Math.Min(8, bad.Count))) + (bad.Count > 8 ? $" 等 {bad.Count} 項" : ""));
        }

        /// <summary>
        /// "全船矩陣：每秒都有在跑": while the board's roster was refreshed within <see cref="MatrixLag"/> s (the same
        /// WorldState.Refreshed, right after the host), the host's last tick is that recent too. Two records of one chain: a
        /// host unwired or stopped by an exception before its stages fails here. Nothing to check while the board isn't ticking.
        /// </summary>
        private static void MatrixTicking()
        {
            double now = Timing.TotalTime;
            if (now - Roster.RefreshedAt > MatrixLag) { return; }
            double age = now - DomainHost.LastTick;
            Check("全船矩陣：每秒都有在跑", age <= MatrixLag,
                double.IsInfinity(age) ? "工作板每秒在跑，全船領域這一回合一次都沒跑" : $"工作板 {now - Roster.RefreshedAt:0.0} 秒前跑過，全船領域 {age:0.0} 秒前");
        }

        /// <summary>
        /// "全船矩陣：察覺格寫的筆數 = 帳本的筆數": the Detect cells' produced counts of the last tick, added up, equal the
        /// stocks and countdowns the ledger sealed in that tick (the writers' own count against the ledger's record; only
        /// Detect contexts can write either). A cell that threw after writing, or a writer that miscounts, fails here.
        /// Nothing to check when neither side has anything, or the ledger isn't the last tick's.
        /// </summary>
        private static void MatrixLedger()
        {
            if (double.IsNegativeInfinity(DomainHost.LastTick) || ShipLedger.At != DomainHost.LastTick) { return; }
            int said = 0;
            for (int i = 0; i < DomainHost.All.Count; i++) { said += DomainHost.Last(i, ShipStage.Detect).Produced; }
            int held = ShipLedger.Stocks.Count + ShipLedger.Countdowns.Count;
            if (said == 0 && held == 0) { return; }
            Check("全船矩陣：察覺格寫的筆數 = 帳本的筆數", said == held,
                $"察覺格說寫了 {said} 筆，帳本有 {held} 筆（存量 {ShipLedger.Stocks.Count}、倒數 {ShipLedger.Countdowns.Count}）");
        }
    }
}
