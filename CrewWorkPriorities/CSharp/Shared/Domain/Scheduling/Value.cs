// contract 2.22.2 C0 (SPEC-2.22.2-ADDENDUM §4.3). Owner after fan-out: K2 (writes the model; every term marked // APPROX:).
// Pure. CWP102 (tools/inspect/Analyzers.cs): no float literal here other than 0, 1, 0.5: the numbers are in Weights.
namespace CrewWorkPriorities
{
    /// <summary>The value of one cell of the board's matrix (2.22.2 §4.3): bot × offer, in lives or points by layer.</summary>
    internal static class Value
    {
        /// <summary>
        /// C0 stub: the cell of the base (the offer's points in the Rest layer, the appraisal's block kept). K2 writes the
        /// §4.3 model. Nothing calls it before K2.
        /// </summary>
        public static CellTerms Cell(in WorkOffer offer, in Stake stake, in Appraisal appraisal, Weights w, float personal, float stick) =>
            new CellTerms { Layer = Layer.Rest, Points = offer.Value, Personal = personal, Stick = stick, Total = offer.Value + personal, Block = appraisal.Block };
    }
}
