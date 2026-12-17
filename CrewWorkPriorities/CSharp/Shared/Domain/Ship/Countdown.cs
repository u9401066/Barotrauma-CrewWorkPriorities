// contract 2.22.0 (base commit). Owner after fan-out: P2 ledger. Pure: BCL only, no game type, the time is a parameter.
namespace CrewWorkPriorities
{
    /// <summary>
    /// One countdown in the ship's ledger (2.22 design §3.1): what runs out in how many seconds, how much that matters
    /// (the board's <see cref="WorkClass"/>), whether it is a hard deadline, and where the number comes from. Every Life or
    /// Ship countdown must have a holder or be declared uncovered and said (invariant I1).
    /// </summary>
    internal readonly struct Countdown
    {
        /// <summary>The stock that runs out.</summary>
        public readonly StockId Stock;
        /// <summary>Seconds until it runs out (+infinity: it doesn't).</summary>
        public readonly float Seconds;
        /// <summary>How much it matters (Life, Ship, Station, Support, Upkeep, Chore).</summary>
        public readonly WorkClass Class;
        /// <summary>Past the deadline nothing can be saved (a meltdown, the crush depth).</summary>
        public readonly bool Hard;
        /// <summary>Where the number comes from (I3: work only on Known or Estimated).</summary>
        public readonly Basis Basis;
        /// <summary>Entity id of the room it happens in (0: the whole ship or no room), for the walk to it.</summary>
        public readonly int Site;
        /// <summary>What it is, in Traditional Chinese ("反應堆機房 38 秒後致命水壓").</summary>
        public readonly string Label;
        /// <summary>The domain that wrote it (stamped by the host: <see cref="From"/>); the mechanism a monitor names.</summary>
        public readonly string Source;

        /// <summary>Builds a countdown (the source is stamped by the ledger's writer).</summary>
        public Countdown(StockId stock, float seconds, WorkClass cls, Basis basis, string label, int site = 0, bool hard = false, string source = null)
        {
            Stock = stock;
            Seconds = seconds;
            Class = cls;
            Hard = hard;
            Basis = basis;
            Site = site;
            Label = label ?? "";
            Source = source ?? "";
        }

        /// <summary>A clock is running (finite, not NaN).</summary>
        public bool Running => !float.IsInfinity(Seconds) && !float.IsNaN(Seconds);

        /// <summary>The crew may act on it and a player may hear of it (not <see cref="Basis.Truth"/>).</summary>
        public bool Known => Basis != Basis.Truth;

        /// <summary>The same countdown, written by <paramref name="source"/>.</summary>
        public Countdown From(string source) => new Countdown(Stock, Seconds, Class, Basis, Label, Site, Hard, source);
    }

    /// <summary>
    /// A countdown nobody can carry, declared by the domain that saw it (invariant I1: "沒人能" must be said, with the
    /// reason). The ledger keeps this second's declarations; the I1 monitor accepts one only when its line was said.
    /// </summary>
    internal readonly struct Uncovered
    {
        /// <summary>The countdown nobody can carry.</summary>
        public readonly Countdown Countdown;
        /// <summary>Why not, in Traditional Chinese ("沒有人有潛水衣").</summary>
        public readonly string Why;

        /// <summary>Builds a declaration.</summary>
        public Uncovered(Countdown countdown, string why)
        {
            Countdown = countdown;
            Why = why ?? "";
        }
    }
}
