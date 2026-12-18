// contract 2.22.6 C0 (SPEC-2.22.6 §3.5, §4.3, D-6.12). Owner after fan-out: K4 (the blood bank draw as a Rest BoardJob, Sub
// ErrandSource.BloodBank 4, Weights.BloodDrawPoints, only in ShipMode.Calm, never in a crisis; WhyNotDrawer and the donor rules
// as the appraisal; the RosterSweep.Claim only with <CareFixes rescueboard> off, tagged "// R23 legacy rescueboard").
// Wiring (C0, integrator): BoardJobs.Sources via App/BoardKinds.MedicalJobs. C0: publishes nothing.
namespace CrewWorkPriorities
{
    /// <summary>The blood bank's draws on the board (2.22.6 §3.5, C6).</summary>
    internal static partial class BloodBank
    {
        /// <summary>Once a second from the board jobs' sources: the draw jobs of this second. C0: none.</summary>
        internal static void Publish(double now)
        {
        }
    }
}
