// 2.22.9 (integrator, SPEC-2.22.9 §10.2; NOTES-K1 §2.2, NOTES-K2 §3, NOTES-K3 §2, NOTES-K4 §2): the round report's lines and
// [CWP RESULT] fields of "off means vanilla": 手術 (K2), 留船 (the WaterFromAboard budget, K1 + K3), 潛水裝 (K4) and the
// helm's no-grant count (K3); the board's 交給原版 part is on the 工作板經濟 line (WorkBoard.IsolatedSummary). gun_board and
// gun_none wait for the Gun/Watch flip (deferred to 2.22.10). Read only at the round's end: no per-tick cost.
using System.Globalization;

namespace CrewWorkPriorities
{
    /// <summary>The 2.22.9 round lines and RESULT fields.</summary>
    internal static partial class Outcomes
    {
        /// <summary>Registers the 2.22.9 round lines (each "" or null when its area had nothing this round).</summary>
        private static void RegisterOffVanilla()
        {
            Audit.Report("手術", SurgeryJobs.RoundLine);
            Audit.Report("留船", KeepAboardLine);
            Audit.Report("潛水裝", DivingGear.CarryHoldLine);
            Audit.Report("駕駛", HelmWatch.NoGrantSummary);
        }

        /// <summary>The 留船 line (§10.2): "留船：出水預算削掉 n 次（留 k 人）" ("" when the budget cut nothing).</summary>
        private static string KeepAboardLine()
        {
            int cut = WorkBoard.BudgetCutsOf(BudgetGroup.WaterFromAboard);
            return cut == 0 ? "" : $"留船：出水預算削掉 {cut} 次（留 {Escort.Settings.KeepAboard} 人）";
        }

        /// <summary>
        /// The 2.22.9 RESULT fields: " board_vanilla=n surgery_leases=n surgery_none=n keepaboard_cut=n helm_none=n retired_keys=n"
        /// and K4's " suit_held=n".
        /// </summary>
        private static string OffVanillaResultFields() =>
            string.Format(CultureInfo.InvariantCulture, " board_vanilla={0} surgery_leases={1} surgery_none={2} keepaboard_cut={3} helm_none={4} retired_keys={5}",
                WorkBoard.IsolatedCount, SurgeryJobs.RoundLeases, SurgeryJobs.RoundNone, WorkBoard.BudgetCutsOf(BudgetGroup.WaterFromAboard),
                HelmWatch.NoGrants, SectionReader.RetiredFoundCount) + DivingGear.CarryHoldFields();
    }
}
