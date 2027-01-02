using Barotrauma;
using Barotrauma.Items.Components;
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
            /// <summary>Following into a site from the water: CWP steers (true) or vanilla (false), and since when the other is wanted.</summary>
            public bool Ours;
            public double OwnerSeen = double.NegativeInfinity;
            public double SwitchSince = double.NaN;
            public double NextProbe;
            public bool VanillaWay;
            public double NextEntryPlan;
            /// <summary>The door it is working on (opening) and since when.</summary>
            public Door DoorWorked;
            public double DoorSince;
            public double DoorSeen;
            /// <summary>The ladder or the drop it is taking after the leader (Travel.Steps.cs).</summary>
            public FloorStep Step;
            /// <summary>First indoor crossing only, scoped to this escort and its current room.</summary>
            public Gap Crossing;
            public Hull From;
            public Character Leader;
            public double NextCrossing;
        }

        private static ref ConditionalWeakTable<AIObjectiveGoTo, Exit> exits => ref Mine.exits;
        private static Dictionary<Character, Chase> chases => Mine.chases;
        private static ref int leaves => ref Mine.leaves;
        private static ref int trails => ref Mine.trails;
        private static ref int doorsOpened => ref Mine.doorsOpened;
        private static ref int outsideOpened => ref Mine.outsideOpened;
        /// <summary>Out in the water: the sub each bot's current goal is in (null: in the water) and when that was.</summary>
        private static Dictionary<Character, (Submarine To, double At)> goals => Mine.goals;

        /// <summary>From <see cref="SelfRescue.NodePenaltyPostfix"/>: a bot in the water with its goal elsewhere doesn't go in there.</summary>
        internal static bool KeepsOutOf(Character bot, WayPoint node)
        {
            if (goals.Count == 0 || !Settings.Leave || node?.CurrentHull == null || bot.CurrentHull != null || !goals.TryGetValue(bot, out var goal) || GameClock.Now - goal.At > 1.0) { return false; }
            return WorldState.IsSite(node.Submarine) && node.Submarine != goal.To && (goal.To == null || !goal.To.IsConnectedTo(node.Submarine));
        }

        /// <summary>For cwp_status.</summary>
        public static string Summary() => $"沉船、遺跡裡的移動：先離開再去 {leaves} 次｜沿走過的路跟上 {trails} 次（開門 {doorsOpened}，其中從外面 {outsideOpened}）｜{LocalPath.Summary()}";

        /// <summary>
        /// 2.22.2 M4 (SPEC-2.22.2 §4 M4): the one prefix of AIObjectiveGoTo.Act(float). Travel and Scooters patched it at the
        /// same priority, Travel registered first; HarmonyX ran both every frame (all prefixes run, the results ANDed) and so
        /// does this: the site steering, then the scooter choice (which never skips the original).
        /// </summary>
        public static bool GoToActPrefix(AIObjectiveGoTo __instance, float deltaTime, ref bool ___useScooter, ref float ___checkScooterTimer)
        {
            bool runOriginal = SiteSteer(__instance, deltaTime);
            Scooters.GoToPrefix(__instance, ref ___useScooter, ref ___checkScooterTimer);
            return runOriginal;
        }

        /// <summary>
        /// The go-to of a managed bot is CWP's to steer this frame (false) or vanilla's (true). Whenever CWP steers it is
        /// noted, so vanilla's "can't get there" line stays quiet meanwhile (<see cref="Steering"/>).
        /// </summary>
        private static bool SiteSteer(AIObjectiveGoTo __instance, float deltaTime)
        {
            try
            {
                if (!Config.Enabled || !Config.IsAuthority) { return true; }
                var bot = __instance.character;
                if (bot == null || !bot.IsBot || bot.IsIncapacitated || !Config.IsManagedBot(bot)) { return true; }
                // Any follow (vanilla's order too): its "can't get there" is about vanilla's own path, quiet while CWP steers.
                if (__instance.IsFollowOrder && __instance.SpeakCannotReachCondition == null)
                {
                    __instance.SpeakCannotReachCondition = () => !Steering(bot) && !OwnsEntry(bot);
                }
                bool vanilla = Decide(__instance, bot, deltaTime);
                if (!vanilla)
                {
                    if (steeredAt.Count > 64) { steeredAt.Clear(); }
                    steeredAt[bot] = GameClock.Now;
                }
                return vanilla;
            }
            catch (Exception e)
            {
                ModLog.Error("Travel.GoToAct", e);
                return true;
            }
        }

        private static bool Decide(AIObjectiveGoTo goTo, Character bot, float deltaTime)
        {
            if (LocalPath.Steer(bot, deltaTime)) { return false; }
            // Fire, gas, traps, turrets, pressure ahead: stops at the edge (not while getting out of one).
            if (goTo.SourceObjective is not AIObjectiveEscort { Avoiding: true } && Hazards.HoldsBack(goTo, bot)) { return false; }
            if (bot.CurrentHull != null && WorldState.IsSite(bot.Submarine))
            {
                if (Settings.Leave && LeaveFirst(goTo, bot)) { return false; }
                return !(Settings.FollowTrail && FollowInside(goTo, bot, deltaTime));
            }
            // Only this escort may fall back to the leader's steps. Keep departure, airlocks and cutting on the site rules.
            if (bot.CurrentHull != null && Settings.FollowTrail && goTo.IsFollowOrder && goTo.Target is Character lead &&
                goTo.SourceObjective is AIObjectiveEscort escort && escort.OnStationWalk(lead))
            {
                return !FollowInside(goTo, bot, deltaTime, stationWalk: true);
            }
            // Not through a wreck or ruin its goal isn't in (vanilla's way "home" led back in through the next hatch).
            if (bot.CurrentHull == null)
            {
                goals[bot] = (goTo.Target?.Submarine, GameClock.Now);
                if (Settings.FollowTrail && FollowOutside(goTo, bot, deltaTime)) { return false; }
            }
            return Trail.GoToAct(goTo, bot, deltaTime);
        }

        /// <summary>When CWP last steered each bot's go-to instead of vanilla.</summary>
        private static Dictionary<Character, double> steeredAt => Mine.steeredAt;

        /// <summary>CWP steers the bot's go-to right now (within the last 1.5 s): vanilla's missing path isn't the bot's.</summary>
        internal static bool Steering(Character bot) => bot != null && steeredAt.TryGetValue(bot, out double at) && GameClock.Now - at < 1.5;
    }
}
