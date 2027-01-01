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
            Sections = new[] { new SettingsSection("Awareness", Settings.Load) },
            Patches = p =>
            {
                // Vanilla reports (bot or player order) spread knowledge like a radio call.
                p.Patch(typeof(HumanAIController), nameof(HumanAIController.ReportProblem), typeof(Awareness), postfix: nameof(ReportProblemPostfix));
                p.Patch(typeof(CrewManager), nameof(CrewManager.AddOrder), typeof(Awareness), postfix: nameof(AddOrderPostfix));
                // 2.22.2 M4: the report gaps run first inside Speech.VanillaSpeakPrefix (the one Character.Speak prefix).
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
            /// <summary>Direct sight, sound or a witness report. A radio relay cannot renew an intruder's position.</summary>
            public double LocatedAt = double.NegativeInfinity;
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
        /// <summary>As for a gunner's fresh contact, an intruder needs fresh evidence after 15 seconds.</summary>
        private const double IntruderMemory = 15.0;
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

        private static Dictionary<(Kind, Entity), Event> events => Mine.events;
        private static Dictionary<Hull, RoomReading> observed => Mine.observed;
        private static List<Character> crew => Mine.crew;
        private static Dictionary<Character, WifiComponent> radioOut => Mine.radioOut;
        private static List<ItemComponent> detectors => Mine.detectors;
        private static List<(Character Who, Event Event, string How)> finders => Mine.finders;
        private static HashSet<Hull> seen => Mine.seen;
        private static readonly List<(Kind, Entity)> stale = new List<(Kind, Entity)>();
        private static List<(string Source, string What)> alarms => Mine.alarms;
        private static ref double nextDetectorScan => ref Mine.nextDetectorScan;
        private static ref bool speaking => ref Mine.speaking;
        private static ref bool saying => ref Mine.saying;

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
        private static Dictionary<Character, double> nextLineBy => Mine.nextLineBy;
        private static Dictionary<string, double> recentLines => Mine.recentLines;
        private static List<string> oldLines => Mine.oldLines;
        private static ref double nextLine => ref Mine.nextLine;
        private static ref (Character Giver, Identifier Order, double Time) lastOrder => ref Mine.lastOrder;
        private static ref int mutedLines => ref Mine.mutedLines;

        /// <summary>Off: everything counts as known (old omniscient behaviour).</summary>
        public static bool Enabled => Settings.Enabled && Config.IsAuthority;

        /// <summary>Awareness was switched off, or there is no main sub: nothing is known any more.</summary>
        private static void ForgetAll()
        {
            events.Clear();
            Mine.upright.Clear();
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
            ForgetAir();
            ForgetSlept();
            ForgetStale();
        }

        /// <summary>
        /// Some crew member knows about it. 2.21.1 (6a; 2.22.9: always, catchup retired): a conscious one, or it was broadcast (it is
        /// on the radio net or an alarm rang); a knower lying unconscious who never passed it on no longer counts. Never with
        /// no knower left (they all died: as in 2.21.0).
        /// </summary>
        public static bool Known(Kind kind, Entity target) =>
            !Enabled || (target != null && events.TryGetValue((kind, target), out var e) && e.Knowers.Count > 0 && Current(e) && (e.Broadcast || AnyAwake(e.Knowers)));

        public static bool Knows(Character c, Kind kind, Entity target) =>
            !Enabled || (target != null && events.TryGetValue((kind, target), out var e) && e.Knowers.Contains(c) && Current(e));

        /// <summary>Only a recent report about this room can be used to send help here.</summary>
        internal static bool IntruderContact(bool sameRoom, double age) => sameRoom && age >= 0 && age <= IntruderMemory;

        private static Hull IntruderRoom(Character c) => c.CurrentHull ?? c.AnimController?.CurrentHull;

        private static bool Current(Event e) => e.Kind != Kind.Intruder ||
            (e.Target is Character c && IntruderContact(e.Hull == IntruderRoom(c), GameClock.Now - e.LocatedAt));

        /// <summary>The room reported to the caregiver. Never transfer a sighting to a new room between scans.</summary>
        internal static bool KnowsIntruderAt(Character caregiver, Character intruder, Hull room) =>
            !Enabled ? IntruderRoom(intruder) == room :
            events.TryGetValue((Kind.Intruder, intruder), out var e) && e.Hull == room && e.Knowers.Contains(caregiver) && Current(e);

        /// <summary>The room's water level as last seen by the crew (unseen = dry).</summary>
        public static float Water(Hull hull) => !Enabled ? hull.WaterPercentage : Observation(hull, out var o) ? o.Water : 0f;

        public static float Oxygen(Hull hull) => !Enabled ? hull.OxygenPercentage :
            observed.TryGetValue(hull, out var o) && o.AirKnown(GameClock.Now, Kept) ? o.Oxygen : 100f;

        public static float WaterVolume(Hull hull) => !Enabled ? hull.WaterVolume : Water(hull) / 100f * hull.Volume;

        /// <summary>When the crew last saw the room's water (now with awareness off; never: negative infinity).</summary>
        internal static double WaterSeenAt(Hull hull) =>
            !Enabled ? GameClock.Now : hull != null && observed.TryGetValue(hull, out var o) ? o.Time : double.NegativeInfinity;

        /// <summary>The room's water was seen recently enough for its last value to stand (60 s plus stalehold).</summary>
        private static bool Observation(Hull hull, out RoomReading o) =>
            observed.TryGetValue(hull, out o) && GameClock.Now - o.Time < Kept;

        /// <summary>How long a room's last seen values stand (seconds): 60 and the hold (&lt;KnowingFixes stalehold&gt;; 2.22.9: stale retired, always).</summary>
        private static double Kept => ObservationTtl + Fixes.StaleHold.Value;

        /// <summary>
        /// The base ring needs both water and air. A lone water alarm cannot certify breathable air.
        /// </summary>
        internal static bool Unknown(Hull hull) => Enabled && hull != null &&
            (!Observation(hull, out var o) || !o.AirKnown(GameClock.Now, Kept));

        /// <summary>The ledger reads live air. Only a direct reading this update can vouch for that value.</summary>
        internal static bool Seen(Hull hull) => hull != null &&
            (!Enabled || (observed.TryGetValue(hull, out var o) && o.AirAt == GameClock.Now));

        public static void Refresh()
        {
            if (!Enabled || Submarine.MainSub == null)
            {
                if (events.Count > 0 || observed.Count > 0 || Mine.upright.Count > 0) { ForgetAll(); }
                return;
            }
            double now = GameClock.Now;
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
                Log.Line($"[CWP] 警報：{list} → 船上的人都知道了", Color.Orange);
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
