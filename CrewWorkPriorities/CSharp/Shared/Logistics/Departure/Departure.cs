using Barotrauma;
using Barotrauma.Items.Components;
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

            public static void Load(SectionReader r)
            {
                Enabled = r.Bool("enabled", true);
                Repeat = r.Float("repeat", 120f, 10f, 3600f);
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

        private static double nextUpdate, lastReport = double.NegativeInfinity;
        private static int reports;
        private static bool wasPort, clean;
        private static string lastText;

        public static void Reset()
        {
            nextUpdate = 0;
            lastReport = double.NegativeInfinity;
            reports = 0;
            wasPort = clean = false;
            lastText = null;
            ResetRecall();
        }

        public static void Update()
        {
            if (!Config.IsAuthority || Submarine.MainSub == null) { return; }
            double now = Timing.TotalTime;
            if (now < nextUpdate) { return; }
            nextUpdate = now + UpdateInterval;
            // The recall is <Home>'s: it runs whatever <Departure> says.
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
            Run(port, now);
        }

        /// <summary>One check, reported; the doors are sent for.</summary>
        internal static void Run(bool port, double now)
        {
            var (stop, notice) = Check(port);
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

        private static (List<string> Stop, List<string> Notice) Check(bool port)
        {
            var stop = new List<string>();
            var notice = new List<string>();
            var mainSub = Submarine.MainSub;

            var open = Doorways.OpenWaysOut();
            if (open.Count > 0) { stop.Add($"通海的門開著（{string.Join("、", open.Take(4).Select(Doorways.Label))}），已派人去關"); }
            var brokenDoors = Doorways.BrokenWaysOut();
            if (brokenDoors.Count > 0) { stop.Add($"通海的門壞了（{string.Join("、", brokenDoors.Take(4).Select(Doorways.Label))}）"); }

            var crew = Character.CharacterList.Where(c => c.OnOurTeam() && c.IsHuman && !c.IsDead && !c.Removed && !WorldState.Unplaced(c)).ToList();
            var away = crew.Where(c => !WorldState.IsAboard(c, mainSub)).ToList();
            if (away.Count > 0)
            {
                // In our station during the recall: they are on their way (2.20.6).
                var called = Recalling ? away.Where(HomeScope.InStation).ToList() : new List<Character>();
                var rest = away.Except(called).ToList();
                stop.Add($"還沒上船：{(rest.Count > 0 ? Names(rest) : "")}{(rest.Count > 0 && called.Count > 0 ? "；" : "")}{(called.Count > 0 ? $"{Names(called)}（在站裡，已叫回）" : "")}");
            }
            var down = crew.Where(c => c.IsIncapacitated && !away.Contains(c)).ToList();
            if (down.Count > 0) { stop.Add($"昏迷：{Names(down)}"); }

            if (FireFighting.Active) { stop.Add("船上有火"); }
            if (DamageControl.Breaches > 0) { stop.Add($"船殼破洞 {DamageControl.Breaches} 個"); }
            var flooded = Hull.HullList.Where(h => !h.Removed && WorldState.IsCrewSub(h.Submarine) && !h.IsWetRoom && !Escort.IsExit(h) && h.WaterPercentage > FloodedPercent)
                .Select(Storage.HullName).Distinct().ToList();
            if (flooded.Count > 0) { stop.Add($"淹水：{string.Join("、", flooded.Take(4))}"); }

            // 2.22.2 (snapshot): the reactors and batteries from the per-second buckets, in the same order, instead of every item.
            foreach (var item in Items(ScanBucket.Reactor).Where(i => !i.Removed && i.Submarine == mainSub && !WorldState.IsDecor(i)))
            {
                if (item.GetComponent<Reactor>() is not Reactor reactor) { continue; }
                if (ShipFacts.IsOverheating(reactor)) { stop.Add($"{item.Name}過熱"); }
                else if (!reactor.PowerOn) { notice.Add($"{item.Name}關著"); }
            }

            var wounded = crew.Where(c => !c.IsIncapacitated && c.HealthPercentage < Wounded).ToList();
            if (wounded.Count > 0) { notice.Add($"受傷：{Names(wounded)}"); }
            var batteries = Items(ScanBucket.PowerContainer).Where(i => !i.Removed && WorldState.IsCrewSub(i.Submarine) && !WorldState.IsDecor(i) && !i.HasTag("supercapacitor".ToIdentifier()) && i.GetComponent<Pickable>() == null)
                .Select(i => i.GetComponent<PowerContainer>()).Where(p => p != null && p.GetCapacity() > 0f).ToList();
            if (batteries.Count > 0)
            {
                float charge = batteries.Sum(p => p.Charge) / batteries.Sum(p => p.GetCapacity()) * 100f;
                if (charge < LowBattery) { notice.Add($"電池只剩 {charge:0}%（{batteries.Count} 顆）"); }
            }
            if (Extinguishers.Shortage() is string shortage) { notice.Add(shortage); }
            // Our station's trouble stays behind with the sub: a notice, never a stop (2.20.6).
            if (HomeScope.Joined && FireFighting.ActiveAt(HomePlace.Station)) { notice.Add("站裡有火：留守的居民會受影響"); }
            if (HomeScope.Joined && (DamageControl.StationBreaches.Count > 0 || DamageControl.StationFlooded > 0)) { notice.Add("站裡有破洞或淹水：留守的居民會受影響"); }
            // At an outpost the checklist has been radioed already.
            if (!port) { notice.AddRange(Readiness.Problems().Where(p => !p.StartsWith("船殼破洞") && !p.StartsWith(Readiness.FuelPrefix))); }
            return (stop, notice);
        }

        /// <summary>The bucket's items with the snapshot on, else every item (the caller's test still decides).</summary>
        private static IEnumerable<Item> Items(ScanBucket bucket) => ItemScan.Snapshot ? ItemScan.Of(bucket) : ItemScan.World;

        public static string Summary() =>
            !Settings.Enabled ? "出航檢查：關閉" : lastText == null ? "出航檢查：還沒檢查過" : $"出航檢查：已報 {reports} 次｜{lastText}";
    }
}
