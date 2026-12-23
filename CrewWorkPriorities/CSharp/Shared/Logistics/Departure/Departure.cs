using Barotrauma;
using Microsoft.Xna.Framework;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 出航安全檢查 (departure check). When a player takes the helm before leaving an outpost, or for the first time in a
    /// round, a crewmate (the captain first) radios what isn't safe yet: doors to the sea open or broken, someone not
    /// aboard or out cold, fire, breaches, flooded rooms, an overheating reactor. After that what to keep an eye on:
    /// wounded crew, the reactor off, batteries low, extinguishers short (and, away from an outpost, the checklist
    /// <see cref="Readiness"/> reports there). It sends someone to shut the open hatches; the rest is already somebody's
    /// task. It never stops the sub from leaving. At our own station (2.20.6) it runs while joined (also on a connection
    /// level, where the level's outpost flag is false), and the recall brings the crew aboard (Departure.Home.cs).
    /// </summary>
    internal static partial class Departure
    {
        internal static Module Register() => new Module("出航安全檢查")
        {
            Tick = (m, c) => Update(),
            Reset = Reset,
            Sections = new[] { new SettingsSection("Departure", Settings.Load) }
        };

        /// <summary>&lt;Departure&gt;: the safety check at the helm.</summary>
        internal static class Settings
        {
            public static bool Enabled = true;
            /// <summary>Back at the helm this long after a check that found something: once more.</summary>
            public static float Repeat = 120f;
            /// <summary>2.22.10 (§3.3, §8.1): the departure recall on the board (Feature; false = vanilla, no recall, no missing line).</summary>
            public static bool Recall = true;
            /// <summary>2.22.10: seconds after the recall before the missing line names who is not back (the machine's Recalling horizon).</summary>
            public static float RecallWait = 90f;

            public static void Load(SectionReader r)
            {
                Enabled = r.Bool("enabled", true);
                Repeat = r.Float("repeat", 120f, 10f, 3600f);
                Recall = r.Bool("recall", true);
                RecallWait = r.Float("recallwait", 90f, 30f, 300f);
            }
        }

        private const double UpdateInterval = 1.0;
        private const int MaxReports = 3;
        /// <summary>Away from an outpost it only counts as leaving this early in the round.</summary>
        private const double StartWindow = 300.0;
        private const float FloodedPercent = 20f;
        private const float LowBattery = 40f;
        private const float Wounded = 60f;
        /// <summary>How old the stepped checklist may be for the check (Readiness's own cache).</summary>
        private const double ReadinessAge = 10.0;

        private static ref double nextUpdate => ref Mine.nextUpdate;
        private static ref double lastReport => ref Mine.lastReport;
        private static ref int reports => ref Mine.reports;
        private static ref bool wasPort => ref Mine.wasPort;
        private static ref bool clean => ref Mine.clean;
        private static ref string lastText => ref Mine.lastText;

        public static void Reset()
        {
            nextUpdate = 0;
            lastReport = double.NegativeInfinity;
            reports = 0;
            wasPort = clean = false;
            lastText = null;
            ResetRecall();
            ResetChecked();
        }

        public static void Update()
        {
            if (!Config.IsAuthority || Submarine.MainSub == null) { return; }
            double now = GameClock.Now;
            if (!Cadence.Due(ref nextUpdate, now, UpdateInterval)) { return; }
            // 2.22.10 (§3.3): the departure machine runs under <Departure recall>, whatever <Departure enabled> says.
            UpdateRecall(now);
            if (!Settings.Enabled || !Config.Enabled) { return; }
            bool port = WorldState.Docked && (WorldState.AtOutpost || HomeScope.Joined);
            // Docked again: a new departure.
            if (port && !wasPort)
            {
                reports = 0;
                clean = false;
                lastReport = double.NegativeInfinity;
            }
            wasPort = port;
            if (!port && now - WorldState.RoundStart > StartWindow) { return; }
            if (reports >= MaxReports || clean || now - lastReport < Settings.Repeat) { return; }
            if (PlayerAtHelm() == null) { return; }
            // 2.22.2 (snapshot, §25): away from port the checklist is built a step per frame first; the check runs on a later beat.
            if (ItemScan.Snapshot && !port && !Readiness.Fresh(ReadinessAge, out _)) { return; }
            // 2.22.4 (K1, §3.6 task 6): with the frame driver running, the check is its spread job; reported on a later beat.
            if (Spread.Active)
            {
                if (TakeChecked(port, now, out var found)) { Report(port, now, found.Stop, found.Notice); }
                else { StartCheck(port, now); }
                return;
            }
            Run(port, now);
        }

        /// <summary>One check, reported; the doors are sent for.</summary>
        internal static void Run(bool port, double now)
        {
            var (stop, notice) = Check(port);
            Report(port, now, stop, notice);
        }

        /// <summary>A check's findings reported (the console, the radio), counted; the doors are sent for.</summary>
        private static void Report(bool port, double now, List<string> stop, List<string> notice)
        {
            reports++;
            lastReport = now;
            clean = stop.Count == 0;
            // The fuel is always said: a shortage as a warning, otherwise how long it lasts.
            var fuel = ReactorFuel.FuelOutlook();
            string fuelLine = ReactorFuel.OutlookText(fuel);
            if (ReactorFuel.IsLow(fuel)) { notice.Add($"{fuelLine}（太少）"); }
            var sb = new StringBuilder();
            if (stop.Count > 0) { sb.Append($"先處理：{string.Join("；", stop)}"); }
            if (notice.Count > 0) { sb.Append($"{(sb.Length > 0 ? "。" : "")}注意：{string.Join("；", notice)}"); }
            lastText = sb.Length == 0 ? "都安全" : sb.ToString();
            string fuelInfo = ReactorFuel.IsLow(fuel) ? "" : $"{fuelLine}。";
            Log.Line($"[CWP 出航檢查] {(port ? "離港前" : "出發前")}（第 {reports} 次）：{lastText}{(fuelInfo.Length > 0 ? $"｜{fuelLine}" : "")}", stop.Count > 0 ? Color.Orange : Color.LightGreen);
            Speech.Say(Speech.Anyone(c => Speech.IsJob(c, "captain")), Talk.Report, Topic.Readiness,
                stop.Count > 0 ? $"出航前檢查，先不要開船！{lastText}。{fuelInfo}" : notice.Count > 0 ? $"出航前檢查：可以出發。{lastText}。{fuelInfo}" : $"出航前檢查：都安全，可以出發。{fuelInfo}",
                $"cwpdeparture{reports}", 30f, crew: true);
            if (Doorways.OpenWaysOut().Count > 0) { Doorways.CloseNow(now); }
        }

        private static string Names(IEnumerable<Character> list)
        {
            var names = list.Select(c => c.DisplayName).ToList();
            return $"{string.Join("、", names.Take(4))}{(names.Count > 4 ? $" 等 {names.Count} 人" : "")}";
        }

        /// <summary>The whole check at once (the synchronous path: slicer off, the dev harness).</summary>
        private static (List<string> Stop, List<string> Notice) Check(bool port)
        {
            var stop = new List<string>();
            var notice = new List<string>();
            foreach (var _ in CheckSteps(port, stop, notice)) { }
            return (stop, notice);
        }

        public static string Summary() =>
            !Settings.Enabled ? "出航檢查：關閉" : lastText == null ? "出航檢查：還沒檢查過" : $"出航檢查：已報 {reports} 次｜{lastText}";
    }
}
