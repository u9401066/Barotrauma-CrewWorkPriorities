// 2.25.2 (package F). Pure: BCL only, no game type, no clock. How many hands of a ship under fire go to its guns and how many to
// its leaks. Side-free on purpose: hands, guns that reach, rates and compartments in, the split out, so a later optional setting
// can ask it for another ship's crew. tools/replay's fight mode runs it on tools/samples/fight.tsv, searches counterexamples and
// plays it in a closed loop (inspect.ps1 fight).
// Ref R270 (idea only): vanilla's ShipCommandManager weighs its crew's jobs by an importance per kind; it knows no time left.
using System;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The balance (owner, 2026-12-23): under fire a ship loses what the attacker breaks per second against what its crew mends.
    /// While more breaks than is mended, repairs only postpone the loss; silencing the attacker ends it. Every possible split is
    /// played forward second by second (FightRepair.Play.cs); the best outcome wins whatever it costs the guns, so hands are
    /// never kept at guns when welding alone would keep the ship. Among equal outcomes the holes that would sink the ship before
    /// the fight ends get their hands first (<see cref="FightForecast.Owes"/>), then the split decides that gives the most ship
    /// per second of fight. One gun stays manned with <see cref="FloorHands"/> hands or more unless giving it up changes the outcome.
    /// </summary>
    internal static partial class FightRepair
    {
        /// <summary>With this many hands or more one gun stays manned.</summary>
        public const int FloorHands = 3;
        /// <summary>Another gun is only sent for when the ship would also stand this many times the damage (APPROX A-25.20; the closed loop of inspect.ps1 fight): salvos pause.</summary>
        public const float Stress = 1.6f;
        /// <summary>Guns measured below this rate are taken to do nothing (APPROX A-25.20: 90 gun-seconds of trust and about 130 without effect).</summary>
        public const float Useless = 0.41f;
        /// <summary>Another gun must be this much better, and one gun fewer with the same outcome this much (no to and fro).</summary>
        public const float MoreBy = 1.05f, FewerBy = 1.5f;

        /// <summary>
        /// The most hands that may sit at guns: what the ship needs elsewhere and one for the leaks stay off (with holes: from two free
        /// hands on; without: one for whatever comes, from three). A silent attacker needs no more than the last gun.
        /// </summary>
        public static int MostGuns(in FightRepairFacts f)
        {
            int free = Math.Max(0, f.Hands - Math.Max(0, f.OtherHands)), holes = f.Holes;
            int keep = holes > 0 ? (free >= 2 ? 1 : 0) : f.Hands >= FloorHands ? 1 : 0;
            int most = Math.Max(0, Math.Min(f.GunsReach, free - keep)), floor = Math.Min(Floor(f), most);
            if (f.Attacker == FightAttacker.Silent && holes > 0) { return floor; }
            return Math.Max(floor, Math.Min(most, free - Math.Max(0, f.VitalHands)));
        }

        /// <summary>The gun kept manned as long as that doesn't decide between losing and keeping the ship: three hands, one of them free for it.</summary>
        public static int Floor(in FightRepairFacts f) =>
            f.GunsFixed == 0 && f.GunsReach > 0 && f.Hands >= FloorHands && f.Hands - Math.Max(0, f.OtherHands) >= (f.Holes > 0 ? 2 : 1) ? 1 : 0;

        /// <summary>
        /// The guns that hands beyond the holes can man (<paramref name="reach"/>: at most): one hand welds one hole, so a hand without a hole
        /// closes nothing at the leaks and is never called off a gun for them. 0 against a silent attacker.
        /// </summary>
        public static int Spare(in FightRepairFacts f, int reach) => f.Attacker == FightAttacker.Silent ? 0
            : Math.Max(0, Math.Min(reach, f.Hands - Math.Max(0, f.OtherHands) - Math.Max(0, f.Runners) - f.Holes));

        /// <summary>The forecast's split (<see cref="Forecast"/>), but a hand beyond the holes keeps its gun unless that ends worse for the ship. It keeps, it never sends: sending them too changed seats twice as often and saved no ship more (both closed loops).</summary>
        public static FightForecast Choose(in FightRepairFacts f)
        {
            var chosen = Forecast(f);
            int spare = Math.Min(Spare(f, Math.Min(f.GunsReach, f.GunsHeld)), MostGuns(f));
            if (spare <= chosen.Guns) { return chosen; }
            var more = Play(f, spare);
            return more.Outcome >= chosen.Outcome ? more : chosen;
        }

        /// <summary>
        /// The split to go to from <see cref="FightRepairFacts.GunsHeld"/> manned guns. A hand leaves a gun only when that changes the
        /// ship's outcome for the better, when it is needed for something else, or when the guns plainly do nothing.
        /// </summary>
        private static FightForecast Forecast(in FightRepairFacts f)
        {
            int most = MostGuns(f), floor = Math.Min(Floor(f), most);
            var held = Play(f, Math.Min(Math.Max(0, f.GunsHeld), most));
            var best = held;
            for (int g = 0; g <= most; g++)
            {
                if (g == held.Guns) { continue; }
                var other = Play(f, g);
                if (g > held.Guns && held.Outcome > FightOutcome.Lost && Play(Harder(f), g).Outcome < held.Outcome) { continue; }
                if (Better(other, best, held.Guns)) { best = other; }
            }
            // Lost, and the guns have had their time and shown nothing: more than the last one only takes hands off the leaks. Before
            // they had it they stay: a fight that never ends loses more ships (the closed loop) than hands off the leaks do.
            if (best.Guns > floor && best.Outcome == FightOutcome.Lost && f.Holes > 0 && f.GunRate < Useless) { return Play(f, floor); }
            // Nobody shoots any more and the ship is lost as things stand: the last gun's hand goes too when there is a hole for it.
            if (f.Attacker == FightAttacker.Silent && best.Outcome == FightOutcome.Lost && f.Holes > f.Hands - Math.Max(0, f.OtherHands) - floor) { return Play(f, 0); }
            if (best.Guns >= floor) { return best; }
            var one = Play(f, floor);
            return best.Outcome > one.Outcome ? best : one;
        }

        /// <summary>The same ship under <see cref="Stress"/> times the damage.</summary>
        private static FightRepairFacts Harder(FightRepairFacts f)
        {
            f.DamageRate *= Stress;
            return f;
        }

        /// <summary><paramref name="a"/> beats <paramref name="b"/>: a better outcome, else a clearly better score (more so when it takes a hand off a gun it holds).</summary>
        private static bool Better(in FightForecast a, in FightForecast b, int held)
        {
            if (a.Outcome != b.Outcome) { return a.Outcome > b.Outcome; }
            if (a.Owes != b.Owes) { return b.Owes; }
            return a.Score > b.Score * (a.Guns < held ? FewerBy : MoreBy);
        }

        /// <summary>What the guns have shown: <paramref name="done"/> over <paramref name="spent"/>, 0 until there is something (<paramref name="trust"/> gun-seconds of doubt).</summary>
        public static float ProvenFrom(float done, float spent, float trust) => Math.Max(0f, done) / (Math.Max(0f, spent) + Math.Max(1f, trust));

        /// <summary>
        /// Gun-seconds a manned gun really takes off the attacker per second: <paramref name="done"/> (gun-seconds' worth of it gone)
        /// over <paramref name="spent"/> (gun-seconds manned), held to 1 by <paramref name="trust"/> gun-seconds of expectation
        /// until there is evidence. Guns that do nothing count less and less, and the hands go back to the leaks.
        /// </summary>
        public static float GunRateFrom(float done, float spent, float trust) =>
            (Math.Max(0f, done) + trust) / (Math.Max(0f, spent) + Math.Max(1f, trust));
    }
}
