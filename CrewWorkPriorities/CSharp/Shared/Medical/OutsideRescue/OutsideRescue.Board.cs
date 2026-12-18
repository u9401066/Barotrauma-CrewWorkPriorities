// contract 2.22.6 C0 (SPEC-2.22.6 §3.6, §4.3, design A7). Owner after fan-out: K3 (the Life BoardJob, Sub ErrandSource.
// OutsideRescue 24, with the run machine RescueRunMachine from the catalog's factory (CWP103), the Waiting cover through
// Boarding.Water.Covers, the Retry exit choice by HazardMap.AppraiseOutside, the GaveUp line; new part OutsideRescue.Run.cs).
// Wiring (C0, integrator): BoardJobs.Sources via App/BoardKinds.MedicalJobs, after the recovery jobs; it checks its own switch
// (<CareFixes rescueboard>, <CareFixes outsideretry>). C0: publishes nothing; the counters are 0 (Silent must stay 0).
namespace CrewWorkPriorities
{
    /// <summary>The outside rescue on the board (2.22.6 §3.6, C7): its job, its run machine and the round's counts.</summary>
    internal static partial class OutsideRescue
    {
        /// <summary>Once a second from the board jobs' sources: the outside rescue jobs of this second. C0: none.</summary>
        internal static void Publish(double now)
        {
        }

        /// <summary>Retries (another exit, or an approach from outside) this round (the round line's r).</summary>
        internal static int Retries { get; private set; }

        /// <summary>Runs given up this round, each with a line and a reason (the round line's g).</summary>
        internal static int GaveUp { get; private set; }

        /// <summary>Runs that ended without a line or a reason this round (self-check 出艙救援 (a): must stay 0).</summary>
        internal static int Silent { get; private set; }
    }
}
