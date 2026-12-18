// contract 2.22.6 C0 (SPEC-2.22.6 §3.5, §4.3). Owner after fan-out: K4 (blood typing as a Rest BoardJob, Sub
// ErrandSource.BloodTyping 6, 10 points, only in ShipMode.Calm; BloodTypes.Testing's rules as the appraisal; executed by
// AIObjectiveDrawBlood in test mode (P3); the RosterSweep.Claim only with <CareFixes rescueboard> off, tagged "// R23 legacy
// rescueboard"). Wiring (C0, integrator): BoardJobs.Sources via App/BoardKinds.MedicalJobs. C0: publishes nothing.
namespace CrewWorkPriorities
{
    /// <summary>Blood typing on the board (2.22.6 §3.5, C6).</summary>
    internal static partial class BloodTypes
    {
        /// <summary>Once a second from the board jobs' sources: the typing jobs of this second. C0: none.</summary>
        internal static void Publish(double now)
        {
        }
    }
}
