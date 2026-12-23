using Barotrauma;
using Microsoft.Xna.Framework;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Leaving home (2.20.7). Our station isn't simulated while nobody is there: what the save holds is what the crew
    /// comes back to, and last time that was an empty dispenser and rooms at 19-25 % air (the captain went into cardiac
    /// arrest on arrival). So while the sub is joined to it in quiet times, a bot with nothing better to do tops its
    /// machines up to &lt;Refuel leaveoxygen leavefuel&gt; (60 % oxygen, 50 % fuel) even before they are due; on the
    /// departure recall the bots still in the station finish that first (life-critical for the station gate, for the
    /// recall's grace only), and the console says once what was left below the line.
    /// </summary>
    internal static partial class Refuel
    {
        /// <summary>This second the station's machines are topped up to their leave level (<see cref="LeaveTime"/>).</summary>
        private static ref bool leaving => ref Mine.leaving;
        /// <summary>The recall this round was already told about (one line per recall).</summary>
        private static ref bool recallSaid => ref Mine.recallSaid;
        private static ref int toppedUp => ref Mine.toppedUp;

        /// <summary>
        /// Top-ups are wanted now: the station looked after and joined, and either quiet (no fight, nobody aboard who
        /// shouldn't be, no damage control or fire) or a departure recall still within its grace for life-critical work.
        /// </summary>
        private static bool LeaveTime() =>
            Settings.Station && HomeScope.Station != null && HomeScope.Joined && (Settings.LeaveOxygen > 0f || Settings.LeaveFuel > 0f) &&
            (HomeScope.Recall ? Departure.RecallGrace : !WorldState.InCombat && !WorldState.Boarded && !DamageControl.Active && !FireFighting.Active);

        /// <summary>
        /// The top-up's priority: an idle bot's chore while docked (&lt;Refuel topuppriority&gt;); on the recall just above the
        /// walk aboard, for the bots still in the station (the gate lets no one else go).
        /// </summary>
        private static float TopUpPriority => HomeScope.Recall ? Departure.RecallPriority(null) + 0.05f : Settings.TopUpPriority;

        /// <summary>Once a second from <see cref="Update"/>: whether top-ups are wanted, and the recall's one line about what is still low.</summary>
        private static void UpdateLeaving()
        {
            leaving = LeaveTime();
            if (!HomeScope.Recall)
            {
                recallSaid = false;
                return;
            }
            if (recallSaid || HomeScope.Station == null) { return; }
            recallSaid = true;
            var low = machines.Where(m => m.Place == HomePlace.Station && !m.Item.Removed && m.Container.Inventory != null && m.Item.Condition > 0f)
                .Select(m => (Machine: m, Level: FuelLevel(m, out _))).Where(x => TopUpDue(x.Level, Leave(x.Machine))).ToList();
            string what = low.Count == 0 ? "都在離家標準以上" : string.Join("、", low.Select(x => $"{x.Machine.Item.Name} {x.Level:0}%"));
            CrewWorkPriorities.Log.Line($"[CWP 保養] 要開船了：哨站 {HomeScope.StationName(HomeScope.Station)} 的維生機器{what}" +
                $"（離家標準：供氧 {Settings.LeaveOxygen:0}%、燃料 {Settings.LeaveFuel:0}%）{(low.Count > 0 ? "，還在站裡的人先補好再上船" : "")}",
                low.Count > 0 ? Color.Orange : Color.LightGreen);
        }

        /// <summary>For the upkeep's report and the smoke check: each station machine's level against its leave level.</summary>
        internal static List<(Item Machine, float Level, float Leave, bool Due)> StationLevels()
        {
            var list = new List<(Item, float, float, bool)>();
            foreach (var m in machines.Where(m => m.Place == HomePlace.Station && !m.Item.Removed && m.Container.Inventory != null))
            {
                float level = FuelLevel(m, out _);
                list.Add((m.Item, level, Leave(m), DueNow(m, level, SecondsLeft(level, m.Rate), AirFailingOn(m.Sub))));
            }
            return list;
        }
    }
}
