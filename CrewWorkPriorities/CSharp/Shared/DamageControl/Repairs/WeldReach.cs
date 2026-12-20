using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 焊補可及 (weld reach, 2.20.1). Vanilla decides whether a welder reaches a breach by RepairTool.CalculateReach:
    /// range + barrel + twice the arm's length, the arm in metres, so 186 px for the welding tool, measured from the aim
    /// point to the gap's middle (AIObjectiveFixLeak.Act, RepairTool.CrewAIOperate). The beam itself starts at the barrel
    /// of a tool held out 60 px and runs 150 px: about 245 px, and it only has to touch the wall's near face. In play three
    /// small breaches in a 3.4 m high ceiling (222 px from the aim point of a bot standing under them) stayed open a whole
    /// session: the bots took turns standing under them, 34 times, while a player would just have aimed up. Here a managed
    /// bot whose path ended under such a gap is told the beam's reach for it (a postfix on CalculateReach, only for that
    /// gap) and welds it from where it stands. A gap really beyond the beam is judged once, by the first bot that gets
    /// there: with enough water it is swum up to, water that comes soon is waited for, in a crisis it gets a foam
    /// grenade, else someone welds it from outside in a suit (<see cref="AIObjectiveOutsideWeld"/>), else it is left
    /// alone and the crew is told why and what would work. Until then it is nobody's target (no more turns under it), and
    /// neither is a breach whose spot is inside a known hazard.
    /// </summary>
    internal static partial class WeldReach
    {
        internal static Module Register() => new Module("焊補可及")
        {
            Tick = Update,
            Reset = Reset,
            Sections = new[] { new SettingsSection("WeldReach", Settings.Load) },
            Patches = p => p.Patch(typeof(RepairTool), "CalculateReach", typeof(WeldReach), postfix: nameof(ReachPostfix))
        };

        /// <summary>A grenade asked for a breach and not thrown after this many seconds: no longer waited for.</summary>
        private const double FoamLimit = 120.0;
        /// <summary>Seconds at the end of its path without getting nearer before a gap counts as out of reach from there.</summary>
        internal const double Settle = 3.0;
        private static readonly Identifier WeldingTag = "weldingequipment".ToIdentifier();

        private sealed class Extension
        {
            public Gap Gap;
            public RepairTool Tool;
            public float Reach;
            public double Until;
        }

        private sealed class Watch
        {
            public Gap Gap;
            public float Near;
            public double NearAt;
            public bool Logged;
        }

        private static readonly Dictionary<Character, Extension> extensions = new Dictionary<Character, Extension>();
        private static readonly Dictionary<Character, Watch> watches = new Dictionary<Character, Watch>();
        private static readonly Dictionary<Gap, Verdict> verdicts = new Dictionary<Gap, Verdict>();
        /// <summary>Welded under the longer reach without getting smaller: the arithmetic was wrong for this one.</summary>
        private static readonly HashSet<Gap> distrusted = new HashSet<Gap>();
        private static readonly Dictionary<Gap, double> hazardNoted = new Dictionary<Gap, double>();
        /// <summary>Got a foam grenade of its own this round: never a second one (what one didn't seal, the next won't).</summary>
        private static readonly HashSet<Gap> foamed = new HashSet<Gap>();
        /// <summary>The crew was told this one can't be sealed from inside.</summary>
        private static readonly HashSet<Gap> told = new HashSet<Gap>();
        /// <summary>A plan for a held breach stands at least this long before another replaces it.</summary>
        private const double MinPlanTime = 15.0;
        private static double nextReview;

        /// <summary>For cwp_status and the test harness: welds started under the longer reach, breaches judged out of reach, by method.</summary>
        internal static int Extended { get; private set; }
        internal static int Judged { get; private set; }
        internal static readonly int[] ByMethod = new int[Enum.GetValues(typeof(Method)).Length];

        internal static bool On => Settings.Enabled && Config.Enabled && Config.IsAuthority;

        public static void Reset()
        {
            extensions.Clear();
            watches.Clear();
            verdicts.Clear();
            distrusted.Clear();
            hazardNoted.Clear();
            foamed.Clear();
            told.Clear();
            trials.Clear();
            ResetOutside();
            ResetBoard();
            nextReview = 0.0;
            TestBeamCap = 0f;
            Extended = Judged = 0;
            Array.Clear(ByMethod, 0, ByMethod.Length);
        }

        /// <summary>The welding tool the bot's leak fixing uses (the precious ones only in a crisis, <see cref="Precious"/>).</summary>
        internal static RepairTool LeakTool(Character c) => Precious.FindLeakTool(c?.Inventory, WeldingTag, true)?.GetComponent<RepairTool>();

        internal static float VanillaReach(RepairTool tool, Character c) =>
            Vanilla(tool.Range, tool.BarrelPos.X, (c?.AnimController as HumanoidAnimController)?.ArmLength ?? 0f);

        /// <summary>The test harness: the beam counts as no longer than this (0: off), so a ceiling it does reach can stand in for one it doesn't.</summary>
        internal static float TestBeamCap;

        internal static float BeamReach(RepairTool tool, Character c)
        {
            float vanilla = VanillaReach(tool, c), beam = BeamReach(tool.Range, tool.BarrelPos.X, tool.Item.GetComponent<Holdable>()?.AimPos.X ?? 0f, vanilla);
            return TestBeamCap > 0f ? Math.Max(vanilla, Math.Min(beam, TestBeamCap)) : beam;
        }

        internal static float Depth(Gap gap) => Depth(gap.Rect.Width, gap.Rect.Height);

        /// <summary>The distance to this gap's middle up to which this bot's beam touches its wall.</summary>
        internal static float LimitFor(RepairTool tool, Character c, Gap gap) => Limit(BeamReach(tool, c), Depth(gap));

        /// <summary>The verdict on a breach (null: none, welders go as usual).</summary>
        internal static Verdict Of(Gap gap) => gap != null && verdicts.TryGetValue(gap, out var v) ? v : null;

        /// <summary>Judged out of the welders' reach: nobody's target until something changes.</summary>
        internal static bool Holds(Gap gap) => gap != null && verdicts.Count > 0 && verdicts.ContainsKey(gap);

        /// <summary>This bot welds this gap under the longer reach right now.</summary>
        internal static bool Extends(Character c, Gap gap) => c != null && extensions.TryGetValue(c, out var e) && e.Gap == gap && Timing.TotalTime < e.Until;

        /// <summary>Vanilla's reach for this tool and bot, the beam's when the bot stands under a gap only the beam gets to.</summary>
        public static void ReachPostfix(RepairTool __instance, Character character, ref float __result)
        {
            try
            {
                if (extensions.Count == 0 || character == null || !extensions.TryGetValue(character, out var e)) { return; }
                if (e.Tool == __instance && Timing.TotalTime < e.Until && e.Reach > __result) { __result = e.Reach; }
            }
            catch (Exception e) { ModLog.Error("WeldReach.CalculateReach", e); }
        }

        /// <summary>
        /// The leak the bot's leak fixing is on right now (null: none, or still fetching its tool or fuel). 2.22.8 (K4,
        /// weldboard): also a Seal lease's own weld (the actuator's top-level AIObjectiveFixLeak), so the beam's reach and the
        /// judging apply to the board's welders as to the leak loop's.
        /// </summary>
        internal static AIObjectiveFixLeak Fix(AIObjectiveManager manager)
        {
            var current = manager?.CurrentObjective;
            var fix = current is AIObjectiveFixLeaks leaks ? leaks.SubObjectives.FirstOrDefault() as AIObjectiveFixLeak
                : current is AIObjectiveFixLeak leased && OnBoard ? leased : null;
            return fix != null && fix.Leak != null && fix.getWeldingTool == null && fix.refuelObjective == null ? fix : null;
        }

        private static bool PathEnded(Character c, AIObjectiveFixLeak fix) =>
            fix.gotoObjective != null && (c.AIController as HumanAIController)?.PathSteering?.CurrentPath is SteeringPath path && path.Finished && !path.Unreachable;

        private static void Update(AIObjectiveManager manager, Character c)
        {
            double now = Timing.TotalTime;
            if (now >= nextReview)
            {
                nextReview = now + 1.0;
                if (On) { Review(now); }
            }
            if (!On || c.IsIncapacitated || !Config.IsManagedBot(c) || Fix(manager) is not AIObjectiveFixLeak fix || LeakTool(c) is not RepairTool tool)
            {
                watches.Remove(c);
                extensions.Remove(c);
                return;
            }
            var gap = fix.Leak;
            float vanilla = VanillaReach(tool, c), limit = LimitFor(tool, c, gap);
            float d = Vector2.Distance(gap.WorldPosition, c.AnimController.AimSourceWorldPos);
            if (d < vanilla)
            {
                // Vanilla's own business.
                watches.Remove(c);
                return;
            }
            // Only in the gap's own room (or one joined to it), as vanilla's go-to wants it: not through a floor or a wall.
            bool welding = fix.operateObjective != null, arrived = (welding || PathEnded(c, fix)) && InRoom(c, gap);
            if (!watches.TryGetValue(c, out var w) || w.Gap != gap) { watches[c] = w = new Watch { Gap = gap, Near = d, NearAt = now }; }
            bool keeps = welding && Extends(c, gap) && d < limit + 8f;
            if (!distrusted.Contains(gap) && (keeps || Extends(d, vanilla, limit)))
            {
                if (!arrived) { return; }
                // The beam on it and it doesn't get smaller: the arithmetic is wrong for this one (an odd wall, something in the way).
                if (welding && Wasted(gap, now))
                {
                    distrusted.Add(gap);
                    Judge(c, fix, gap, d, vanilla, Math.Min(limit, d - 1f), now, "光束照著也沒進展");
                    return;
                }
                extensions[c] = new Extension { Gap = gap, Tool = tool, Reach = Math.Max(limit, d + 2f), Until = now + 2.5 };
                // Its go-to was made with vanilla's reach: done now, so the fix starts welding.
                if (fix.gotoObjective != null) { fix.gotoObjective.CloseEnough = limit; }
                if (!w.Logged)
                {
                    w.Logged = true;
                    Extended++;
                    Log.Line($"[CWP 損管] {c.Name}：{Storage.HullName(RoomOf(gap, c))} 的破洞離瞄準點 {d:0}px，原版算搆不到（{vanilla:0}px），" +
                        $"焊槍光束其實到 {limit:0}px（{tool.Item.Name}）→ 站在底下對著焊", Color.LightGreen);
                }
                return;
            }
            // Still on its way (a path just asked for still reads as the old, finished one for a second), welding, or
            // getting nearer: the clock starts over. Farther than vanilla's own give-up distance it isn't standing at it.
            if (!arrived || welding || d < w.Near - 5f || d > 2f * vanilla)
            {
                w.Near = d;
                w.NearAt = now;
                return;
            }
            if (now - w.NearAt < Settle) { return; } // R20 hold: one weld's settle dwell
            Judge(c, fix, gap, d, vanilla, Math.Min(limit, d - 1f), now, "路走完了還搆不到");
        }

        /// <summary>The bot is in one of the gap's rooms, or in a room joined to one in the editor (vanilla's condition for its go-to to a leak).</summary>
        private static bool InRoom(Character c, Gap gap) =>
            c.CurrentHull is Hull hull && (gap.linkedTo.Contains(hull) || gap.linkedTo.OfType<Hull>().Any(h => h.linkedTo.Contains(hull)));

        /// <summary>Seconds of welding under the longer reach, by anyone, without the gap getting smaller: enough to call it wrong.</summary>
        internal const double TrialSeconds = 8.0;

        private sealed class Trial
        {
            public float Best;
            public double Seconds, Last;
        }

        private static readonly Dictionary<Gap, Trial> trials = new Dictionary<Gap, Trial>();

        /// <summary>The trial is over: that long under the beam and never smaller (by 0.01 of its opening). Checked by cwp:selftest.</summary>
        internal static bool TrialOver(double seconds) => seconds >= TrialSeconds;

        private static bool Wasted(Gap gap, double now)
        {
            if (!trials.TryGetValue(gap, out var t))
            {
                trials[gap] = new Trial { Best = gap.Open, Last = now };
                return false;
            }
            double step = Math.Min(1.5, now - t.Last);
            t.Last = now;
            if (WeldWatch.Progressed(t.Best, gap.Open))
            {
                t.Best = gap.Open;
                t.Seconds = 0.0;
                return false;
            }
            t.Seconds += step;
            return TrialOver(t.Seconds);
        }

        /// <summary>The room a welder of this gap stands in: the bot's own when it is one of the gap's (or joined to one), else the gap's first.</summary>
        internal static Hull RoomOf(Gap gap, Character c)
        {
            var hull = c?.CurrentHull;
            if (hull != null && (gap.linkedTo.Contains(hull) || gap.linkedTo.OfType<Hull>().Any(h => h.linkedTo.Contains(hull)))) { return hull; }
            return gap.linkedTo.OfType<Hull>().FirstOrDefault();
        }

        /// <summary>
        /// 2.22.9 (K4, D-8.37, ROADMAP 2.22.8 spec-4): the speech event key of the breach incident a gap belongs to
        /// (IncidentBook.SpeechKey "breach:&lt;hull&gt;"; the hull is the gap's first linked one, as the breach feed keys its
        /// incidents, App/Incidents/HazardIncidents.HullOf), so a seal line and the incident's other lines are one event
        /// with one speaker. Null: a gap with no hull (the line keeps its own key).
        /// </summary>
        internal static string BreachSpeechKey(Gap gap)
        {
            if (gap == null) { return null; }
            foreach (var e in gap.linkedTo)
            {
                if (e is Hull h) { return IncidentBook.SpeechKey(IncidentKind.Breach, h.ID); }
            }
            return null;
        }

        internal static float WaterDepth(Hull room) => room == null || room.Rect.Width <= 0 ? 0f : room.WaterVolume / room.Rect.Width;

        /// <summary>For cwp_status.</summary>
        internal static string Summary()
        {
            if (!Settings.Enabled) { return "焊補可及：停用"; }
            string held = verdicts.Count == 0 ? "" : "｜擱置 " + string.Join("、", verdicts.Values.Select(v => $"{Storage.HullName(v.Room)}（{Label(v.Method)}）"));
            return $"焊補可及：照光束距離焊 {Extended} 次、判定搆不到 {Judged} 個{held}{OutsideSummary()}";
        }

        internal static string Label(Method method) => method switch
        {
            Method.Beam => "從地板焊",
            Method.Swim => "游上去焊",
            Method.WaitWater => "等水位",
            Method.Foam => "泡沫手榴彈",
            Method.Outside => "從船外焊",
            _ => "補不了"
        };
    }
}
