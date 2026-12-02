using Barotrauma;
using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 沉船、遺跡裡的移動. The one prefix on vanilla's go-to (<see cref="AIObjectiveGoTo.Act"/>), in this order:
    /// 1. on its way around an edge it was held up at (<see cref="LocalPath"/>): that first;
    /// 2. in a site (a wreck, ruin, beacon station, hostile or abandoned outpost…) with the goal outside it: first out of
    ///    it (<see cref="AIObjectiveLeaveSub"/> as a step of the go-to). Vanilla has no path from inside one sub to
    ///    another: escorts left in a wreck when the player went home stood still until their air ran out;
    /// 3. following someone in a site with no path (a hole without waypoints) or held up: along the way they went;
    /// 4. out in the water: the way home (<see cref="Trail"/>).
    /// </summary>
    internal static partial class Travel
    {
        internal static Module Register() => new Module("地點移動")
        {
            Reset = Reset,
            Sections = new[] { new SettingsSection("Sites", Settings.Load) },
            Patches = p =>
            {
                p.Patch(typeof(AIObjectiveGoTo), "Act", typeof(Travel), prefix: nameof(GoToActPrefix), args: new[] { typeof(float) });
                p.Patch(typeof(AIObjectiveGoTo), "SeekGaps", typeof(Travel), postfix: nameof(SeekGapsPostfix), args: new[] { typeof(float) });
            }
        };

        /// <summary>Vanilla finds the way to something in the water by itself this close to it (and the hull).</summary>
        private const float GapSeek = 450f;
        private const double LeaveRetry = 10.0;
        private const double NoWayGrace = 2.0;
        private const double TrailSpell = 12.0;
        private const double TrailPause = 4.0;
        private const double ProgressTime = 3.0;
        private const float ProgressStep = 40f;
        private const float TrailRange = 1200f;
        private const float ArriveRange = 60f;
        private const float WalkRise = 80f;
        private const double PressInterval = 1.5;

        private sealed class Exit
        {
            public AIObjectiveLeaveSub Leave;
            public double Retry;
        }

        private sealed class Chase
        {
            public double NoWaySince = double.NaN;
            public double Until;
            public double PauseUntil;
            public double NextScan;
            public int Index = -1;
            public float Best = float.MaxValue;
            public double LastProgress;
            public double NextPress;
            public bool Around;
            public bool Logged;
        }

        private static ConditionalWeakTable<AIObjectiveGoTo, Exit> exits = new ConditionalWeakTable<AIObjectiveGoTo, Exit>();
        private static readonly Dictionary<Character, Chase> chases = new Dictionary<Character, Chase>();
        private static int leaves, trails, doorsOpened;
        /// <summary>Out in the water: the sub each bot's current goal is in (null: in the water) and when that was.</summary>
        private static readonly Dictionary<Character, (Submarine To, double At)> goals = new Dictionary<Character, (Submarine, double)>();

        /// <summary>From <see cref="SelfRescue.NodePenaltyPostfix"/>: a bot in the water with its goal elsewhere doesn't go in there.</summary>
        internal static bool KeepsOutOf(Character bot, WayPoint node)
        {
            if (goals.Count == 0 || !Settings.Leave || node?.CurrentHull == null || bot.CurrentHull != null || !goals.TryGetValue(bot, out var goal) || Timing.TotalTime - goal.At > 1.0) { return false; }
            return WorldState.IsSite(node.Submarine) && node.Submarine != goal.To && (goal.To == null || !goal.To.IsConnectedTo(node.Submarine));
        }

        public static void Reset()
        {
            exits = new ConditionalWeakTable<AIObjectiveGoTo, Exit>();
            chases.Clear();
            goals.Clear();
            chasing.Clear();
            locks.Clear();
            gathering.Clear();
            LocalPath.Reset();
            shutSaid.Clear();
            leaves = trails = doorsOpened = 0;
        }

        public static string Summary() => $"沉船、遺跡裡的移動：先離開再去 {leaves} 次｜沿走過的路跟上 {trails} 次（開門 {doorsOpened}）｜{LocalPath.Summary()}";

        public static bool GoToActPrefix(AIObjectiveGoTo __instance, float deltaTime)
        {
            try
            {
                if (!Config.Enabled || !Config.IsAuthority) { return true; }
                var bot = __instance.character;
                if (bot == null || !bot.IsBot || bot.IsIncapacitated || !Config.IsManagedBot(bot)) { return true; }
                if (LocalPath.Steer(bot, deltaTime)) { return false; }
                // Fire, gas, traps, turrets, pressure ahead: stops at the edge (not while getting out of one).
                if (__instance.SourceObjective is not AIObjectiveEscort { Avoiding: true } && Hazards.HoldsBack(__instance, bot)) { return false; }
                if (bot.CurrentHull != null && WorldState.IsSite(bot.Submarine))
                {
                    if (Settings.Leave && LeaveFirst(__instance, bot)) { return false; }
                    return !(Settings.FollowTrail && FollowInside(__instance, bot, deltaTime));
                }
                // Not through a wreck or ruin its goal isn't in (vanilla's way "home" led back in through the next hatch).
                if (bot.CurrentHull == null)
                {
                    goals[bot] = (__instance.Target?.Submarine, Timing.TotalTime);
                    if (Settings.FollowTrail && FollowOutside(__instance, bot, deltaTime)) { return false; }
                }
                return Trail.GoToAct(__instance, bot, deltaTime);
            }
            catch (Exception e)
            {
                ModLog.Error("Travel.GoToAct", e);
                return true;
            }
        }
    }
}
