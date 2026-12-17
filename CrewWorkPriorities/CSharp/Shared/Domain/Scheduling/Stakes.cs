// contract 2.22.2 C0 (SPEC-2.22.2-ADDENDUM §4.2). Owner after fan-out: K2 (fills Default with the §4.2 table). Pure.
namespace CrewWorkPriorities
{
    /// <summary>The stake of an offer whose publisher states none (2.22.2 §4.2, APPROX A2), and the one rule consumers read stakes by.</summary>
    internal static class Stakes
    {
        /// <summary>
        /// C0 stub: every unstated offer is in the Rest layer with its Value as points and no work time. K2 replaces the body
        /// with the §4.2 table (Life and Ship with a clock, the rest in points). Nothing reads it before K2.
        /// </summary>
        public static Stake Default(in WorkOffer o, int nAboard) => new Stake(Layer.Rest, 0f, 0f, 0f, points: o.Value, stated: false);

        /// <summary>The offer's stake: the publisher's when stated, else <see cref="Default"/>.</summary>
        public static Stake Resolve(in WorkOffer o, int nAboard) => o.Stake.Explicit ? o.Stake : Default(o, nAboard);
    }
}
