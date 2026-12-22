// 2.23.0 K1 (SPEC-2.23.0 §1): the arithmetic of a power system: enough or not, why not, and the cheapest set of generators
// that covers a shortage. Pure: BCL only; Logistics/HomeLoop/StationPower gathers the numbers from the game.
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>What is the matter with a power system (one verdict: the first that applies, see <see cref="PowerBook.Judge"/>).</summary>
    internal enum PowerVerdict
    {
        /// <summary>The sources cover the load.</summary>
        Fine = 0,
        /// <summary>Enough for the devices, not for the batteries charging on the same grid as well.</summary>
        RechargeHeavy,
        /// <summary>A power device or an important load has no power wire at all.</summary>
        Unwired,
        /// <summary>A source is broken, or has fuel and gives nothing.</summary>
        Broken,
        /// <summary>A source has no fuel.</summary>
        NoFuel,
        /// <summary>Not enough even with every source running.</summary>
        Undersized,
    }

    /// <summary>One power system's numbers (kW; stored: kW·min).</summary>
    internal struct PowerFacts
    {
        /// <summary>The most the sources running now can give.</summary>
        public float Running;
        /// <summary>The most the sources without fuel would give.</summary>
        public float Dry;
        /// <summary>The most the broken or stopped sources would give.</summary>
        public float Down;
        /// <summary>The most the sources without a power wire would give.</summary>
        public float Loose;
        /// <summary>What the devices draw, the batteries' charging left out.</summary>
        public float Load;
        /// <summary>What the batteries draw to charge.</summary>
        public float Recharge;
        /// <summary>What the batteries hold.</summary>
        public float Stored;
        /// <summary>How many of the station's own sources have no fuel, are broken or stopped, or have no power wire.</summary>
        public int DryCount, DownCount, LooseCount;
        /// <summary>How many batteries and important loads have no power wire.</summary>
        public int LooseDevices;
        /// <summary>Some grid has enough for its devices, not for its batteries' charging as well (<see cref="PowerBook.Crowded"/>).</summary>
        public bool Crowded;
    }

    /// <summary>One kind of source that can be bought: its power, its price, how many may still be placed.</summary>
    internal readonly struct PowerOption
    {
        /// <summary>The most one gives (kW).</summary>
        public readonly float Kw;
        /// <summary>What one costs (marks, its materials' price included).</summary>
        public readonly float Cost;
        /// <summary>How many more may be placed.</summary>
        public readonly int Max;

        /// <summary>An option.</summary>
        public PowerOption(float kw, float cost, int max)
        {
            Kw = kw;
            Cost = cost;
            Max = max;
        }
    }

    /// <summary>The rules on <see cref="PowerFacts"/>.</summary>
    internal static class PowerBook
    {
        /// <summary>APPROX: a load this much above the supply is a shortage (the starved diagnosis' own margin, A18).</summary>
        public const float Slack = 1.02f;
        /// <summary>Differences up to this (kW) are nothing.</summary>
        private const float Trifle = 1f;
        /// <summary>The search for the cheapest set looks at no more kinds than this (the cheapest per kW first).</summary>
        private const int MostKinds = 6;

        /// <summary><paramref name="need"/> is more than <paramref name="supply"/> can give.</summary>
        public static bool Above(float need, float supply) => need > supply * Slack + Trifle;

        /// <summary>
        /// One grid has enough for its devices and too little for its batteries' charging as well. A battery that is the only
        /// way from a generator to the devices sits on the generator's grid alone (no devices there): charging it less would
        /// starve them, so that grid is never crowded.
        /// </summary>
        public static bool Crowded(float running, float load, float recharge) =>
            load > Trifle && recharge > Trifle && !Above(load, running) && Above(load + recharge, running);

        /// <summary>
        /// The verdict and the kW missing (0 unless <see cref="PowerVerdict.Undersized"/>). Too little now: Undersized when even
        /// everything together isn't enough, else what would close the gap: fuel, then a repair, then a wire. Enough now: the
        /// batteries' charging, then what is out of use anyway.
        /// </summary>
        public static PowerVerdict Judge(in PowerFacts f, out float shortKw)
        {
            shortKw = 0f;
            if (Above(f.Load, f.Running))
            {
                float all = f.Running + f.Dry + f.Down + f.Loose;
                if (Above(f.Load, all))
                {
                    shortKw = f.Load - all;
                    return PowerVerdict.Undersized;
                }
                if (f.Dry > 0f && !Above(f.Load, f.Running + f.Dry)) { return PowerVerdict.NoFuel; }
                return f.Down > 0f && !Above(f.Load, f.Running + f.Dry + f.Down) ? PowerVerdict.Broken : PowerVerdict.Unwired;
            }
            if (f.Crowded) { return PowerVerdict.RechargeHeavy; }
            if (f.LooseCount > 0 || f.LooseDevices > 0) { return PowerVerdict.Unwired; }
            if (f.DownCount > 0) { return PowerVerdict.Broken; }
            return f.DryCount > 0 ? PowerVerdict.NoFuel : PowerVerdict.Fine;
        }

        /// <summary>Minutes the batteries cover what the sources don't (infinite: nothing missing; 0: nothing stored).</summary>
        public static float BatteryMinutes(in PowerFacts f) =>
            f.Load <= f.Running ? float.PositiveInfinity : Math.Max(0f, f.Stored) / (f.Load - f.Running);

        /// <summary>
        /// The cheapest numbers of each option that together cover <paramref name="shortKw"/> (null: they can't). A small exact
        /// search: at most <see cref="MostKinds"/> kinds, cut off as soon as a branch costs more than the best set so far.
        /// </summary>
        public static int[] Cheapest(IReadOnlyList<PowerOption> options, float shortKw)
        {
            if (options == null || shortKw <= 0f) { return null; }
            var order = new List<int>();
            for (int i = 0; i < options.Count; i++)
            {
                if (options[i].Kw > 0f && options[i].Max > 0) { order.Add(i); }
            }
            order.Sort((a, b) =>
            {
                int byPrice = (options[a].Cost / options[a].Kw).CompareTo(options[b].Cost / options[b].Kw);
                return byPrice != 0 ? byPrice : a.CompareTo(b);
            });
            if (order.Count > MostKinds) { order.RemoveRange(MostKinds, order.Count - MostKinds); }
            var counts = new int[options.Count];
            int[] best = null;
            float bestCost = float.PositiveInfinity;
            Try(options, order, 0, shortKw, 0f, counts, ref best, ref bestCost);
            return best;
        }

        /// <summary>Every sensible number of the kind at <paramref name="at"/>, the most first, then the rest of the kinds.</summary>
        private static void Try(IReadOnlyList<PowerOption> options, List<int> order, int at, float left, float cost, int[] counts, ref int[] best, ref float bestCost)
        {
            if (left <= 0f)
            {
                if (cost < bestCost)
                {
                    bestCost = cost;
                    best = (int[])counts.Clone();
                }
                return;
            }
            if (at >= order.Count) { return; }
            int i = order[at];
            var o = options[i];
            // The kinds are sorted by price per kW: this one covering all that is left is the least any branch can cost.
            if (cost + left / o.Kw * o.Cost >= bestCost) { return; }
            int most = Math.Min(o.Max, (int)Math.Ceiling(left / o.Kw));
            for (int n = most; n >= 0; n--)
            {
                counts[i] = n;
                Try(options, order, at + 1, left - n * o.Kw, cost + n * o.Cost, counts, ref best, ref bestCost);
            }
            counts[i] = 0;
        }
    }
}
