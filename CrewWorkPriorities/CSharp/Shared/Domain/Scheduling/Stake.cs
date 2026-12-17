// contract 2.22.2 C0 (SPEC-2.22.2-ADDENDUM §4.2). Owner after fan-out: K2 (board economics). K4 sets explicit stakes for the
// damage duties (Dispatch.Board.cs) and K1's Speech reads Layer; the shape of Layer, StockUse and Stake is frozen after C0
// (fields may be added at the end, none renamed). Pure: BCL and this mod's Domain types only, no game type, no clock.
using System;

namespace CrewWorkPriorities
{
    /// <summary>The layer an offer competes in (2.22.2 §4.1): solved in this order, each an exact solve of its own cells.</summary>
    internal enum Layer : byte
    {
        /// <summary>Someone's life (unit: expected lives).</summary>
        Life = 0,
        /// <summary>The ship (unit: expected lives; a loss counts everyone aboard).</summary>
        Ship = 1,
        /// <summary>Everything else (unit: points; lives converted at Weights.PointsPerLife inside this layer only).</summary>
        Rest = 2,
    }

    /// <summary>The scarce stock an offer uses up (2.22.2 §4.2, §4.4 C): at most two stocks, each with an amount in its ledger unit.</summary>
    internal readonly struct StockUse
    {
        /// <summary>The first stock (empty: none).</summary>
        public readonly StockId First;
        /// <summary>How much of the first stock, in its ledger unit.</summary>
        public readonly float FirstAmount;
        /// <summary>The second stock (empty: none).</summary>
        public readonly StockId Second;
        /// <summary>How much of the second stock, in its ledger unit.</summary>
        public readonly float SecondAmount;

        /// <summary>Uses <paramref name="amount"/> of <paramref name="stock"/> (and optionally a second stock).</summary>
        public StockUse(StockId stock, float amount, StockId second = default, float secondAmount = 0f)
        {
            First = stock;
            FirstAmount = Math.Max(0f, amount);
            Second = second;
            SecondAmount = Math.Max(0f, secondAmount);
        }

        /// <summary>No stock is used.</summary>
        public bool IsEmpty => First.IsEmpty && Second.IsEmpty;
    }

    /// <summary>
    /// What an offer is worth in the cost model (2.22.2 §4.2): the layer, the lives at stake and how likely the loss is, the
    /// work time at the site, a preventive job's saved lives, the Rest layer's points and the stock it uses. A publisher
    /// states it for a migrated kind (<see cref="Explicit"/>); for every other kind <see cref="Stakes.Default"/> derives
    /// one (APPROX A2). default(Stake) is "not stated": consumers read it through <see cref="Stakes.Resolve"/>.
    /// </summary>
    internal readonly struct Stake
    {
        /// <summary>The layer the offer competes in while its lives value is above Weights.LayerEpsilon.</summary>
        public readonly Layer Layer;
        /// <summary>S: lives the threat would take (Life: the patient(s); Ship: everyone aboard × the threat's share).</summary>
        public readonly float Lives;
        /// <summary>q: the chance the loss happens at the clock if nobody acts (0..1).</summary>
        public readonly float Q;
        /// <summary>d: seconds of work at the site.</summary>
        public readonly float WorkSeconds;
        /// <summary>Rest layer: expected lives a preventive job saves (a suit before a flood, stock).</summary>
        public readonly float Prevented;
        /// <summary>Rest layer points (NaN: the offer's Value).</summary>
        public readonly float Points;
        /// <summary>The scarce stock the work uses up.</summary>
        public readonly StockUse Uses;
        /// <summary>Stated by the publisher; false: not stated, or derived by <see cref="Stakes.Default"/> (APPROX).</summary>
        public readonly bool Explicit;

        /// <summary>A stake; <paramref name="stated"/> is true when the publisher states it (false only from <see cref="Stakes.Default"/>).</summary>
        public Stake(Layer layer, float lives, float q, float workSeconds, float prevented = 0f, float points = float.NaN, StockUse uses = default, bool stated = true)
        {
            Layer = layer;
            Lives = Math.Max(0f, lives);
            Q = Math.Clamp(q, 0f, 1f);
            WorkSeconds = Math.Max(0f, workSeconds);
            Prevented = Math.Max(0f, prevented);
            Points = points;
            Uses = uses;
            Explicit = stated;
        }

        /// <summary>The Rest layer points are the offer's Value (<see cref="Points"/> is NaN).</summary>
        public bool PointsFromOffer => float.IsNaN(Points);
    }
}
