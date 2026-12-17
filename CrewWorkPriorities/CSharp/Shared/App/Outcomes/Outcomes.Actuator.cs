// contract 2.22.2 C0 (SPEC-2.22.2-ADDENDUM §15.1 item 9). Owner after fan-out: K4. Registered in Outcomes.Register (C0).
using Barotrauma;
using System.Collections.Generic;
using System.Text;

namespace CrewWorkPriorities
{
    /// <summary>The round report's lines of the actuator, the jobs, the checklist and salvage (ADDENDUM §3.3, §3.4, §23).</summary>
    internal static partial class Outcomes
    {
        /// <summary>Dry rooms of the main sub this monitor already counted over half full (the losses' own rule, FloodedPercent).</summary>
        private static readonly HashSet<Hull> missWatched = new HashSet<Hull>();
        /// <summary>The first look of the round is done (a room already flooded then isn't a miss).</summary>
        private static bool missLooked;
        /// <summary>Flooding losses this round, and those with a hand free and a duty open for it (ADDENDUM §25 item 5).</summary>
        private static int floodMisses, unsent;

        /// <summary>
        /// The round line(s): the executor's ("執行器：損管 N（完成…）｜…"), the audit's misses ("稽核：失手 N（有空的人卻沒派 a）",
        /// a = 0 is the damage board's acceptance), the failure memory, the labels, 派工比對, the checklist and salvage ("" : none).
        /// </summary>
        internal static string ActuatorReport()
        {
            var sb = new StringBuilder();
            string runs = Actuator.Report();
            if (runs.Length > 0) { sb.Append(runs.StartsWith("執行器：") ? runs.Substring(4) : runs); }
            void Part(string text)
            {
                if (string.IsNullOrEmpty(text)) { return; }
                if (sb.Length > 0) { sb.Append('｜'); }
                sb.Append(text);
            }
            int lost = Audit.Noted(Audit.Category.Lost);
            if (lost > 0 || unsent > 0) { Part($"稽核：失手 {lost}（有空的人卻沒派 {unsent}；淹水 {floodMisses}）"); }
            if (FailMemory.Noted > 0 || FailMemory.Refusals > 0) { Part($"失敗記憶：記下 {FailMemory.Noted}、擋下 {FailMemory.Refusals}"); }
            if (Labels.Stamped > 0 || PriorityRules.LabelledSkips > 0) { Part($"標籤：{Labels.Stamped}（排序略過 {PriorityRules.LabelledSkips}）"); }
            var (same, differ) = Dispatch.Matches;
            if (same + differ > 0) { Part($"派工比對（舊派法對工作板）：一致 {same}、不一致 {differ}"); }
            // 2.22.2 review (spec-12, SPEC M5): the known damage-control regressions, named when their counter moved.
            Part(Dispatch.RegressionLine());
            if (BoardJobs.Published > 0) { Part($"工作：上板 {BoardJobs.Published}、撤回 {BoardJobs.Withdrawn}"); }
            if (PostBattle.Lists > 0) { Part($"戰後清單 {PostBattle.Lists} 次（{PostBattle.LastLine}）"); }
            Part(WreckSalvage.Report());
            return sb.ToString();
        }

        /// <summary>
        /// Once a second (the actuator's monitors): a dry room of the main sub newly over half full is a flooding miss; with a hand
        /// that had no duty while one was open for it (Dispatch.Unsent) it is also "有空的人卻沒派", with a Problem line.
        /// </summary>
        internal static void WatchMisses(double now)
        {
            var main = Submarine.MainSub;
            if (main == null || !Config.IsAuthority) { return; }
            foreach (var h in Hull.HullList)
            {
                if (h == null || h.Submarine != main || !DamageControl.MeantDry(h)) { continue; }
                if (h.WaterPercentage <= FloodedPercent)
                {
                    missWatched.Remove(h);
                    continue;
                }
                if (!missWatched.Add(h) || !missLooked) { continue; }
                floodMisses++;
                var free = Dispatch.Unsent();
                if (free == null) { continue; }
                unsent++;
                Log.Problem(LogArea.Damage, $"[CWP 稽核] {PlayerWatch.RoomName(h)} 淹過一半（{h.WaterPercentage:0}%）：{free.Name} 有空、有損管任務能接卻沒派（{(Dispatch.BoardDecides ? "工作板" : "調度")}）");
            }
            missLooked = true;
        }

        /// <summary>Round start: the misses.</summary>
        internal static void ResetMisses()
        {
            missWatched.Clear();
            missLooked = false;
            floodMisses = unsent = 0;
        }
    }
}
