// contract 2.22.0 (base commit). Owner after fan-out: P2 ledger. Pure: BCL only, no game type, the time is a parameter.
namespace CrewWorkPriorities
{
    /// <summary>
    /// One reading of a stock at one moment (2.22 design §3.1): how much there is, how much there could be, and how fast it
    /// changes (negative: it is running down). Immutable; a domain's Detect stage writes a new one every second.
    /// </summary>
    internal readonly struct StockLevel
    {
        /// <summary>Which stock.</summary>
        public readonly StockId Id;
        /// <summary>How much there is now (the unit is the kind's, see <see cref="StockKind"/>).</summary>
        public readonly float Amount;
        /// <summary>How much there could be (+infinity: no limit known).</summary>
        public readonly float Capacity;
        /// <summary>The net change per second (inflow minus outflow); negative while it runs down.</summary>
        public readonly float NetRate;
        /// <summary>Where the numbers come from (I3).</summary>
        public readonly Basis Basis;
        /// <summary>Game seconds of the reading (a parameter: Domain never reads the clock).</summary>
        public readonly double At;

        /// <summary>Builds a reading.</summary>
        public StockLevel(StockId id, float amount, float capacity, float netRate, Basis basis, double at)
        {
            Id = id;
            Amount = amount;
            Capacity = capacity;
            NetRate = netRate;
            Basis = basis;
            At = at;
        }

        /// <summary>Seconds until it is gone at the current net rate (+infinity: it isn't running down).</summary>
        public float Clock => StockMath.Clock(Amount, NetRate);
    }
}
