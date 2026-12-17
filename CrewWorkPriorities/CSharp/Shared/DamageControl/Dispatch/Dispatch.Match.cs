// 2.22.2 (K4, ADDENDUM §3.3, §25 item 5): split from Dispatch.Board.cs (file length). 派工比對 (the old pick against the
// board's grants) and the hand that was free for an open duty (read at a flooding loss).
using Barotrauma;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>The damage duties on the work board: 派工比對 and the unsent hand.</summary>
    internal static partial class Dispatch
    {
        /// <summary>派工比對: the old pick against the board's grants, counted when either changes; a difference is a Detail line.</summary>
        private static void Compare(Dictionary<object, Job> plan, Dictionary<object, Job> given)
        {
            string Text(Dictionary<object, Job> m) => string.Join("、", m.OrderBy(p => ((Character)p.Key).ID).Select(p => $"{((Character)p.Key).Name}→{Name(p.Value)}"));
            string old = Text(plan), now = Text(given);
            string key = old + "|" + now;
            if (key == lastMatch) { return; }
            lastMatch = key;
            bool same = plan.Count == given.Count && plan.All(p => given.TryGetValue(p.Key, out var j) && Same(j, p.Value));
            if (same) { matchSame++; } else { matchDiffer++; }
            Audit.Count(Audit.Mechanism.Dispatch, same ? "派工比對：一致" : "派工比對：不一致");
            if (!same) { Log.Detail(LogArea.Damage, () => $"[CWP 損管] 派工比對：舊派法 {(old.Length > 0 ? old : "無")}；工作板 {(now.Length > 0 ? now : "無")}"); }
        }

        /// <summary>For the round report and the live check: 派工比對 (old pick against the board) this round.</summary>
        internal static (int Same, int Differ) Matches => (matchSame, matchDiffer);

        /// <summary>
        /// ADDENDUM §25 item 5: a hand of this second without a duty although a duty was open for it (board mode: an unheld offer
        /// whose board cell is feasible and worth more than idling, or without a cell one it appraises feasible; else a job with
        /// hands left that it qualifies for); null: nobody. Read at a flooding loss.
        /// </summary>
        internal static Character Unsent()
        {
            if (!On) { return null; }
            foreach (var pair in handOf)
            {
                if (duties.ContainsKey(pair.Key) || (boardUrgent && pair.Value.Medic)) { continue; }
                if (BoardDecides)
                {
                    foreach (var o in offered)
                    {
                        if (Leases.Holder(o.Key) != null) { continue; }
                        // 2.22.2 review fix: the board's own cell when it has one (its risk cap, its value against idle), else the appraisal.
                        if (WorkBoard.LastCells.TryGetValue((pair.Key.ID, o.Key), out var cell))
                        {
                            if (cell.Block == null && cell.Total > 0f) { return pair.Key; }
                            continue;
                        }
                        if (Appraise(pair.Key, o.Value.Offer).Feasible) { return pair.Key; }
                    }
                    continue;
                }
                foreach (var job in openJobs)
                {
                    if (job.Hands > 0 && Qualifies(pair.Value, job) && !duties.Values.Any(a => Same(a.Job, job))) { return pair.Key; }
                }
            }
            return null;
        }

        /// <summary>The published duty offers (the live check compares each DamageDuty lease with them).</summary>
        internal static bool IsBoardOffer(WorkKey key) => offered.ContainsKey(key);
    }
}
