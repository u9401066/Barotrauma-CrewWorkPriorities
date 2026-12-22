// 2.23.0 K1 (reviews of the 12-21 round): what reaches each grid of our station. A relay gives only at its output, at most its
// MaxPower (Ref R213); a battery passes on for good only what it is charged with (Ref R212: "負載 510 > 供電 252" behind a battery
// charging at 50 % of 500 kW). Both are links of one net that Domain/Home/PowerNet solves; every question here (what is missing,
// would fuel do, is the battery in the way, which charging rate does) is that same solve with other numbers.
using Barotrauma;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>The station's power: the net between the grids.</summary>
    internal static partial class StationPower
    {
        /// <summary>
        /// What the net delivers. <paramref name="full"/>: with the dry and stopped sources running. <paramref name="set"/>: the
        /// batteries' settings (null: as they are). <paramref name="free"/>: as if the batteries were wires.
        /// <paramref name="charging"/>: the batteries draw their charging on top of the devices and give it on.
        /// </summary>
        private static PowerFlow Flow(bool full, Func<Link, float> set = null, bool free = false, bool charging = false)
        {
            var supply = new float[parts.Count];
            var load = new float[parts.Count];
            foreach (var p in parts)
            {
                supply[p.Index] = p.Running + (full ? p.Dry + p.Down : 0f);
                load[p.Index] = p.Load + (charging ? Charging(p, set) : 0f);
            }
            var ways = new PowerLink[links.Count];
            for (int i = 0; i < links.Count; i++)
            {
                var l = links[i];
                if (l.In == null || l.Out == null || l.In == l.Out) { continue; }
                float most = !l.Battery ? l.Most : free ? NoLimit : Math.Min(l.Rate(set?.Invoke(l) ?? l.Set), l.Most / l.Efficiency);
                if (l.Battery && charging)
                {
                    float draw = Draws(l, set);
                    supply[l.Out.Index] += Math.Min(l.Most, draw * l.Efficiency);
                    most -= draw;
                }
                ways[i] = new PowerLink(l.In.Index, l.Out.Index, most, free ? 1f : l.Efficiency);
            }
            return PowerNet.Solve(supply, load, ways);
        }

        /// <summary>
        /// What a battery draws for good (kW): as measured (a full one draws nothing), or its whole rate at a setting; with both
        /// sides on one grid only the loss, the rest it gives back.
        /// </summary>
        private static float Draws(Link l, Func<Link, float> set) => l.In == l.Out ? l.Draw * (1f - l.Efficiency) : set == null ? l.Draw : l.Rate(set(l));

        /// <summary>What the batteries on a grid draw (kW).</summary>
        private static float Charging(Part p, Func<Link, float> set = null) => links.Where(l => l.Battery && l.In == p).Sum(l => Draws(l, set));

        /// <summary>The station's grids that hang together, each such set with its numbers.</summary>
        private static List<PowerSystem> Solve()
        {
            var systems = new List<PowerSystem>();
            if (!parts.Any(p => p.Matters)) { return systems; }
            var now = Flow(full: false);
            var seen = new HashSet<Part>();
            foreach (var first in parts.Where(p => p.Matters))
            {
                if (seen.Contains(first)) { continue; }
                var set = Reached(first, down: true);
                seen.UnionWith(set);
                systems.Add(Build(set, now));
            }
            return systems;
        }

        /// <summary>The grids that feed <paramref name="from"/>, itself included; with <paramref name="down"/> everything that hangs together with it.</summary>
        private static HashSet<Part> Reached(Part from, bool down = false)
        {
            var set = new HashSet<Part> { from };
            var open = new Queue<Part>(set);
            while (open.Count > 0)
            {
                var p = open.Dequeue();
                foreach (var l in links)
                {
                    if (l.In == null || l.Out == null) { continue; }
                    if (l.Out == p && set.Add(l.In)) { open.Enqueue(l.In); }
                    if (down && l.In == p && set.Add(l.Out)) { open.Enqueue(l.Out); }
                }
            }
            return set;
        }

        /// <summary>One set's numbers: its shortest grid with all that feeds it, else the station's grids with what feeds them.</summary>
        private static PowerSystem Build(HashSet<Part> set, PowerFlow now)
        {
            var s = new PowerSystem();
            foreach (var p in set) { s.Loads.UnionWith(p.Loads); }
            Part tight = null;
            var answered = new HashSet<Part>();
            foreach (var p in set)
            {
                // A grid of the docked sub counts only while ours feeds it: then its shortage draws on our sources.
                if (!Lacks(p, now) || (!p.Matters && !Reached(p).Any(q => q.Matters))) { continue; }
                if (Answered(p))
                {
                    // What it draws is no shortage of the rest either.
                    answered.Add(p);
                    s.Others = true;
                    continue;
                }
                if (tight == null || p.Load - now.Got[p.Index] > tight.Load - now.Got[tight.Index]) { tight = p; }
            }
            var scope = tight != null ? Reached(tight) : new HashSet<Part>(set.Where(p => p.Matters && !answered.Contains(p)).SelectMany(p => Reached(p)));
            foreach (var p in scope) { Add(s, p); }
            // What the grids outside draw on these sources.
            for (int i = 0; i < links.Count; i++)
            {
                var l = links[i];
                if (l.In != null && l.Out != null && scope.Contains(l.In) && !scope.Contains(l.Out)) { s.Facts.Load += now.Drawn[i]; }
            }
            // What a changed setting must not take away: the grids of ours that have enough now.
            var kept = set.Where(p => p.Matters && !Lacks(p, now)).ToList();
            if (tight != null) { Tight(s, tight, scope, kept, now); }
            else { Crowd(s, set, kept); }
            return s;
        }

        /// <summary>Its devices get less than they draw.</summary>
        private static bool Lacks(Part p, PowerFlow flow) => PowerBook.Above(p.Load, flow.Got[p.Index]);

        /// <summary>
        /// Nothing feeds it, and the starved diagnosis names a broken box, an open relay or a switch on the way: those have their
        /// own answers (a repair, a question, nothing), and "run a wire" would be wrong.
        /// </summary>
        private static bool Answered(Part p) => Reached(p).All(q => q.Sources <= 0f) &&
            p.Loads.Any(i => DamageControl.CauseOf(i) is StarvedCause.BrokenLink or StarvedCause.RelayOpen or StarvedCause.SwitchedOff);

        /// <summary>A grid into the system's numbers.</summary>
        private static void Add(PowerSystem s, Part p)
        {
            s.Facts.Running += p.Running;
            s.Facts.Dry += p.Dry;
            s.Facts.Down += p.Down;
            s.Facts.Load += p.Load;
            s.Facts.Recharge += Charging(p);
            s.Facts.DryCount += p.DryCount;
            s.Facts.DownCount += p.DownCount;
            s.Dry.AddRange(p.DryItems);
            s.Down.AddRange(p.DownItems);
            s.PlayersReactors.AddRange(p.PlayersReactors);
            foreach (var o in p.Optional)
            {
                s.Optional.TryGetValue(o.Key, out var had);
                s.Optional[o.Key] = (had.Kw + o.Value.Kw, had.Count + o.Value.Count);
            }
        }

        /// <summary>The shortest grid: what is missing, what with every source running, and what is in the way.</summary>
        private static void Tight(PowerSystem s, Part tight, HashSet<Part> scope, List<Part> kept, PowerFlow now)
        {
            var full = Flow(full: true);
            s.Facts.TightLoad = tight.Load;
            s.Facts.TightSupply = now.Got[tight.Index];
            s.Facts.TightFull = full.Got[tight.Index];
            s.TightLoads.AddRange(tight.Loads.Where(i => i.Submarine == HomeScope.Station));
            s.Drained = !tight.Ours;
            s.Vague = scope.Any(p => p.Vague);
            s.NoWire = tight.Loads.Any(i => DamageControl.CauseOf(i) == StarvedCause.NoSource);
            s.BrokenBoxes.AddRange(brokenBoxes);
            var elsewhere = parts.Where(p => p.Matters && !scope.Contains(p)).ToList();
            s.SpareKw = elsewhere.Sum(p => Math.Min(p.OwnRunning, now.Left[p.Index]));
            s.Cut = scope.All(p => p.Sources <= 0f) && elsewhere.Any(p => p.Sources > 0f);
            s.TightMinutes = PowerBook.BatteryMinutes(links.Where(l => l.Battery && l.Out == tight).Sum(l => l.Usable), tight.Load - now.Got[tight.Index]);
            if (!Lacks(tight, full)) { return; }
            // Short with everything running: do the batteries hold it back? As wires they would bring more.
            var banks = links.Where(l => l.Battery && l.In != null && l.Out != null && l.In != l.Out && scope.Contains(l.Out)).ToList();
            if (banks.Count > 0 && PowerBook.Above(Flow(full: true, free: true).Got[tight.Index], full.Got[tight.Index]))
            {
                s.Batteries.AddRange(banks.OrderByDescending(l => l.Out == tight).Select(l => l.Item));
                s.SetPercent = (int)Math.Round(100f * banks.Average(l => l.Set));
                s.RatePercent = RateFor(tight, kept, banks);
                return;
            }
            for (int i = 0; i < links.Count; i++)
            {
                var l = links[i];
                if (l.Battery || l.Most >= NoLimit || !scope.Contains(l.Out) || full.Drawn[i] < l.Most - 1f) { continue; }
                (s.Relay, s.RelayKw) = (l.Item, l.Most);
            }
        }

        /// <summary>
        /// The first setting (%, in tens as vanilla has them) with which these batteries feed the grid; 0: none above today's, or
        /// it would starve another grid of ours.
        /// </summary>
        private static int RateFor(Part tight, List<Part> kept, List<Link> banks)
        {
            for (int percent = 10; percent <= 100; percent += 10)
            {
                Func<Link, float> set = l => banks.Contains(l) ? Math.Max(l.Set, percent / 100f) : l.Set;
                if (banks.All(l => l.Set * 100f >= percent - 0.5f) || Lacks(tight, Flow(full: true, set))) { continue; }
                return Fits(set, kept, full: true) ? percent : 0;
            }
            return 0;
        }

        /// <summary>With the batteries at these settings the <paramref name="kept"/> grids still have enough, for their devices and the charging on them.</summary>
        private static bool Fits(Func<Link, float> set, List<Part> kept, bool full)
        {
            var flow = Flow(full, set, charging: true);
            return kept.All(p => p.Load <= 0f || !PowerBook.Above(p.Load + Charging(p, set), flow.Got[p.Index]));
        }

        /// <summary>
        /// Nothing is short but for the charging: the grid of ours that lacks most with it, and the highest common setting of the
        /// batteries (in tens) that leaves every grid enough, the ones behind them included (-1: there is none).
        /// </summary>
        private static void Crowd(PowerSystem s, HashSet<Part> set, List<Part> kept)
        {
            var all = links.Where(l => l.Battery && l.In != l.Out && l.In != null && set.Contains(l.In) && l.Draw > 0f).ToList();
            if (all.Count == 0) { return; }
            var flow = Flow(full: false, charging: true);
            Part worst = null;
            float most = 0f;
            foreach (var p in kept)
            {
                float need = p.Load + Charging(p), missing = need - flow.Got[p.Index];
                if (p.Load <= 0f || !PowerBook.Above(need, flow.Got[p.Index]) || missing <= most) { continue; }
                (worst, most) = (p, missing);
            }
            if (worst == null) { return; }
            var banks = all.Where(l => l.In == worst).ToList();
            if (banks.Count == 0) { banks = all; }
            s.Facts.Crowded = true;
            (s.CrowdRunning, s.CrowdLoad, s.CrowdRecharge) = (flow.Got[worst.Index], worst.Load, Charging(worst));
            s.CrowdBatteries.AddRange(banks.Select(l => l.Item));
            for (int percent = 90; percent >= 0; percent -= 10)
            {
                Func<Link, float> lower = l => banks.Contains(l) ? Math.Min(l.Set, percent / 100f) : l.Set;
                if (banks.All(l => l.Set * 100f <= percent + 0.5f) || !Fits(lower, kept, full: false)) { continue; }
                var with = Flow(full: false, lower);
                if (kept.Any(p => Lacks(p, with))) { continue; }
                s.CrowdPercent = percent;
                return;
            }
        }
    }
}
