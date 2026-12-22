// 2.25.2 (package F). Pure: BCL only, no game type, no clock. How many hands of a ship under fire go to its guns and how many to
// its leaks. Side-free on purpose: hands, guns that reach, rates and stocks in, the split out, so a later optional setting can
// ask it for another ship's crew. tools/replay's fight mode runs it on tools/samples/fight-*.tsv (inspect.ps1 fight).
// Ref R270 (idea only): vanilla's ShipCommandManager weighs its crew's jobs by an importance per kind; it knows no time left.
using System;

namespace CrewWorkPriorities
{
    /// <summary>
    /// What <see cref="FightRepair"/> reads of one ship under fire. Water in the game's volume units, rates per second. The
    /// attacker is counted in gun-seconds: how long one gun of this ship needs to silence what is left of it.
    /// </summary>
    internal struct FightRepairFacts
    {
        /// <summary>Hands that can be put at a gun or on the leaks now (the ones already there included).</summary>
        public int Hands;
        /// <summary>Guns that reach the attacker and work, not counting <see cref="GunsFixed"/>.</summary>
        public int GunsReach;
        /// <summary>Of those, the ones manned now.</summary>
        public int GunsHeld;
        /// <summary>Guns that reach it manned by someone this rule doesn't move (a player, someone under orders).</summary>
        public int GunsFixed;
        /// <summary>People on the leaks this rule doesn't move (a player welding).</summary>
        public int MendersFixed;
        /// <summary>Hands that carry ammunition while guns are manned.</summary>
        public int Runners;
        /// <summary>Hands needed in rooms that must not be lost (at most this many are kept off the guns, the last gun aside).</summary>
        public int VitalHands;
        /// <summary>Seconds until a hand sent now sits at an unmanned gun.</summary>
        public float GunWalk;
        /// <summary>What is left of the attacker, in gun-seconds (0: not known, it never stops by itself).</summary>
        public float Attack;
        /// <summary>Gun-seconds of it one manned gun really takes per second (1: as expected; measured).</summary>
        public float GunRate;
        /// <summary>Inflow the attacker adds per second now.</summary>
        public float DamageRate;
        /// <summary>Water coming in per second now, and what the pumps take out.</summary>
        public float Inflow, Pumped;
        /// <summary>Water per second one hole lets in (its average).</summary>
        public float HoleFlow;
        /// <summary>Seconds one hand needs per hole, the way to it included.</summary>
        public float MendSeconds;
        /// <summary>Water aboard, how much more until the ship is too heavy, and until it is full (infinite: never).</summary>
        public float Water, ToHeavy, ToFull;
        /// <summary>Seconds a ship that is too heavy still has (its crush depth).</summary>
        public float SinkSeconds;
    }

    /// <summary>What becomes of the ship with one split.</summary>
    internal enum FightOutcome : byte
    {
        /// <summary>Lost before the horizon.</summary>
        Lost,
        /// <summary>Too heavy for a while, not lost.</summary>
        Heavy,
        /// <summary>Stays afloat with a margin.</summary>
        Afloat,
    }

    /// <summary>One split and its forecast.</summary>
    internal struct FightForecast
    {
        /// <summary>Hands at guns (without the fixed ones).</summary>
        public int Guns;
        /// <summary>What becomes of the ship.</summary>
        public FightOutcome Outcome;
        /// <summary>Seconds the ship lasts (at most the horizon), and until the attacker is silenced (at most <see cref="FightRepair.FightMost"/>: not in sight).</summary>
        public float Lasts, FightEnds;
        /// <summary>The worst it gets: the share of the way to being lost (0-1).</summary>
        public float Worst;
        /// <summary>A hole that would sink the ship before this fight ends has nobody on it because of the guns (the last gun aside).</summary>
        public bool Owes;
        /// <summary>Seconds of ship per second of fight: what the splits of one outcome are compared by.</summary>
        public float Score => Lasts * (1f - 0.5f * Worst) / Math.Max(1f, FightEnds);
    }

    /// <summary>
    /// The balance (owner, 2026-12-23): under fire a ship loses what the attacker breaks per second against what its crew mends.
    /// While more breaks than is mended, repairs only postpone the loss; silencing the attacker ends it. Every possible split is
    /// played forward second by second; the best outcome wins whatever it costs the guns, so hands are never kept at guns when
    /// welding alone would keep the ship. Among equal outcomes the holes that would sink the ship before the fight ends get
    /// their hands first (<see cref="FightForecast.Owes"/>), then the split decides that gives the most ship per second of
    /// fight. One gun stays manned with <see cref="FloorHands"/> hands or more unless giving it up changes the outcome.
    /// </summary>
    internal static class FightRepair
    {
        /// <summary>Seconds played forward (APPROX A-25.20): the longest fight that is worth forecasting.</summary>
        public const int Horizon = 240;
        /// <summary>A fight that would last longer than this counts as one without an end (APPROX A-25.20).</summary>
        public const int FightMost = 2 * Horizon;
        /// <summary>With this many hands or more one gun stays manned.</summary>
        public const int FloorHands = 3;
        /// <summary>The share of the way to "too heavy" that still counts as afloat (APPROX A-25.20: what is measured lags and holes are found late).</summary>
        public const float SafeShare = 0.7f;
        /// <summary>Another gun must be this much better, and one gun fewer with the same outcome this much (no to and fro).</summary>
        public const float MoreBy = 1.05f, FewerBy = 1.5f;

        /// <summary>The most hands that may sit at guns: one stays for the leaks (with holes: from two hands on; without: from three).</summary>
        public static int MostGuns(in FightRepairFacts f)
        {
            int keep = f.Inflow > 0f ? (f.Hands >= 2 ? 1 : 0) : f.Hands >= FloorHands ? 1 : 0;
            int most = Math.Min(f.GunsReach, f.Hands - keep);
            int floor = Floor(f);
            return Math.Max(0, Math.Max(Math.Min(most, f.Hands - Math.Max(0, f.VitalHands)), Math.Min(floor, most)));
        }

        /// <summary>The guns kept manned as long as that doesn't decide between losing and keeping the ship.</summary>
        public static int Floor(in FightRepairFacts f) => f.GunsFixed == 0 && f.GunsReach > 0 && f.Hands >= FloorHands ? 1 : 0;

        /// <summary>
        /// The split to go to from <see cref="FightRepairFacts.GunsHeld"/> manned guns. A hand leaves a gun only when that changes the ship's
        /// outcome for the better, when there is no gun for it any more, or when the guns plainly do nothing.
        /// </summary>
        public static FightForecast Choose(in FightRepairFacts f)
        {
            int most = MostGuns(f), floor = Math.Min(Floor(f), most);
            var held = Play(f, Math.Min(Math.Max(0, f.GunsHeld), most));
            var best = held;
            for (int g = 0; g <= most; g++)
            {
                if (g == held.Guns) { continue; }
                var other = Play(f, g);
                if (Better(other, best, held.Guns)) { best = other; }
            }
            if (best.Guns >= floor) { return best; }
            var one = Play(f, floor);
            return best.Outcome > one.Outcome ? best : one;
        }

        /// <summary><paramref name="a"/> beats <paramref name="b"/>: a better outcome, else a clearly better score (more so when it takes a hand off a gun it holds).</summary>
        private static bool Better(in FightForecast a, in FightForecast b, int held)
        {
            if (a.Outcome != b.Outcome) { return a.Outcome > b.Outcome; }
            if (a.Owes != b.Owes) { return b.Owes; }
            return a.Score > b.Score * (a.Guns < held ? FewerBy : MoreBy);
        }

        /// <summary>The ship played forward second by second with <paramref name="guns"/> hands at its guns; they go to the leaks once the attacker is silent.</summary>
        public static FightForecast Play(in FightRepairFacts f, int guns)
        {
            float attack = f.Attack, inflow = Math.Max(0f, f.Inflow), water = 0f, worst = 0f;
            float flow = Math.Max(1f, f.HoleFlow), perHand = flow / Math.Max(1f, f.MendSeconds);
            float sink = Math.Max(1f, f.SinkSeconds), full = Math.Max(1f, f.ToFull);
            bool endless = !(attack > 0f), light = true;
            float ends = EndsAt(f, guns);
            int heavy = 0, held = Math.Min(guns, Math.Max(0, f.GunsHeld)), runners = guns + f.GunsFixed > 0 ? Math.Max(0, f.Runners) : 0;
            var result = new FightForecast { Guns = guns, Lasts = Horizon, Outcome = FightOutcome.Lost };
            int first = f.MendersFixed + Math.Max(0, f.Hands - guns - runners);
            float kills = f.Inflow > f.Pumped ? Math.Min(f.ToHeavy, f.ToFull) / (f.Inflow - f.Pumped) : float.PositiveInfinity;
            for (int t = 1; t <= Horizon; t++)
            {
                bool over = !endless && attack <= 0f;
                if (!over && !endless)
                {
                    attack -= Math.Max(0f, f.GunRate) * (f.GunsFixed + (t > f.GunWalk ? guns : held));
                }
                float breaks = over ? 0f : endless ? f.DamageRate : f.DamageRate * Math.Max(0f, attack) / f.Attack;
                int menders = f.MendersFixed + Math.Max(0, f.Hands - guns - runners) + (over ? guns + runners : 0);
                // No more hands than holes; the last one is one hand's.
                float mended = Math.Min(menders, (float)Math.Ceiling(inflow / flow)) * perHand;
                inflow = Math.Max(0f, inflow + breaks - mended);
                water = Math.Max(-Math.Max(0f, f.Water), water + inflow - Math.Max(0f, f.Pumped));
                if (water >= f.ToHeavy) { heavy++; } else { heavy = 0; }
                if (water >= f.ToHeavy * SafeShare) { light = false; }
                worst = Math.Max(worst, Math.Max(water / full, heavy / sink));
                if (water >= f.ToFull || heavy >= f.SinkSeconds)
                {
                    result.Lasts = t;
                    result.FightEnds = ends;
                    result.Owes = Owes(f, guns, first, kills, ends);
                    result.Worst = 1f;
                    return result;
                }
            }
            result.FightEnds = ends;
            result.Owes = Owes(f, guns, first, kills, ends);
            result.Worst = Math.Min(1f, Math.Max(0f, worst));
            result.Outcome = light ? FightOutcome.Afloat : FightOutcome.Heavy;
            return result;
        }

        /// <summary>When the attacker is silent with this many guns (the walk to the unmanned ones included).</summary>
        private static float EndsAt(in FightRepairFacts f, int guns)
        {
            float all = Math.Max(0f, f.GunRate) * (f.GunsFixed + guns);
            if (!(f.Attack > 0f) || all <= 0f) { return FightMost; }
            float before = Math.Max(0f, f.GunRate) * (f.GunsFixed + Math.Min(guns, Math.Max(0, f.GunsHeld))) * Math.Max(0f, f.GunWalk);
            float seconds = f.Attack <= before ? f.Attack / before * f.GunWalk : f.GunWalk + (f.Attack - before) / all;
            return Math.Min(FightMost, Math.Max(1f, seconds));
        }

        /// <summary>Guns beyond the last one while a hole nobody is on sinks the ship (<paramref name="kills"/> s) before the fight <paramref name="ends"/>.</summary>
        private static bool Owes(in FightRepairFacts f, int guns, int menders, float kills, float ends) =>
            guns > Floor(f) && kills < ends && menders < (int)Math.Ceiling(f.Inflow / Math.Max(1f, f.HoleFlow));

        /// <summary>
        /// Gun-seconds a manned gun really takes off the attacker per second: <paramref name="done"/> (gun-seconds' worth of it gone)
        /// over <paramref name="spent"/> (gun-seconds manned), held to 1 by <paramref name="trust"/> gun-seconds of expectation
        /// until there is evidence. Guns that do nothing count less and less, and the hands go back to the leaks.
        /// </summary>
        public static float GunRateFrom(float done, float spent, float trust) =>
            (Math.Max(0f, done) + trust) / (Math.Max(0f, spent) + Math.Max(1f, trust));
    }
}
