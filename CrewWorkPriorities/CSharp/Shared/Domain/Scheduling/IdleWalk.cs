// 2.25.0 W3 (<BoardFixes idlewalk>). Pure: the board says who is idle (WorkBoard.Idle.cs).
using System;

namespace CrewWorkPriorities
{
    /// <summary>
    /// What an idle bot's walk costs a chore. The cost model charges κ points a second for every walk (Value.Cell), so a chore worth
    /// 3 points was worth nothing beyond 30 seconds (play 12-22: "打掃：工程艙 -0.71", with half the crew idle). That price is
    /// for a bot that would do something better meanwhile; an idle one has nothing better.
    /// </summary>
    internal static class IdleWalk
    {
        /// <summary>
        /// The cell of an idle bot <paramref name="seconds"/> away: at least a small share of the chore's worth, less the farther
        /// it is (so the nearer bot and the better job still win), up to Weights.IdleWalkMax seconds. Unchanged: a cell of the Life or
        /// Ship layer, a blocked one, and one that its risk or its costs other than the walk already make worthless.
        /// </summary>
        public static CellTerms Of(CellTerms cell, float seconds, Weights w)
        {
            if (cell.Layer != Layer.Rest || cell.Block != null || float.IsNaN(seconds) || seconds > w.IdleWalkMax) { return cell; }
            float worth = cell.Total + cell.Time;
            if (!(worth > 0f)) { return cell; }
            float least = worth * w.IdleWalkShare * (1f - 0.5f * Math.Max(0f, seconds) / w.IdleWalkMax);
            if (cell.Total >= least) { return cell; }
            cell.Total = least;
            cell.Time = worth - least;
            return cell;
        }
    }
}
