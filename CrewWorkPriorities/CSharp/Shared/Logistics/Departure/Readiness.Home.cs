using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 2.22.1 (departure, SPEC §8.3): docked at our station, the readiness list also says what home can't fill
    /// (「家裡補不到：…」, the stock targets' stuck gaps and the station spares the sub can't give: a problem, bought or
    /// decided by a player) and what the home loop is still filling (「補給中：潛水衣 6/9（正在做 1）」: information, not a
    /// problem, it is being done). Only-report, like the rest of the list. 2.26.2: what the station itself lacks is no
    /// problem of the departure's while its manager speaks for it (<see cref="Household.HasVoice"/>).
    /// </summary>
    internal static partial class Readiness
    {
        /// <summary>The gaps read for the list (both sides).</summary>
        private static readonly List<StockGap> homeGaps = new List<StockGap>();

        /// <summary>The home lines (text, is a problem); none away from home (2.22.9: &lt;HomeFixes departure&gt; retired, always on).</summary>
        internal static List<(string Line, bool Problem)> HomeLines()
        {
            var lines = new List<(string, bool)>();
            if (!HomeScope.Joined || HomeScope.Station == null) { return lines; }
            homeGaps.Clear();
            StockTargets.Gaps(HomeSide.Sub, homeGaps);
            int aboard = homeGaps.Count;
            StockTargets.Gaps(HomeSide.Station, homeGaps);
            var stuck = Stuck(homeGaps.Take(aboard));
            var ashore = Stuck(homeGaps.Skip(aboard));
            ashore.AddRange(Harbor.SpareLines.Where(l => l.Stuck.Length > 0).Select(l => $"哨站{l.Name} {l.Have}/{l.Target}（{l.Stuck}）"));
            if (!Household.HasVoice)
            {
                stuck.AddRange(ashore);
                ashore.Clear();
            }
            if (stuck.Count > 0) { lines.Add((NotAtHome(stuck), true)); }
            if (ashore.Count > 0) { lines.Add((NotAtHome(ashore), false)); }
            var filling = homeGaps.Where(g => g.Missing > 0 && !g.Stuck).Select(g => $"{Label(g)} {g.Have}/{g.Want}{Working(g)}").ToList();
            filling.AddRange(Harbor.SpareLines.Where(l => l.Stuck.Length == 0 && l.Have < l.Target).Select(l => $"哨站{l.Name} {l.Have}/{l.Target}"));
            if (filling.Count > 0) { lines.Add(($"補給中：{string.Join("、", filling.Take(6))}{(filling.Count > 6 ? $" 等 {filling.Count} 項" : "")}", false)); }
            return lines;
        }

        /// <summary>The gaps home can't fill, in words.</summary>
        private static List<string> Stuck(IEnumerable<StockGap> gaps) =>
            gaps.Where(g => g.Stuck).Select(g => g.Lack.Length > 0 ? $"{Label(g)}（{g.Lack}）" : $"{Label(g)} {g.Have}/{g.Want}").ToList();

        /// <summary>The line of what home can't fill (the first six).</summary>
        private static string NotAtHome(List<string> stuck) => $"家裡補不到：{string.Join("、", stuck.Take(6))}{(stuck.Count > 6 ? $" 等 {stuck.Count} 項" : "")}";

        /// <summary>A gap's words (its label, else its kind).</summary>
        private static string Label(StockGap g) => g.Target.Label.Length > 0 ? g.Target.Label : g.Target.Kind.ToString();

        /// <summary>"（正在做 1）" / "（在搬 2）": the home jobs open for this target (matched by its label), "" when none.</summary>
        private static string Working(StockGap g)
        {
            if (g.Target.Label.Length == 0) { return ""; }
            var jobs = HomeJobs.All.Where(j => j.Offer.Label.Contains(g.Target.Label)).ToList();
            int crafting = jobs.Count(j => HomeTasks.Of(j.Offer.Key) == HomeTask.Craft);
            int moving = jobs.Count - crafting;
            return crafting > 0 ? $"（正在做 {crafting}）" : moving > 0 ? $"（在搬 {moving}）" : "";
        }
    }
}
