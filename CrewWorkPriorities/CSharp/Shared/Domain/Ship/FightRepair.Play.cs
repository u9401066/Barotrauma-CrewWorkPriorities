// 2.25.2 (package F; final review F1). Pure: BCL only. The forecast of one split, compartment by compartment: a full one takes no
// more, a pump empties only its own, the weight of them all against what the ship still carries. Seconds and shares marked
// APPROX A-25.20 are the forecast's own.
using System;

namespace CrewWorkPriorities
{
    /// <summary>The ship played forward.</summary>
    internal static partial class FightRepair
    {
        /// <summary>Seconds played forward (APPROX A-25.20): the longest fight that is worth forecasting.</summary>
        public const int Horizon = 240;
        /// <summary>A fight that would last longer than this counts as one without an end (APPROX A-25.20).</summary>
        public const int FightMost = 2 * Horizon;
        /// <summary>The share of the way to "too heavy" that still counts as afloat, and the smaller one it takes to be called so again (APPROX A-25.20: what is measured lags and holes are found late).</summary>
        public const float SafeShare = 0.7f, SafeAgain = 0.55f;
        /// <summary>A compartment this small a part of the dry volume may be full without the ship counting as flooded (APPROX A-25.20).</summary>
        private const float SmallRoom = 0.05f;
        /// <summary>Full: less than this share of its volume left (DamageControl's pools say the same).</summary>
        private const float FullShare = 0.02f;
        /// <summary>Seconds from the guns back to the leaks once the attacker is silent (APPROX A-25.20).</summary>
        private const int WalkBack = 8;
        /// <summary>The hands on the leaks look again which hole lets in the most every so many seconds.</summary>
        private const int LookAgain = 5;
        /// <summary>The last seconds the trend of a ship still too heavy at the horizon is read from.</summary>
        private const int Trend = 30;

        /// <summary>The ship played forward second by second with <paramref name="guns"/> hands at its guns; they go to the leaks once the attacker is silent.</summary>
        public static FightForecast Play(in FightRepairFacts f, int guns)
        {
            var rooms = f.Rooms ?? Array.Empty<FightRoom>();
            int n = rooms.Length;
            Span<float> added = stackalloc float[n], holes = stackalloc float[n], flow = stackalloc float[n];
            Span<int> on = stackalloc int[n];
            float hits = 0f, dryVolume = 0f, sink = Math.Max(0f, f.SinkSeconds), newHole = Math.Max(1f, f.NewHole), perHand = 1f / Math.Max(1f, f.MendSeconds);
            int most = -1;
            for (int i = 0; i < n; i++)
            {
                (holes[i], flow[i]) = (Math.Max(0f, rooms[i].Holes), Math.Max(0f, rooms[i].Flow));
                hits += Math.Max(0f, rooms[i].Hit);
                if (rooms[i].Tank) { continue; }
                dryVolume += rooms[i].Water + rooms[i].Space;
                if (most < 0 || rooms[i].Space > rooms[most].Space) { most = i; }
            }
            bool light = f.ToHeavy > 0f;
            for (int i = 0; i < n; i++)
            {
                float volume = rooms[i].Water + rooms[i].Space;
                if (!rooms[i].Tank && rooms[i].Water > 0f && rooms[i].Space <= volume * FullShare && volume >= dryVolume * SmallRoom) { light = false; }
            }
            bool silent = f.Attacker == FightAttacker.Silent, known = f.Attacker == FightAttacker.Known;
            float rate = Rate(f), attack = known ? Math.Max(1f, f.Attack) : 0f, whole = attack, safe = f.ToHeavy * (f.WasAfloat ? SafeShare : SafeAgain);
            int held = Math.Min(guns, Math.Max(0, f.GunsHeld)), runners = guns + f.GunsFixed > 0 ? Math.Max(0, f.Runners) : 0;
            int hands = Math.Max(0, f.Hands - Math.Max(0, f.OtherHands)), first = f.MendersFixed + Math.Max(0, hands - guns - runners);
            int heavy = 0, over = silent ? 0 : -1;
            float weight = 0f, before = 0f, worst = 0f;
            var result = new FightForecast { Guns = guns, FightEnds = EndsAt(f, guns, Rate(f)), Lasts = FightMost, Outcome = FightOutcome.Lost };
            result.Owes = Owes(f, guns, first, result.FightEnds);
            for (int t = 1; t <= Horizon; t++)
            {
                if (known && attack > 0f)
                {
                    attack -= rate * (f.GunsFixed + (t > f.GunWalk ? guns : held));
                    if (attack <= 0f) { over = t; }
                }
                float breaks = over >= 0 ? 0f : Math.Max(0f, f.DamageRate) * (known ? attack / whole : 1f);
                int menders = over >= 0 && t >= over + WalkBack ? f.MendersFixed + hands : first;
                if (t % LookAgain == 1) { Assign(rooms, added, holes, flow, on, menders); }
                weight = 0f;
                float left = 0f;
                for (int i = 0; i < n; i++)
                {
                    float share = hits > 0f ? Math.Max(0f, rooms[i].Hit) / hits : i == most ? 1f : 0f;
                    flow[i] += breaks * share;
                    holes[i] += breaks * share / newHole;
                    if (holes[i] > 0f && on[i] > 0)
                    {
                        float shut = Math.Min(holes[i], Math.Min(on[i], (float)Math.Ceiling(holes[i])) * perHand);
                        flow[i] *= 1f - shut / holes[i];
                        holes[i] -= shut;
                    }
                    float pump = Math.Max(0f, rooms[i].Pump), space = Math.Max(0f, rooms[i].Space - added[i]);
                    added[i] = Math.Max(-Math.Max(0f, rooms[i].Water), added[i] + Math.Min(flow[i] + Math.Max(0f, rooms[i].Seep), space + pump) - pump);
                    weight += added[i];
                    if (!rooms[i].Tank) { left += Math.Max(0f, rooms[i].Space - added[i]); }
                }
                heavy = weight >= f.ToHeavy ? heavy + 1 : 0;
                if (weight >= safe) { light = false; }
                bool full = dryVolume > 0f && left <= dryVolume * FullShare;
                worst = Math.Max(worst, Math.Max(dryVolume > 0f ? 1f - left / dryVolume : 0f, heavy > 0 ? (sink > 0f ? Math.Min(1f, heavy / sink) : 1f) : 0f));
                if (full || (heavy > 0 && heavy >= sink))
                {
                    (result.Lasts, result.Worst) = (t, 1f);
                    return result;
                }
                if (t == Horizon - Trend) { before = weight; }
            }
            // Still too heavy at the horizon and sinking: light again before its crush depth, or not.
            if (heavy > 0 && !float.IsInfinity(sink))
            {
                float falls = (before - weight) / Trend, more = falls > 0f ? (weight - f.ToHeavy) / falls : float.PositiveInfinity;
                if (heavy + more >= sink)
                {
                    (result.Lasts, result.Worst) = (Math.Min(FightMost, Horizon + sink - heavy), 1f);
                    return result;
                }
            }
            result.Worst = Math.Min(1f, Math.Max(0f, worst));
            result.Outcome = light ? FightOutcome.Afloat : FightOutcome.Heavy;
            return result;
        }

        /// <summary>The hands on the leaks spread over the holes: each next one where a hole lets in the most now (a full compartment only what its pump makes room for).</summary>
        private static void Assign(FightRoom[] rooms, Span<float> added, Span<float> holes, Span<float> flow, Span<int> on, int menders)
        {
            on.Clear();
            for (int m = 0; m < menders; m++)
            {
                int best = -1;
                float most = 0f;
                for (int i = 0; i < rooms.Length; i++)
                {
                    if (holes[i] <= 0f || on[i] >= Math.Ceiling(holes[i])) { continue; }
                    float gives = (Math.Min(flow[i], Math.Max(0f, rooms[i].Space - added[i]) + Math.Max(0f, rooms[i].Pump)) + 1f) / (on[i] + 1);
                    if (best < 0 || gives > most) { (best, most) = (i, gives); }
                }
                if (best < 0) { return; }
                on[best]++;
            }
        }

        /// <summary>What a gun is counted for: as expected and measured, or for a ship too heavy already only what was shown.</summary>
        private static float Rate(in FightRepairFacts f) => Math.Max(0f, f.ToHeavy <= 0f ? f.GunProven : f.GunRate);

        /// <summary>When the attacker is silent with this many guns taking <paramref name="rate"/> each (the walk to the unmanned ones included).</summary>
        private static float EndsAt(in FightRepairFacts f, int guns, float rate)
        {
            if (f.Attacker == FightAttacker.Silent) { return 1f; }
            float all = rate * (f.GunsFixed + guns), attack = Math.Max(1f, f.Attack);
            if (f.Attacker != FightAttacker.Known || all <= 0f) { return FightMost; }
            float before = rate * (f.GunsFixed + Math.Min(guns, Math.Max(0, f.GunsHeld))) * Math.Max(0f, f.GunWalk);
            float seconds = attack <= before ? attack / before * f.GunWalk : f.GunWalk + (attack - before) / all;
            return Math.Min(FightMost, Math.Max(1f, seconds));
        }

        /// <summary>
        /// Guns beyond the last one while holes nobody is on sink the ship before the fight <paramref name="ends"/>: at what comes in now it
        /// is too heavy (or, too heavy already, at its crush depth) by then.
        /// </summary>
        private static bool Owes(in FightRepairFacts f, int guns, int menders, float ends)
        {
            if (guns <= Floor(f) || menders >= f.Holes) { return false; }
            float net = 0f;
            foreach (var r in f.Rooms) { net += Math.Max(0f, Math.Min(r.Flow + Math.Max(0f, r.Seep), Math.Max(0f, r.Space) + Math.Max(0f, r.Pump)) - Math.Max(0f, r.Pump)); }
            return net > 0f && (f.ToHeavy > 0f ? f.ToHeavy / net : f.SinkSeconds) < ends;
        }
    }
}
