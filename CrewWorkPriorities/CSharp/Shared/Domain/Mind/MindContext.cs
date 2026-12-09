// 2.21.0 minds (WP7). Pure: BCL only, no game type, no clock.

namespace CrewWorkPriorities
{
    /// <summary>
    /// What a mind's rules need to know about one task beyond the offer, the trait and the state, as the application read it
    /// from the round (known hostiles, crewmates, the feed): plain values, so the rules stay pure and a round replays.
    /// </summary>
    internal readonly struct MindContext
    {
        /// <summary>A hostile this bot knows of is in the task's room or the next one.</summary>
        public readonly bool Danger;
        /// <summary>A crewmate bot it distrusts (trust below -0.5) has a weapon drawn in the task's room (never a player).</summary>
        public readonly bool Distrust;
        /// <summary>Not its trade: its skill for the kind is low and a far better bot is on this crew (only on crews of more than three bots).</summary>
        public readonly bool OffTrade;
        /// <summary>Its trust toward the one it would help (-1..1, 0 at rest or for a player).</summary>
        public readonly float Trust;
        /// <summary>Seconds the task has been open on the board (0: unknown).</summary>
        public readonly float OpenSeconds;
        /// <summary>&lt;Minds refuse&gt;: declines are allowed at all.</summary>
        public readonly bool Refuse;
        /// <summary>The mind's seed (level seed and name): the only source of variation.</summary>
        public readonly int Seed;
        /// <summary>A hash of the task's key, for the seeded whim.</summary>
        public readonly int KeyHash;
        /// <summary>The neutral value is a board bid in points (higher is better, cap 100) rather than seconds of cost (cap 30).</summary>
        public readonly bool Points;
        /// <summary>Game seconds now (the whim's 10-second bucket).</summary>
        public readonly double Now;
        /// <summary>
        /// 2.21.1 (3a, &lt;MindFixes statescale&gt;, passed in by the application): the shaken and exhausted thresholds and the
        /// stress aversion scale with the strength (<see cref="MindRules.StateK"/>); false: the 2.21.0 absolute ones.
        /// </summary>
        public readonly bool StateScale;

        /// <summary>Builds a context.</summary>
        public MindContext(bool danger, bool distrust, bool offTrade, float trust, float openSeconds, bool refuse, int seed, int keyHash, bool points, double now,
            bool stateScale = false)
        {
            StateScale = stateScale;
            Danger = danger;
            Distrust = distrust;
            OffTrade = offTrade;
            Trust = float.IsNaN(trust) ? 0f : System.Math.Max(-1f, System.Math.Min(1f, trust));
            OpenSeconds = float.IsNaN(openSeconds) ? 0f : openSeconds;
            Refuse = refuse;
            Seed = seed;
            KeyHash = keyHash;
            Points = points;
            Now = now;
        }

        /// <summary>Nothing known beyond the offer: no danger, no distrust, declines allowed, seconds.</summary>
        public static readonly MindContext None = new MindContext(false, false, false, 0f, 0f, true, 0, 0, false, 0);
    }
}
