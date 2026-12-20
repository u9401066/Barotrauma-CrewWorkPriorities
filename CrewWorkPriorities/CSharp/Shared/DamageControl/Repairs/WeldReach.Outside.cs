using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Welding a breach from outside the hull: when it is allowed (a breach to the sea, no fight going on, the sub nearly
    /// at rest, no hostile near it that no turret covers, one such trip at a time), who goes, and what became of the trip.
    /// </summary>
    internal static partial class WeldReach
    {
        /// <summary>After a trip that failed, nobody goes out for this long.</summary>
        private const double OutsideCooldown = 120.0;
        /// <summary>
        /// How far out from the gap's middle the welder hangs: the tool is held 60 px out and its barrel is 35 px long, and
        /// the wall's outer face is up to 40 px out, so nearer than this the barrel would be in the wall.
        /// </summary>
        internal const float Standoff = 170f;

        private static AIObjectiveOutsideWeld outside;
        private static Verdict outsideFor;
        private static double outsideNext;
        /// <summary>2.21: the trip's Errand lease expired (the welder hasn't been at it for the class's limit): reviewed as given up.</summary>
        private static bool outsideLapsed;
        private static int trips, sealedOutside;

        /// <summary>Just above the bot's first task and the foam grenade, below rescues, suiting up and orders.</summary>
        internal static float OutsidePriority => Math.Min(Config.TopPriority + 0.35f, AIObjectiveManager.LowestOrderPriority - 0.15f);

        private static void ResetOutside()
        {
            outside = null;
            outsideFor = null;
            outsideNext = 0.0;
            outsideLapsed = false;
            trips = sealedOutside = 0;
        }

        /// <summary>On a trip to weld from outside (getting ready, out there, on its way back).</summary>
        internal static bool OutsideWelder(Character c) => c != null && outside != null && outside.Welder == c && !outside.Finished && !outside.Abandon;

        /// <summary>Out there in a suit with air and not on its way home: find safety shouldn't pull it in (as for a rescuer).</summary>
        internal static bool KeepsOut(Character c)
        {
            if (!OutsideWelder(c) || outside.GoingHome || c.IsLowInOxygen || !HumanAIController.HasDivingSuit(c)) { return false; }
            var hull = c.CurrentHull;
            return hull == null || (hull.FireSources.Count == 0 && (hull.IsWetRoom || hull.WaterPercentage > 10f));
        }

        /// <summary>The spot outside the hull a welder of this gap hangs at, and the way out of the hull there.</summary>
        internal static Vector2 OutsideSpot(Gap gap, out Vector2 outward)
        {
            var room = gap.linkedTo.OfType<Hull>().FirstOrDefault();
            var box = room?.WorldRect ?? gap.WorldRect;
            outward = Outward(gap.WorldPosition, new Vector2(box.X, box.Y - box.Height), new Vector2(box.Right, box.Y), gap.IsHorizontal);
            return gap.WorldPosition + outward * Standoff;
        }

        /// <summary>Null: someone may go out for it now. Else why not, for the radio and the console.</summary>
        private static string OutsideBlocked(Verdict v)
        {
            if (!Settings.Outside) { return "設定關了"; }
            var gap = v.Gap;
            if (gap.IsRoomToRoom || gap.Submarine == null) { return "這面牆不通船外"; }
            if (v.OutsideTried) { return v.OutsideWhy ?? "試過了"; }
            if (outside != null && outsideFor == v) { return null; }
            if (outside != null) { return "已經有人在船外焊別的破洞"; }
            if (Timing.TotalTime < outsideNext) { return "剛試過，稍後再去"; }
            if (WorldState.InCombat) { return "戰鬥中"; }
            float speed = gap.Submarine.Velocity.Length();
            if (speed > Settings.MaxSpeed) { return $"船還在動（每秒 {speed:0.0} 公尺）"; }
            if (HostileNear(OutsideSpot(gap, out _), null) is string hostile) { return hostile; }
            // 2.22.8 (K4, weldboard): the board picks the welder (WeldReach.Board.cs, per bot); the pick is not asked here.
            if (OnBoard) { return null; }
            return PickOutside(v) == null ? "現在沒有人手能出艙" : null;
        }

        /// <summary>
        /// A hostile out in the water within &lt;WeldReach clear&gt; of the spot that no turret covers (manned, or one the
        /// battle stations would man now: cover is asked for). Null: none. 2.22.0.1 (&lt;CombatFixes stayinside&gt;): an armed
        /// hostile craft in range keeps everyone in (<see cref="StayInside.Holds"/>), covered or not.
        /// </summary>
        internal static string HostileNear(Vector2 spot, Character by)
        {
            if (StayInside.Holds is string fire) { return fire; }
            float range = Settings.Clear * 100f;
            if (range <= 0f) { return null; }
            foreach (var c in Character.CharacterList)
            {
                if (!c.Enabled || c.IsIncapacitated || !HomeScope.HostileHere(c) || c.CurrentHull != null) { continue; }
                float d = Vector2.Distance(c.WorldPosition, spot);
                if (d >= range) { continue; }
                if (by != null) { FieldsOfFire.RequestCover(c, by, "要到船外焊補"); }
                if (FieldsOfFire.Covers(c, out _, includeMannable: true)) { continue; }
                return $"{c.DisplayName} 離破洞外側 {d / 100f:0} 公尺，沒有砲塔掩護";
            }
            return null;
        }

        /// <summary>Sends someone out for the verdict's gap (false: nobody can go).</summary>
        private static bool StartOutside(Verdict v, double now)
        {
            if (outside != null) { return outsideFor == v; }
            var bot = PickOutside(v);
            if (bot == null)
            {
                v.OutsideWhy = "現在沒有人手能出艙";
                return false;
            }
            var manager = ((HumanAIController)bot.AIController).ObjectiveManager;
            outside = new AIObjectiveOutsideWeld(bot, v.Gap, manager);
            outsideFor = v;
            manager.AddObjective(outside);
            trips++;
            outsideLapsed = false;
            var trip = outside;
            // R35 legacy weldboard (errand 17: only with <BoardFixes weldboard> off or the board not deciding; on, Start leaves the trip to the Seal offer) // R36 kept weldboard 2.22.10
            RosterSweep.Claim(bot, ErrandSource.OutsideWeld, bot.ID, $"船外焊補@{Storage.HullName(v.Room)}", "WeldReach", WorkClass.Ship, v.Room, trip,
                held: () => outside == trip, lapse: () => outsideLapsed = true);
            string room = Storage.HullName(v.Room);
            Log.Line($"[CWP 船外焊補] {bot.Name} → {room} 的破洞（離地板 {v.GapUp:0}px，從裡面搆不到）：穿潛水衣從船外焊", Color.Orange);
            Speech.Say(bot, Talk.Report, Topic.Damage, $"{room}的破洞從裡面搆不到，我穿潛水衣從船外焊。", $"cwpoutsideweld{v.Room.ID}",
                BreachSpeechKey(v.Gap), default, 120f, crew: true); // 2.22.9 (K4, D-8.37): one event with the breach incident
            return true;
        }

        /// <summary>
        /// A managed bot that isn't on something more urgent, with both hands: the one that found the gap first, then one
        /// already in a suit, then the nearest.
        /// </summary>
        private static Character PickOutside(Verdict v)
        {
            Character best = null;
            float bestScore = float.MaxValue;
            foreach (var c in Character.CharacterList)
            {
                if (!Config.IsManagedBot(c) || c.AIController is not HumanAIController ai) { continue; }
                var manager = ai.ObjectiveManager;
                var current = manager.CurrentObjective;
                // 2.21: the common part through the roster (far work: a tethered bot stays aboard).
                bool legacy = WorldState.IsAvailable(c) && WorldState.HasHands(c, both: true) && !OutsideRescue.IsRescuer(c) && !BuddyAid.IsHelping(c) &&
                    !SelfRescue.IsBreaching(c) && !FireFighting.IsAssigned(c) && !Gunnery.IsGunner(c) && !Escort.HasActiveOrders(manager) &&
                    !(current != null && current is not AIObjectiveIdle && current.Priority >= OutsidePriority);
                var need = new FreeNeed(WorkKind.Errand, WorkClass.Ship, OutsidePriority, v.Room, FreeFlags.Far | FreeFlags.MainSub | FreeFlags.BothHands, FreeClaims.Rescuer | FreeClaims.Buddy | FreeClaims.Breach | FreeClaims.FireTeam | FreeClaims.Gunner);
                if (!RosterSweep.Free(c, need, "WeldReach.PickOutside", legacy)) { continue; }
                if (c.CurrentHull == null || !HomeScope.IsAtHome(c) || Casualty.IsWounded(c)) { continue; }
                if (current != null && (current is AIObjectiveCombat || current.Priority >= OutsidePriority || manager.IsOrder(current))) { continue; }
                float score = Vector2.Distance(c.WorldPosition, v.Gap.WorldPosition);
                if (c == v.By) { score -= 1500f; }
                if (HumanAIController.HasDivingSuit(c, 0f, false, false)) { score -= 800f; }
                // In our station without a welder (2.20.6): vanilla would fetch the station's; a bot aboard goes first.
                if (HomeScope.InStation(c) && LeakTool(c) == null) { score += 5000f; }
                if (score < bestScore)
                {
                    best = c;
                    bestScore = score;
                }
            }
            return best;
        }

        /// <summary>The trip for this verdict is still on.</summary>
        private static bool OutsideBusy(Verdict v) => outside != null && outsideFor == v;

        /// <summary>Once a second: the trip that ended (sealed, given up, the bot gone).</summary>
        private static void ReviewOutside(double now)
        {
            if (outside == null) { return; }
            var bot = outside.Welder;
            bool gone = bot == null || bot.Removed || bot.IsDead || bot.AIController is not HumanAIController ai || !ai.ObjectiveManager.Objectives.Contains(outside);
            if (!gone && !outside.Finished && !outside.Abandon && !outsideLapsed) { return; }
            // 2.21: a lapsed trip is taken off the welder like one it gave up (the objective leaves at vanilla's next update).
            bool lapsed = outsideLapsed && !gone && !outside.Finished && !outside.Abandon;
            if (lapsed) { outside.Abandon = true; }
            outsideLapsed = false;
            if (outside.Succeeded) { sealedOutside++; }
            else
            {
                outsideNext = now + OutsideCooldown;
                if (outsideFor != null)
                {
                    outsideFor.OutsideTried = true;
                    outsideFor.OutsideWhy = outside.FailReason ?? (gone ? "去的人不在了" : lapsed ? "一直在做別的（租約逾時）" : "沒焊成");
                }
            }
            outside = null;
            outsideFor = null;
        }

        private static string OutsideSummary() =>
            !Settings.Outside ? "｜船外焊補：關閉" : $"｜船外焊補 {trips} 趟、封好 {sealedOutside} 個{(outside != null ? $"（{outside.Welder?.Name} {outside.State}）" : "")}";
    }
}
