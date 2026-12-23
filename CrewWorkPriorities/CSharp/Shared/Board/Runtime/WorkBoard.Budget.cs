// 2.22.9 (K1, SPEC-2.22.9 §3.10, D-9.11): the clearing house's grant budget post-pass made live. After the solve, the grants
// whose kind's spec declares a budget group (KindSpec.Budget) are trimmed by GrantBudget.Trim: the live leases of the group
// that this plan did not grant again count first, then drafted grants, then by bid. A dropped grant is not made; its offer
// stays open for the next solve. Board names no feature: groups are numbers (BudgetGroup), their words are the feature's.
// Approximation A-9.3: greedy in value order, not a constrained optimum (stable: the hold bonus keeps the incumbent).
using Barotrauma;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>The grant budget post-pass (2.22.9 K1, §3.10): budget groups trimmed after the clearing, the cut counters and the self-check.</summary>
    internal static partial class WorkBoard
    {
        /// <summary>The plan's grants and the live leases of a budget group the plan left out (reused; no allocation per solve).</summary>
        private static List<PlanGrant> budgetGrants => Mine.budgetGrants;
        /// <summary>Each entry's budget, parallel to <see cref="budgetGrants"/> (reused).</summary>
        private static List<GrantBudget> budgetCaps => Mine.budgetCaps;
        /// <summary>The indices GrantBudget.Trim dropped this solve, ascending (reused).</summary>
        private static List<int> budgetDrop => Mine.budgetDrop;
        /// <summary>Grants dropped by the budget this round, per group (index = group number; grown on first use).</summary>
        private static ref int[] budgetCuts => ref Mine.budgetCuts;
        /// <summary>The group a grant was dropped in, for this solve's grants (index = the plan's grant index; -1: kept).</summary>
        private static List<int> droppedGroup => Mine.droppedGroup;
        /// <summary>The keys whose grant a budget dropped this solve, with the group (the dead letter's reason).</summary>
        private static Dictionary<WorkKey, int> droppedKeys => Mine.droppedKeys;

        /// <summary>
        /// 2.22.9 recheck 5 (r5a-1), set by App/Wiring (HomeScope.IsAtHome): the bot is aboard its home ship. A budgeted grant
        /// to a bot already out takes nobody from aboard, so it is not counted (null: every grantee counts).
        /// </summary>
        internal static Func<Character, bool> AtHome;

        /// <summary>Grants dropped by a budget this round, all groups.</summary>
        internal static int BudgetCuts { get => Mine.BudgetCuts; private set => Mine.BudgetCuts = value; }
        /// <summary>
        /// Solves this round that ended with a group over its cap while a new grant of it was kept (the post-pass's own
        /// post-condition; must stay 0: self-check 留船 (a)).
        /// </summary>
        internal static int BudgetOver { get => Mine.BudgetOver; private set => Mine.BudgetOver = value; }
        /// <summary>The first such solve's words (for the self-check line), or null.</summary>
        private static ref string budgetOverWhy => ref Mine.budgetOverWhy;

        /// <summary>Grants dropped by the budget of <paramref name="group"/> this round (the feature's round line names the group).</summary>
        internal static int BudgetCutsOf(int group) => group > 0 && group < budgetCuts.Length ? budgetCuts[group] : 0;

        /// <summary>
        /// After the clearing: marks the plan's grants a budget drops (<see cref="BudgetDropped"/>). Fast path without a
        /// budgeted grant: one spec lookup per grant, nothing else. Journals each cut.
        /// </summary>
        private static void BudgetPass(ClearingPlan plan)
        {
            droppedGroup.Clear();
            droppedKeys.Clear();
            budgetGrants.Clear();
            budgetCaps.Clear();
            bool any = false;
            for (int i = 0; i < plan.Grants.Count; i++)
            {
                var g = plan.Grants[i];
                var budget = BudgetOf(g.Key);
                droppedGroup.Add(-1);
                // A grant to the key's own holder (a keep) ranks with the incumbents: dropping it would release nothing.
                bool keep = budget.Group != BudgetGroup.None && HoldsNow(g.MemberId, g.Key);
                // Recheck 4 (r4b-2): a keep by a holder already away takes nobody from the group: not counted.
                if (keep && budget.HolderAway) { (budget, keep) = (GrantBudget.NoBudget, false); }
                // Recheck 5 (r5a-1): nor does a grant to a bot already out (a hand-over between two bots outside, or an
                // unheld place to one outside): only a grantee still aboard leaves the ship.
                if (!keep && budget.Group != BudgetGroup.None && AtHome != null && Member(g.MemberId) is Character grantee && !AtHome(grantee))
                {
                    budget = GrantBudget.NoBudget;
                }
                any |= budget.Group != BudgetGroup.None;
                budgetGrants.Add(keep ? Incumbent(g) : g);
                budgetCaps.Add(budget);
            }
            if (!any) { return; }
            int planned = budgetGrants.Count;
            // The group's live leases this plan did not grant again still hold their bots out (they rank above every grant).
            var table = Leases.Table;
            for (int i = 0; i < table.Count; i++)
            {
                var lease = table[i];
                if (lease?.Bot == null) { continue; }
                var budget = BudgetOf(lease.Key);
                if (budget.Group == BudgetGroup.None || budget.HolderAway || InPlan(plan, lease)) { continue; }
                budgetGrants.Add(new PlanGrant(lease.Bot.ID, lease.Key, 0, float.PositiveInfinity, true, 0, ""));
                budgetCaps.Add(budget);
            }
            GrantBudget.Trim(budgetGrants, budgetCaps, budgetDrop);
            for (int d = 0; d < budgetDrop.Count; d++)
            {
                int i = budgetDrop[d];
                // An incumbent (a live lease, or a keep) is never taken back by the budget: only new grants are cut.
                if (i >= planned || budgetGrants[i].Drafted && float.IsPositiveInfinity(budgetGrants[i].Bid)) { continue; }
                int group = budgetCaps[i].Group;
                droppedGroup[i] = group;
                if (group >= budgetCuts.Length) { System.Array.Resize(ref budgetCuts, group + 1); }
                budgetCuts[group]++;
                BudgetCuts++;
                var g = plan.Grants[i];
                droppedKeys[g.Key] = group;
                Journal.Verbose(Journal.Board, $"預算第 {group} 組（上限 {budgetCaps[i].Cap}）削掉：{Journal.NameOf(g.MemberId)} → {g.Key}，留給更要緊的同組工作，下次求解再看");
            }
            CheckBudget(planned);
        }

        /// <summary>The plan's grant <paramref name="index"/> was dropped by its budget this solve (it is not made).</summary>
        private static bool BudgetDropped(int index) => index < droppedGroup.Count && droppedGroup[index] > 0;

        /// <summary>The dead letter's reason when a budget dropped the key's grant this solve, else null.</summary>
        private static string BudgetReason(WorkKey key) =>
            droppedKeys.TryGetValue(key, out int group) ? $"同組預算已滿（第 {group} 組），留給更要緊的同組工作" : null;

        /// <summary>The budget a grant of <paramref name="key"/> counts against (its kind's spec; none when it declares none).</summary>
        private static GrantBudget BudgetOf(WorkKey key)
        {
            var budget = Executor.Spec(key.Kind).Budget;
            return budget == null ? GrantBudget.NoBudget : budget(key);
        }

        /// <summary>The grant as an incumbent's entry: drafted with an infinite bid, so it ranks above every new grant.</summary>
        private static PlanGrant Incumbent(in PlanGrant g) => new PlanGrant(g.MemberId, g.Key, g.Slot, float.PositiveInfinity, true, g.RunnerUp, g.Reason);

        /// <summary>The member <paramref name="id"/> holds a live lease on <paramref name="key"/> now.</summary>
        private static bool HoldsNow(int id, WorkKey key)
        {
            var table = Leases.Table;
            for (int i = 0; i < table.Count; i++)
            {
                var lease = table[i];
                if (lease?.Bot != null && lease.Bot.ID == id && lease.Key.Equals(key)) { return true; }
            }
            return false;
        }

        /// <summary>The plan grants <paramref name="lease"/>'s key to its holder again.</summary>
        private static bool InPlan(ClearingPlan plan, BoardLease lease)
        {
            for (int i = 0; i < plan.Grants.Count; i++)
            {
                var g = plan.Grants[i];
                if (g.MemberId == lease.Bot.ID && g.Key.Equals(lease.Key)) { return true; }
            }
            return false;
        }

        /// <summary>
        /// The post-pass's post-condition: in each group, the kept entries (incumbents and kept new grants) are at most the
        /// group's largest cap, unless every kept one is an incumbent (the board never takes a bot back for a budget).
        /// </summary>
        private static void CheckBudget(int planned)
        {
            for (int i = 0; i < planned; i++)
            {
                int group = budgetCaps[i].Group;
                if (group == BudgetGroup.None || droppedGroup[i] > 0 || budgetGrants[i].Drafted && float.IsPositiveInfinity(budgetGrants[i].Bid)) { continue; }
                int kept = 0, cap = 0;
                for (int j = 0; j < budgetGrants.Count; j++)
                {
                    if (budgetCaps[j].Group != group || j < planned && droppedGroup[j] > 0) { continue; }
                    kept++;
                    if (budgetCaps[j].Cap > cap) { cap = budgetCaps[j].Cap; }
                }
                if (kept <= cap) { continue; }
                BudgetOver++;
                budgetOverWhy ??= $"第 {group} 組留下 {kept} 個、上限 {cap}，其中有新的授予 {budgetGrants[i].Key}";
                return;
            }
        }

        /// <summary>Self-check 留船 (a): null when every solve kept each budget group within its cap; else the failure line.</summary>
        internal static string BudgetCheck() =>
            BudgetOver == 0 ? null : $"[CWP 工作板] 預算：{BudgetOver} 次求解超過上限（{budgetOverWhy}）";

        /// <summary>Round start: the budget's counters and reused lists.</summary>
        private static void ResetBudget()
        {
            budgetGrants.Clear();
            budgetCaps.Clear();
            budgetDrop.Clear();
            droppedGroup.Clear();
            droppedKeys.Clear();
            System.Array.Clear(budgetCuts, 0, budgetCuts.Length);
            BudgetCuts = 0;
            BudgetOver = 0;
            budgetOverWhy = null;
        }
    }
}
