// contract 2.22.5 C0 (SPEC-2.22.5 §10.2); K2 bodies. Registered in Outcomes.Register ("收尾") and appended to the [CWP RESULT]
// line (C0, integrator). The line is RecoveryBook.RoundLine (the checklists, Board) plus Recovery's door part (the feature).
namespace CrewWorkPriorities
{
    /// <summary>The round report's recovery line and its RESULT fields (2.22.5 §10.2).</summary>
    internal static partial class Outcomes
    {
        /// <summary>"收尾：事故 N，完成 a、逾時放棄 b、進行中 c（最常卡：…）；重開門 r（玩家動過略過 p）" ("" none this round).</summary>
        internal static string RecoveryReport()
        {
            string line = RecoveryBook.RoundLine();
            return line.Length == 0 ? "" : line + Recovery.DoorsLine();
        }

        /// <summary>The ASCII fields of the [CWP RESULT] line (" recov_done=… recov_overdue=… recov_doors=…").</summary>
        internal static string RecoveryResultFields() =>
            $" recov_done={RecoveryBook.Completed} recov_overdue={RecoveryBook.Overdue} recov_doors={Recovery.DoorsRestored}";
    }
}
