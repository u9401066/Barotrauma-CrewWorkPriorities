using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// What the crew knows. A fire, breach, damaged device, injured crewmate, intruder or overheating reactor only
    /// drives the crew once someone perceived it: seen or heard by a crew member (bot or player), shown on a status
    /// monitor, sensed by a skilled crew member nearby, or announced by an alarm. Whoever finds it reports it like
    /// vanilla does (chat line + report icon): over the radio to everyone whose headset receives it, otherwise only
    /// to those within earshot. Room water/oxygen levels are what someone last saw (forgotten after a minute). Sounds
    /// carry along the rooms (<see cref="Senses"/>); smoke smelled and an explosion or a hit on the hull heard without
    /// a known cause are only clues of where to look (<c>Awareness.Clues</c>), until someone sees what it was.
    /// </summary>
    internal static partial class Awareness
    {
        internal static Module Register() => new Module("感知")
        {
            Reset = Reset,
            Sections = new[] { new SettingsSection("Awareness", Settings.Load) },
            Patches = p =>
            {
                // Vanilla reports (bot or player order) spread knowledge like a radio call.
                p.Patch(typeof(HumanAIController), nameof(HumanAIController.ReportProblem), typeof(Awareness), postfix: nameof(ReportProblemPostfix));
                p.Patch(typeof(CrewManager), nameof(CrewManager.AddOrder), typeof(Awareness), postfix: nameof(AddOrderPostfix));
                p.Patch(typeof(Character), nameof(Character.Speak), typeof(Awareness), prefix: nameof(SpeakPrefix));
            }
        };

        /// <summary>
        /// Line of sight that counts windows, uncached. 1.15's <see cref="Character.CanSeeTarget"/> caches the answer for a
        /// second per target without the window flag, shared with vanilla's own no-window checks (so either would get the
        /// other's answer).
        /// </summary>
        internal static bool SeesThroughWindows(Character c, ISpatialEntity target)
        {
            if (c == null || target == null) { return false; }
            ISpatialEntity eye = (ISpatialEntity)c.AnimController?.GetLimb(LimbType.Head) ?? (ISpatialEntity)c.AnimController?.GetLimb(LimbType.Torso) ?? c;
            return target is Character tc
                ? ISpatialEntity.IsCharacterVisible(tc, eye, seeThroughWindows: true)
                : ISpatialEntity.CheckVisibility(target, eye, seeThroughWindows: true);
        }

        public enum Kind { Fire, Breach, Device, Patient, Intruder, Overheat }

        private sealed class Event
        {
            public Kind Kind;
            public Entity Target;
            public Hull Hull;
            public Vector2 Position;
            public Submarine Sub;
            /// <summary>When it started (or CWP first saw it).</summary>
            public double Since;
            /// <summary>Heard within this distance (0 = silent).</summary>
            public float Noise;
            public bool Alive;
            /// <summary>Went out over the radio (or an alarm): no need to report it again.</summary>
            public bool Broadcast;
            /// <summary>2.21.1 (6a): went out over the radio (not only an alarm): a crewmate who comes to, or back in range, catches up on it.</summary>
            public bool Radioed;
            public bool Alarmed;
            public readonly HashSet<Character> Knowers = new HashSet<Character>();
        }

        /// <summary>
        /// A room's water/oxygen level nobody has looked at for this long counts as normal again; 2.21.1 (WP10, &lt;KnowingFixes
        /// stale&gt;): kept for stalehold seconds more, then unknown (not dry: <see cref="Unknown"/>).
        /// </summary>
        private const double ObservationTtl = 60.0;
        private const double DetectorRescan = 15.0;
        private const float OutsideSight = 1500f;
        /// <summary>The same chat line from anyone in the crew is not repeated within this many seconds.</summary>
        private const double RepeatLine = 30.0;
        private static readonly Identifier[] ReportOrders =
        {
            "reportfire".ToIdentifier(), "reportbreach".ToIdentifier(), "reportbrokendevices".ToIdentifier(),
            "requestfirstaid".ToIdentifier(), "reportintruders".ToIdentifier(), Identifier.Empty,
        };
        private static readonly string[] KindNames = { "火災", "破洞", "損壞裝置", "傷患", "入侵者", "反應爐過熱" };

        private static readonly Dictionary<(Kind, Entity), Event> events = new Dictionary<(Kind, Entity), Event>();
        private static readonly Dictionary<Hull, (float Water, float Oxygen, double Time)> observed = new Dictionary<Hull, (float, float, double)>();
        private static readonly List<Character> crew = new List<Character>();
        private static readonly Dictionary<Character, WifiComponent> radioOut = new Dictionary<Character, WifiComponent>();
        private static readonly List<ItemComponent> detectors = new List<ItemComponent>();
        private static readonly List<(Character Who, Event Event, string How)> finders = new List<(Character, Event, string)>();
        private static readonly HashSet<Hull> seen = new HashSet<Hull>();
        private static readonly List<(Kind, Entity)> stale = new List<(Kind, Entity)>();
        private static readonly List<(string Source, string What)> alarms = new List<(string, string)>();
        private static double nextDetectorScan;
        private static bool speaking;
        private static bool saying;

        private sealed class Told
        {
            public readonly List<string> News = new List<string>();
            public readonly HashSet<Character> Heard = new HashSet<Character>();
            public bool Radio;
        }

        // Chat throttle: crew-wide gap, per-bot gap, identical lines.
        private static readonly Identifier[] UrgentReports =
        {
            "reportfire".ToIdentifier(), "requestfirstaid".ToIdentifier(), "reportintruders".ToIdentifier(),
        };
        private static readonly Dictionary<Character, double> nextLineBy = new Dictionary<Character, double>();
        private static readonly Dictionary<string, double> recentLines = new Dictionary<string, double>();
        private static readonly List<string> oldLines = new List<string>();
        private static double nextLine;
        private static (Character Giver, Identifier Order, double Time) lastOrder;
        private static int mutedLines;

        /// <summary>Off: everything counts as known (old omniscient behaviour).</summary>
        public static bool Enabled => Settings.Enabled && Config.IsAuthority;

        public static void Reset()
        {
            events.Clear();
            observed.Clear();
            detectors.Clear();
            nextDetectorScan = 0;
            nextLineBy.Clear();
            recentLines.Clear();
            nextLine = 0;
            lastOrder = default;
            mutedLines = 0;
            clues.Clear();
            fireKnownAt = double.NegativeInfinity;
            dwellers.Clear();
            dwellerReports = 0;
            asked.Clear();
            ResetAir();
            ResetKnowing();
            ResetStale();
        }

        /// <summary>
        /// Some crew member knows about it. 2.21.1 (6a, &lt;KnowingFixes catchup&gt;): a conscious one, or it was broadcast (it is
        /// on the radio net or an alarm rang); a knower lying unconscious who never passed it on no longer counts. Never with
        /// no knower left (they all died: as in 2.21.0).
        /// </summary>
        public static bool Known(Kind kind, Entity target) =>
            !Enabled || (target != null && events.TryGetValue((kind, target), out var e) && e.Knowers.Count > 0 && (!Fixes.Catchup.On || e.Broadcast || AnyAwake(e.Knowers)));

        public static bool Knows(Character c, Kind kind, Entity target) =>
            !Enabled || (target != null && events.TryGetValue((kind, target), out var e) && e.Knowers.Contains(c));

        /// <summary>The room's water level as last seen by the crew (unseen = dry).</summary>
        public static float Water(Hull hull) => !Enabled ? hull.WaterPercentage : Observation(hull, out var o) ? o.Water : 0f;

        public static float Oxygen(Hull hull) => !Enabled ? hull.OxygenPercentage : Observation(hull, out var o) ? o.Oxygen : 100f;

        public static float WaterVolume(Hull hull) => !Enabled ? hull.WaterVolume : Water(hull) / 100f * hull.Volume;

        /// <summary>When the crew last saw the room's water (now with awareness off; never: negative infinity).</summary>
        internal static double WaterSeenAt(Hull hull) =>
            !Enabled ? Timing.TotalTime : hull != null && observed.TryGetValue(hull, out var o) ? o.Time : double.NegativeInfinity;

        /// <summary>The room was seen recently enough for its last values to stand (60 s; with stale on, 60 s plus stalehold).</summary>
        private static bool Observation(Hull hull, out (float Water, float Oxygen, double Time) o) =>
            observed.TryGetValue(hull, out o) && Timing.TotalTime - o.Time < Kept;

        /// <summary>How long a room's last seen values stand (seconds): 60, and the hold with &lt;KnowingFixes stale&gt;.</summary>
        private static double Kept => Fixes.Stale.On ? ObservationTtl + Fixes.StaleHold.Value : ObservationTtl;

        /// <summary>
        /// 2.21.1 (WP10): nobody has seen the room within 60 s plus the hold (or ever): its water and air are unknown, not
        /// dry (damage control's base ring doesn't start from it). Always false with stale off or awareness off (2.21.0).
        /// </summary>
        internal static bool Unknown(Hull hull) => Enabled && Fixes.Stale.On && hull != null && !Observation(hull, out _);

        /// <summary>2.22.0: the crew knows the room's water and air now (seen within the time its values stand; always with awareness off): the ledger's basis for a room's air.</summary>
        internal static bool Seen(Hull hull) => hull != null && (!Enabled || Observation(hull, out _));

        public static void Refresh()
        {
            if (!Enabled || Submarine.MainSub == null)
            {
                if (events.Count > 0 || observed.Count > 0) { Reset(); }
                return;
            }
            double now = Timing.TotalTime;
            ScanEvents(Submarine.MainSub);
            GatherCrew();
            if (now >= nextDetectorScan)
            {
                nextDetectorScan = now + DetectorRescan;
                ScanDetectors();
            }
            finders.Clear();
            alarms.Clear();
            Senses.Update(now);
            Alarms(now);
            foreach (var c in crew) { Perceive(c, now); }
            Witness();
            Share();
            CatchUp(now);
            NoteStale(now);
            UpdateClues(now);
            if (alarms.Count > 0)
            {
                string list = string.Join("；", alarms.GroupBy(a => a.Source).Select(g => $"{g.Key}：{Counted(g.Select(a => a.What).ToList())}"));
                DebugConsole.NewMessage($"[CWP] 警報：{list} → 船上的人都知道了", Color.Orange);
            }
        }

        /// <summary>"A×3、B" (identical entries merged), at most <paramref name="limit"/> distinct ones.</summary>
        private static string Counted(List<string> items, int limit = 4)
        {
            var groups = items.GroupBy(s => s).Select(g => g.Count() > 1 ? $"{g.Key}×{g.Count()}" : g.Key).ToList();
            return string.Join("、", groups.Take(limit)) + (groups.Count > limit ? $" 等 {items.Count} 件" : "");
        }

        public static string Summary()
        {
            if (!Enabled) { return "感知：關閉（全知模式）"; }
            var parts = new List<string>();
            foreach (Kind kind in Enum.GetValues(typeof(Kind)))
            {
                int all = 0, known = 0;
                foreach (var e in events.Values)
                {
                    if (e.Kind != kind) { continue; }
                    all++;
                    if (e.Knowers.Count > 0) { known++; }
                }
                if (all > 0) { parts.Add($"{KindNames[(int)kind]} {known}/{all}"); }
            }
            string muted = (mutedLines > 0 ? $"；聊天略過 {mutedLines} 行重複/過密回報" : "") + DwellerSummary();
            return $"感知（已知/實際）：{(parts.Count > 0 ? string.Join("、", parts) : "無事件")}{muted}｜{ClueSummary()}";
        }
    }
}
