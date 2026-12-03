using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The suit run's numbers, pure and checked by cwp:selftest: when a room turns deadly for a bot without a suit
    /// (vanilla's pressure: Gap.cs, Hull.cs, Character.cs), when a suit counts as in time, who gets which suit when there
    /// aren't enough near ones, and which room to wait in when none can be reached in time.
    /// </summary>
    internal static partial class SuitRun
    {
        /// <summary>Vanilla crushes a bot without pressure protection from this pressure on (Character: PressureTimer, about 5 s at 100).</summary>
        internal const float DeadlyPressure = 80f;
        /// <summary>
        /// A room counts as full (and pressure starts building) from this share of its volume on: vanilla's
        /// WaterVolume &gt;= Volume / 1.05 (Gap.cs).
        /// </summary>
        internal const float FullShare = 1f / 1.05f;
        /// <summary>
        /// Pressure per second a full room takes from a full, pressurised neighbour through an open gap: vanilla evens
        /// two full rooms out at 15 × the opening a second and, once the water overflows into it, copies a tenth of the
        /// difference every frame (Gap.SimulateWaterFlowFromOutsideToConnectedHullsRecursive), within a second. Taken as
        /// this rate (80 in a second) when the room has no breach of its own, and for a full room with pressure whose
        /// source isn't known yet.
        /// </summary>
        internal const float NeighbourPressureRate = 80f;
        /// <summary>Pressure per second per breach opening of 1 (size/100 × open): 15, or 100 at the crush depth (Gap.cs).</summary>
        internal const float BreachPressure = 15f, CrushPressure = 100f;
        /// <summary>The penalty (path cost) vanilla's path finder gives a room that crushes the bot (vanilla: +1000 for any full room).</summary>
        internal const float DeadlyNodePenalty = 20000f;
        /// <summary>A full room from this pressure on gets <see cref="DeadlyNodePenalty"/> (it reaches the deadly 80 within seconds).</summary>
        internal const float PenaltyPressure = 30f;
        /// <summary>Rooms that will stay survivable longer than this all count the same when choosing where to wait.</summary>
        internal const float RefugeHorizon = 120f;
        /// <summary>
        /// The bot's own room: it is in it either way, so a suit there (or the way out of it) counts while done no later
        /// than this after the room turns deadly (vanilla's pressure clock: about 16 % a second at 80, organ damage from
        /// 0.5 %; 1 s is what the meltdown and suitrun scenarios allow).
        /// </summary>
        internal const float StartGrace = 1f;
        /// <summary>Its own room is only a room to wait in while it stays survivable this long after the plan (never when urgent).</summary>
        internal const float HereSlack = 9f;
        /// <summary>A claim whose bot hasn't been on its way to the suit for this long is no longer kept, and costs this much more.</summary>
        internal const float IdleSeconds = 3f;

        /// <summary>
        /// Seconds until a room crushes a bot without pressure protection: 0 at <see cref="DeadlyPressure"/> or more;
        /// otherwise the time to fill up to vanilla's "full" at the net inflow (none: never), then the pressure rising to
        /// <see cref="DeadlyPressure"/> at the fastest of its own breaches' rate (<paramref name="ownRate"/>, per second),
        /// <see cref="NeighbourPressureRate"/> with <paramref name="viaNeighbour"/> (an open gap to a full room that has
        /// pressure or a breach) and the rise measured (<paramref name="slope"/>). None: a full room never turns deadly.
        /// Not full yet, the pressure it has now drains away (Hull.cs), so it starts from 0.
        /// </summary>
        internal static float LethalEta(float volume, float water, float netInflow, float pressure, float ownRate, bool viaNeighbour, float slope = 0f)
        {
            if (pressure >= DeadlyPressure) { return 0f; }
            float rate = Math.Max(Math.Max(ownRate, viaNeighbour ? NeighbourPressureRate : 0f), slope);
            if (rate <= 0f) { return float.PositiveInfinity; }
            float full = volume * FullShare;
            bool isFull = water >= full;
            float fill = isFull ? 0f : netInflow <= 0f ? float.PositiveInfinity : (full - water) / netInflow;
            if (float.IsPositiveInfinity(fill)) { return float.PositiveInfinity; }
            return fill + (DeadlyPressure - (isFull ? Math.Max(0f, pressure) : 0f)) / rate;
        }

        /// <summary>Pressure per second a full room gains from its own breaches: rate × Σ (size / 100 × open) (Gap.cs).</summary>
        internal static float PressureRate(IEnumerable<(float Size, float Open)> breaches, bool crushDepth)
        {
            float sum = 0f;
            foreach (var (size, open) in breaches) { sum += Math.Max(0f, size) / 100f * Math.Max(0f, open); }
            return (crushDepth ? CrushPressure : BreachPressure) * sum;
        }

        /// <summary>
        /// The inflow to plan with: before two measurements, or while nobody watches the room's water (Awareness keeps the
        /// last level seen), the larger of what was measured and what its known breaches let in; after that the measured
        /// one, the larger of the smoothed and the latest (a room filling faster than before isn't missed).
        /// </summary>
        internal static float Inflow(int samples, bool watched, float smoothed, float latest, float breaches) =>
            samples < 2 || !watched ? Math.Max(Math.Max(smoothed, latest), breaches) : Math.Max(smoothed, latest);

        /// <summary>The bot is out of a room that turns deadly at <paramref name="lethal"/> by <paramref name="leave"/>, with <paramref name="margin"/> seconds to spare.</summary>
        internal static bool Passable(float leave, float lethal, float margin) => leave + margin <= lethal;

        /// <summary>
        /// A suit counts as in time: worn by <paramref name="seconds"/> with <paramref name="margin"/> to spare before its room
        /// turns deadly, or in the bot's own room (<paramref name="own"/>) by the same rule as getting out of it (no later
        /// than <see cref="StartGrace"/> after: either ends the danger).
        /// </summary>
        internal static bool InTime(float seconds, float lethal, float margin, bool own) =>
            own ? seconds <= lethal + StartGrace : Passable(seconds, lethal, margin);

        /// <summary>
        /// A claimed suit out of time in this plan is kept a little longer (one estimate can be off): not when it is out for
        /// good (<paramref name="hard"/>), not past <paramref name="strikes"/> plans in a row out of time, not without a time
        /// it was last in time by.
        /// </summary>
        internal static bool StrikeKeeps(bool hard, int strikes, int maxStrikes, bool hadTime) => !hard && strikes < maxStrikes && hadTime;

        /// <summary>
        /// A bot's claim on its suit holds (Assign keeps it unless another bot is <c>steal</c> seconds sooner): while it is
        /// on its way to it, its own room is about to crush it, or it was last on its way less than <see cref="IdleSeconds"/>
        /// ago. A bot busy with something else (an order, a gun) doesn't keep a suit from a crewmate who needs it.
        /// </summary>
        internal static bool Holds(bool fetching, bool urgent, double sinceFetching) => fetching || urgent || sinceFetching < IdleSeconds;

        /// <summary>
        /// Who gets which suit (<paramref name="seconds"/>[bot, suit]: when it would have it on, infinite: not in time or
        /// not at all): as many bots as possible get a suit in time (a bot that could also reach a far one leaves the near
        /// one to a crewmate who can reach nothing else: live run 128, the fourth bot), then the soonest in all. A suit a bot
        /// already goes for (<paramref name="held"/>) counts <paramref name="steal"/> seconds sooner for it, so it stays its
        /// own unless that much is won. Bots left out get -1. A minimum-cost assignment (Hungarian method) over a square
        /// matrix: pairs out of time and padding cost <see cref="OutOfTime"/>, more than any sum of real seconds.
        /// </summary>
        internal static int[] Assign(float[,] seconds, int[] held, float steal)
        {
            int bots = seconds.GetLength(0), suits = seconds.GetLength(1), n = Math.Max(bots, suits);
            var result = new int[bots];
            for (int b = 0; b < bots; b++) { result[b] = -1; }
            if (bots == 0 || suits == 0) { return result; }
            bool Valid(int b, int s) => b < bots && s < suits && !float.IsInfinity(seconds[b, s]) && !float.IsNaN(seconds[b, s]);
            var cost = new double[n + 1, n + 1];
            for (int i = 1; i <= n; i++)
            {
                for (int j = 1; j <= n; j++)
                {
                    int b = i - 1, s = j - 1;
                    // Rows past the bots take the suits left over at no cost; a bot on a padding column or out of time: left out.
                    cost[i, j] = b >= bots ? 0.0 : !Valid(b, s) ? OutOfTime
                        : seconds[b, s] - (held != null && b < held.Length && held[b] == s ? Math.Max(0f, steal) : 0f);
                }
            }
            var owner = Hungarian(cost, n);
            for (int j = 1; j <= n; j++)
            {
                int b = owner[j] - 1, s = j - 1;
                if (b >= 0 && Valid(b, s)) { result[b] = s; }
            }
            return result;
        }

        /// <summary>A pair that can't be had: more than any sum of seconds the crew's suits add up to.</summary>
        private const double OutOfTime = 1e7;

        /// <summary>Minimum-cost assignment on a square 1-based matrix (rows to columns); returns the row given each column.</summary>
        private static int[] Hungarian(double[,] a, int n)
        {
            var u = new double[n + 1];
            var v = new double[n + 1];
            var p = new int[n + 1];
            var way = new int[n + 1];
            for (int i = 1; i <= n; i++)
            {
                p[0] = i;
                int j0 = 0;
                var minv = new double[n + 1];
                var used = new bool[n + 1];
                for (int j = 0; j <= n; j++) { minv[j] = double.PositiveInfinity; }
                do
                {
                    used[j0] = true;
                    int i0 = p[j0], j1 = 0;
                    double delta = double.PositiveInfinity;
                    for (int j = 1; j <= n; j++)
                    {
                        if (used[j]) { continue; }
                        double cur = a[i0, j] - u[i0] - v[j];
                        if (cur < minv[j])
                        {
                            minv[j] = cur;
                            way[j] = j0;
                        }
                        if (minv[j] < delta)
                        {
                            delta = minv[j];
                            j1 = j;
                        }
                    }
                    for (int j = 0; j <= n; j++)
                    {
                        if (used[j])
                        {
                            u[p[j]] += delta;
                            v[j] -= delta;
                        }
                        else { minv[j] -= delta; }
                    }
                    j0 = j1;
                }
                while (p[j0] != 0);
                do
                {
                    int j1 = way[j0];
                    p[j0] = p[j1];
                    j0 = j1;
                }
                while (j0 != 0);
            }
            return p;
        }

        /// <summary>
        /// The room to wait in when no suit can be had in time: rooms reached (<paramref name="rooms"/>: when the bot gets
        /// there, when the room turns deadly, its water %, whether it is the bot's own room) that stay survivable at least
        /// 3 s after it gets there. In a room turning deadly now (<paramref name="urgent"/>) the nearest other one;
        /// otherwise the one that stays survivable longest after it gets there (all past <see cref="RefugeHorizon"/> count
        /// the same, then the nearest), head above water counting 20 s more. Its own room only while not urgent and
        /// survivable <see cref="HereSlack"/> s on (review: it was told to wait in the room about to crush it). -1: none.
        /// </summary>
        internal static int Refuge(IList<(float Arrival, float Lethal, float Water, bool Here)> rooms, bool urgent)
        {
            int best = -1;
            float bestScore = float.NegativeInfinity;
            for (int i = 0; i < rooms.Count; i++)
            {
                var (arrival, lethal, water, here) = rooms[i];
                if (float.IsNaN(arrival) || float.IsInfinity(arrival) || lethal - arrival < 3f) { continue; }
                if (here && (urgent || lethal - arrival < HereSlack)) { continue; }
                float score = urgent ? -arrival : Math.Min(lethal - arrival, RefugeHorizon) - 0.25f * arrival + (water < 60f ? 20f : 0f);
                if (score > bestScore)
                {
                    best = i;
                    bestScore = score;
                }
            }
            return best;
        }

        /// <summary>
        /// Vanilla's finding safety stands down while the suit run (or the wait for one) is on: for crew bots inside the sub
        /// it only fetches diving gear, with no regard for pressure, and walked three bots into crushing rooms (live run 128).
        /// Not when the bot is drowning (vanilla finds air), nor in a burning room (fire safety and vanilla's escape), nor
        /// under a player's order unless its own room is about to crush it (<paramref name="urgent"/>: survival first, as
        /// the way out of the flames; otherwise the order goes first and vanilla's search may take any suit).
        /// </summary>
        internal static bool HoldsFindSafety(bool active, bool drowning, bool fireHere, bool ordered, bool urgent) =>
            active && !drowning && !fireHere && (!ordered || urgent);

        /// <summary>
        /// Vanilla's finding safety held for this bot: by the suit run's rule while the run decides for it
        /// (<paramref name="owned"/>), else the older one: on CWP's own diving gear trip (a mask the ration sent it for too)
        /// while not short of air, not under pressure and not in a burning room (a flip-flop between the locker and the
        /// first dry room loses the race with the water). Checked by cwp:selftest.
        /// </summary>
        internal static bool HoldsSafety(bool owned, bool runHolds, bool fetching, bool lowOxygen, bool pressure, bool fire) =>
            owned ? runHolds : fetching && !lowOxygen && !pressure && !fire;

        /// <summary>
        /// The extra path cost for a room that crushes the bot: a full room with pressure from <see cref="PenaltyPressure"/>
        /// on, except the room it is in (getting out is never made harder). Finite: with no other way it still goes through.
        /// </summary>
        internal static float PressurePenalty(bool full, float pressure, bool current) => !current && full && pressure >= PenaltyPressure ? DeadlyNodePenalty : 0f;
    }
}
