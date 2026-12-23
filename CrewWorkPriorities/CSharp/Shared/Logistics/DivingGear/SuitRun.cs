using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 潛水衣路線 (the suit run). Water coming in sent every bot without a suit for the nearest one by a straight line, all
    /// racing for the same few; vanilla's go-to stood a bot still for 3 s and dropped the suit whenever a room on the way
    /// was 75 % full (its unsafe-room rule, for a bot without orders), and once the bot's own room had pressure, vanilla's
    /// finding safety (which for the crew inside the sub only fetches diving gear) walked it through crushing rooms to
    /// another suit. Live run 128: three bots died of pressure that way. Now, while suiting up, each managed bot without a
    /// suit is given one suit it reaches before its room (and every room on the way) turns deadly (<see cref="Lethal"/>,
    /// <see cref="Routes"/>), the crew's suits shared out soonest first and kept while still in time
    /// (<see cref="Assign"/>); every diving-suit search of that bot goes for it (SuitChoice), vanilla's unsafe-room
    /// rule doesn't stop it, and vanilla's finding safety waits. With no suit in time it waits in the room that stays
    /// survivable longest (<see cref="AIObjectiveAirPocket"/>) and takes a suit as soon as one is in time again.
    /// </summary>
    internal static partial class SuitRun
    {
        internal static Module Register() => new Module("潛水衣路線")
        {
            Tick = Tick,
            Reset = Reset,
            Sections = new[] { new SettingsSection("SuitRun", Settings.Load) },
            Patches = p =>
            {
                // 2.22.2 M4: the unsafe-room exemption runs inside FireSafety.ReactorIgnoreUnsafePostfix (one postfix on the getter);
                // the one GetNodePenalty postfix is here (PathCostPostfix, SuitRun.PathCost.cs).
                p.Patch(typeof(IndoorsSteeringManager), nameof(IndoorsSteeringManager.GetNodePenalty), typeof(SuitRun), postfix: nameof(PathCostPostfix));
            }
        };

        /// <summary>&lt;SuitRun&gt;: one suit each, reached in time, or a room to wait in.</summary>
        internal static class Settings
        {
            public static bool Enabled = true;
            /// <summary>Seconds to spare: out of every room on the way, and the suit in hand, this long before it turns deadly.</summary>
            public static float Margin = 2f;
            /// <summary>Vanilla's path finder goes round a crushing room when there is another way.</summary>
            public static bool Avoid = true;

            public static void Load(SectionReader r)
            {
                Enabled = r.Bool("enabled", true);
                Margin = r.Float("margin", 2f, 0f, 10f);
                Avoid = r.Bool("avoid", true);
            }
        }

        /// <summary>Dev harness only: the "off" control run.</summary>
        internal static ref bool TestOff => ref Mine.TestOff;

        internal static bool On => Settings.Enabled && !TestOff && Config.Enabled && Config.IsAuthority;

        /// <summary>
        /// The run (or the wait for a suit) when the bot's own room is about to crush it: above the way out of the flames
        /// (95: a full room has no fire) and player orders, below vanilla's fleeing (100, held while this runs).
        /// </summary>
        internal const float EscapePriority = 96f;
        /// <summary>The bot's room turns deadly within this many seconds (or its pressure clock runs): <see cref="EscapePriority"/>.</summary>
        private const float UrgentSeconds = 6f;
        /// <summary>No suit in time: the bot waits in a room that stays survivable only when its own room turns deadly within this.</summary>
        private const float DangerSeconds = 60f;
        /// <summary>CWP's own suit trip, given up on, is tried again this soon while the suit run is on (not 30 s).</summary>
        internal const double RetrySeconds = 2.0;

        private sealed class Plan
        {
            /// <summary>The suit it goes for, or the room it waits in (neither: nothing planned, vanilla's rules).</summary>
            public Item Suit;
            public Hull Refuge;
            public AIObjectiveAirPocket Pocket;
            public float Seconds, Px, Lethal;
            /// <summary>The soonest a room on the way to the suit (its own included) turns deadly, at the last commit (+infinity: none).</summary>
            public float RouteLethal = float.PositiveInfinity;
            public int Switches, Strikes;
            /// <summary>Seconds to the suit at the last check, and when it last got nearer.</summary>
            public float Best = float.PositiveInfinity;
            public double ProgressAt;
            /// <summary>When it was last on its way to a suit (a claim of a bot busy elsewhere stops holding: <see cref="Holds"/>).</summary>
            public double FetchedAt;
            /// <summary>Suits this bot reaches in time (others count 0 in its diving gear searches).</summary>
            public readonly HashSet<Item> Feasible = new HashSet<Item>();
            /// <summary>Suits and rooms it couldn't get to just now, and until when they are left out.</summary>
            public readonly Dictionary<Item, double> Rejected = new Dictionary<Item, double>();
            public readonly Dictionary<Hull, double> Avoid = new Dictionary<Hull, double>();
            public string RejectWhy;
            /// <summary>In danger with no suit in time and no room to wait in: handed to vanilla, every suit allowed (its best effort).</summary>
            public bool Fallback;
            /// <summary>2.22.3 (K3): the room it goes to (the suit's, or the one to wait in; null: nothing planned), as of the last plan.</summary>
            public Hull Dest;
            /// <summary>2.22.3 (K3): the openings on its way there (PressureDoors keeps a door on them open).</summary>
            public readonly HashSet<Gap> Route = new HashSet<Gap>();
            public bool Active => Suit != null || Refuge != null;
        }

        private static Dictionary<Character, Plan> plans => Mine.plans;
        private static ref int commits => ref Mine.commits;
        private static ref int switches => ref Mine.switches;
        private static ref int refuges => ref Mine.refuges;
        private static ref int rejects => ref Mine.rejects;

        public static void Reset()
        {
            plans.Clear();
            roomStates.Clear();
            ownRates.Clear();
            breachInflow.Clear();
            enterable.Clear();
            sampledAt = double.NegativeInfinity;
            nextUpdate = 0.0;
            commits = switches = refuges = rejects = 0;
            ResetEvac();
            // A control run cut short by a new round must not leave the run off for every later one (review).
            TestOff = false;
        }

        /// <summary>The suit this bot is committed to (null: none).</summary>
        internal static Item Committed(Character c) => c != null && plans.TryGetValue(c, out var p) ? p.Suit : null;

        /// <summary>No suit in time: the bot waits in a room that stays survivable (<see cref="AIObjectiveAirPocket"/>).</summary>
        internal static bool Sheltering(Character c) => c != null && plans.TryGetValue(c, out var p) && p.Suit == null && p.Refuge != null;

        internal static Hull RefugeOf(Character c) => c != null && plans.TryGetValue(c, out var p) ? p.Refuge : null;

        /// <summary>
        /// Seconds until the bot would have its planned suit on, by the run's own estimate (its route at its speed, the pickup,
        /// a suit without air): what a seated gunner's suit lead is built from (2.21.1, G-03). NaN: no suit planned.
        /// </summary>
        internal static float RouteSeconds(Character c) =>
            c != null && plans.TryGetValue(c, out var p) && p.Suit != null && !float.IsInfinity(p.Seconds) && !float.IsNaN(p.Seconds) ? p.Seconds : float.NaN;

        /// <summary>
        /// 2.21.1 (G-03): the seconds to spare on the way to the planned suit: the sooner of the suit's room and the rooms on the
        /// way turning deadly, less the seconds to have it on (NaN: no suit planned). <paramref name="which"/> names the clock
        /// ("潛水衣所在的房間", "沿路的房間"). A seated gunner may wait at its turret only while this is at least its margin.
        /// </summary>
        internal static float SlackSeconds(Character c, out string which)
        {
            which = null;
            if (c == null || !plans.TryGetValue(c, out var p) || p.Suit == null || float.IsNaN(p.Seconds) || float.IsInfinity(p.Seconds)) { return float.NaN; }
            bool route = p.RouteLethal < p.Lethal;
            which = route ? "沿路的房間" : "潛水衣所在的房間";
            float soonest = route ? p.RouteLethal : p.Lethal;
            return float.IsNaN(soonest) ? float.PositiveInfinity : soonest - p.Seconds;
        }

        /// <summary>The suit run decides for this bot (a suit, or a room to wait in): DivingGear doesn't give up on suits for it.</summary>
        internal static bool Owns(Character c) => On && c != null && plans.TryGetValue(c, out var p) && p.Active;

        /// <summary>
        /// Its own room is about to crush it, or already does: the run goes at <see cref="EscapePriority"/>. 2.22.3 (K3,
        /// &lt;ShipFixes evacuate&gt;): also while it evacuates (<see cref="Evacuating"/>: its room turns deadly within its
        /// walk out and evacmargin, no player's order holds it); off: exactly 2.22.2's rule.
        /// </summary>
        internal static bool Urgent(Character c) =>
            Owns(c) && (c.PressureTimer > 0f || Lethal(c.CurrentHull) < UrgentSeconds || Evacuating(c));

        /// <summary>The priority of the run or the wait: CWP's suit trip's, or <see cref="EscapePriority"/> when urgent.</summary>
        internal static float RunPriority(Character c) => Urgent(c) ? EscapePriority : Executor.Trips.DivePriority;

        /// <summary>
        /// A diving suit the bot can't reach in time while suiting up (its diving gear searches give it 0, vanilla's finding
        /// safety's too: the way there crosses a room that crushes it first). Not when the bot is in danger with neither a
        /// suit in time nor a room to wait in (<see cref="Plan.Fallback"/>), nor while it should wait but the wait doesn't run
        /// (an order, drowning, fire: <see cref="Waits"/>): then vanilla's search takes whatever suit it can (review: every
        /// search came back empty and the bot was crushed with a suit at hand). A bot out of danger still doesn't walk to a
        /// suit that isn't in time. Masks and anything else: not judged.
        /// </summary>
        internal static bool Blocked(Character c, Item item) =>
            On && item != null && item.HasTag(Tags.HeavyDivingGear) && c != null && plans.TryGetValue(c, out var p) && !p.Feasible.Contains(item) &&
            !p.Fallback && !(p.Suit == null && p.Refuge != null && !Waits(c));

        /// <summary>Vanilla's finding safety waits for the run (<see cref="HoldsFindSafety(bool, bool, bool, bool, bool)"/>).</summary>
        internal static bool HoldsFindSafety(AIObjectiveManager manager, Character c) =>
            HoldsFindSafety(Owns(c), c.IsLowInOxygen, c.CurrentHull?.FireSources.Count > 0, manager.HasOrders(), Urgent(c));

        /// <summary>
        /// The bot waits for a suit and the wait really runs: vanilla's finding safety is held for it (no order unless its
        /// room is about to crush it, not drowning, no fire here). Otherwise its suit searches are left to vanilla.
        /// </summary>
        internal static bool Waits(Character c) =>
            Sheltering(c) && c.AIController is HumanAIController ai && HoldsFindSafety(ai.ObjectiveManager, c);

        /// <summary>The go-to gave up on the room it was to wait in: another one for a while.</summary>
        internal static void Unreachable(Character c, Hull room)
        {
            if (c == null || room == null || !plans.TryGetValue(c, out var p)) { return; }
            p.Avoid[room] = GameClock.Now + RejectFor;
            if (p.Refuge == room) { p.Refuge = null; }
            nextUpdate = 0.0;
        }

        /// <summary>
        /// AIObjectiveGetItem.FindTargetItem (via SuitChoice): a diving-suit search of a bot the run decides for goes
        /// straight for its suit, whoever started it (CWP's trip, vanilla's finding safety, a go-to fetching gear); with no
        /// suit in time it gives up at once while the bot really waits instead (<see cref="Waits"/>: under a player's order,
        /// drowning or in fire vanilla's search goes on; review: the order's go-to gave up again and again). True: done
        /// here, vanilla's search is skipped.
        /// </summary>
        internal static bool Steer(AIObjectiveGetItem search)
        {
            var c = search.character;
            if (!On || c == null || !plans.TryGetValue(c, out var p) || !p.Active || search.IdentifiersOrTags == null || !search.IdentifiersOrTags.Contains(Tags.HeavyDivingGear)) { return false; }
            if (p.Suit is Item suit)
            {
                string why = suit.Removed ? "不見了" : search.ignoredItems.Contains(suit) ? "去的路走不通（原版放棄）"
                    : c.IsItemTakenBySomeoneElse(suit) ? $"被 {(suit.GetRootInventoryOwner() as Character)?.Name} 拿走" : !search.CheckItem(suit) ? "拿不到" : null;
                if (why != null)
                {
                    Reject(c, p, suit, why);
                    return false;
                }
                search.targetItem = suit;
                search.moveToTarget = suit.GetRootInventoryOwner() ?? suit;
                search.isDoneSeeking = true;
                search.itemCandidates.Clear();
                return true;
            }
            if (!Waits(c)) { return false; }
            search.isDoneSeeking = true;
            search.itemCandidates.Clear();
            search.abandonDelayIfItemNotFound = 0f;
            return true;
        }

        /// <summary>This suit is out for the bot for a while (the way failed, it was taken, it can't be had): planned again at once.</summary>
        private static void Reject(Character c, Plan p, Item suit, string why)
        {
            p.Rejected[suit] = GameClock.Now + RejectFor;
            p.Feasible.Remove(suit);
            p.RejectWhy = why;
            rejects++;
            nextUpdate = 0.0;
        }

        private const double RejectFor = 15.0;

        /// <summary>
        /// Vanilla's go-to stands a bot without orders still for 3 s and gives up when a room on the way (its own too) is
        /// unsafe, which for a bot without a suit is any room about 75 % full (AIObjectiveGoTo.Act, HumanAIController.
        /// CalculateHullSafety): the suit was dropped and another one tried, again and again (live run 128). The run has
        /// checked the way against the pressure itself, so it isn't stopped by that. Not with intruders aboard: the rule
        /// also keeps bots out of their rooms, which the run's way doesn't know of on vanilla's path.
        /// </summary>
        internal static void IgnoreUnsafePostfix(AIObjective __instance, ref bool __result)
        {
            if (__result || plans.Count == 0 || __instance is not AIObjectiveFindDivingGear) { return; }
            try
            {
                if (On && !WorldState.Boarded && __instance.character is Character c && plans.TryGetValue(c, out var p) && p.Suit != null) { __result = true; }
            }
            catch (Exception e) { ModLog.Error("SuitRun.IgnoreUnsafeHulls", e); }
        }

        /// <summary>
        /// IndoorsSteeringManager.GetNodePenalty: a bot the run decides for goes round a crushing room when there is another
        /// way (<see cref="PressurePenalty"/>; vanilla adds only 1000 for any full room). 2.22.2 M4: called by <see cref="PathCostPostfix"/>.
        /// </summary>
        internal static void NodePenaltyPostfix(IndoorsSteeringManager __instance, PathNode nextNode, ref float? __result)
        {
            if (!__result.HasValue || plans.Count == 0 || !Settings.Avoid) { return; }
            try
            {
                var h = nextNode?.Waypoint?.CurrentHull;
                if (h == null || h.LethalPressure < PenaltyPressure) { return; }
                var c = __instance.character;
                if (c == null || c.IsProtectedFromPressure || !plans.ContainsKey(c)) { return; }
                float penalty = PressurePenalty(h.WaterVolume >= h.Volume * FullShare, h.LethalPressure, h == c.CurrentHull);
                if (penalty > 0f) { __result += penalty; }
            }
            catch (Exception e) { ModLog.Error("SuitRun.NodePenalty", e); }
        }

        /// <summary>Per bot: the plans are made for everyone at once (<see cref="Update"/>); here the bot is put on its own.</summary>
        private static void Tick(AIObjectiveManager manager, Character c)
        {
            if (!On)
            {
                if (plans.Count > 0) { plans.Clear(); }
                if (evacs.Count > 0) { evacs.Clear(); }
                return;
            }
            Update();
            if (!plans.TryGetValue(c, out var p) || !p.Active || (p.Suit == null && !Waits(c))) { return; }
            // A search still heading for another suit starts again: for this one, or (no suit in time) it gives up (Steer).
            foreach (var search in Searches(manager))
            {
                var target = search.targetItem;
                if (target != null && target != p.Suit && target.GetRootInventoryOwner() != c && search.IdentifiersOrTags?.Contains(Tags.HeavyDivingGear) == true) { search.ResetInternal(); }
            }
            if (p.Refuge != null && p.Suit == null)
            {
                if (p.Pocket == null || p.Pocket.IsCompleted || p.Pocket.Abandon || !manager.Objectives.Contains(p.Pocket))
                {
                    p.Pocket = new AIObjectiveAirPocket(c, manager);
                    // V1 reflex: self-safety, a bot with no suit in time waits in an air pocket of its refuge
                    manager.AddObjective(p.Pocket);
                }
            }
        }

        /// <summary>The bot's diving gear searches in progress: its objectives' and their sub-objectives'.</summary>
        private static IEnumerable<AIObjectiveGetItem> Searches(AIObjectiveManager manager) =>
            manager.Objectives.SelectMany(o => o.GetSubObjectivesRecursive(includingSelf: true)).OfType<AIObjectiveGetItem>().Where(g => g.IsFindDivingGearSubObjective && !g.IsCompleted && !g.Abandon);

        /// <summary>For the test harness and the meltdown ticks: what the run has for this bot ("" nothing).</summary>
        internal static string Describe(Character c)
        {
            if (c == null || !plans.TryGetValue(c, out var p) || !p.Active) { return ""; }
            return p.Suit != null ? $"潛水衣@{Storage.HullName(Place(p.Suit))} 約 {p.Seconds:0} 秒" : $"躲在 {Storage.HullName(p.Refuge)}";
        }

        /// <summary>For the test harness: target changes this round.</summary>
        internal static int Switches => switches;

        /// <summary>For cwp_status and the test harness.</summary>
        internal static string Summary() =>
            !Settings.Enabled ? "潛水衣路線：關閉" : TestOff ? "潛水衣路線：關閉（測試對照）" :
            $"潛水衣路線：指定 {commits} 次、換目標 {switches} 次、躲水壓 {refuges} 次、走不通 {rejects} 次｜現在 {plans.Count(p => p.Value.Suit != null)} 人去拿、{plans.Count(p => p.Value.Suit == null && p.Value.Refuge != null)} 人在躲";
    }
}
