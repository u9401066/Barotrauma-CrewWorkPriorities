// 2.22.1 P1 home loop: the rest (SPEC §3.5) and the rest rooms. AIObjectiveIdle stays vanilla: TaskSpawner.ApplyIdle pins its
// room (StayInHull) to RestHull the way it pins a tethered bot's, and gives the profile's or the player's room back after.
using Barotrauma;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>The rest: one line per empty period (at most every 10 minutes), the free bots idle aboard, a new job ends it.</summary>
    internal static partial class HomeLoop
    {
        /// <summary>The rest line is said again only this long after the last time (SPEC §3.5).</summary>
        private const double RestLineGap = 600.0;
        /// <summary>The rest room by the dock is chosen among the dry rooms within this walk of the dock's room.</summary>
        private const float DockWalk = 20f;
        /// <summary>A room with this much water or more is no rest room (percent).</summary>
        private const float DryWater = 10f;
        /// <summary>The rest room by the dock is chosen again after this long (water comes and goes).</summary>
        private const double DockRoomEvery = 30.0;

        /// <summary>Since when the backlog has been empty while docked (NaN: it isn't).</summary>
        private static ref double emptySince => ref Mine.emptySince;
        /// <summary>When the rest line was last said (NegativeInfinity: not this round).</summary>
        private static ref double restSaidAt => ref Mine.restSaidAt;
        /// <summary>The rest room by the dock as last chosen, and when.</summary>
        private static ref Hull dockRoom => ref Mine.dockRoom;
        /// <summary>When the rest room by the dock was last chosen.</summary>
        private static ref double dockRoomAt => ref Mine.dockRoomAt;
        /// <summary>The main sub's rooms matching each profile's idleroom text, this stay.</summary>
        private static Dictionary<string, List<Hull>> profileRooms => Mine.profileRooms;

        /// <summary>Rest periods begun this round.</summary>
        internal static int RestPeriods { get => Mine.RestPeriods; private set => Mine.RestPeriods = value; }
        /// <summary>Rest lines said this round.</summary>
        internal static int RestLines { get => Mine.RestLines; private set => Mine.RestLines = value; }
        /// <summary>Rest lines said in the current (or last) rest period: the live check wants at most 1.</summary>
        internal static int LinesThisPeriod { get => Mine.LinesThisPeriod; private set => Mine.LinesThisPeriod = value; }
        /// <summary>The shortest gap between two rest lines this round (PositiveInfinity: fewer than two).</summary>
        internal static double ShortestLineGap { get => Mine.ShortestLineGap; private set => Mine.ShortestLineGap = value; }

        /// <summary>
        /// The rest room for a free bot's idle while resting (TaskSpawner.ApplyIdle pins idle there; null: no rest, the
        /// profile's idle): docked and resting with &lt;HomeFixes rest&gt; on, a managed bot that isn't the watch (it rests at its
        /// post: its tether). The profile's idleroom aboard the main sub if it names one there, else the largest dry room
        /// near the dock aboard.
        /// </summary>
        public static Hull RestHull(Character bot)
        {
            if (!Resting || !Fixes.HomeRest.On || Mode != HomeMode.Docked || bot == null || !Config.IsManagedBot(bot) || SubWatch.IsWatch(bot)) { return null; }
            if (Submarine.MainSub == null) { return null; }
            return ProfileRoom(bot) ?? DockRoom(GameClock.Now);
        }

        /// <summary>The rest step: the empty clock, the rest begun (said once) when it has run &lt;HomeFixes restafter&gt; s, ended by any work.</summary>
        private static void StepRest(double now)
        {
            if (!Fixes.HomeRest.On || Mode != HomeMode.Docked)
            {
                emptySince = double.NaN;
                if (Resting) { EndRest(Fixes.HomeRest.On ? HomeModes.Words(Mode) : "休息關了"); }
                return;
            }
            int total = HomeBacklog.Total();
            if (total > 0)
            {
                emptySince = double.NaN;
                if (Resting) { EndRest($"有新的工作：{HomeBacklog.Words()}"); }
                return;
            }
            if (double.IsNaN(emptySince)) { emptySince = now; }
            if (!Resting && HomeModes.Rests(Mode, total, now - emptySince, Fixes.HomeRestAfter.Value)) { BeginRest(now); }
        }

        /// <summary>
        /// The rest begins: one bot (the watch, else the first free one) says the line unless it was said less than
        /// <see cref="RestLineGap"/> s ago; with the line, one console line and the docked summary (Harbor.Summary).
        /// </summary>
        private static void BeginRest(double now)
        {
            Resting = true;
            RestPeriods++;
            LinesThisPeriod = 0;
            if (now - restSaidAt < RestLineGap)
            {
                Journal.Verbose(Audit.Mechanism.HomePort, "家裡的事又做完了：休息（距上次說不到 10 分鐘，不再說）");
                return;
            }
            var speaker = Speaker();
            if (speaker != null && Speech.Say(speaker, Talk.Report, Topic.Work, Lines.Get("home.rest", "家裡的事都做完了，我們先休息，有事叫我。"), "cwphomerest", (float)RestLineGap, crew: true))
            {
                LinesThisPeriod++;
                RestLines++;
                if (!double.IsNegativeInfinity(restSaidAt)) { ShortestLineGap = Math.Min(ShortestLineGap, now - restSaidAt); }
            }
            restSaidAt = now;
            var room = DockRoom(now);
            Journal.Note(Audit.Mechanism.HomePort, $"家裡的事都做完了：有空的人回船上休息（{(room == null ? "各自的房間" : HullChart.RoomName(room))}，值班 {SubWatch.Watcher?.Name ?? "沒有"}）", always: true);
            PrintSummary();
        }

        /// <summary>The rest ends without a word (a journal line kept for cwp_board log).</summary>
        private static void EndRest(string why)
        {
            Resting = false;
            Journal.Verbose(Audit.Mechanism.HomePort, $"不休息了（{why}）");
        }

        /// <summary>The docked summary (P4's Harbor.Summary) on the console, if it has one; a line that brings its own tag is printed as it is.</summary>
        internal static void PrintSummary()
        {
            string summary = SummaryText();
            if (summary.Length == 0) { return; }
            if (summary.StartsWith("[CWP", StringComparison.Ordinal)) { Journal.Line(summary); }
            else { Journal.Note(Audit.Mechanism.HomePort, summary, always: true); }
        }

        /// <summary>Harbor.Summary(), a failure logged and read as nothing.</summary>
        internal static string SummaryText()
        {
            try { return Harbor.Summary() ?? ""; }
            catch (Exception e)
            {
                ModLog.Error("Harbor.Summary", e);
                return "";
            }
        }

        /// <summary>Who says the rest line: the watch, else the first managed bot at home that can speak and holds no work.</summary>
        private static Character Speaker()
        {
            if (SubWatch.Watcher is Character watch && Speech.CanSpeak(watch)) { return watch; }
            foreach (var c in Roster.Bots)
            {
                if (Speech.CanSpeak(c) && HomeScope.IsAtHome(c) && Leases.Of(c) == null) { return c; }
            }
            return null;
        }

        /// <summary>The nearest main-sub room the bot's profile names as its idleroom (null: none named, or none aboard).</summary>
        private static Hull ProfileRoom(Character bot)
        {
            string text = Config.GetProfile(bot)?.IdleRoom;
            if (string.IsNullOrEmpty(text)) { return null; }
            if (!profileRooms.TryGetValue(text, out var rooms))
            {
                rooms = new List<Hull>();
                foreach (var h in Hull.HullList)
                {
                    if (h.Submarine == Submarine.MainSub && !h.AvoidStaying && Matches(h, text)) { rooms.Add(h); }
                }
                profileRooms[text] = rooms;
            }
            Hull best = null;
            float bestDistance = float.MaxValue;
            foreach (var h in rooms)
            {
                if (h.Removed) { continue; }
                float d = Microsoft.Xna.Framework.Vector2.DistanceSquared(h.WorldPosition, bot.WorldPosition);
                if (d < bestDistance) { best = h; bestDistance = d; }
            }
            return best;
        }

        /// <summary>The room's name or display name contains the text (case ignored; TaskSpawner's idleroom rule).</summary>
        private static bool Matches(Hull hull, string text) =>
            (hull.RoomName?.IndexOf(text, StringComparison.OrdinalIgnoreCase) ?? -1) >= 0 ||
            (hull.DisplayName?.Value?.IndexOf(text, StringComparison.OrdinalIgnoreCase) ?? -1) >= 0;

        /// <summary>
        /// The largest dry room of the main sub within <see cref="DockWalk"/> s of the room by the dock to our station (no
        /// AvoidStaying, not a wet room, under <see cref="DryWater"/>% water, no pen); else the largest dry room aboard; null
        /// without a main sub. Chosen again every <see cref="DockRoomEvery"/> s.
        /// </summary>
        internal static Hull DockRoom(double now)
        {
            var sub = Submarine.MainSub;
            if (sub == null) { return null; }
            if (dockRoom != null && !dockRoom.Removed && dockRoom.Submarine == sub && now - dockRoomAt < DockRoomEvery) { return dockRoom; }
            dockRoomAt = now;
            var dock = DockHull(sub);
            Hull near = null, largest = null;
            foreach (var h in Hull.HullList)
            {
                if (h.Submarine != sub || h.Removed || h.AvoidStaying || h.IsWetRoom || h.WaterPercentage >= DryWater || HomeScope.IsPen(h)) { continue; }
                if (largest == null || h.Volume > largest.Volume) { largest = h; }
                if (dock != null && HullChart.Seconds(dock, h) <= DockWalk && (near == null || h.Volume > near.Volume)) { near = h; }
            }
            dockRoom = near ?? largest;
            return dockRoom;
        }

        /// <summary>The main sub's room at its docking port joined to our station (the nearest room to the port; null: not docked there).</summary>
        private static Hull DockHull(Submarine sub)
        {
            var station = HomeScope.Station;
            if (station == null) { return null; }
            foreach (var port in Barotrauma.Items.Components.DockingPort.List)
            {
                if (port?.Item == null || port.Item.Submarine != sub || !port.Docked || port.DockingTarget?.Item?.Submarine != station) { continue; }
                if (port.Item.CurrentHull != null) { return port.Item.CurrentHull; }
                Hull nearest = null;
                float best = float.MaxValue;
                foreach (var h in Hull.HullList)
                {
                    if (h.Submarine != sub) { continue; }
                    float d = Microsoft.Xna.Framework.Vector2.DistanceSquared(h.WorldPosition, port.Item.WorldPosition);
                    if (d < best) { nearest = h; best = d; }
                }
                return nearest;
            }
            return null;
        }

        /// <summary>A new stay: no rest, the rooms chosen afresh, the idle reports of the last stay forgotten.</summary>
        private static void StayBegins()
        {
            Resting = false;
            emptySince = double.NaN;
            LinesThisPeriod = 0;
            dockRoom = null;
            dockRoomAt = double.NegativeInfinity;
            profileRooms.Clear();
            idleSince.Clear();
        }

        /// <summary>Round start: the rest state and the counts.</summary>
        private static void ResetRest()
        {
            emptySince = double.NaN;
            restSaidAt = double.NegativeInfinity;
            dockRoom = null;
            dockRoomAt = double.NegativeInfinity;
            profileRooms.Clear();
            RestPeriods = RestLines = LinesThisPeriod = 0;
            ShortestLineGap = double.PositiveInfinity;
        }
    }
}
