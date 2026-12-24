// 2.23.0 K2 (SPEC-2.23.0 §2). Pure: plain values only; the time is a parameter.
namespace CrewWorkPriorities
{
    /// <summary>
    /// The rules behind <see cref="StationDefenceMachine"/> on plain values (2.23.0): which event this second's signals raise,
    /// whether the fighters can hold the station, and which guard post a fighter takes.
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
        /// <see cref="Hysteresis.StationSettle"/> seconds inside, <see cref="Hysteresis.StationAlertSettle"/> outside.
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
                    if (now - quietSince < (state == StationDefenceState.Alert ? Hysteresis.StationAlertSettle : Hysteresis.StationSettle)) { return null; }
                    return s.Threat ? StationDefenceEvent.ThreatSeen : StationDefenceEvent.Settled;
                case StationDefenceState.Clear:
                    return s.Aftermath ? (StationDefenceEvent?)null : StationDefenceEvent.Done;
                default:
                    return null;
            }
        }

        /// <summary>
        /// 2.26.2: an enemy out in the water counts for the station's alarm (the owner's rule). A creature only when it is getting in:
        /// a wall that broke under its own blow (<paramref name="broke"/>, newer than the time it was set aside), or it is at an open
        /// breach of home and after us (<paramref name="atHole"/>). One that only swims by, comes closer or gnaws at a hull that holds is
        /// ignored, and so is one that fights somebody outside: that is for those near him. A human walks in by the doors: he counts
        /// also when he attacks (<paramref name="attacks"/>), or when a strong one the crew knows of comes closer
        /// (<paramref name="coming"/>). <paramref name="setAside"/>: an alert ended without a new blow of his.
        /// </summary>
        public static bool OutsideCounts(bool human, bool broke, bool atHole, bool attacks, bool coming, bool setAside) =>
            broke || (human && attacks) || (!setAside && (atHole || (human && coming)));

        /// <summary>
        /// 2.26.2: a board job goes on whatever the alarm says: it keeps people breathing or the station powered
        /// (<paramref name="lifeSupport"/>) and nobody hostile is in the room it is for.
        /// </summary>
        public static bool GoesOn(bool lifeSupport, bool intruderInRoom) => lifeSupport && !intruderInRoom;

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
