// contract 2.22.6 C0 (SPEC-2.22.6 §3.5, §4.3). Owner after fan-out: K3 (BuddyAid as a BoardJob, Sub ErrandSource.BuddyAid 25:
// Life when the target's air clock is finite, else Support 40; PickHelper's rules as the appraisal; the RosterSweep.Claim stays
// only with <CareFixes rescueboard> off, tagged "// R23 legacy rescueboard"). Wiring (C0, integrator): BoardJobs.Sources via
// App/BoardKinds.MedicalJobs. C0: publishes nothing.
namespace CrewWorkPriorities
{
    /// <summary>Buddy aid on the board (2.22.6 §3.5, C6).</summary>
    internal static partial class BuddyAid
    {
        /// <summary>Once a second from the board jobs' sources: the buddy aid jobs of this second. C0: none.</summary>
        internal static void Publish(double now)
        {
        }
    }
}
