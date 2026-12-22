// 2.23.0 K2 (SPEC-2.23.0 §2). Pure: plain values only; the time is a parameter.
namespace CrewWorkPriorities
{
    /// <summary>
    /// The rules behind <see cref="StationDefenceMachine"/> on plain values (2.23.0): which event this second's signals raise,
    /// whether the fighters can hold the station, whether one bot should wait for the others, and which guard post it takes.
    /// </summary>
    internal static class StationDefenceRules
    {
        /// <summary>This second's signals.</summary>
        internal readonly struct Signals
        {
            /// <summary>The station is ours to look after: joined to the sub, or crew are in it.</summary>
            public readonly bool Present;
            /// <summary>A known intruder is in the station.</summary>
            public readonly bool Intruder;
            /// <summary>An enemy is outside, near.</summary>
            public readonly bool Threat;
            /// <summary>Wounded, fires or leaks are left from the attack.</summary>
            public readonly bool Aftermath;

            /// <summary>Builds the signals.</summary>
            public Signals(bool present, bool intruder, bool threat, bool aftermath)
            {
                Present = present;
                Intruder = intruder;
                Threat = threat;
                Aftermath = aftermath;
            }
        }

        /// <summary>
        /// The event this second raises (null: none). <paramref name="quietSince"/> is when the state's own enemy was last gone
        /// (NaN: still there); the caller forgets it on a change of state. An enemy is gone only after
        /// <see cref="Hysteresis.StationSettle"/> seconds.
        /// </summary>
        public static StationDefenceEvent? Next(in Signals s, StationDefenceState state, ref double quietSince, double now)
        {
            if (!s.Present)
            {
                quietSince = double.NaN;
                return state == StationDefenceState.Quiet ? (StationDefenceEvent?)null : StationDefenceEvent.Left;
            }
            if (s.Intruder)
            {
                quietSince = double.NaN;
                return state == StationDefenceState.Defend ? (StationDefenceEvent?)null : StationDefenceEvent.IntruderKnown;
            }
            if (s.Threat && state != StationDefenceState.Defend)
            {
                quietSince = double.NaN;
                return state == StationDefenceState.Alert ? (StationDefenceEvent?)null : StationDefenceEvent.ThreatSeen;
            }
            switch (state)
            {
                case StationDefenceState.Alert:
                case StationDefenceState.Defend:
                    if (double.IsNaN(quietSince)) { quietSince = now; }
                    // R20 hold: the enemy counts as gone only after the settle time
                    if (now - quietSince < Hysteresis.StationSettle) { return null; }
                    return s.Threat ? StationDefenceEvent.ThreatSeen : StationDefenceEvent.Settled;
                case StationDefenceState.Clear:
                    return s.Aftermath ? (StationDefenceEvent?)null : StationDefenceEvent.Done;
                default:
                    return null;
            }
        }

        /// <summary>
        /// One fighter waits for the others before it goes in: it is outmatched where it stands
        /// (<paramref name="outmatched"/>, the reinforcement's rule on the enemies there), more fighters exist than are with
        /// it, nobody of ours is down next to the enemy and no player is already fighting there; at most
        /// <paramref name="limit"/> seconds.
        /// </summary>
        public static bool WaitsForOthers(bool outmatched, int near, int fighters, bool crewDown, bool playerFights, double waited, double limit) =>
            outmatched && fighters > near && !crewDown && !playerFights && waited < limit;

        /// <summary>
        /// The guard post (an index into the posts, the most valuable first; -1: none) of the <paramref name="index"/>th
        /// fighter: the first two go together to the first post, then two to the next (nobody guards alone while there is a
        /// second fighter), the rest to the first.
        /// </summary>
        public static int PostFor(int index, int posts) => posts <= 0 || index < 0 ? -1 : index / 2 < posts ? index / 2 : 0;

        /// <summary>
        /// The room beside what is guarded (g) is on the intruder's (i) way to it: going through it costs at most a second more
        /// than the shortest way, and it isn't already next to the intruder (<see cref="MinStandOff"/>).
        /// </summary>
        public static bool OnTheWay(float iToRoom, float roomToGuarded, float iToGuarded) =>
            !float.IsNaN(iToRoom) && !float.IsNaN(roomToGuarded) && !float.IsInfinity(iToGuarded) &&
            iToRoom >= MinStandOff && iToRoom + roomToGuarded <= iToGuarded + 1f;

        /// <summary>Walking seconds between the intruder and a post at least (time to turn and aim) (APPROX A-23.25).</summary>
        public const float MinStandOff = 4f;
    }
}
