using Barotrauma;
using Microsoft.Xna.Framework;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// What the crew is told about the station's machines: the arrival report, and the readiness list's lines before
    /// leaving (its machines and spares against the reserve, its open repairs, what it holds that the sub lacks). The
    /// station's stock is never taken to the sub (the ownership boundary); the sub's surplus is carried over by the
    /// restock (2.20.7, Logistics/Upkeep), which the shortage line says.
    /// </summary>
    internal static partial class Refuel
    {
        /// <summary>
        /// Once a round, <see cref="ArrivalDelay"/> seconds after the station began to count: its machines, their fuel and
        /// minutes left, the spares there and the worst room in one console line; on the radio too when something is low.
        /// </summary>
        private static void Arrival(Submarine station)
        {
            double now = GameClock.Now;
            var list = machines.Where(m => m.Sub == station).ToList();
            var (oxygen, fuel, oxygenName, fuelName) = CountStationSpares(now);
            int oxygenMachines = list.Count(m => m.Oxygen), fuelMachines = list.Count - oxygenMachines;
            string text = list.Count == 0 ? "沒有要補燃料的機器" : string.Join("、", list.Select(MachineText));
            string spareText = SpareText("哨站備用", oxygenMachines, oxygen, oxygenName, fuelMachines, fuel, fuelName);
            bool low = list.Any(m => FuelLevel(m, out _) < Threshold(m)) || SparesShort(oxygenMachines, oxygen, HomeScope.Settings.ReserveOxygen) ||
                SparesShort(fuelMachines, fuel, HomeScope.Settings.ReserveFuel) || (lowest != null && lowestPeople > 0 && lowest.OxygenPercentage < Settings.AirWarn);
            string name = HomeScope.StationName(station);
            Log(HomePlace.Station, $"抵達自家哨站 {name}：{text}{(spareText.Length > 0 ? $"｜{spareText}" : "")}{LowestText()}", low ? Color.Orange : Color.LightGreen);
            // 2.26.2: with a manager in the station it is in his report.
            if (!low || Household.HasVoice) { return; }
            Speech.Say(Speech.Anyone(c => Speech.IsJob(c, "captain")), Talk.Report, Topic.Readiness,
                $"哨站{name}：{text}{(spareText.Length > 0 ? $"；{spareText}" : "")}。", "cwphomearrive", 600f, crew: true);
        }

        /// <summary>"哨站備用：氧氣罐 31 個、乙醇 16 個" (after <paramref name="prefix"/>), only for the kinds of machine the station has, against its reserve.</summary>
        private static string SpareText(string prefix, int oxygenMachines, int oxygen, string oxygenName, int fuelMachines, int fuel, string fuelName)
        {
            var parts = new List<string>();
            int keepOxygen = HomeScope.Settings.ReserveOxygen, keepFuel = HomeScope.Settings.ReserveFuel;
            if (oxygenMachines > 0) { parts.Add($"{oxygenName} {oxygen} 個{(SparesShort(oxygenMachines, oxygen, keepOxygen) ? $"（要 {keepOxygen}）" : "")}"); }
            if (fuelMachines > 0) { parts.Add($"{fuelName} {fuel} 個{(SparesShort(fuelMachines, fuel, keepFuel) ? $"（要 {keepFuel}）" : "")}"); }
            return parts.Count == 0 ? "" : $"{prefix}：{string.Join("、", parts)}";
        }

        /// <summary>
        /// The readiness list's lines about the station before leaving (none without a station that counts), each with
        /// whether it is a problem: its machines with minutes left and its spares against &lt;Home reserveoxygen
        /// reservefuel&gt; (a problem when they won't last until the next visit); its open repairs (information only); and
        /// "站裡有：…" for supplies the sub lacks that the station holds above its reserve (a problem only when no bot may bring them).
        /// </summary>
        internal static List<(string Line, bool Problem)> ReadinessLines()
        {
            var lines = new List<(string, bool)>();
            var station = HomeScope.Station;
            if (!Settings.Enabled || !Config.Enabled || station == null || !HomeScope.StationLife) { return lines; }
            string name = HomeScope.StationName(station);
            var list = machines.Where(m => m.Sub == station).ToList();
            if (list.Count > 0)
            {
                var (oxygen, fuel, oxygenName, fuelName) = CountStationSpares(GameClock.Now);
                int oxygenMachines = list.Count(m => m.Oxygen), fuelMachines = list.Count - oxygenMachines;
                bool shortage = SparesShort(oxygenMachines, oxygen, HomeScope.Settings.ReserveOxygen) || SparesShort(fuelMachines, fuel, HomeScope.Settings.ReserveFuel);
                string spares = SpareText("備品", oxygenMachines, oxygen, oxygenName, fuelMachines, fuel, fuelName), late = shortage ? $"，撐不到下次回來，{Upkeep.RestockNote()}" : "";
                lines.Add((PhraseBook.Text($"自家哨站{name}：{string.Join("、", list.Select(MachineText))}｜{spares}{late}"), shortage && !Household.HasVoice)); // 2.26.2: the manager's to say
            }
            var repairs = Item.RepairableItems
                .Where(i => !i.Removed && i.Submarine == station && !WorldState.IsDecor(i) && i.Repairables.Any(r => r.IsBelowRepairThreshold))
                .Select(i => i.Name).GroupBy(n => n).Select(g => g.Count() > 1 ? $"{g.Key}×{g.Count()}" : g.Key).ToList();
            if (repairs.Count > 0) { lines.Add(($"哨站待修（不擋出港）：{string.Join("、", repairs.Take(5))}{(repairs.Count > 5 ? $" 等 {repairs.Count} 項" : "")}", false)); }
            string held = StationHolds(station, list);
            // 2.26.2: the crew brings it, or takes it there, by itself (stationgear, balance): nothing for a player to do.
            if (held.Length > 0)
            {
                bool brings = Fixes.StationGear.On || Fixes.HomeBalance.On;
                lines.Add((brings ? $"船上缺的，站裡有：{held}" : $"船上缺的，站裡有：{held}（要的話自己搬，bot 不會把哨站的東西搬上船）", !brings));
            }
            return lines;
        }

        /// <summary>
        /// The kinds the sub lacks (<see cref="Loadout.MissingSupplyKinds"/>) that the station holds, as "氧氣罐 28 個（留 3）":
        /// lying or stored there and the station's own, more than it keeps for its own machines.
        /// </summary>
        private static string StationHolds(Submarine station, List<Machine> stationMachines)
        {
            var kinds = Loadout.MissingSupplyKinds();
            if (kinds.Count == 0) { return ""; }
            var own = Item.ItemList.Where(i => !i.Removed && !i.Illegitimate && i.Submarine == station && i.GetRootInventoryOwner() is not Character &&
                i.Container?.HasTag(RefuelableTag) != true && HomeScope.Origin(i, quiet: true) == HomePlace.Station).ToList();
            var parts = new List<string>();
            foreach (var (label, matches) in kinds)
            {
                var found = own.Where(matches).ToList();
                if (found.Count == 0) { continue; }
                int keep = stationMachines.Any(m => m.Oxygen && found.Any(i => Fits(m, i.Prefab))) ? HomeScope.Settings.ReserveOxygen
                    : stationMachines.Any(m => !m.Oxygen && found.Any(i => Fits(m, i.Prefab))) ? HomeScope.Settings.ReserveFuel : 0;
                if (found.Count > keep) { parts.Add($"{label} {found.Count} 個{(keep > 0 ? $"（留 {keep}）" : "")}"); }
            }
            return string.Join("、", parts.Take(5));
        }
    }
}
