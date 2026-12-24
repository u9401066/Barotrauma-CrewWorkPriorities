// 2.26.2 (play 12-24: 540 used-up tanks and cells lay in the station, its cabinets were full, and by rule nothing of the
// station's was ever taken apart). The owner asked for it: what is used up and can't be filled again, and the empties of a kind
// far above need, go to the deconstructor. Left alone: anything still partly full, of quality, a player's or put aside by one,
// precious, medical, a weapon, reactor rods. The arithmetic is BulkRules.ToScrap.
// Read from the content, not from names: a used-up "single-use" oxygen cell was never scrap before 2.26.2, because it carries
// the tag of the tank that some powered suits and the outpost oxygen generator top up (RefillersOf). In a pile of hundreds
// that is no way out, so the count decides here, not that rule.
using Barotrauma;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>2.26.2: the station's used-up things that go to the deconstructor.</summary>
    internal static partial class Empties
    {
        /// <summary>A piece with this much left (%) counts as ready.</summary>
        private const float ReadyFrom = 50f;
        /// <summary>What a kind without a stock target of its own is kept at.</summary>
        private const int LeastNeed = 4;

        /// <summary>The station's used-up pieces above what is kept (each until it is gone, filled again or a player's).</summary>
        private static HashSet<Item> surplus => Mine.surplus;

        /// <summary>The station's used-up things may be taken apart: &lt;HomeFixes stationscrap&gt; and scrapping itself on.</summary>
        internal static bool StationScrapOn => Fixes.StationScrap.On && Settings.Scrap != "off";

        /// <summary>A station thing that goes to the deconstructor (null of the ownership rule's veto: HomeScope.MaySalvage).</summary>
        private static bool StationSpent(Item item) => StationScrapOn && item.Condition <= 0f;

        /// <summary>It waits to be taken apart: nothing gathers it into a cabinet meanwhile (a crate of them is carried off whole).</summary>
        internal static bool WaitsForScrap(Item item) => item.Condition <= 0f && surplus.Contains(item);

        /// <summary>A crate with some of them in it: it stays where it stands until it is carried to the machine (it went back to the station's shelf and came again).</summary>
        internal static bool HoldsScrap(Item crate) => surplus.Count > 0 && crate.OwnInventory is ItemInventory inside && inside.AllItems.Any(WaitsForScrap);

        /// <summary>How many used-up things of the station wait to be taken apart (the household list).</summary>
        internal static int ScrapLeft
        {
            get
            {
                int n = 0;
                foreach (var item in surplus) { if (!item.Removed) { n++; } }
                return n;
            }
        }

        /// <summary>
        /// At a survey's start: per kind of tank, cell or bottle the station owns, how many are ready and how many used up, and which
        /// of the used-up ones are too many. The better kind is kept (quality, then price), and what is on its way already stays chosen. The
        /// station's own lying aboard count too: a crate of them the sub sailed off with goes on to the machine at the next docking.
        /// </summary>
        private static void CountSurplus()
        {
            if (!StationScrapOn || !HomeScope.Joined || HomeScope.Station == null)
            {
                surplus.Clear();
                return;
            }
            surplus.RemoveWhere(i => i.Removed || i.Condition > 0f);
            var candidates = new List<Item>();
            ItemScan.Candidates(p => (p.Category & (MapEntityCategory.Medical | MapEntityCategory.Weapon | MapEntityCategory.Alien)) == 0 && !p.Tags.Contains(AmmoBoxTag) &&
                (p.Tags.Contains(Tags.OxygenSource) || RefillablePrefab(p, out _) || RecycleOf(p) != null), candidates);
            // The station's own targets first: only they say how many it wants; the sub's name the kind.
            var gaps = new List<StockGap>();
            StockTargets.Gaps(HomeSide.Station, gaps);
            int stationRows = gaps.Count;
            StockTargets.Gaps(HomeSide.Sub, gaps);
            var groups = new Dictionary<string, (int Need, int Ready, List<Item> Spent)>();
            foreach (var item in candidates)
            {
                if (item.Removed || HomeScope.NotOurs(item) || item.HasTag(ReactorFuelTag) || !HomeScope.IsHome(item.Submarine) || HomeScope.Origin(item, quiet: true) != HomePlace.Station) { continue; }
                if (!surplus.Contains(item) && (!Loose(item) || item.GetRootInventoryOwner() is Character ||
                    (item.Submarine != HomeScope.Station && (Storage.IsRefillerKind(item.Container, false) || Storage.IsRefillerKind(item.Container, true))))) { continue; }
                string kind = SurplusKind(item.Prefab, gaps, stationRows, out int need);
                if (!groups.TryGetValue(kind, out var g)) { g = (need, 0, new List<Item>()); }
                if (item.ConditionPercentage >= ReadyFrom) { g.Ready++; }
                else if (item.Condition <= 0f) { g.Spent.Add(item); }
                g.Need = System.Math.Max(g.Need, need);
                groups[kind] = g;
            }
            foreach (var g in groups.Values)
            {
                int most = BulkRules.ToScrap(g.Need, g.Ready, g.Spent.Count);
                int chosen = g.Spent.Count(surplus.Contains);
                if (most <= chosen) { continue; }
                foreach (var item in g.Spent.Where(i => !surplus.Contains(i) && ScrapsAsSurplus(i))
                    .OrderBy(i => Storage.IsRefillable(i, out _) ? 1 : 0).ThenBy(i => i.Prefab.DefaultPrice?.Price ?? 0).ThenBy(i => i.ID).Take(most - chosen))
                {
                    surplus.Add(item);
                }
            }
        }

        /// <summary>The kind a piece counts with, and what the station wants ready of it: oxygen (its machines' spares), a stock target's kind, else its own prefab.</summary>
        private static string SurplusKind(ItemPrefab prefab, List<StockGap> gaps, int stationRows, out int need)
        {
            need = LeastNeed;
            if (prefab.Tags.Contains(Tags.OxygenSource))
            {
                foreach (var line in Harbor.SpareLines) { if (line.Oxygen) { need = System.Math.Max(need, line.Target); } }
                need = System.Math.Max(need, 2 * Refuel.StationMachines(oxygen: true) + HomeScope.Settings.ReserveOxygen);
                return "oxygen";
            }
            for (int i = 0; i < gaps.Count; i++)
            {
                var g = gaps[i];
                if (g.Target.Variant.Length > 0 || !StockTargets.PrefabMay(g.Target, prefab)) { continue; }
                if (i < stationRows) { need = System.Math.Max(need, g.Want); }
                return g.Target.Kind.ToString();
            }
            return prefab.Identifier.Value;
        }

        /// <summary>A used-up piece that may go: carried by hand, nothing in it, of no quality, no player's, nothing precious, and something comes out of it.</summary>
        private static bool ScrapsAsSurplus(Item item) =>
            !item.HasTag(PlacedTag) && item.AllowDeconstruct && !Precious.IsPrecious(item) && !Precious.HasHome(item) && Scrappable(item) && SafeItemWhy(item) == null &&
            item.Prefab.DeconstructItems.Any(d => d.RequiredOtherItem.Length == 0 && YieldsAt(d, 0f));
    }
}
