// contract 2.21.1 (base commit). Owner after fan-out: Q2 lease core. <HandoverFixes> in priorities.xml (written by the base).
namespace CrewWorkPriorities
{
    /// <summary>&lt;HandoverFixes&gt;: the 2.21.1 fixes of the leases (how they end, absence, worth, the arrival watchdog, the backlog).</summary>
    internal static partial class Fixes
    {
        /// <summary>endcause (4c): a lease ends with its cause (BoardLease.EndCause); owners penalise only a holder who didn't come or got stuck (vanilla's own 0, a target given up, is stuck, not the rules). Off: Unknown, penalised as in 2.21.0.</summary>
        public static readonly Switch LeaseCauses = Add("HandoverFixes", "endcause", true, "結束原因");
        /// <summary>budget (4d): absence accumulates within a window instead of starting over on every resume; a flickering holder whose absence is its own (stuck, no-show) hands the lease over; an absence that isn't its fault (an order, a reflex, more urgent work, the rules) isn't counted and keeps the lease.</summary>
        public static readonly Switch Budget = Add("HandoverFixes", "budget", true, "缺席預算");
        /// <summary>budgetwindow: the window of the absence budget, seconds.</summary>
        public static readonly Number BudgetWindow = AddNumber("HandoverFixes", "budgetwindow", 60f, 10f, 600f);
        /// <summary>budgetseconds: absent this many seconds within the window, the lease expires.</summary>
        public static readonly Number BudgetSeconds = AddNumber("HandoverFixes", "budgetseconds", 20f, 3f, 300f);
        /// <summary>worthagain (5b): a held lease's worth is computed again whenever its owner asks again (the clock moved).</summary>
        public static readonly Switch WorthAgain = Add("HandoverFixes", "worthagain", true, "重算價值");
        /// <summary>watchdog (4f/WP9 live): a lease travelling longer than watchfactor × its first ETA + watchslack without getting closer is stalled and handed over; fetching gear for the work, its own need (a suit, its care), a shared loop at work on another target or other work vanilla ranked higher restarts the clock (a loop on the lease's own target is measured), and a holder nobody could replace keeps it (shadow line). Off: measured and logged only (shadow).</summary>
        public static readonly Switch Watchdog = Add("HandoverFixes", "watchdog", true, "到達看門狗");
        /// <summary>watchfactor: how many times its first ETA a lease may travel.</summary>
        public static readonly Number WatchFactor = AddNumber("HandoverFixes", "watchfactor", 3f, 1.5f, 10f);
        /// <summary>watchslack: seconds added to the arrival limit.</summary>
        public static readonly Number WatchSlack = AddNumber("HandoverFixes", "watchslack", 10f, 0f, 120f);
        /// <summary>selected (WP9): the leased objective's vanilla Selected/Deselected events update the lease's presence; a lease whose presence is only its objective ends when vanilla completes or abandons it (not after its park and expiry).</summary>
        public static readonly Switch Selected = Add("HandoverFixes", "selected", true, "原版選中算在場");
        /// <summary>backlogall (4e): the backlog report and its radio line also with more than &lt;Board smallcrew&gt; bots (the sequencer still only up to it).</summary>
        public static readonly Switch BacklogAll = Add("HandoverFixes", "backlogall", true, "大船也回報人手");
        /// <summary>backlogspeaker (2a'): the backlog line is said by a free, unordered bot aboard the main sub; a late task by the bot the schedule has for it; "[left]我先放著" only when new critical work appears.</summary>
        public static readonly Switch BacklogSpeaker = Add("HandoverFixes", "backlogspeaker", true, "人手不足由有空的人說");
        /// <summary>leftgap: seconds between two "[left]我先放著" lines at least.</summary>
        public static readonly Number LeftGap = AddNumber("HandoverFixes", "leftgap", 60f, 10f, 600f);
        /// <summary>claimspecs (4a): FireTeam and DamageDuty get a spec like Treat's (SharedObjective, no park cap): a parked claim no longer holds every fire and breach at 20.</summary>
        public static readonly Switch ClaimSpecs = Add("HandoverFixes", "claimspecs", true, "滅火隊／損管不壓整個迴圈");
    }
}
