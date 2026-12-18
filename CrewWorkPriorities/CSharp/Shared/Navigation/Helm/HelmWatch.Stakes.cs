// 2.22.4 (K4, SPEC-2.22.4 §3.7, <BoardFixes poststakes>): in Combat ship mode the helm protects the ship: its offer states a
// Ship-layer stake (nAboard × Weights.PostShareHelm, q = LifeQ, d of the kind) and a clock (a player's air in the water when
// shorter, else Gunnery.PostClockSeconds). It replaces the "keep station for the party" Rest stake while in Combat. Off, or
// not in Combat: the 2.22.3 offer. Inert while ShipMode is not live (<MachineFixes shipmode>, K2).
using System;

namespace CrewWorkPriorities
{
    /// <summary>The helm's stake in Combat (2.22.4 §3.7).</summary>
    internal static partial class HelmWatch
    {
        /// <summary>The helm offer's clock: <paramref name="clock"/> (2.22.3) unless post stakes decide; then the shorter of it and the post clock.</summary>
        private static float HelmClock(float clock) =>
            !Gunnery.PostStakesOn ? clock : float.IsNaN(clock) || float.IsInfinity(clock) ? Gunnery.PostClockSeconds : Math.Min(clock, Gunnery.PostClockSeconds);

        /// <summary>The helm offer's stake: the Ship stake while post stakes decide, else <paramref name="normal"/> (2.22.3: the party's Rest stake or none).</summary>
        private static Stake? HelmStake(Stake? normal)
        {
            if (!Gunnery.PostStakesOn) { return normal; }
            var w = Weights.Default;
            return new Stake(Layer.Ship, Math.Max(1, HazardMap.Aboard()) * w.PostShareHelm, w.LifeQ, w.WorkOf(WorkKind.Helm));
        }
    }
}
