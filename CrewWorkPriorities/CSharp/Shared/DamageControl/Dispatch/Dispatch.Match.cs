// 2.22.2 (K4, ADDENDUM §3.3, §25 item 5): split from Dispatch.Board.cs (file length): the hand that was free for an open
// duty (read at a flooding loss). 2.22.9 (D-9.1): 派工比對 (the 2.20.7 pick against the board's grants) is deleted with P2.
using Barotrauma;

namespace CrewWorkPriorities
{
    /// <summary>The damage duties on the work board: the unsent hand and the board-offer test.</summary>
    internal static partial class Dispatch
    {
        /// <summary>
        /// ADDENDUM §25 item 5: a hand of this second without a duty although a duty offer was open for it (an unheld offer whose
        /// board cell is feasible and worth more than idling, or without a cell one it appraises feasible); null: nobody, or the
        /// board doesn't decide the duties (2.22.9, D1: vanilla acts then). Read at a flooding loss.
        /// </summary>
        internal static Character Unsent()
        {
            if (!BoardDecides) { return null; }
            foreach (var pair in handOf)
            {
                if (duties.ContainsKey(pair.Key) || (boardUrgent && pair.Value.Medic)) { continue; }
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
            }
            return null;
        }

        /// <summary>The published duty offers (the live check compares each DamageDuty lease with them).</summary>
        internal static bool IsBoardOffer(WorkKey key) => offered.ContainsKey(key);
    }
}
