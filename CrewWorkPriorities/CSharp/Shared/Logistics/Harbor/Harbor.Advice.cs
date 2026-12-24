// 2.22.7, from the 12-18 rounds (FIXPLAN-1218 S7-8, analysis canisters-1, -5, -6; package F2): what the docked summary's
// 「要你決定」 adds. Advice only: nothing here moves, sells or scraps anything (decision D6: the players' decon bin and sale pile).
using Barotrauma;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The docked summary's advice about canisters and storage: how the station could refill its own tanks, its empty welding
    /// fuel and liquid oxygen tanks, its used-up single-use oxygen cells, its tanks far over target (&lt;HomeFixes
    /// stationadvice&gt;), and one storage line (&lt;StockFixes storage&gt;): free slots aboard and at the station, the biggest
    /// hoard, the kinds with no cabinet and the remedy for a full place.
    /// </summary>
    internal static partial class Harbor
    {
        /// <summary>Station oxygen tanks at this many times the station's own target or more are "far over target".</summary>
        private const int FarOver = 3;
        private static readonly Identifier TankShelfTag = "oxygentankrefiller".ToIdentifier();
        private static readonly Identifier RefillableTag = "refillableoxygensource".ToIdentifier();

        /// <summary>
        /// canisters-1 (a): the station's tank shelves that don't refill, named, with what each lacks (a player's change: 2.26.2, power or the
        /// link to an oxygen generator or an intake vent, whichever it is); "" with the switch off or none.
        /// </summary>
        private static string LinkAdvice()
        {
            if (!Fixes.StationAdvice.On || HomeScope.Station == null || Refuel.StationRefills()) { return ""; }
            var dead = Item.ContainerItems.Where(i => !i.Removed && i.Submarine == HomeScope.Station && i.HasTag(TankShelfTag) && !Storage.RefillerWorks(i)).Take(2).ToList();
            if (dead.Count == 0) { return "；要讓哨站自己充，得有連著製氧機或進氣口的氧氣瓶架"; }
            return $"；{string.Join("、", dead.Select(d => $"{d.Name}#{d.ID} @ {Storage.HullName(d.CurrentHull)}（{Storage.RefillerLacks(d)}）"))}，弄好哨站就能自己充";
        }

        /// <summary>The granted station carries' labels and destinations (the live check reads them).</summary>
        internal static IEnumerable<(string Label, Item To)> CarryTargets => carries.Values.Where(c => c.Bot != null && c.Into != null).Select(c => (c.Label, c.Into));

        /// <summary>The advice words (each a 「要你決定」 part) added to <paramref name="words"/>.</summary>
        private static void Advice(List<string> words)
        {
            if (Fixes.StationAdvice.On && HomeScope.Station != null) { StationCanisters(words); }
            string storage = StorageWords();
            if (storage.Length > 0) { words.Add(storage); }
        }

        /// <summary>
        /// canisters-5, -6: the station's own empty welding fuel and liquid oxygen tanks (recyclable only aboard, and the station's
        /// property is not recycled: 「帶上船才能回收」, the owner's choice), its used-up single-use oxygen cells (the decon bin): both only
        /// while the crew doesn't take them apart by itself (2.26.2, &lt;HomeFixes stationscrap&gt;; the household list counts them);
        /// and its refillable tanks far over the station's target (sold only full; kept to be refilled otherwise).
        /// </summary>
        private static void StationCanisters(List<string> words)
        {
            var recycle = new Dictionary<string, int>();
            int cells = 0, tanks = 0;
            bool asked = !Empties.StationScrapOn;
            foreach (var c in ItemScan.Of(ScanBucket.FixedContainer))
            {
                if (c.Removed || c.OwnInventory == null || c.Submarine != HomeScope.Station || !Storage.HoldsSpares(c) || c.HasTag("refuelableitem".ToIdentifier())) { continue; }
                foreach (var i in c.OwnInventory.AllItems)
                {
                    if (HomeScope.Origin(i, quiet: true) != HomePlace.Station) { continue; }
                    bool oxygen = i.HasTag(Tags.OxygenSource), refillable = i.HasTag(RefillableTag);
                    if (oxygen && refillable && i.ConditionPercentage >= 50f) { tanks++; }
                    else if (asked && oxygen && !refillable && i.Condition <= 0f) { cells++; }
                    else if (asked && Empties.Classify(i) == EmptyKind.Recycle) { recycle[i.Name] = recycle.GetValueOrDefault(i.Name) + 1; }
                }
            }
            if (recycle.Count > 0)
            {
                words.Add($"哨站空的 {string.Join("、", recycle.OrderByDescending(p => p.Value).Take(3).Select(p => $"{p.Key} ×{p.Value}"))}" +
                    "（是哨站的，不拿來回收；要回收請搬上船）");
            }
            if (cells > 0) { words.Add($"哨站用完的一次性氧氣電池 ×{cells}（要拆請放進拆解箱：cwp_storage decon）"); }
            int want = SpareLines.Where(l => l.Oxygen).Select(l => l.Target).DefaultIfEmpty(0).Max();
            if (want > 0 && tanks >= FarOver * want)
            {
                words.Add($"哨站能充的氧氣瓶 {tanks} 個，遠超過目標 {want}（留著充；滿的才賣得掉，要拆請放進拆解箱）");
            }
        }

        /// <summary>
        /// S7-8: 「收納：空格 船上 3%、哨站 41%，最多 Reinforced Oxygen Tank ×94（哨站），沒地方放 2 種（…），船上滿了：…」;
        /// "" with &lt;StockFixes storage&gt; off or nothing counted.
        /// </summary>
        private static string StorageWords()
        {
            if (!Storage.RoomOn) { return ""; }
            bool sub = Storage.PlaceRoom(HomePlace.Sub, out int subFree, out int subTotal);
            bool station = Storage.PlaceRoom(HomePlace.Station, out int stFree, out int stTotal);
            if (!sub && !station) { return ""; }
            var parts = new List<string>
            {
                $"空格 船上 {(sub ? $"{100f * subFree / subTotal:0}%" : "?")}、哨站 {(station ? $"{100f * stFree / stTotal:0}%" : "?")}"
            };
            var hoard = Storage.MapCabinets().Where(c => !c.Removed && c.OwnInventory != null).SelectMany(c => c.OwnInventory.AllItems.Select(i => (i.Prefab, Place: HomeScope.PlaceOf(c.Submarine))))
                .GroupBy(x => x).OrderByDescending(g => g.Count()).FirstOrDefault();
            if (hoard != null && hoard.Count() > 1) { parts.Add($"最多 {hoard.Key.Prefab.Name.Value} ×{hoard.Count()}（{HomeScope.PlaceName(hoard.Key.Place)}）"); }
            int homeless = Storage.HomelessKinds(3, out string names);
            if (homeless > 0) { parts.Add($"沒地方放 {homeless} 種（{names}{(homeless > 3 ? " 等" : "")}）"); }
            foreach (var place in new[] { HomePlace.Sub, HomePlace.Station })
            {
                if (Storage.AnyFull(place)) { parts.Add($"{HomeScope.PlaceName(place)}有區滿了：{Storage.FullRemedyWords(place)}"); }
            }
            return $"收納：{string.Join("，", parts)}";
        }
    }
}
