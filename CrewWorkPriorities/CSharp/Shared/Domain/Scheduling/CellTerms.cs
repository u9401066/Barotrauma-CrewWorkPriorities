// contract 2.22.2 C0 (SPEC-2.22.2-ADDENDUM §4.3). Owner after fan-out: K2 (Value.Cell fills it; why, dead letters and the
// recorder read it). Frozen after C0 (fields may be added at the end). Pure: BCL and Domain types only.
namespace CrewWorkPriorities
{
    /// <summary>
    /// The record behind one cell of the board's matrix (2.22.2 §4.3): the layer, the gain now against later and each
    /// subtracted term, in lives (Life, Ship) or points (Rest). <see cref="Total"/> is what the clearing house solves;
    /// <see cref="Block"/> non-null makes the cell infeasible.
    /// </summary>
    internal struct CellTerms
    {
        /// <summary>The layer the cell competes in.</summary>
        public Layer Layer;
        /// <summary>S·q·(P now − P later), in lives.</summary>
        public float Gain;
        /// <summary>P_t(τ): the chance the work succeeds if the effect starts now.</summary>
        public float PNow;
        /// <summary>P_t(τ + H): the same if it starts a layer's H later.</summary>
        public float PLater;
        /// <summary>R: the bot's own risk.</summary>
        public float Risk;
        /// <summary>R by term.</summary>
        public RiskParts Parts;
        /// <summary>O: the absence.</summary>
        public float Opp;
        /// <summary>C: the stock.</summary>
        public float Res;
        /// <summary>The time term (κ·τ).</summary>
        public float Time;
        /// <summary>The holder's stick (multiplies |cell|).</summary>
        public float Stick;
        /// <summary>The mind's personal term (Rest layer only).</summary>
        public float Personal;
        /// <summary>The Rest layer's points.</summary>
        public float Points;
        /// <summary>The cell's value.</summary>
        public float Total;
        /// <summary>Why the cell is infeasible (null: feasible).</summary>
        public string Block;
    }
}
