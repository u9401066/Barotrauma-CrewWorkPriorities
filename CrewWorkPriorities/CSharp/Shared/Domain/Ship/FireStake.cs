// contract 2.22.8 C0 (SPEC-2.22.8 §3.1, §4.1, APPROX A-8.1). Owner after fan-out: K1 (FireTeam) fills Lives; the shape of
// FireReading is frozen (fields may be added at the end, none renamed). Pure: BCL and this mod's Domain types only.
// K1 (2.22.8): Lives filled; the harm, doorway and spread helpers added (pure).
using System;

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

    /// <summary>
    /// The fire stake in expected lives (2.22.8 §3.1, APPROX A-8.1): one hull's worth before the hand shares. Pure: the
    /// publisher (FireFighting.Publish, K1) reads the room and passes plain numbers. Ref R102: FakeFishGames/Barotrauma
    /// v1.15.40.0 (0d8280eb), Barotrauma/BarotraumaShared/SharedSource/Map/FireSource.cs :18 (GrowSpeed 20), :26/:31 (a
    /// spread try every 5 s at 15 %), :230/:248 (growth by oxygen), :305-317 (TrySpreadToNearbyHulls: an open room-to-room
    /// gap the flames touch) - derived (the spread chance below).
    /// </summary>
    internal static class FireStake
    {
        /// <summary>Vanilla's seconds between two spread tries of a fire touching an open doorway (FireSource.SpreadToOtherHullsInterval).</summary>
        public const float SpreadInterval = 5f;
        /// <summary>Vanilla's chance per try that the fire spreads through that doorway (FireSource.SpreadToOtherHullsProbability).</summary>
        public const float SpreadTry = 0.15f;

        /// <summary>
        /// Expected lives of one burning hull: (people in it + the neighbours' share) × p(harm) + device lives in damage range
        /// + the spread share of everyone aboard (<paramref name="aboard"/>). Never negative.
        /// </summary>
        public static float Lives(in FireReading r, Weights w, float aboard)
        {
            float people = Math.Max(0f, r.PeopleInHull) + w.FireNeighbourShare * Math.Max(0f, r.PeopleNear);
            float lives = people * Clamp01(r.HarmChance) + Math.Max(0f, r.DeviceLives) + w.FireSpreadLives * Clamp01(r.SpreadShare) * Math.Max(0f, aboard);
            return float.IsNaN(lives) ? 0f : lives;
        }

        /// <summary>
        /// p(harm before the fire is out) (APPROX A-8.1): the fight's seconds against the fire's clock (how soon its edge reaches a
        /// person, a doorway or a device): fight / (fight + clock), the clock no shorter than <see cref="FireClock.Least"/>.
        /// </summary>
        public static float HarmChance(float fightSeconds, float clock)
        {
            float fight = Math.Max(0f, fightSeconds);
            if (float.IsNaN(clock) || float.IsInfinity(clock)) { return 0f; }
            float c = Math.Max(FireClock.Least, clock);
            return fight + c <= 0f ? 0f : fight / (fight + c);
        }

        /// <summary>
        /// Seconds until the fire's edge touches an open doorway <paramref name="distance"/> px away (0: it already does), its
        /// width growing <paramref name="growthPerSecond"/> px/s at full oxygen (half to each side) times the oxygen factor
        /// <paramref name="oxygenGrowth"/> (FireSafety.Growth); infinite when it isn't growing.
        /// </summary>
        public static float DoorwaySeconds(float distance, float growthPerSecond, float oxygenGrowth)
        {
            if (distance <= 0f) { return 0f; }
            float side = growthPerSecond * 0.5f * oxygenGrowth;
            return side <= 0f || float.IsNaN(side) ? float.PositiveInfinity : distance / side;
        }

        /// <summary>
        /// p(the fire spreads through an open doorway before the fight is over): vanilla tries every
        /// <see cref="SpreadInterval"/> s at <see cref="SpreadTry"/> once the flames touch it, so 1 − 0.85^((fight − reach) / 5).
        /// </summary>
        public static float SpreadChance(float fightSeconds, float doorwaySeconds)
        {
            if (float.IsNaN(doorwaySeconds) || float.IsInfinity(doorwaySeconds)) { return 0f; }
            float tries = Math.Max(0f, fightSeconds - Math.Max(0f, doorwaySeconds)) / SpreadInterval;
            return tries <= 0f ? 0f : 1f - (float)Math.Pow(1f - SpreadTry, tries);
        }

        /// <summary>
        /// The ship's spread share (0-1 of everyone aboard, APPROX A-8.1): the rooms the fire holds or reaches through open
        /// doorways over the home rooms, times the chance it spreads.
        /// </summary>
        public static float SpreadShare(float spreadChance, int reachedRooms, int homeRooms) =>
            homeRooms <= 0 ? 0f : Clamp01(spreadChance) * Math.Min(1f, (1f + Math.Max(0, reachedRooms)) / homeRooms);

        /// <summary>The value within [0, 1] (NaN: 0).</summary>
        private static float Clamp01(float v) => float.IsNaN(v) ? 0f : Math.Max(0f, Math.Min(1f, v));
    }
}
