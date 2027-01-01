using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The turret-assignment rules on plain values (2.20.7), without the game: which bot takes which gun at battle
    /// stations (one matching for all seats, cost = walking seconds + a switch penalty - what the seat is worth) and which
    /// turret the watch takes for the lead threat (stay while it covers, else the closest free one that does, with a hold).
    /// Kept pure so the in-round smoke check can run them on the real sub and crew.
    /// </summary>
    internal static partial class Gunnery
    {
        /// <summary>Threat times weapons skill is divided by this to give seconds (threat 1, skill 50 = 5 s).</summary>
        internal const float SkillScale = 10f;
        /// <summary>The matching looks at no more guns than this (a bit mask of them is its state).</summary>
        internal const int MaxPlanGuns = 12;
        /// <summary>... and at no more bots than this.</summary>
        internal const int MaxPlanHands = 12;
        /// <summary>A held bot at its own gun counts this much less: it is only stood down when fewer seats are wanted than bots held.</summary>
        private const float PinBonus = 1000f;

        /// <summary>One gun as the matching sees it.</summary>
        internal readonly struct PlanGun
        {
            /// <summary>Can be manned now (in order, not dry, not taken by a player or an ordered bot, not given up on).</summary>
            public readonly bool Open;
            /// <summary>What having it manned is worth, in seconds (a hot gun more than one that only faces a hostile).</summary>
            public readonly float Value;
            /// <summary>The threat on it (weighted known hostiles); times a gunner's skill / <see cref="SkillScale"/> is worth seconds too.</summary>
            public readonly float Threat;

            /// <summary>Builds the matching's view of one gun.</summary>
            public PlanGun(bool open, float value, float threat)
            {
                Open = open;
                Value = value;
                Threat = threat;
            }
        }

        /// <summary>One bot as the matching sees it.</summary>
        internal readonly struct PlanHand
        {
            /// <summary>Weapons skill.</summary>
            public readonly float Skill;
            /// <summary>The gun (index into the plan's guns) its turret task points at now; -1 none.</summary>
            public readonly int Target;
            /// <summary>Seated at its gun or moved there a moment ago, and the plan still wants that gun manned: <see cref="Target"/> or no gun at all, never another.</summary>
            public readonly bool Held;
            /// <summary>Seconds it costs to take this bot off its work (0 for a bot already at a gun for us).</summary>
            public readonly float Draft;
            /// <summary>Walking seconds to each gun.</summary>
            public readonly float[] Walk;

            /// <summary>Builds the matching's view of one bot.</summary>
            public PlanHand(float skill, int target, bool held, float draft, float[] walk)
            {
                Skill = skill;
                Target = target;
                Held = held;
                Draft = draft;
                Walk = walk;
            }
        }

        /// <summary>One gun as the watch's sector rule sees it.</summary>
        internal readonly struct SectorGun
        {
            /// <summary>Usable and nobody else on it.</summary>
            public readonly bool Free;
            /// <summary>It can aim at the lead threat's predicted position (vanilla's arc test).</summary>
            public readonly bool Covers;
            /// <summary>Walking seconds for the watcher.</summary>
            public readonly float Walk;

            /// <summary>Builds the sector rule's view of one gun.</summary>
            public SectorGun(bool free, bool covers, float walk)
            {
                Free = free;
                Covers = covers;
                Walk = walk;
            }
        }

        /// <summary>What hand <paramref name="h"/> at gun <paramref name="g"/> costs, in seconds (lower is better).</summary>
        internal static float SeatCost(PlanHand h, PlanGun g, int gunIndex, float switchCost) =>
            (h.Walk != null && gunIndex < h.Walk.Length ? h.Walk[gunIndex] : 0f) + (h.Target == gunIndex ? 0f : switchCost) + h.Draft
            - g.Value - g.Threat * h.Skill / SkillScale;

        /// <summary>
        /// The one assignment of bots to guns: <paramref name="seats"/> seats (fewer when there aren't enough open guns or
        /// bots that can use them), at the least total <see cref="SeatCost"/>. A held bot gets its own gun or none (stood
        /// down only when fewer seats are wanted than bots held, never moved to another gun while its own is open, and
        /// nobody else takes its gun). Exact (a dynamic program over the set of guns taken), and deterministic: equal costs keep the
        /// earlier choice, so the same state always gives the same answer. Returns each hand's gun index, -1 for none.
        /// </summary>
        internal static int[] AssignSeats(IReadOnlyList<PlanGun> guns, IReadOnlyList<PlanHand> hands, int seats, float switchCost)
        {
            int n = Math.Min(hands.Count, MaxPlanHands), m = Math.Min(guns.Count, MaxPlanGuns);
            var result = new int[hands.Count];
            Array.Fill(result, -1);
            if (n == 0 || m == 0 || seats <= 0) { return result; }
            var plan = Solve(guns, hands, n, m, seats, switchCost);
            if (plan != null) { Array.Copy(plan, result, n); }
            return result;
        }

        /// <summary>A held hand keeps a reachable open gun. A blocked route must not reserve it against a relief gunner.</summary>
        private static bool Pinned(PlanHand h, IReadOnlyList<PlanGun> guns, int m) =>
            h.Held && h.Target >= 0 && h.Target < m && guns[h.Target].Open &&
            (h.Walk == null || h.Target >= h.Walk.Length || !float.IsPositiveInfinity(h.Walk[h.Target]));

        private static int[] Solve(IReadOnlyList<PlanGun> guns, IReadOnlyList<PlanHand> hands, int n, int m, int seats, float switchCost)
        {
            int full = 1 << m;
            var dp = new float[full];
            var next = new float[full];
            var choice = new sbyte[n, full];
            Array.Fill(dp, float.PositiveInfinity);
            dp[0] = 0f;
            // A held bot's gun is nobody else's: it is never stood up for another, only stood down.
            int reserved = 0;
            for (int i = 0; i < n; i++)
            {
                if (Pinned(hands[i], guns, m)) { reserved |= 1 << hands[i].Target; }
            }
            for (int i = 0; i < n; i++)
            {
                Array.Fill(next, float.PositiveInfinity);
                var h = hands[i];
                bool pinned = Pinned(h, guns, m);
                for (int mask = 0; mask < full; mask++)
                {
                    float here = dp[mask];
                    if (float.IsPositiveInfinity(here)) { continue; }
                    if (here < next[mask])
                    {
                        next[mask] = here;
                        choice[i, mask] = -1;
                    }
                    for (int g = 0; g < m; g++)
                    {
                        int bit = 1 << g;
                        if ((mask & bit) != 0 || !guns[g].Open || (pinned ? g != h.Target : (reserved & bit) != 0)) { continue; }
                        float cost = here + SeatCost(h, guns[g], g, switchCost) - (pinned ? PinBonus : 0f);
                        if (cost < next[mask | bit])
                        {
                            next[mask | bit] = cost;
                            choice[i, mask | bit] = (sbyte)g;
                        }
                    }
                }
                (dp, next) = (next, dp);
            }
            // The most seats up to the number asked for.
            int best = -1, bestCount = -1;
            for (int mask = 0; mask < full; mask++)
            {
                int count = PopCount(mask);
                if (float.IsPositiveInfinity(dp[mask]) || count > seats) { continue; }
                bool better = best < 0 || count > bestCount || (count == bestCount && dp[mask] < dp[best]);
                if (better)
                {
                    best = mask;
                    bestCount = count;
                }
            }
            if (best < 0) { return null; }
            var plan = new int[n];
            int at = best;
            for (int i = n - 1; i >= 0; i--)
            {
                int g = choice[i, at];
                plan[i] = g;
                if (g >= 0) { at ^= 1 << g; }
            }
            return plan;
        }

        private static int PopCount(int x)
        {
            int c = 0;
            for (; x != 0; x &= x - 1) { c++; }
            return c;
        }

        /// <summary>
        /// Which gun the watch should man for the lead threat. Its own gun gone (not free) → the closest free gun that
        /// covers, else the closest free one. No threat known, or its gun covers it → stay. Otherwise the closest free gun
        /// that covers, but within <paramref name="hold"/> seconds of the last move only once the threat has been out of
        /// its arc for two updates (<paramref name="outFor"/>). -1: no gun at all.
        /// </summary>
        internal static int WatchSector(IReadOnlyList<SectorGun> guns, int current, bool known, double sinceMove, int outFor, double hold)
        {
            bool have = current >= 0 && current < guns.Count;
            if (!have || !guns[current].Free)
            {
                int any = known ? Closest(guns, -1, covering: true) : -1;
                return any >= 0 ? any : Closest(guns, -1, covering: false);
            }
            if (!known || guns[current].Covers) { return current; }
            if (sinceMove < hold && outFor < 2) { return current; }
            int to = Closest(guns, current, covering: true);
            return to >= 0 ? to : current;
        }

        /// <summary>The free gun (not <paramref name="except"/>) with the shortest walk, covering the threat if asked; -1 none.</summary>
        private static int Closest(IReadOnlyList<SectorGun> guns, int except, bool covering)
        {
            int best = -1;
            for (int i = 0; i < guns.Count; i++)
            {
                var g = guns[i];
                if (i == except || !g.Free || (covering && !g.Covers)) { continue; }
                if (best < 0 || g.Walk < guns[best].Walk) { best = i; }
            }
            return best;
        }
    }
}
