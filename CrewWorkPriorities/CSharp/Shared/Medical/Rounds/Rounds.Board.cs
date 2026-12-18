// contract 2.22.6 C0 (SPEC-2.22.6 §3.5, §4.3). Owner after fan-out: K3 (the ward round as a Rest BoardJob, Sub
// ErrandSource.WardRound 26, 10 points, only in ShipMode.Calm (the old flags with <MachineFixes shipmode> off, P7); the medic
// rules as the appraisal; the RosterSweep.Claim stays only with <CareFixes rescueboard> off, tagged "// R23 legacy
// rescueboard"). Wiring (C0, integrator): BoardJobs.Sources via App/BoardKinds.MedicalJobs. C0: publishes nothing.
namespace CrewWorkPriorities
{
    /// <summary>The ward round on the board (2.22.6 §3.5, C6, P7).</summary>
    internal static partial class Rounds
    {
        /// <summary>Once a second from the board jobs' sources: the ward round job of this second. C0: none.</summary>
        internal static void Publish(double now)
        {
        }
    }
}
