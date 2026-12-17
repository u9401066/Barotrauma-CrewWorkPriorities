using Barotrauma;
using Barotrauma.Items.Components;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>Rooms filling up or running out of air at home (our station's while it is home, tagged [站]), and jobs nobody covers.</summary>
    internal static partial class Incidents
    {
        /// <summary>On but under-volted: damage control's one test (2.22.3 K4 moved it there; the starved-load diagnosis uses it too).</summary>
        private static bool Starved(Powered device) => DamageControl.IsStarved(device);

        private static void UpdateHulls()
        {
            var hulls = Hull.HullList.Where(h => !h.IsWetRoom && HomeScope.IsHome(h.Submarine)).ToList();
            var pumps = new List<Pump>();
            var oxygen = new List<OxygenGenerator>();
            foreach (var item in Item.ItemList)
            {
                if (item.Removed || !HomeScope.IsHome(item.Submarine)) { continue; }
                if (item.GetComponent<Pump>() is Pump pump) { pumps.Add(pump); }
                if (item.GetComponent<OxygenGenerator>() is OxygenGenerator generator) { oxygen.Add(generator); }
            }
            string summary =
                $"破洞 {DamageControl.Breaches}｜淹水過半：{Rooms(hulls.Where(h => h.WaterPercentage > 50f))}" +
                $"｜缺氧：{Rooms(hulls.Where(h => h.OxygenPercentage < 30f))}" +
                $"｜著火：{Rooms(hulls.Where(h => h.FireSources.Count > 0))}" +
                $"｜缺電（開著但沒電）：泵浦 {pumps.Count(Starved)}/{pumps.Count}、製氧機 {oxygen.Count(Starved)}/{oxygen.Count}";
            // Water levels shift constantly while flooding; don't log more often than every few seconds.
            if (summary == hullSummary || Timing.TotalTime - hullLoggedAt < HullInterval) { return; }
            hullSummary = summary;
            hullLoggedAt = Timing.TotalTime;
            Log($"船況：{summary}");
        }

        private static void UpdateGaps()
        {
            var gaps = Config.Fallback.Where(f => WorldState.Holds(f.When) && !WorldState.IsCovered(f)).Select(f => f.ToString());
            string summary = string.Join(", ", gaps);
            if (summary == gapSummary || (gapSummary == null && summary.Length == 0)) { gapSummary = summary; return; }
            gapSummary = summary;
            Log($"人手缺口（補位接手）：{(summary.Length > 0 ? summary : "無")}");
        }
    }
}
