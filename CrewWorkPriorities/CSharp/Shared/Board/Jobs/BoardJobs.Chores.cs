// contract 2.22.7 C0 (SPEC-2.22.7 §3.7, §10.2). Owner after fan-out: K2. The signature is frozen: App/Outcomes prints it as the
// round line 雜務. Until K2 fills it: "" (no line).
namespace CrewWorkPriorities
{
    /// <summary>2.22.7 (C0; K2): the wave-2 chores' round line.</summary>
    internal static partial class BoardJobs
    {
        /// <summary>
        /// The round line 雜務 (§10.2): the wave-2 chores published, granted, done and ended by cause this round, and the legacy
        /// adapter's runs (LegacyRuns); "" prints nothing. C0: "".
        /// </summary>
        internal static string ChoresRoundLine() => "";
    }
}
