// 2.22.8 K4 (SPEC-2.22.8 §3.9 W1, K-9, D-8.15; <BoardFixes weldboard>, latched at the round's first read). With the damage
// duties on the board (Dispatch.BoardDecides) every known breach is a Seal offer; a breach this class judged out of reach
// from inside is no longer skipped. The Seal appraisal asks here, per bot, how that bot would seal it, and the grant runs
// that way (fixed per lease, Dispatch.Seal.cs):
//   inside   vanilla's AIObjectiveFixLeak (a breach with no verdict; the beam's reach and the judging as before)
//   outside  AIObjectiveOutsideWeld, under this class's outside rules (settings, a breach to the sea, one trip at a time,
//            the cooldown after a failed trip, no fight, the sub nearly at rest, no uncovered hostile: StayInside and the
//            fields of fire) and PickOutside's per-bot rules (both hands, not on a rescue, a buddy, a breach, the fire team
//            or a gun, no orders, aboard, not wounded, not fighting; the ship's watch only while no other bot can)
//   foam     AIObjectiveFoamGrenade, when FoamGrenades.Method (K1) says this bot can (crisis, a grenade in reach)
// Both possible: the faster one. A breach waiting for its water, or with nothing that works, stays blocked with the reason.
// Ref R102: Barotrauma v1.15.40.0 (0d8280eb13) AIObjectiveFixLeak.cs :97 (FindItemByTag "weldingequipment"), :131 (no
// WeldingFuel item above condition 0 → the refuel sub-objective; on its abandon the fix is abandoned): the fuel test of
// "焊料用完" (FuelOut). Idea-only, API use.
// The verdict rules (Judge, Decide, the beam) are unchanged; weldboard off, or the board not deciding: errand 17
// (StartOutside) and the grenade request (FoamGrenades.Request) run as in 2.22.7.
using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>2.22.8 (K4, W1): the Seal offer's method per bot for a breach out of reach from inside.</summary>
    internal static partial class WeldReach
    {
        /// <summary>APPROX (K-9): seconds an outside trip adds to the walk to the breach's room (suit, airlock, the swim round).</summary>
        private const float OutsideSetupSeconds = 45f;
        /// <summary>APPROX: seconds saved by a bot already in a suit that holds the depth (PickOutside's 800 px).</summary>
        private const float SuitWornSeconds = 20f;
        /// <summary>APPROX: seconds saved by the bot that found the breach (PickOutside's 1500 px: it knows where it is).</summary>
        private const float FinderSeconds = 15f;
        /// <summary>APPROX: seconds added for a bot in our station without a welder (PickOutside's 5000 px: aboard first).</summary>
        private const float StationNoToolSeconds = 50f;

        /// <summary>&lt;BoardFixes weldboard&gt; as read at the round's first look (null: not read yet).</summary>
        private static ref bool? boardSwitch => ref Mine.boardSwitch;
        /// <summary>The foam grenades the board sent, by breach (the bot and its objective).</summary>
        private static Dictionary<Gap, (Character Bot, AIObjectiveFoamGrenade Objective)> boardFoams => Mine.boardFoams;
        /// <summary>The roster's far-work need of an outside trip (a tethered bot, the ship's watch, stays aboard while somebody else can go).</summary>
        private static readonly FreeNeed OutsideNeed = new FreeNeed(WorkKind.DamageDuty, WorkClass.Ship, float.NaN, null, FreeFlags.Far | FreeFlags.MainSub | FreeFlags.BothHands, FreeClaims.None);

        /// <summary>&lt;BoardFixes weldboard&gt;, latched for the round (a Restore switch applied at the next round; 2.22.9: no legacy round any more).</summary>
        internal static bool BoardSwitch => boardSwitch ??= Fixes.WeldBoard.On;

        /// <summary>The Seal offer chooses the method per bot: weldboard on for this round and the board deciding the damage duties.</summary>
        internal static bool OnBoard => BoardSwitch && Dispatch.BoardDecides;

        /// <summary>
        /// 2.22.9 recheck 2 (r2a-4, D1, D10): someone will act on a foam or outside verdict: the old errands (weldboard off) or the
        /// board's Seal offer (<see cref="OnBoard"/>). False (weldboard on, the board not deciding): neither is chosen, and a
        /// verdict keeps no vanilla welder off its breach.
        /// </summary>
        internal static bool Acts => !BoardSwitch || OnBoard;

        /// <summary>
        /// How <paramref name="bot"/> would seal <paramref name="gap"/> now (OnBoard): <see cref="Method.Beam"/> for a breach with
        /// no verdict (vanilla's weld from inside; <paramref name="seconds"/> NaN: the walk decides), <see cref="Method.Outside"/>
        /// or <see cref="Method.Foam"/> with their seconds (the faster when both work), else <see cref="Method.None"/> with
        /// <paramref name="why"/>. No allocation.
        /// </summary>
        internal static Method BoardMethod(Character bot, Gap gap, out float seconds, out string why)
        {
            seconds = float.NaN;
            why = null;
            if (!OnBoard || gap == null || !verdicts.TryGetValue(gap, out var v)) { return Method.Beam; }
            if (v.Method == Method.WaitWater)
            {
                why = "等水位再游上去焊";
                return Method.None;
            }
            bool foam = FoamFor(bot, v, out float foamSeconds, out string foamWhy);
            bool outside = OutsideFor(bot, v, out float outSeconds, out string outWhy);
            if (foam && (!outside || foamSeconds <= outSeconds))
            {
                seconds = foamSeconds;
                return Method.Foam;
            }
            if (outside)
            {
                seconds = outSeconds;
                return Method.Outside;
            }
            why = outWhy ?? foamWhy ?? "裡面焊不到";
            return Method.None;
        }

        /// <summary>Foam for this bot: the verdict's own foam rules (a breach to the sea, not foamed nor tried) and K1's per-bot method.</summary>
        private static bool FoamFor(Character bot, Verdict v, out float seconds, out string why)
        {
            seconds = float.PositiveInfinity;
            why = null;
            var gap = v.Gap;
            if (!Settings.Foam || v.FoamTried || foamed.Contains(gap) || gap.IsRoomToRoom) { return false; }
            if (boardFoams.TryGetValue(gap, out var f) && f.Bot != bot && FoamLive(f.Objective)) { why = "已經有人去丟泡沫"; return false; }
            if (!FoamGrenades.Method(bot, gap, out seconds)) { why = "沒有泡沫手榴彈可用"; return false; }
            return !float.IsNaN(seconds) && !float.IsInfinity(seconds);
        }

        /// <summary>Outside for this bot: the trip's rules for the breach (OutsideBlocked, the pick left out), then PickOutside's per-bot rules.</summary>
        private static bool OutsideFor(Character bot, Verdict v, out float seconds, out string why)
        {
            seconds = float.PositiveInfinity;
            why = OutsideBlocked(v);
            if (why == null && outside != null && outside.Welder != bot) { why = "已經有人在船外焊"; }
            if (why == null) { why = OutsideUnfit(bot); }
            if (why != null) { return false; }
            float walk = HullChart.Seconds(bot, v.Room);
            if (float.IsInfinity(walk) || float.IsNaN(walk))
            {
                why = "走不到";
                return false;
            }
            seconds = walk + OutsideSetupSeconds;
            if (HumanAIController.HasDivingSuit(bot, 0f, false, false)) { seconds -= SuitWornSeconds; }
            if (bot == v.By) { seconds -= FinderSeconds; }
            if (HomeScope.InStation(bot) && LeakTool(bot) == null) { seconds += StationNoToolSeconds; }
            seconds = Math.Max(0f, seconds);
            return true;
        }

        /// <summary>PickOutside's per-bot rules without the roster's common part (the board asks that itself); null: this bot may go.</summary>
        private static string OutsideUnfit(Character c)
        {
            if (c == null || !Config.IsManagedBot(c) || c.AIController is not HumanAIController ai) { return "不歸 CWP 管"; }
            if (!WorldState.HasHands(c, both: true)) { return "手不空"; }
            if (OutsideRescue.IsRescuer(c) || BuddyAid.IsHelping(c) || SelfRescue.IsBreaching(c) || FireFighting.IsAssigned(c)) { return "在做別的急事"; }
            // The watch sits at a gun only while there is nothing better to do; with a hostile known he stays there like any gunner.
            if (Gunnery.IsGunner(c) && (!ShipWatch.IsWatch(c) || Gunnery.HoldsPostAny(c) || Gunnery.AlarmOn)) { return "在做別的急事"; }
            var manager = ai.ObjectiveManager;
            if (Escort.HasActiveOrders(manager) || manager.CurrentOrder != null) { return "有命令在身"; }
            if (c.CurrentHull == null || !HomeScope.IsAtHome(c)) { return "不在船上"; }
            if (Casualty.IsWounded(c)) { return "受傷了"; }
            if (manager.CurrentObjective is AIObjectiveCombat) { return "在戰鬥"; }
            // Who has the boat's watch goes only while nobody else could.
            return Leases.TetherOf(c) != null && AnyoneElseOutside() ? Roster.TetherReason(c) : null;
        }

        /// <summary>A bot without a tether, on nothing as urgent, could go outside now by the roster and the rules above (which ask this only of who has a tether).</summary>
        private static bool AnyoneElseOutside()
        {
            foreach (var o in Roster.Bots)
            {
                if (Leases.TetherOf(o) == null && Leases.Of(o)?.Class is not (WorkClass.Life or WorkClass.Ship) && Roster.WhyNot(o, OutsideNeed) == null && OutsideUnfit(o) == null) { return true; }
            }
            return false;
        }

        /// <summary>
        /// The board's outside trip for <paramref name="gap"/> (Dispatch's Seal actuation, Make): registered as this class's one
        /// trip, so the one-trip rule, KeepsOut and ReviewOutside (sealed, the cooldown after a failure) hold as for errand 17.
        /// Null: no verdict any more, or another trip is out.
        /// </summary>
        internal static AIObjective MakeOutside(Character bot, Gap gap, AIObjectiveManager manager)
        {
            if (bot == null || manager == null || gap == null || !verdicts.TryGetValue(gap, out var v)) { return null; }
            if (outside != null) { return outsideFor == v && outside.Welder == bot && !outside.Finished && !outside.Abandon ? outside : null; }
            var trip = new AIObjectiveOutsideWeld(bot, gap, manager);
            outside = trip;
            outsideFor = v;
            outsideLapsed = false;
            trips++;
            double now = GameClock.Now;
            if (v.Method != Method.Outside)
            {
                v.Method = Method.Outside;
                v.JobSince = now;
            }
            string room = Storage.HullName(v.Room);
            Log.Detail(LogArea.Damage, $"[CWP 焊補] 破洞 G{gap.ID}（{room}，船殼外側）→ {bot.Name} 船外焊（裡面焊不到）", Color.Orange);
            Speech.Say(bot, Talk.Report, Topic.Damage, $"{room}的破洞從裡面搆不到，我穿潛水衣從船外焊。", $"cwpoutsideweld{v.Room.ID}",
                BreachSpeechKey(gap), default, 120f, crew: true); // 2.22.9 (K4, D-8.37): one event with the breach incident
            return trip;
        }

        /// <summary>
        /// 2.22.8 review (reactor-power-8): the board ended the Seal lease of the outside trip <paramref name="o"/> (outranked,
        /// withdrawn, revoked) before the trip itself finished or gave up: the trip is released without marking the breach as
        /// tried or starting the cooldown, since nobody failed the weld. A welder dead or down still counts as a failed trip.
        /// </summary>
        internal static void BoardTripReleased(Character bot, AIObjective o)
        {
            if (outside == null || o != outside || outside.Finished || outside.Abandon) { return; }
            if (bot == null || bot.Removed || bot.IsDead || bot.IsIncapacitated) { return; }
            Log.Detail(LogArea.Damage, $"[CWP 焊補] 船外焊 G{outsideFor?.Gap?.ID.ToString() ?? "?"}：{bot.Name} 的工作被工作板收回 → 不算焊失敗、不冷卻", Color.Gray);
            outside.Abandon = true;
            outside = null;
            outsideFor = null;
            outsideLapsed = false;
        }

        /// <summary>
        /// The board's foam grenade for <paramref name="gap"/> (Dispatch's Seal actuation, Make): a single-breach grenade
        /// (AIObjectiveFoamGrenade.Single). <paramref name="faster"/>: an outside trip was possible but slower. Null: another bot's
        /// grenade for it is on its way.
        /// </summary>
        internal static AIObjective MakeFoam(Character bot, Gap gap, AIObjectiveManager manager, bool faster)
        {
            if (bot == null || manager == null || gap == null) { return null; }
            if (boardFoams.TryGetValue(gap, out var f) && FoamLive(f.Objective)) { return f.Bot == bot ? f.Objective : null; }
            var objective = new AIObjectiveFoamGrenade(bot, gap, manager) { Single = true };
            boardFoams[gap] = (bot, objective);
            FoamGrenades.BoardRunStarted(bot, objective);
            if (verdicts.TryGetValue(gap, out var v) && v.Method != Method.Foam)
            {
                v.Method = Method.Foam;
                v.JobSince = GameClock.Now;
            }
            Log.Detail(LogArea.Damage, $"[CWP 焊補] 破洞 G{gap.ID}（{FoamGrenades.Name(gap)}，船殼外側）→ {bot.Name} 泡沫（危機，{(faster ? "比焊快" : "裡面焊不到")}）", Color.Orange);
            Speech.Say(bot, Talk.Report, Topic.Foam, $"{FoamGrenades.Name(gap)}的破洞太高焊不到，我去底下丟泡沫手榴彈！", "cwpfoam",
                BreachSpeechKey(gap), default, 30f, fresh: true); // 2.22.9 (K4, D-8.37): one event with the breach incident
            return objective;
        }

        /// <summary>The board's grenade run stopped (its OnStop): armed, the breach got its grenade (never a second one); either way it is forgotten.</summary>
        internal static void FoamStopped(Gap gap, AIObjective objective)
        {
            if (gap == null || !boardFoams.TryGetValue(gap, out var f) || f.Objective != objective) { return; }
            boardFoams.Remove(gap);
            // ARCHITECTURE 2.22.8 seal: the armed drop goes into FoamGrenades' recent-drop memory (its cooldown near it), as the errand's.
            FoamGrenades.BoardRunStopped(f.Bot, f.Objective);
            if (f.Objective.Armed) { foamed.Add(gap); }
        }

        /// <summary>A grenade run still on its way (not armed, not given up).</summary>
        private static bool FoamLive(AIObjectiveFoamGrenade o) => o != null && !o.Armed && !o.Abandon && !o.IsCompleted;

        /// <summary>The board's grenade for this breach is on its way (Review leaves the verdict's plan alone meanwhile).</summary>
        private static bool BoardFoamBusy(Gap gap) => boardFoams.Count > 0 && boardFoams.TryGetValue(gap, out var f) && FoamLive(f.Objective);

        /// <summary>
        /// W3 (A-8.10): the bot's welding tool (the one its leak fixing uses) has a fuel slot and no welding fuel above
        /// condition 0 in it (vanilla's refuel test, AIObjectiveFixLeak :131). No tool, or a tool without a slot: false.
        /// </summary>
        internal static bool FuelOut(Character bot)
        {
            var tool = LeakTool(bot)?.Item;
            if (tool?.OwnInventory == null) { return false; }
            foreach (var item in tool.OwnInventory.AllItems)
            {
                if (item.HasTag(Tags.WeldingFuel) && item.Condition > 0f) { return false; }
            }
            return true;
        }

        /// <summary>
        /// A leased weld from inside ended stalled (Dispatch's Seal end): a breach beyond the beam is judged for the whole crew,
        /// as WeldWatch does for the leak loop (<see cref="Stalled"/>, the same rule).
        /// </summary>
        internal static void LeasedStall(Character bot, AIObjectiveFixLeak fix)
        {
            if (bot == null || fix?.Leak == null || LeakTool(bot) is not Barotrauma.Items.Components.RepairTool tool) { return; }
            float d = Vector2.Distance(fix.Leak.WorldPosition, bot.AnimController.AimSourceWorldPos);
            Stalled(bot, fix, tool, d, ordered: false);
        }
    }
}
