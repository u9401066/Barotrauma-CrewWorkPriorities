// contract 2.22.2 C0 (SPEC-2.22.2-ADDENDUM §4.2), filled by K2. Pure. CWP102: no float literal here other than 0, 1, 0.5
// (the numbers are in Weights).
using System;

namespace CrewWorkPriorities
{
    /// <summary>The stake of an offer whose publisher states none (2.22.2 §4.2, APPROX A2), and the one rule consumers read stakes by.</summary>
    internal static class Stakes
    {
        /// <summary>§4.2's table with the game's weights (<see cref="Default(in WorkOffer, int, Weights)"/>).</summary>
        public static Stake Default(in WorkOffer o, int nAboard) => Default(o, nAboard, Weights.Default);

        /// <summary>
        /// §4.2's table: a Life offer with a clock is the Life layer (S = 1 person, q = LifeQ); a Ship offer with a clock is
        /// the Ship layer (S = everyone aboard × ShipDefaultShare, q = 1); anything else competes in the Rest layer with the
        /// offer's points. d is the kind's (<see cref="Weights.WorkOf"/>). A Life or Ship offer without a clock still carries
        /// its S and q: the Rest layer doesn't use them, but the risk cap of its class does (§4.4: what may be risked for it
        /// is a share of the lives it can save). Never explicit.
        /// </summary>
        public static Stake Default(in WorkOffer o, int nAboard, Weights w)
        {
            w ??= Weights.Default;
            float d = w.WorkOf(o.Key.Kind);
            // APPROX A2: the layer from the class and the clock, S and q from the table, d from the kind.
            if (o.Class == WorkClass.Life)
            {
                return new Stake(o.HasClock ? Layer.Life : Layer.Rest, 1f, w.LifeQ, d, points: o.Value, stated: false);
            }
            if (o.Class == WorkClass.Ship)
            {
                float lives = Math.Max(1, nAboard) * w.ShipDefaultShare;
                return new Stake(o.HasClock ? Layer.Ship : Layer.Rest, lives, 1f, d, points: o.Value, stated: false);
            }
            return new Stake(Layer.Rest, 0f, 0f, d, points: o.Value, stated: false);
        }

        /// <summary>The offer's stake: the publisher's when stated, else <see cref="Default(in WorkOffer, int)"/>.</summary>
        public static Stake Resolve(in WorkOffer o, int nAboard) => o.Stake.Explicit ? o.Stake : Default(o, nAboard);

        /// <summary>The offer's stake: the publisher's when stated, else <see cref="Default(in WorkOffer, int, Weights)"/>.</summary>
        public static Stake Resolve(in WorkOffer o, int nAboard, Weights w) => o.Stake.Explicit ? o.Stake : Default(o, nAboard, w);

        /// <summary>The same stake competing in the Rest layer (§4.3: no bot gains lives by doing it now); points as stated, else the offer's.</summary>
        public static Stake InRest(in Stake s) => new Stake(Layer.Rest, s.Lives, s.Q, s.WorkSeconds, s.Prevented, s.Points, s.Uses, s.Explicit);
    }
}
