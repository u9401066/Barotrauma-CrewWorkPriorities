using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// While trace is on, logs crew injuries, device damage, the reactor, damage control and hull state,
    /// and for every open problem why no bot is handling it. Lines repeat only when the situation changes.
    /// </summary>
    internal static partial class Incidents
    {
        internal static Module Register() => new Module("事件紀錄") { Reset = Reset };

        private const double UpdateInterval = 2.0;
        private const double CrewRepeat = 30.0;
        private const double HullInterval = 30.0;
        private const double SummaryInterval = 10.0;
        private const double RepairRepeat = 60.0;
        private const int ListLimit = 6;
        private const string AllFixed = "done";

        private sealed class Entry
        {
            public string State;
            public string Key;
            public double LoggedAt;
        }

        private static ref double nextUpdate => ref Mine.nextUpdate;
        private static Dictionary<string, Entry> entries => Mine.entries;
        private static HashSet<ushort> deaths => Mine.deaths;
        private static Dictionary<ushort, string> deviceStates => Mine.deviceStates;
        /// <summary>Reactors that had fuel this round (a spare reactor never fueled isn't worth tracking).</summary>
        private static HashSet<ushort> fueledReactors => Mine.fueledReactors;
        private static readonly List<(Item Item, Reactor Reactor)> reactors = new List<(Item, Reactor)>();
        private static ref string hullSummary => ref Mine.hullSummary;
        private static ref string gapSummary => ref Mine.gapSummary;
        private static ref string repairKey => ref Mine.repairKey;
        private static ref string crisisKey => ref Mine.crisisKey;
        private static ref double hullLoggedAt => ref Mine.hullLoggedAt;
        private static ref double repairLoggedAt => ref Mine.repairLoggedAt;
        private static ref double crisisLoggedAt => ref Mine.crisisLoggedAt;

        public static void Reset()
        {
            nextUpdate = 0;
            hullLoggedAt = repairLoggedAt = crisisLoggedAt = double.NegativeInfinity;
            entries.Clear();
            deaths.Clear();
            deviceStates.Clear();
            fueledReactors.Clear();
            hullSummary = gapSummary = repairKey = crisisKey = null;
        }

        /// <summary>The bots looked at this update (reused: no list per update).</summary>
        private static readonly List<Character> bots = new List<Character>();

        /// <summary>
        /// Every <see cref="UpdateInterval"/> seconds while trace is on: the crew, the crisis, the reactors, the devices, the
        /// repairs, the hulls and the gaps. 2.22.10 K1 (SPEC-2.22.10 §3.8, F-25): no WorldState.Refresh here any more (the frame
        /// driver's phase 1 refreshed it this second; the integrator moves the call out of the SortObjectives postfix to the
        /// Outcomes phase, NOTES-K1), and the bots in a reused list instead of a LINQ query per update.
        /// </summary>
        public static void Update()
        {
            if (!Config.Trace || !Cadence.Due(ref nextUpdate, GameClock.Now, UpdateInterval) || Submarine.MainSub == null) { return; }
            bots.Clear();
            foreach (var c in Character.CharacterList)
            {
                if (c.IsBot && c.AIController is HumanAIController && WorldState.IsAvailable(c)) { bots.Add(c); }
            }
            UpdateCrew(bots);
            UpdateCrisis();
            UpdateReactors(bots);
            UpdateDevices();
            UpdateRepairs(bots);
            UpdateHulls();
            UpdateGaps();
        }

        private static void Log(string text) => CrewWorkPriorities.Log.Line($"[CWP 事件] {text}", Color.Khaki);

        /// <summary>
        /// Logs when the state changes; while a problem lasts, also when the coarse detail key changes
        /// or every <paramref name="repeat"/> seconds.
        /// </summary>
        private static void Track(string key, string label, string state, bool problem, string numbers, Func<(string Key, string Text)> detail, double repeat)
        {
            entries.TryGetValue(key, out var entry);
            if (!problem)
            {
                if (entry == null) { return; }
                entries.Remove(key);
                Log($"{label}：{entry.State}→{state}（{numbers}）");
                return;
            }
            var (detailKey, text) = detail();
            double now = GameClock.Now;
            if (entry != null && entry.State == state && entry.Key == detailKey && now - entry.LoggedAt < repeat) { return; }
            string change = entry == null || entry.State == state ? state : $"{entry.State}→{state}";
            Log($"{label}：{change}（{numbers}）｜{text}");
            entries[key] = new Entry { State = state, Key = detailKey, LoggedAt = now };
        }

        private static AIObjectiveManager Manager(Character bot) => ((HumanAIController)bot.AIController).ObjectiveManager;

        private static string Who(Character c)
        {
            string job = c.Info?.Job?.Prefab?.Identifier.Value ?? "?";
            return $"{c.Name}[{job}{(c.IsPlayer ? ",玩家" : "")}]";
        }

        /// <summary>The room's name ("[站]" in front for our station's), or outside.</summary>
        private static string Place(Hull hull) => hull == null ? "艙外" : StationTag(hull.Submarine) + hull.DisplayName.Value;

        private static string Label(Item item) => $"{item.Name}#{item.ID}@{Place(item.CurrentHull)}";

        /// <summary>An item as "name#id" ("[站]" in front for our station's).</summary>
        private static string Short(Item item) => $"{StationTag(item.Submarine)}{item.Name}#{item.ID}";

        /// <summary>"[站]" for a thing of our station, else nothing (a sub without a station logs as before).</summary>
        private static string StationTag(Submarine sub) => HomeScope.PlaceOf(sub) == HomePlace.Station ? "[站]" : "";

        private static string Busy(AIObjectiveManager manager)
        {
            var current = manager.CurrentObjective;
            return current == null ? "閒置" : $"{Executor.Trips.Describe(current)} p={current.Priority:0}";
        }

        private static string List(ICollection<string> items) =>
            string.Join("、", items.Take(ListLimit)) + (items.Count > ListLimit ? $"…等 {items.Count} 件" : "");

        private static string Rooms(IEnumerable<Hull> hulls)
        {
            var names = hulls.Select(Place).Distinct().ToList();
            if (names.Count == 0) { return "無"; }
            return string.Join("、", names.Take(5)) + (names.Count > 5 ? $" 等 {names.Count} 間" : "");
        }
    }
}
