// contract 2.22.5 C0 (SPEC-2.22.5 §10.3). Owner after fan-out: K1. Called by LiveCheck's group "開放水域" (DevTest.LiveCheck.cs,
// integrator). Smoke and edge checks on this round's real state, read-only, only failures print.
// 2.22.5 K1: written. (a) is a direct world scan with margins (threats within 0.9 × waterrange, fighters within 1.1 ×), asked
// only about a charge the publisher read in the last 1.5 s and only 5 s after it went live, so a monster that came into
// range this very second is the next second's business, not a failure.
using Barotrauma;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>The live check's group "開放水域" (2.22.5, K1): open-water reinforcement through the board.</summary>
    internal static partial class DevTest
    {
        /// <summary>The water lines' ids (§9).</summary>
        private static readonly string[] WaterLineIds = { "water.ask", "water.go", "water.off", "water.nobody" };
        /// <summary>A Boarding water lease younger than this is not asked for its objective (granted and bound in one call; margin).</summary>
        private const double WaterLeaseSettle = 3.0;

        /// <summary>
        /// The group "開放水域" (§10.3): the lines in every language; the publisher ticks; (a) every charge in need found by a
        /// direct scan has an offer or a dead letter; (b) the old rule sent nobody since the board took over; (c) every water
        /// lease runs a live escort objective; (d) no water offer for someone on an enemy vessel.
        /// </summary>
        private static void WaterSmoke()
        {
            WaterLines();
            if (!Config.IsAuthority || Submarine.MainSub == null) { return; }
            if (Supplies.Settings.Enabled && Config.Enabled) { FieldSuppliesCheck(); }
            double now = GameClock.Now;
            double last = Boarding.Water.LastTick;
            Check("開放水域：發布者每秒都有跑", !double.IsNaN(last) && now - last <= 2.5, double.IsNaN(last) ? "這回合還沒跑過" : $"上次 {now - last:0.0} 秒前");
            if (!Boarding.Water.Live) { return; }
            WaterCharges(now);
            double sent = Escort.LastSendAt;
            Check("開放水域：工作板接手後，舊增援規則沒有自己派人", double.IsNaN(sent) || sent < Boarding.Water.LiveSince, $"舊規則這回合派了 {Escort.OwnSends} 次");
            WaterLeases(now);
            var onVessel = new List<string>();
            Boarding.Water.OnVessel(onVessel);
            Check("開放水域：沒有替在敵船上的人發船外支援", onVessel.Count == 0, string.Join("、", onVessel));
            BoardWaterCheck();
        }

        /// <summary>Check actual field rosters against the ship and station rooms. Probe a long swim with a stop on a private track.</summary>
        private static void FieldSuppliesCheck()
        {
            var wrong = new List<string>();
            int looked = 0;
            foreach (var leader in Escort.Charges())
            {
                if (!Sides.IsCrew(leader) || !Escort.IsAway(leader)) { continue; }
                var field = Supplies.FieldTeam(leader);
                foreach (var mate in Escort.TeamOf(leader))
                {
                    var bot = mate.character;
                    if (!mate.InField) { continue; }
                    looked++;
                    if (field.Contains(mate))
                    {
                        var spare = Escort.SpareTank(bot, AIObjectiveEscort.SpareTankMin);
                        if (spare != null && bot.NeedsAir && DivingGear.WornDivingGear(bot, out _) != null &&
                            !(Supplies.AirLeft(bot, spare) < Supplies.AirLeft(bot)))
                        {
                            wrong.Add($"{bot.Name} 仍把要交出去的氧氣瓶算進返程用量");
                        }
                        if (HomeScope.IsAtHome(bot) || !Sides.IsCrew(bot)) { wrong.Add($"{bot.Name} 在船上或不屬於我方"); }
                    }
                    else if (Sides.IsCrew(bot) && bot.CurrentHull == null && bot.AnimController?.CurrentHull == null)
                    {
                        wrong.Add($"{bot.Name} 在海裡卻漏算");
                    }
                }
            }
            if (looked > 0) { Sweep("外勤補給：核對外勤名單及捐出備瓶後的餘氧", wrong, looked, "人"); }
            Check("外勤補給：已在送氣的隊員優先，否則取近者，等距時只選一人",
                AIObjectiveEscort.AirBefore(true, 100f, 17, false, 1f, 3) &&
                !AIObjectiveEscort.AirBefore(false, 1f, 3, true, 100f, 17) &&
                AIObjectiveEscort.AirBefore(false, 1f, 17, false, 2f, 3) &&
                AIObjectiveEscort.AirBefore(false, 2f, 3, false, 2f, 17) &&
                !AIObjectiveEscort.AirBefore(false, 2f, 17, false, 2f, 3));
            // A 750 px detour each way adds ten seconds to a twenty second swim.
            float enough = Supplies.Settings.Reserve + 30f * Supplies.Settings.Margin;
            Check("外勤補給：交出氧氣後仍須能折返並留足預備量",
                Supplies.EnoughAfterDelivery(enough + 0.1f, 20f, 750f) &&
                !Supplies.EnoughAfterDelivery(enough - 0.1f, 20f, 750f) &&
                Supplies.EnoughAfterDelivery(enough - 0.1f, 20f, 0f));
            if (!Supplies.Settings.Leave) { return; }

            // Travel at 1 m/s toward the boat for 30 s, then stay still. Exercise the old 20 s rollover.
            var track = new Supplies.ReturnTrack();
            bool uninterrupted = true;
            for (int t = 0; t <= 30; t += 2)
            {
                track.Observe(6000f - t * 100f, t);
                if (t >= 6 && !track.CanFollow(90f, 30f, false)) { uninterrupted = false; }
            }
            bool emergency = !track.CanFollow(20f, 30f, false) && !track.CanFollow(90f, 30f, true);
            for (int t = 32; t <= 42; t += 2) { track.Observe(3000f, t); }
            bool stalled = !track.CanFollow(90f, 30f, false);
            Check("外勤補給：回游時保持隊形，停下或缺氧時能自行撤退", uninterrupted && stalled && emergency,
                $"持續回游 {uninterrupted}、停下 {stalled}、缺氧 {emergency}");
        }

        /// <summary>§9: the water lines exist in every language shipped, filled without a bracket left.</summary>
        private static void WaterLines()
        {
            var missing = new List<string>();
            foreach (string language in Lines.Shipped)
            {
                foreach (string id in WaterLineIds)
                {
                    string text = Lines.GetIn(language, id, "", ("charge", "x"), ("n", "2"), ("player", "x"), ("why", "x"));
                    if (!Lines.HasIn(id, language) || text.Contains('[')) { missing.Add($"{language}：{id}"); }
                }
            }
            Check("開放水域台詞：求援、出發、不用去了、派不出人四句在每種語言都有", missing.Count == 0, string.Join("、", missing));
        }

        /// <summary>
        /// (a): every water charge (the publisher's own definition, Boarding.Water.IsCharge) whose direct reading asks for help
        /// with a margin (Σ threat weights within 0.9 × waterrange − BoardThreat × armed fighters within 1.1 × waterrange &gt; 0,
        /// or down with a threat that near) has a live water offer or a dead letter, or the vessel publisher's cover.
        /// </summary>
        private static void WaterCharges(double now)
        {
            if (!Escort.Settings.Reinforce || Escort.Settings.Reinforcements <= 0 || now - Boarding.Water.LiveSince < 5.0) { return; }
            var w = Weights.Default;
            float range = Fixes.WaterRange.Value * 100f;
            float near2 = range * 0.9f * range * 0.9f, far2 = range * 1.1f * range * 1.1f;
            var wrong = new List<string>();
            int count = 0;
            foreach (var c in Character.CharacterList)
            {
                if (!Boarding.Water.IsCharge(c)) { continue; }
                double seen = Boarding.Water.SeenAt(c);
                if (double.IsNaN(seen) || now - seen > 1.5) { continue; }
                float sum = 0f;
                int threats = 0;
                foreach (var t in Character.CharacterList)
                {
                    if (t == null || t.Removed || !t.Enabled || t.IsDead || t.IsIncapacitated || t.IsHandcuffed || t.IsPet || t.ForceDisableTargetingTimer > 0f) { continue; }
                    if (Microsoft.Xna.Framework.Vector2.DistanceSquared(t.WorldPosition, c.WorldPosition) > near2) { continue; }
                    var hull = t.CurrentHull ?? t.AnimController?.CurrentHull;
                    if (hull != null && (WorldState.IsCrewSub(hull.Submarine) || HomeScope.IsHome(hull.Submarine)) || !HomeScope.HostileHere(t)) { continue; }
                    if (t.IsHuman) { sum += w.BoardThreat; }
                    else if (t.AIController is EnemyAIController ai && ai.CombatStrength >= 20f) { sum += w.BoardThreat * Math.Min(w.WaterMonsterCap, ai.CombatStrength / w.WaterMonsterScale); }
                    else { continue; }
                    threats++;
                }
                int fighters = 0;
                foreach (var f in Character.CharacterList)
                {
                    if (f == null || f.Removed || f.IsDead || f.IsIncapacitated || !f.IsHuman || !Sides.IsCrew(f)) { continue; }
                    if (f != c && (Microsoft.Xna.Framework.Vector2.DistanceSquared(f.WorldPosition, c.WorldPosition) > far2 || !Escort.IsAway(f))) { continue; }
                    if (Boarding.Armed(f)) { fighters++; }
                }
                if (threats == 0 || !(sum - w.BoardThreat * fighters > 0f || c.IsIncapacitated)) { continue; }
                count++;
                if (!Boarding.Water.Answered(c)) { wrong.Add($"{c.Name}（敵人 {threats}、能打的 {fighters}、{(c.IsIncapacitated ? "倒下" : "清醒")}）沒有支援的工作也沒有死信"); }
            }
            Sweep("開放水域：船外被圍或倒下的人都有支援的工作或死信", wrong, count, "人");
        }

        /// <summary>(c): every water lease of 3 s or more runs a live escort objective in its bot's list.</summary>
        private static void WaterLeases(double now)
        {
            var wrong = new List<string>();
            int count = 0;
            foreach (var lease in Leases.Table)
            {
                if (lease == null || !lease.Live || lease.Bot == null || !Boarding.Water.IsWater(lease.Key) || now - lease.GrantedAt < WaterLeaseSettle) { continue; }
                count++;
                var manager = (lease.Bot.AIController as HumanAIController)?.ObjectiveManager;
                if (lease.Objective is AIObjectiveEscort e && !e.Abandon && manager != null && manager.Objectives.Contains(e)) { continue; }
                wrong.Add($"{lease.Bot.Name} 的船外支援（{lease.Key}）沒有在跑的護衛目標");
            }
            Sweep("開放水域：每個船外支援的租約都有在跑的護衛目標", wrong, count, "個租約");
        }
    }
}
