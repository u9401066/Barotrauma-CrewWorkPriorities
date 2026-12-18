// contract 2.22.8 C0 (SPEC-2.22.8 §3.1, §4.1, APPROX A-8.1). Owner after fan-out: K1 (FireTeam) fills Lives; the shape of
// FireReading is frozen (fields may be added at the end, none renamed). Pure: BCL and this mod's Domain types only.
namespace CrewWorkPriorities
{
    /// <summary>
    /// One burning home hull as the fire stake sees it (2.22.8 §3.1), read once a second by FireFighting.Publish (K1) from
    /// the room, its neighbours and the fire's clock (FireSource growth 20 px/s, oxygen burn; Ref R-8.3).
    /// </summary>
    internal readonly struct FireReading
    {
        /// <summary>People (players, bots, passengers) in the burning hull.</summary>
        public readonly float PeopleInHull;
        /// <summary>People in the rooms next to it that the fire reaches within its clock.</summary>
        public readonly float PeopleNear;
        /// <summary>p(harm before the fire is out), 0-1.</summary>
        public readonly float HarmChance;
        /// <summary>Expected lives of the devices in damage range (the reactor, the oxygen generator…).</summary>
        public readonly float DeviceLives;
        /// <summary>The ship's share of the fire spreading (0-1 of everyone aboard).</summary>
        public readonly float SpreadShare;
        /// <summary>Someone who cannot leave unaided (downed, incapacitated, cuffed, stuck) is in a burning room or one the fire reaches in time (D-8.26: Life).</summary>
        public readonly bool Trapped;

        /// <summary>Builds a reading.</summary>
        public FireReading(float peopleInHull, float peopleNear, float harmChance, float deviceLives, float spreadShare, bool trapped)
        {
            PeopleInHull = peopleInHull;
            PeopleNear = peopleNear;
            HarmChance = harmChance;
            DeviceLives = deviceLives;
            SpreadShare = spreadShare;
            Trapped = trapped;
        }
    }

    /// <summary>The fire stake in expected lives (2.22.8 §3.1, APPROX A-8.1): one hull's worth before the hand shares.</summary>
    internal static class FireStake
    {
        /// <summary>
        /// Expected lives of one burning hull: (people in it + the neighbours' share) × p(harm) + device lives in damage range
        /// + the spread share of everyone aboard (<paramref name="aboard"/>). C0 stub: the people in the hull × p(harm) + the
        /// device lives (K1 completes it with the Weights terms).
        /// </summary>
        public static float Lives(in FireReading r, Weights w, float aboard) => r.PeopleInHull * r.HarmChance + r.DeviceLives;
    }
}
