// The crew simulator: parameter sets against the present one. Every set is dealt the same evening (the dice depend on the seed and on
// what, where and when, not on how many tasks there were before), so the differences are taken evening by evening; a difference counts
// when it is well beyond its own scatter. Many figures and sets are looked at together, so "clear" asks for three standard errors, not
// two, for better and for worse alike: one of the seven deciding figures is two standard errors worse by chance in about every sixth set.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>The comparison of parameter sets.</summary>
    internal static partial class Sim
    {
        /// <summary>Standard errors from which a difference is called clear, and from which it is called a hint.</summary>
        private const double Clear = 3.0, Hint = 2.0;
        /// <summary>One situation speaks against a set from this many standard errors on, or from fewer when the change is over a tenth of the present value.</summary>
        private const double Against = 2.5, AgainstLarge = 1.4, Large = 0.1;

        /// <summary>One figure's difference to the present parameters over the paired evenings.</summary>
        private readonly struct Shift
        {
            /// <summary>The mean difference, its standard errors from zero, evenings it is higher and lower.</summary>
            public readonly double Mean, Errors;
            public readonly int Higher, Lower;

            /// <summary>The paired difference of two lists (evenings without the figure in either are left out).</summary>
            public Shift(IEnumerable<(double Now, double Set)> pairs)
            {
                var d = pairs.Where(p => !double.IsNaN(p.Now) && !double.IsNaN(p.Set)).Select(p => p.Set - p.Now).ToList();
                (Mean, Errors) = (0, 0);
                (Higher, Lower) = (d.Count(x => x > 1e-9), d.Count(x => x < -1e-9));
                if (d.Count < 2) { return; }
                double mean = d.Average(), scatter = Math.Sqrt(d.Sum(x => (x - mean) * (x - mean)) / (d.Count - 1) / d.Count);
                Mean = mean;
                Errors = scatter > 0 ? mean / scatter : mean == 0 ? 0 : double.PositiveInfinity * Math.Sign(mean);
            }

            /// <summary>Better (above 0) or worse by this many standard errors.</summary>
            public double Gain(SimFigure f) => Errors * f.Good;
        }

        /// <summary>The sets against "now": per situation and over all of them, with the spread and a verdict.</summary>
        private static int Compare(Dictionary<string, string> options, List<SimTuning> sets)
        {
            if (sets.Count == 0) { return Fail("compare what?"); }
            int seeds = Whole(options, "seeds", 24), from = Whole(options, "from", 1);
            if (seeds < 8) { return Fail("a comparison needs at least 8 seeds: one evening says nothing"); }
            var situations = Situations(options, "played,small,large", "10,4,16", "1222,1218,1218x3");
            sets.Insert(0, new SimTuning());
            var clock = Stopwatch.StartNew();
            var all = Play(sets, situations, from, seeds);
            Console.WriteLine($"SIM compare: {sets.Count} sets x {situations.Count} situations x {seeds} seeds ({from}-{from + seeds - 1}), {situations[0].Legs.Sum(l => l.Minutes):0}-minute evenings, {clock.Elapsed.TotalSeconds:0} s");
            for (int s = 0; s < situations.Count; s++) { Console.WriteLine($"  {(char)('A' + s)}: {situations[s].Words}"); }
            if (!Paired(all[0], situations, from)) { return 1; }
            Console.WriteLine($"\n  now{"",-36} {string.Join(" ", situations.Select((_, s) => $"{(char)('A' + s),16}"))}   (mean, and where 8 of 10 evenings lie)");
            foreach (var f in SimFigure.All)
            {
                Console.WriteLine($"  {f.Name,-38} {string.Join(" ", situations.Select((_, s) => $"{Spread(all[0][s].Select(f.Of).Where(x => !double.IsNaN(x)).ToList(), f.Format),16}"))}");
            }
            for (int i = 1; i < sets.Count; i++) { Verdict(sets[i], all[0], all[i], situations); }
            if (Whole(options, "kinds", 0, 0) > 0)
            {
                for (int i = 0; i < sets.Count; i++) { Console.Write($"\n  {sets[i].Name}, all situations:"); Kinds(all[i].SelectMany(m => m).ToList()); }
            }
            Foot();
            return 0;
        }

        /// <summary>
        /// The premise of the comparison, tried each time on the first seeds: the present parameters with other task numbers (SimTuning.Sham) must
        /// play the same evenings to the last figure. If not, chance hangs on something the crew's doings change, and every difference below is noise.
        /// </summary>
        private static bool Paired(SimMeter[][] now, IReadOnlyList<SimOptions> situations, int from)
        {
            int seeds = Math.Min(4, now[0].Length), moved = 0;
            var sham = Play(new[] { SimTuning.Sham() }, situations, from, seeds)[0];
            for (int s = 0; s < situations.Count; s++)
            {
                for (int i = 0; i < seeds; i++) { moved += SimFigure.All.Any(f => !f.Of(now[s][i]).Equals(f.Of(sham[s][i]))) ? 1 : 0; }
            }
            Console.WriteLine($"  Dealt the same: a set that only numbers its tasks otherwise moved {moved} of {situations.Count * seeds} evenings{(moved == 0 ? "" : ". NOT PAIRED: chance hangs on what the crew does (SimTask.Luck, SimDice); no comparison is worth reading")}");
            return moved == 0;
        }

        /// <summary>"12.3 (8-20)".</summary>
        private static string Spread(List<double> v, string format) => v.Count == 0 ? "-" : $"{Number(v.Average(), format)} ({Number(At(v, 0.1), "0.#")}-{Number(At(v, 0.9), "0.#")})";

        /// <summary>One set's table and what it amounts to.</summary>
        private static void Verdict(SimTuning set, SimMeter[][] now, SimMeter[][] mine, IReadOnlyList<SimOptions> situations)
        {
            Console.WriteLine($"\n  {set.Name}: change against now, evening by evening{"",-3} (** clear, * a hint; good + or bad -)");
            Console.WriteLine($"  {"",-38} {"all",18} {"evenings +/-",13} {string.Join(" ", situations.Select((_, s) => $"{(char)('A' + s),12}"))}");
            int better = 0, hints = 0, moved = 0;
            var worse = new List<string>();
            var perhaps = new List<string>();
            foreach (var f in SimFigure.All)
            {
                IEnumerable<(double, double)> Pairs(int s) => now[s].Zip(mine[s], (a, b) => (f.Of(a), f.Of(b)));
                var all = new Shift(Enumerable.Range(0, situations.Count).SelectMany(Pairs));
                var each = Enumerable.Range(0, situations.Count).Select(s => new Shift(Pairs(s))).ToList();
                Console.WriteLine($"  {f.Name,-38} {Mark(all, f),18} {all.Higher + "/" + all.Lower,13} {string.Join(" ", each.Select(x => $"{Mark(x, f),12}"))}");
                moved += all.Higher + all.Lower;
                if (!f.Decides) { continue; }
                if (all.Gain(f) >= Clear) { better++; } else if (all.Gain(f) >= Hint) { hints++; }
                if (all.Gain(f) <= -Clear) { worse.Add(f.Name); } else if (all.Gain(f) <= -Hint) { perhaps.Add(f.Name); }
                for (int s = 0; s < each.Count; s++)
                {
                    var were = now[s].Select(f.Of).Where(x => !double.IsNaN(x)).ToList();
                    bool large = were.Count > 0 && Math.Abs(each[s].Mean) > Large * Math.Abs(were.Average());
                    if (each[s].Gain(f) > (large ? -AgainstLarge : -Against)) { continue; }
                    perhaps.Add($"{f.Name} in {(char)('A' + s)}");
                }
            }
            string words = moved == 0 ? "changes nothing at all here: the simulator can't judge it (what it acts on is missing or a stand-in)"
                : better > 0 && worse.Count + perhaps.Count == 0 ? "CLEARLY BETTER here: check it with other seeds (--from) before believing it"
                : (worse.Count > 0 ? $"{(better > 0 ? $"a trade: better in {better} of the deciding figures, but worse" : "WORSE")} in {string.Join(", ", worse)}"
                    : better > 0 ? $"better in {better} of the deciding figures" : hints > 0 ? "no clear difference (a hint of better)" : "no clear difference")
                + (perhaps.Count > 0 ? $"; perhaps worse, perhaps chance (try other seeds): {string.Join(", ", perhaps)}" : "");
            Console.WriteLine($"  => {set.Name}: {words}");
        }

        /// <summary>"-1.23 +**": the change and whether it is good.</summary>
        private static string Mark(Shift x, SimFigure f)
        {
            string stars = Math.Abs(x.Errors) >= Clear ? "**" : Math.Abs(x.Errors) >= Hint ? "*" : "";
            string way = stars == "" || f.Good == 0 ? "" : x.Gain(f) > 0 ? " +" : " -";
            return $"{(x.Mean > 0 ? "+" : "")}{Number(x.Mean, f.Format)}{way}{stars}";
        }
    }
}
