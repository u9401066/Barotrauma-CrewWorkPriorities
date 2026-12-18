// contract 2.22.7 C0 (SPEC-2.22.7 §3.1, §4.1). Owner after fan-out: K1 (the stock ledger writes it through ShipLedger.Want;
// Recovery, Readiness, Harbor.Surplus and Board/Risk read it through ShipLedger.TryWant). Frozen: new fields are appended.
// Pure: BCL only, no game type, the time is a parameter.
namespace CrewWorkPriorities
{
    /// <summary>
    /// One stock's target in the ship's ledger (2.22.7 §3.1, design B1): how many are wanted in port, the reorder point at sea,
    /// the use rate and the lead time it rests on, and where the numbers come from. One writer (the stock ledger); every
    /// reader of a target (recovery, the departure checklist, the surplus margin, the welding fuel reserve) reads this.
    /// </summary>
    internal readonly struct StockWant
    {
        /// <summary>Which stock.</summary>
        public readonly StockId Id;
        /// <summary>The top-up target in port or before departure (StockMath.Want), in the kind's unit.</summary>
        public readonly float Want;
        /// <summary>The reorder point at sea (StockMath.ReorderPoint: rate × lead + base); below it a gap is a need.</summary>
        public readonly float ReorderPoint;
        /// <summary>Units used per hour at sea (the D8 history, else the row's default rate).</summary>
        public readonly float RatePerHour;
        /// <summary>Hours until the fastest listed remedy can deliver (0 in port).</summary>
        public readonly float LeadHours;
        /// <summary>Counts are Known; a rate from the defaults or the history is Estimated (I3).</summary>
        public readonly Basis Basis;
        /// <summary>Who set the target ("庫存帳"; the round line and self-check 物流 (d) read it).</summary>
        public readonly string Source;
        /// <summary>Game seconds it was written (a parameter: Domain never reads the clock).</summary>
        public readonly double At;

        /// <summary>Builds a target.</summary>
        public StockWant(StockId id, float want, float reorderPoint, float ratePerHour, float leadHours, Basis basis, string source, double at)
        {
            Id = id;
            Want = want;
            ReorderPoint = reorderPoint;
            RatePerHour = ratePerHour;
            LeadHours = leadHours;
            Basis = basis;
            Source = source ?? "";
            At = at;
        }
    }
}
