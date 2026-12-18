// contract 2.22.7 C0 (SPEC-2.22.7 §3.7, BoardJobs wave 2). Owner after fan-out: K2. The signature is frozen: App/BoardKinds.Logistics
// calls it once a second as a board-job source (its own try and perf slot). Until K2 fills it: nothing (the 2.22.6 path, a
// RosterSweep claim tagged "// R34 legacy jobswave2" by then, stays in force).
namespace CrewWorkPriorities
{
    /// <summary>2.22.7 (C0; K2): empties trips, refills and recycling as wave-2 board jobs.</summary>
    internal static partial class Empties
    {
        /// <summary>
        /// Once a second (BoardJobs.Sources, &lt;BoardFixes jobswave2&gt; and the feature's own switch): the empties trips, refills and recycling from the ledger's Refill and Recycle needs (ErrandSource.EmptiesTrip) as board jobs, at
        /// most Weights.MaxLivePerSource live. C0: nothing.
        /// </summary>
        internal static void Publish(double now) { }
    }
}
