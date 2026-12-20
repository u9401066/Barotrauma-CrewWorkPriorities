// contract 2.21.1 (base commit). Owner after fan-out: Q2 lease core. <HandoverFixes> in priorities.xml (written by the base).
namespace CrewWorkPriorities
{
    /// <summary>&lt;HandoverFixes&gt;: the 2.21.3 fixes of the leases (how they end, absence, worth, the arrival watchdog, the backlog).</summary>
    internal static partial class Fixes
    {
        /// <summary>budgetwindow: the window of the absence budget, seconds.</summary>
        public static readonly Number BudgetWindow = AddNumber("HandoverFixes", "budgetwindow", 60f, 10f, 600f);
        /// <summary>budgetseconds: absent this many seconds within the window, the lease expires.</summary>
        public static readonly Number BudgetSeconds = AddNumber("HandoverFixes", "budgetseconds", 20f, 3f, 300f);
        /// <summary>watchfactor: how many times its first ETA a lease may travel.</summary>
        public static readonly Number WatchFactor = AddNumber("HandoverFixes", "watchfactor", 3f, 1.5f, 10f);
        /// <summary>watchslack: seconds added to the arrival limit.</summary>
        public static readonly Number WatchSlack = AddNumber("HandoverFixes", "watchslack", 10f, 0f, 120f);
        /// <summary>leftgap: seconds between two "[left]我先放著" lines at least.</summary>
        public static readonly Number LeftGap = AddNumber("HandoverFixes", "leftgap", 60f, 10f, 600f);
    }
}
