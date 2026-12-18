// contract 2.22.6 C0 (SPEC-2.22.6 §3.5, §3.3 "Carry", §4.3). Owner after fan-out: K3 (the medic supply jobs as Support 40
// BoardJobs, Sub ErrandSource.Teamwork 19; the stretcher as the executor of the plan's Carry offer, which K1 publishes and K1's
// CarryBoardSpec acts through CarryAct; CarryEnded stays the end; the RosterSweep.Claim and the stretcher's Leases.Request stay
// only with <CareFixes rescueboard> off, tagged "// R23 legacy rescueboard"). Wiring (C0, integrator): Publish through
// App/BoardKinds.MedicalJobs. C0: publishes nothing, and CarryAct starts nothing (no board Carry spec is chosen at C0).
namespace CrewWorkPriorities
{
    /// <summary>Teamwork's medical jobs on the board and the stretcher's act for a board-granted Carry (2.22.6 §3.3, §3.5).</summary>
    internal static partial class Teamwork
    {
        /// <summary>Once a second from the board jobs' sources: Teamwork's medic supply jobs of this second. C0: none.</summary>
        internal static void Publish(double now)
        {
        }

        /// <summary>
        /// The act of a board-granted Carry lease (K1's CarryBoardSpec.Act): the stretcher in room mode or Surgery's bed
        /// transfer, by the plan's destination (null: nothing to start, the kind's own OnGrant runs). C0: null.
        /// </summary>
        internal static Actuation CarryAct(BoardLease lease) => null;
    }
}
