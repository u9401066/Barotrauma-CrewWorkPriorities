// contract 2.22.6 C0 (SPEC-2.22.6 §3.3, §4.3). Owner after fan-out: K1 (the appraisal: WhyNotTreat's rules as blocks with the
// plan's reason code, τ from CareStakes.TreatSeconds, the vanilla-treating credit; the three board specs' bodies). Frozen: the
// names and signatures, and the wiring in App/BoardKinds.cs, which defines each board spec after the kind's owner spec, so the
// board spec is asked first and holds only while its When does. C0: every board spec's When is false (never chosen), so the
// owner specs of 2.22.5 stand; K1 sets When to <CareFixes rescueboard> (Fixes.CareRescueBoard.On) and Solver = Board.
// Hot path (tools/hotpaths.txt): Appraise has no LINQ, no lambda, no allocation.
using Barotrauma;

namespace CrewWorkPriorities
{
    /// <summary>Treat, Carry and SeekCare on the board (2.22.6 §3.3, C3): their appraisal, free test and board-solved specs.</summary>
    internal static partial class Patients
    {
        /// <summary>The reason a C0 appraisal gives (no board spec is chosen at C0, so it is never asked).</summary>
        private const string NotWired = "救治上工作板還沒接上";

        /// <summary>
        /// A bot's appraisal of a Treat, Carry or SeekCare offer (§3.3): FailMemory, the roster's free test, the caregiver rule,
        /// the old "why not" rules as blocks with the plan's reason code, then τ and the board's risk. C0: blocked.
        /// </summary>
        internal static Appraisal Appraise(Character bot, WorkOffer offer) => Appraisal.Blocked(NotWired);

        /// <summary>The free test of a medical offer for the board (§3.3 step 2; the life floor keeps a tethered bot). C0: the roster's default.</summary>
        internal static FreeNeed NeedOf(WorkOffer offer) => FreeNeed.For(offer);

        /// <summary>Treat, board-solved (§3.3): defined after <see cref="TreatSpec"/>; K1 fills it. C0: never chosen.</summary>
        public static KindSpec TreatBoardSpec() => new KindSpec(WorkKind.Treat) { When = Never };

        /// <summary>Carry, board-solved (§3.3; the stretcher's executor is K3's Teamwork.CarryAct): K1 fills it. C0: never chosen.</summary>
        public static KindSpec CarryBoardSpec() => new KindSpec(WorkKind.Carry) { When = Never };

        /// <summary>SeekCare, board-solved and pinned to the wounded bot (§3.3): K1 fills it. C0: never chosen.</summary>
        public static KindSpec SeekCareBoardSpec() => new KindSpec(WorkKind.SeekCare) { When = Never };

        /// <summary>C0: a board spec's When that never holds.</summary>
        private static bool Never() => false;
    }
}
