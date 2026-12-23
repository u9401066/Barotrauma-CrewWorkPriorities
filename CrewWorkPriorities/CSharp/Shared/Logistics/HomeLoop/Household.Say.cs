// 2.23.0 K1 (SPEC-2.23.0 §1): the module (every 5 s while docked at home: the station's power, then the list's one docking
// line), the list for "!狀態" and cwp_home, and the docked summary's "要你決定" part.
using Barotrauma;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace CrewWorkPriorities
{
    /// <summary>The household list as it is said and shown.</summary>
    internal static partial class Household
    {
        /// <summary>The step runs this often while docked at home (s).</summary>
        private const double StepEvery = 5.0;
        /// <summary>When the next step is due.</summary>
        private static ref double nextStep => ref Mine.nextStep;
        /// <summary>The stay (<see cref="HomeLoop.StayNumber"/>) whose docking line was dealt with (0: none).</summary>
        private static ref int saidStay => ref Mine.saidStay;

        /// <summary>The module: the step in the per-bot hook, and the round reset.</summary>
        internal static Module Register()
        {
            RegisterRows();
            return new Module("家務清單")
            {
                Tick = (manager, bot) => Step(),
                Reset = Reset,
            };
        }

        /// <summary>The list is shown: &lt;HomeFixes household&gt;, CWP on.</summary>
        private static bool On => Fixes.HouseholdList.On && Config.Enabled;

        /// <summary>Docked at our station, nothing dangerous going on: the time to talk about the household.</summary>
        internal static bool MayTalk => HomeLoop.Stay != HomeMode.Away && HomeLoop.Stay != HomeMode.Busy && !StationAlarm.On && !Speech.Policy.InCrisis;

        /// <summary>Every <see cref="StepEvery"/> s: the station's power, then the docking line once per stay.</summary>
        private static void Step()
        {
            if (!Config.Enabled || !Config.IsAuthority) { return; }
            double now = GameClock.Now;
            if (!Cadence.Due(ref nextStep, now, StepEvery)) { return; }
            try { StationPower.Step(now); }
            catch (System.Exception e) { ModLog.Error("StationPower.Step", e); }
            try { SayDocked(now); }
            catch (System.Exception e) { ModLog.Error("Household.Step", e); }
        }

        /// <summary>
        /// Once per stay, when the home loop has settled: the whole list on the console and its most important item on the
        /// radio (the watch, else someone at home).
        /// </summary>
        private static void SayDocked(double now)
        {
            if (!On || HomeLoop.Mode != HomeMode.Docked || !MayTalk || saidStay == HomeLoop.StayNumber) { return; }
            saidStay = HomeLoop.StayNumber;
            var rows = Rows();
            if (rows.Count == 0) { return; }
            Log.Key(LogArea.Logistics, $"[CWP 母港] 家務清單：{string.Join("；", rows.Select(r => Line(r.Row)))}");
            var top = rows.OrderByDescending(r => r.Row.Weight).First();
            var speaker = SubWatch.Watcher ?? Speech.Anyone(c => HomeScope.IsAtHome(c));
            if (speaker == null) { return; }
            string text = Lines.Get("house.dock", "到家了，最要緊的是：[item]。", ("item", SaidLine(top.Row)));
            if (Speech.Say(speaker, Talk.Report, Topic.Readiness, text, "cwphousedock", 60f, crew: true) && top.Name == PowerName) { StationPower.Told(now); }
        }

        /// <summary>"!狀態" and cwp_home: the list, one row a line, the most important first; "" away from home or switched off.</summary>
        internal static string Status()
        {
            if (!On || HomeLoop.Stay == HomeMode.Away) { return ""; }
            var rows = Rows();
            if (rows.Count == 0) { return Lines.Get("house.none", "家務清單：沒有要處理的。"); }
            var sb = new StringBuilder(Lines.Get("house.list", "家務清單："));
            int n = 0;
            foreach (var (_, row) in rows.OrderByDescending(r => r.Row.Weight)) { sb.Append($"\n{++n}. {SaidLine(row)}"); }
            return sb.ToString();
        }

        /// <summary>The docked summary's "要你決定" part: the rows only a player can answer (the stock and the empties say their own part there).</summary>
        internal static void AddDecisions(List<string> words)
        {
            if (!On) { return; }
            foreach (var (name, row) in Rows())
            {
                if (row.By == HouseBy.Player && name != EmptiesName && name != StockName) { words.Add(row.Text); }
            }
        }

        /// <summary>A row with who it waits for, for the console.</summary>
        private static string Line(in HouseRow row) => $"{row.Text}（{ByWords(row.By).Zh}）";

        /// <summary>A row with who it waits for, in the speech language (the radio, "!status").</summary>
        private static string SaidLine(in HouseRow row) => Lines.Get("house.line", "[row]（[by]）", ("row", row.Said ?? row.Text), ("by", ByWords(row.By).Said));

        /// <summary>Who a row waits for, in words.</summary>
        private static Worded ByWords(HouseBy by) => by switch
        {
            HouseBy.Crew => Worded.Line("house.by.crew", "船員在做"),
            HouseBy.Queued => Worded.Line("house.by.queued", "排隊"),
            _ => Worded.Line("house.by.player", "要你決定"),
        };

        /// <summary>Round start: nothing said, no power read.</summary>
        private static void Reset()
        {
            nextStep = 0;
            saidStay = 0;
            StationPower.Reset();
        }
    }
}
