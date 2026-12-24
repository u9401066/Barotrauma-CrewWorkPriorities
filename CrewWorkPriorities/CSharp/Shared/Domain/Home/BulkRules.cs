// 2.23.0 K4 (SPEC-2.23.0 §4). Pure: the arithmetic of a haul by crate, on seconds and counts the feature measured.
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>
    /// When a pile of empties is worth a crate (2.23.0): the seconds one by one against the seconds with a crate, how many
    /// trips, whether a second pair of hands makes it finish sooner, and which piece is next on the route. Estimates only: the
    /// haul's journal line gives what it really took beside them.
    /// </summary>
    internal static class BulkRules
    {
        /// <summary>APPROX: seconds to pick one thing up and to put it in, by hand, one trip per piece.</summary>
        public const float HandleOne = 3f;
        /// <summary>Seconds between two pieces moved into or out of the crate (also the pace the bot really keeps).</summary>
        public const float HandleBulk = 0.4f;
        /// <summary>A second bot must bring the end this much closer (seconds).</summary>
        public const float SecondSaves = 60f;

        /// <summary>One trip per piece: there and back, and the handling. <paramref name="walk"/>: seconds one way, on average.</summary>
        public static float OneByOne(int pieces, float walk) => Math.Max(0, pieces) * (2f * Math.Max(0f, walk) + HandleOne);

        /// <summary>Loads a crate of <paramref name="capacity"/> needs for the pieces.</summary>
        public static int Loads(int pieces, int capacity) => pieces <= 0 ? 0 : capacity <= 0 ? int.MaxValue : (pieces + capacity - 1) / capacity;

        /// <summary>
        /// With a crate: fetched and taken back once (<paramref name="fetch"/> seconds each), a walk there and back per load, and
        /// each piece handled twice.
        /// </summary>
        public static float WithCrate(int pieces, int capacity, float walk, float fetch)
        {
            int loads = Loads(pieces, capacity);
            if (loads == int.MaxValue) { return float.PositiveInfinity; }
            return 2f * Math.Max(0f, fetch) + loads * 2f * Math.Max(0f, walk) + Math.Max(0, pieces) * 2f * HandleBulk;
        }

        /// <summary>The crate is worth it: at least <paramref name="least"/> pieces and fewer seconds than one by one.</summary>
        public static bool Worth(int pieces, int least, float oneByOne, float withCrate) => pieces >= Math.Max(2, least) && withCrate < oneByOne;

        /// <summary>
        /// A second bot with a crate of its own finishes the pile clearly sooner. The machine sets the end when it is slower than the
        /// carrying (<paramref name="machine"/>: its seconds for the whole pile, 0 for a shelf or a bin): then nobody is added.
        /// </summary>
        public static bool SecondHand(int pieces, int capacity, float walk, float fetch, float machine)
        {
            if (Loads(pieces, capacity) < 2) { return false; }
            float one = Math.Max(WithCrate(pieces, capacity, walk, fetch), machine);
            float two = Math.Max(WithCrate((pieces + 1) / 2, capacity, walk, fetch), machine);
            return one - two >= SecondSaves;
        }

        /// <summary>2.26.2: a kind is far above need at this many times what the station wants of it.</summary>
        public const int FarOver = 3;

        /// <summary>
        /// 2.26.2: how many of a kind's <paramref name="spent"/> pieces go to the deconstructor (0: none). <paramref name="need"/> is what
        /// the station wants ready, <paramref name="usable"/> what it has ready. Spent ones to refill are kept: as many as are missing
        /// to <see cref="FarOver"/> times the need, and always one whole need, so a stock used up can be filled again.
        /// </summary>
        public static int ToScrap(int need, int usable, int spent)
        {
            need = Math.Max(1, need);
            int keep = Math.Max(need, FarOver * need - Math.Max(0, usable));
            return Math.Max(0, spent - keep);
        }

        /// <summary>
        /// The next piece on the route: the nearest to where the bot stands, a floor up or down counting three times (as every CWP
        /// pick does); -1 for none. <paramref name="at"/>: the pieces' positions in pixels, NaN for one to leave out.
        /// </summary>
        public static int Nearest(float x, float y, IReadOnlyList<(float X, float Y)> at)
        {
            int best = -1;
            float bestCost = float.PositiveInfinity;
            for (int i = 0; i < at.Count; i++)
            {
                float cost = Math.Abs(at[i].X - x) + 3f * Math.Abs(at[i].Y - y);
                if (!(cost < bestCost)) { continue; }
                bestCost = cost;
                best = i;
            }
            return best;
        }
    }
}
