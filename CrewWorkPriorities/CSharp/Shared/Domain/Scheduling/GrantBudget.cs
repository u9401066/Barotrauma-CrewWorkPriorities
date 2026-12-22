// target: CrewWorkPriorities/CSharp/Shared/Domain/Scheduling/GrantBudget.cs
// contract 2.22.9 C0 (SPEC-2.22.9 §3.10, §4.1): a grant budget, a group key and a cap on how many of one solve's grants share
// the group. Pure: BCL only, no game type, no clock. K1 makes the clearing house's post-pass read KindSpec.Budget; K3 declares
// WaterFromAboard on the water and reinforce offers. No group exists at C0, so nothing is trimmed (behaviour-equal).
// Approximation A-9.3: greedy in value order, not a constrained optimum (stable: the board's hold bonus keeps the incumbent).
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>The budget groups (stable numbers; 0 is no budget).</summary>
    internal static class BudgetGroup
    {
        /// <summary>No budget: the grant is never trimmed.</summary>
        public const int None = 0;
        /// <summary>2.22.9 (K3, §3.10): bots sent off the ship into the water (boarding water way, escort reinforcement); cap = aboard crew bots − &lt;Escort keepaboard&gt;.</summary>
        public const int WaterFromAboard = 1;
        /// <summary>2.23.1: a board-job source that runs only so many jobs at once (the sweep, the carry-back): this plus the source's number.</summary>
        public const int JobSource = 100;
    }

    /// <summary>One grant's budget: its group (<see cref="BudgetGroup"/>) and the most grants of that group one solve keeps.</summary>
    internal readonly struct GrantBudget
    {
        /// <summary>The group (<see cref="BudgetGroup.None"/>: no budget).</summary>
        public readonly int Group;
        /// <summary>The most grants of the group one solve keeps (0 or less: none of them).</summary>
        public readonly int Cap;
        /// <summary>
        /// 2.22.9 recheck 4 (r4b-2): the key's current holder is already away (it holds nobody back from the group): its keep and
        /// its live lease are not counted, only a grant of the key to another member is (a transfer that is a new departure).
        /// </summary>
        public readonly bool HolderAway;

        /// <summary>No budget.</summary>
        public static readonly GrantBudget NoBudget = new GrantBudget(BudgetGroup.None, int.MaxValue);

        /// <summary>Builds a budget.</summary>
        public GrantBudget(int group, int cap, bool holderAway = false)
        {
            Group = group;
            Cap = cap;
            HolderAway = holderAway;
        }

        /// <summary>
        /// The post-pass (§3.10): the indices of <paramref name="grants"/> to drop into <paramref name="drop"/> (cleared first,
        /// ascending). <paramref name="budgets"/> is parallel to the grants. A grant of a group is dropped when at least Cap
        /// other grants of the same group rank above it: a higher bid, or the same bid and a lower index. A drafted grant (a
        /// life or a running ship clock taken by the floor) ranks above every bid. No allocation (the caller keeps the list),
        /// O(n²) on the few grants of one solve; offers whose grant is dropped stay open for the next solve.
        /// </summary>
        public static void Trim(IReadOnlyList<PlanGrant> grants, IReadOnlyList<GrantBudget> budgets, List<int> drop)
        {
            drop.Clear();
            if (grants == null || budgets == null) { return; }
            int n = grants.Count < budgets.Count ? grants.Count : budgets.Count;
            for (int i = 0; i < n; i++)
            {
                var budget = budgets[i];
                if (budget.Group == BudgetGroup.None) { continue; }
                int above = 0;
                for (int j = 0; j < n; j++)
                {
                    if (j == i || budgets[j].Group != budget.Group) { continue; }
                    if (Above(grants[j], j, grants[i], i)) { above++; }
                }
                if (above >= budget.Cap) { drop.Add(i); }
            }
        }

        /// <summary>Grant <paramref name="a"/> (index <paramref name="ia"/>) ranks above <paramref name="b"/>: drafted first, then the higher bid, then the lower index.</summary>
        private static bool Above(in PlanGrant a, int ia, in PlanGrant b, int ib)
        {
            if (a.Drafted != b.Drafted) { return a.Drafted; }
            if (a.Bid != b.Bid) { return a.Bid > b.Bid; }
            return ia < ib;
        }
    }
}
