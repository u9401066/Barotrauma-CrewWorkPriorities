// contract 2.22.6 C0 (SPEC-2.22.6 §3.7, §4.3, design B10, D4). Owner after fan-out: K4 (the normal craft job: Rest, Support
// 40, only when quiet; the crisis job: one item, one batch, Life layer, from CarePlan.LifeBlocks with CareStakes.Craft, blocked
// for a bot on a Life or Ship lease, a post or damage control, a player-touched or busy fabricator; Sub ErrandSource.Crafting 5;
// the old pick and the "船上有狀況" put-down only with <CareFixes craftincrisis> or <CareFixes rescueboard> off, tagged
// "// R23 legacy rescueboard"). Wiring (C0, integrator): BoardJobs.Sources via App/BoardKinds.MedicalJobs. C0: publishes
// nothing; the counters are 0 (CrisisWrong must stay 0).
namespace CrewWorkPriorities
{
    /// <summary>Medical crafting on the board (2.22.6 §3.7, C8): the normal job and the crisis craft of the one missing remedy.</summary>
    internal static partial class MedicalCrafting
    {
        /// <summary>Once a second from the board jobs' sources: the craft jobs of this second (normal and crisis). C0: none.</summary>
        internal static void Publish(double now)
        {
        }

        /// <summary>Crisis craft jobs granted this round (the round line's 做藥（危機中）k).</summary>
        internal static int CrisisCrafts { get; private set; }

        /// <summary>Crisis craft leases granted against §3.7's rules this round (self-check 醫藥 (d): must stay 0).</summary>
        internal static int CrisisWrong { get; private set; }
    }
}
