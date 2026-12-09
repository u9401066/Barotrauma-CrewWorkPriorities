using System;

namespace CrewWorkPriorities
{
    /// <summary>What a fire's proxy clock runs out on first (2.21.1, the fire's clock).</summary>
    internal enum FireReach
    {
        /// <summary>Nothing within reach in its room: the clock is the longest one (fireclockmax).</summary>
        Nothing,
        /// <summary>An open doorway it spreads through (vanilla spreads a fire whose flames overlap an open gap).</summary>
        Doorway,
        /// <summary>An item that explodes in a fire (an oxygen tank, welding fuel, explosives).</summary>
        Explosive,
        /// <summary>A critical device that burns (its OnFire effects).</summary>
        Device,
        /// <summary>Someone in the room (the flames' damage range).</summary>
        Person,
    }

    /// <summary>
    /// The fire's proxy clock (2.21.1, fp-clocks.md 5.3): the fire team's offer carries how soon the fire reaches something
    /// that matters, instead of a made-up 60 s. Vanilla's flame grows 10 × g px/s at each side (FireSource.Update: width +20 g,
    /// left edge −10 g, g = FireSafety.Growth of the room's oxygen), so a target <c>d</c> px beyond the fire's edge is
    /// reached in <c>d / (10 g)</c> s. The earliest target sets the clock, kept within [<see cref="Least"/>, the setting's
    /// maximum]: always finite, so the offer stays Ship with a clock (an emergency, as the fake clock made it). Pure.
    /// </summary>
    internal static class FireClock
    {
        /// <summary>The shortest clock (s): a fire already touching something still leaves the team a moment's lead.</summary>
        public const float Least = 10f;

        /// <summary>Vanilla's flame growth per second at each side, at full oxygen (FireSource.Update).</summary>
        public const float SideGrowth = 10f;

        /// <summary>The gap (px) between the fire's span and a target's span; 0 when they overlap.</summary>
        public static float Apart(float fireLeft, float fireRight, float left, float right) => Math.Max(0f, Math.Max(left - fireRight, fireLeft - right));

        /// <summary>Seconds for the fire's edge to grow over <paramref name="distance"/> px at growth <paramref name="growth"/>; infinite when it isn't growing.</summary>
        public static float Seconds(float distance, float growth) =>
            growth <= 0f || float.IsNaN(growth) ? float.PositiveInfinity : Math.Max(0f, distance) / (SideGrowth * growth);

        /// <summary>The clock the offer carries: <paramref name="seconds"/> within [<see cref="Least"/>, <paramref name="max"/>] (infinite or NaN: the maximum).</summary>
        public static float Clamp(float seconds, float max)
        {
            float top = Math.Max(Least, max);
            if (float.IsNaN(seconds) || seconds > top) { return top; }
            return Math.Max(Least, seconds);
        }

        /// <summary>What it reaches, in a few Traditional Chinese words for the log ("延燒到", "燒到").</summary>
        public static string Verb(FireReach reach) => reach switch
        {
            FireReach.Doorway => "延燒到",
            FireReach.Explosive => "燒到會爆的",
            FireReach.Device => "燒到關鍵裝置",
            FireReach.Person => "燒到人",
            _ => "附近沒有要緊的東西",
        };
    }
}
