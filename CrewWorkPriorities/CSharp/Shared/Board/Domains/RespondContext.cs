// contract 2.22.0 (base commit). Owner after fan-out: P1 matrix. Frozen: P2's ledger writers take DetectContext, P4's stage
// hooks take RespondContext, ReportContext and RecoverContext. A context is a ref struct: a stage can't keep it.
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>
    /// What a Respond stage gets (2.22 design §3.2): only the countdowns the crew knows (I3: no Truth), and the two ways
    /// to answer one: raise a need, or declare that nobody can carry it, with the reason (I1).
    /// </summary>
    internal readonly ref struct RespondContext
    {
        /// <summary>Game seconds now.</summary>
        public readonly double Now;
        /// <summary>The domain answering (stamped on what it raises).</summary>
        public readonly string Domain;

        /// <summary>Built by the host only.</summary>
        internal RespondContext(double now, string domain)
        {
            Now = now;
            Domain = domain;
        }

        /// <summary>This second's countdowns the crew knows (Known or Estimated).</summary>
        public IReadOnlyList<Countdown> Known => ShipLedger.Known;

        /// <summary>Raises a need for this second (the same key every second).</summary>
        public void Need(in Need need) => ShipLedger.Need(need.From(Domain));

        /// <summary>Declares that nobody can carry <paramref name="countdown"/>, and why; the domain must also say it (Speech), or I1 still counts it.</summary>
        public void CannotCover(in Countdown countdown, string why) => ShipLedger.CannotCover(countdown.From(Domain), why);
    }

    /// <summary>What a Detect stage gets: last second's picture, and the two writers of this second's (stocks, countdowns).</summary>
    internal readonly ref struct DetectContext
    {
        /// <summary>Game seconds now.</summary>
        public readonly double Now;
        /// <summary>The domain writing (stamped on its countdowns).</summary>
        public readonly string Domain;

        /// <summary>Built by the host only.</summary>
        internal DetectContext(double now, string domain)
        {
            Now = now;
            Domain = domain;
        }

        /// <summary>Last second's countdowns (all of them, Truth included: a forecast may compare).</summary>
        public IReadOnlyList<Countdown> Before => ShipLedger.Countdowns;

        /// <summary>Writes a stock reading.</summary>
        public void Stock(in StockLevel level) => ShipLedger.Stock(level);

        /// <summary>2.22.7 (C0, SPEC-2.22.7 §3.1): writes a stock target (the stock ledger's, K1).</summary>
        public void Want(in StockWant want) => ShipLedger.Want(want);

        /// <summary>Writes a countdown (stamped with the domain).</summary>
        public void Clock(in Countdown countdown) => ShipLedger.Clock(countdown.From(Domain));
    }

    /// <summary>What a Prepare stage gets: this second's known stocks and countdowns, and needs that are still in time.</summary>
    internal readonly ref struct PrepareContext
    {
        /// <summary>Game seconds now.</summary>
        public readonly double Now;
        /// <summary>The domain answering.</summary>
        public readonly string Domain;

        /// <summary>Built by the host only.</summary>
        internal PrepareContext(double now, string domain)
        {
            Now = now;
            Domain = domain;
        }

        /// <summary>This second's stocks.</summary>
        public IReadOnlyList<StockLevel> Stocks => ShipLedger.Stocks;

        /// <summary>Raises a need for this second.</summary>
        public void Need(in Need need) => ShipLedger.Need(need.From(Domain));
    }

    /// <summary>What a Recover stage gets: this second's known countdowns (is the event over?) and needs to get back to readiness.</summary>
    internal readonly ref struct RecoverContext
    {
        /// <summary>Game seconds now.</summary>
        public readonly double Now;
        /// <summary>The domain answering.</summary>
        public readonly string Domain;

        /// <summary>Built by the host only.</summary>
        internal RecoverContext(double now, string domain)
        {
            Now = now;
            Domain = domain;
        }

        /// <summary>This second's countdowns the crew knows.</summary>
        public IReadOnlyList<Countdown> Known => ShipLedger.Known;

        /// <summary>Raises a need for this second.</summary>
        public void Need(in Need need) => ShipLedger.Need(need.From(Domain));
    }

    /// <summary>
    /// What a Report stage gets: this second's known countdowns, needs and declarations. It speaks only through Speech and
    /// the sub alert (the domain calls them; the host never names a feature), and a player hears only Known facts (I3).
    /// </summary>
    internal readonly ref struct ReportContext
    {
        /// <summary>Game seconds now.</summary>
        public readonly double Now;
        /// <summary>The domain answering.</summary>
        public readonly string Domain;

        /// <summary>Built by the host only.</summary>
        internal ReportContext(double now, string domain)
        {
            Now = now;
            Domain = domain;
        }

        /// <summary>This second's countdowns the crew knows.</summary>
        public IReadOnlyList<Countdown> Known => ShipLedger.Known;

        /// <summary>This second's needs.</summary>
        public IReadOnlyList<Need> Needs => ShipLedger.Needs;

        /// <summary>This second's "nobody can" declarations.</summary>
        public IReadOnlyList<Uncovered> Uncovered => ShipLedger.Uncovered;
    }
}
