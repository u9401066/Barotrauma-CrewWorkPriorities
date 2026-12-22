// 2.22.0 P4 (A4, <ShipFixes airalert>, decision D7): the 維生 domain's Report cell (P1's adapter returns it) and the sub
// alert's air and lethal-pressure items.
using Barotrauma;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 空氣和水壓上船況通報 (2.22.0 A4). Until 2.21.3 the air and the lethal-pressure clocks were known only to the F3 console's
    /// damage-control lines: a player away never heard "the engine room has 40 seconds of air". Now the running air and
    /// pressure countdowns the crew knows (<see cref="ShipLedger.Known"/>: never a room no crewmate saw, I3) get one
    /// "[CWP 通報]" line per room per episode and go into the away alert ("X 一帶空氣 N 秒", "Y 將有致命水壓（N 秒）"); D7: a room
    /// with crew in it and under <see cref="AirRadio"/> seconds is life-critical, one radio line per room per episode; everything
    /// else stays on the alert and the console. Off (&lt;ShipFixes airalert="false"&gt;): 2.21.3.
    /// </summary>
    internal static partial class SubAlert
    {
        /// <summary>A countdown is news below this many seconds (a slow drain over an hour isn't).</summary>
        private const float AirShown = 300f;
        /// <summary>Below this many seconds, in a room with crew in it, the countdown is life-critical (D7: the radio).</summary>
        private const float AirRadio = 120f;
        /// <summary>A room's episode ends after its countdown has been gone this long (seconds).</summary>
        private const double AirEpisodeGap = 30.0;
        /// <summary>At most this many air and this many pressure items in one alert.</summary>
        private const int AirPartsMax = 2;
        /// <summary>For the self check: a room counts as seen by the crew this long after its last observation, past the awareness hold.</summary>
        private const double SeenMargin = 120.0;

        /// <summary>One air or pressure item said (journal or alert), and whether the crew had seen that room then (I3).</summary>
        internal readonly struct AirItem
        {
            /// <summary>Air or Pressure.</summary>
            public readonly StockKind Kind;
            /// <summary>The room's hull id.</summary>
            public readonly int Site;
            /// <summary>The words said.</summary>
            public readonly string Text;
            /// <summary>Crew in or next to the room, or the room observed within the awareness hold.</summary>
            public readonly bool Seen;

            /// <summary>Builds an item.</summary>
            public AirItem(StockKind kind, int site, string text, bool seen)
            {
                Kind = kind;
                Site = site;
                Text = text;
                Seen = seen;
            }
        }

        /// <summary>When each (kind, room) countdown was last seen running (its episode).</summary>
        private static readonly Dictionary<(StockKind Kind, int Site), double> airSeen = new Dictionary<(StockKind, int), double>();
        /// <summary>Rooms whose console line was written this episode.</summary>
        private static readonly HashSet<(StockKind Kind, int Site)> airNoted = new HashSet<(StockKind, int)>();
        /// <summary>Rooms whose radio line was said this episode.</summary>
        private static readonly HashSet<(StockKind Kind, int Site)> airRadioed = new HashSet<(StockKind, int)>();
        /// <summary>
        /// 2.22.2 review (foundation-1): rooms whose radio line was not said (nobody could talk, or the line was held) and when
        /// it is tried again; the journal notes only the first miss of an episode.
        /// </summary>
        private static readonly Dictionary<(StockKind Kind, int Site), double> airRetry = new Dictionary<(StockKind, int), double>();
        /// <summary>Seconds between tries of a radio line that was not said.</summary>
        private const double AirRetryGap = 5.0;
        /// <summary>The air and pressure items said this round (journal or alert), the latest last; bounded.</summary>
        private static readonly List<AirItem> airItems = new List<AirItem>();

        /// <summary>The air and pressure items said this round (for the self check).</summary>
        internal static IReadOnlyList<AirItem> AirItems => airItems;

        /// <summary>The 維生 domain's Report cell: the console line and (D7) the radio line per room per episode.</summary>
        internal static Stage AirReport(ReportContext c)
        {
            const string Note = "空氣和致命水壓上船況通報和 F3；有人在的房間才上無線電";
            if (!Fixes.AirAlert.On) { return Stage.Off("<ShipFixes airalert> 關"); }
            if (!Config.IsAuthority || !Config.Enabled) { return Stage.Partial(Note, 0); }
            double now = c.Now;
            int shown = 0;
            foreach (var d in c.Known)
            {
                if (!News(d, out var hull)) { continue; }
                // 2.23.1: a forecast is said once it has held (SubAlert.AirForecast.cs).
                if (d.Stock.Kind == StockKind.Air && !AirHolds(d.Site, d.Seconds, now)) { continue; }
                shown++;
                var key = (d.Stock.Kind, d.Site);
                airSeen[key] = now;
                string words = Words(d, hull);
                if (airNoted.Add(key))
                {
                    Journal.Note("通報", $"{words}（{Awareness.CrewIn(hull)} 人在裡面）（機制：船況通報）", always: true);
                    Keep(d, hull, words, now);
                }
                // 2.22.2 review (foundation-1): the room counts as told only when the line was said; else it is tried again shortly.
                if (d.Seconds < AirRadio && Awareness.CrewIn(hull) > 0 && !airRadioed.Contains(key)
                    && (!airRetry.TryGetValue(key, out double retryAt) || now >= retryAt))
                {
                    if (RadioAir(d, hull, note: !airRetry.ContainsKey(key))) { airRadioed.Add(key); airRetry.Remove(key); }
                    else { airRetry[key] = now + AirRetryGap; }
                }
            }
            TrimAirWatched(now);
            foreach (var key in airSeen.Where(p => now - p.Value >= AirEpisodeGap).Select(p => p.Key).ToList())
            {
                airSeen.Remove(key);
                airNoted.Remove(key);
                airRadioed.Remove(key);
                airRetry.Remove(key);
            }
            return Stage.Ran(shown);
        }

        /// <summary>The away alert's air and pressure parts (the soonest first, at most two of each); raises the level.</summary>
        private static void AirParts(List<string> parts, ref int level)
        {
            double now = Timing.TotalTime;
            foreach (var kind in new[] { StockKind.Air, StockKind.Pressure })
            {
                var items = new List<(Countdown D, Hull Hull)>();
                foreach (var d in ShipLedger.Known)
                {
                    if (d.Stock.Kind == kind && News(d, out var hull) && (kind != StockKind.Air || AirHeld(d.Site, d.Seconds))) { items.Add((d, hull)); }
                }
                foreach (var (d, hull) in items.OrderBy(i => i.D.Seconds).Take(AirPartsMax))
                {
                    string words = Words(d, hull);
                    parts.Add(words);
                    Keep(d, hull, words, now);
                    level = System.Math.Max(level, d.Seconds < AirRadio && Awareness.CrewIn(hull) > 0 ? 2 : 1);
                }
            }
        }

        /// <summary>A running known air or pressure countdown below <see cref="AirShown"/> in a room of a crew sub.</summary>
        private static bool News(in Countdown d, out Hull hull)
        {
            hull = null;
            if ((d.Stock.Kind != StockKind.Air && d.Stock.Kind != StockKind.Pressure) || !d.Running || !d.Known || d.Seconds >= AirShown) { return false; }
            hull = Leases.HullOf(d.Site);
            return hull != null && WorldState.IsCrewSub(hull.Submarine);
        }

        /// <summary>
        /// "X 一帶空氣 N 秒" / "Y 將有致命水壓（N 秒）"; a countdown already at 0 (the air below the line, the room already
        /// lethal) is said as happening now: "X 一帶空氣不夠了" / "Y 已經是致命水壓".
        /// </summary>
        private static string Words(in Countdown d, Hull hull)
        {
            string room = Storage.HullName(hull);
            bool now = d.Seconds < 1f;
            return d.Stock.Kind == StockKind.Air
                ? now ? $"{room}一帶空氣不夠了" : $"{room}一帶空氣 {DamageControl.Seconds(d.Seconds)}"
                : now ? $"{room}已經是致命水壓" : $"{room}將有致命水壓（{DamageControl.Seconds(d.Seconds)}）";
        }

        /// <summary>
        /// Records an item said, with whether the crew knew the room (independent of the ledger's basis): someone in or next
        /// to it, its water seen recently, or (pressure) a breach into it the crew knows (the forecast is made from that breach).
        /// </summary>
        private static void Keep(in Countdown d, Hull hull, string words, double now)
        {
            bool seen = Awareness.CrewIn(hull) > 0 || Awareness.NextToOccupied(hull) ||
                now - Awareness.WaterSeenAt(hull) < 60.0 + Fixes.StaleHold.Value + SeenMargin ||
                (d.Stock.Kind == StockKind.Pressure && KnownBreachInto(hull));
            if (airItems.Count >= 64) { airItems.RemoveAt(0); }
            airItems.Add(new AirItem(d.Stock.Kind, d.Site, words, seen));
        }

        /// <summary>A breach into the room that some crew member knows about.</summary>
        private static bool KnownBreachInto(Hull hull)
        {
            foreach (var gap in hull.ConnectedGaps)
            {
                if (ShipFacts.IsBreach(gap) && Awareness.Known(Awareness.Kind.Breach, gap)) { return true; }
            }
            return false;
        }

        /// <summary>D7: the life-critical line on the radio, by someone in the room if possible; nobody: the console line was all.</summary>
        private static bool RadioAir(in Countdown d, Hull hull, bool note)
        {
            string room = Storage.HullName(hull), n = $"{d.Seconds:0}";
            bool air = d.Stock.Kind == StockKind.Air;
            // Already at 0: said as happening now, not "in about 0 seconds".
            string line = d.Seconds < 1f
                ? air ? Lines.Get("ship.air.room.now", "[room]一帶的空氣已經不夠了，大家注意！", ("room", room))
                    : Lines.Get("ship.pressure.room.now", "[room]已經是致命水壓了，沒穿潛水衣的快出來！", ("room", room))
                : air ? Lines.Get("ship.air.room", "[room]一帶的空氣大約 [n] 秒後就不夠了，大家注意！", ("room", room), ("n", n))
                    : Lines.Get("ship.pressure.room", "[room]快淹滿了，大約 [n] 秒後水壓會致命，沒穿潛水衣的快出來！", ("room", room), ("n", n));
            var speaker = Speech.Anyone(prefer: c => c.CurrentHull == hull);
            bool said = speaker != null && Speech.Say(speaker, Talk.Alert, Topic.Damage, line, $"cwpair{d.Stock.Kind}{d.Site}", $"air:{d.Stock.Kind}:{d.Site}", Speech.LifeWarning, 0f, crew: true);
            if (said || note)
            {
                Journal.Note("通報", $"→ 無線電：{line}（{(said ? speaker.Name : speaker == null ? "沒有能通話的船員，稍後再試" : $"{speaker.Name} 沒說出口，稍後再試")}）（機制：船況通報）", always: true);
            }
            return said;
        }

        /// <summary>Round start: no episodes, no items.</summary>
        private static void ResetAir()
        {
            airSeen.Clear();
            airNoted.Clear();
            airRadioed.Clear();
            airRetry.Clear();
            airItems.Clear();
            airWatched.Clear();
        }
    }
}
