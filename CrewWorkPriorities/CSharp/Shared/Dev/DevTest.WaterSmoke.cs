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

        /// <summary>Aim past an open ladder hatch only when already inside it and the onward rung is safe.</summary>
        private static void LadderHatchChecks()
        {
            Check("梯門：接近開口、同梯且安全才前進一點",
                Unstuck.CanPassHatch(true, true, true, 5, 90, 151) && Unstuck.CanPassHatch(true, true, true, -5, -90, -115) &&
                !Unstuck.CanPassHatch(false, true, true, 5, 17, 151) && !Unstuck.CanPassHatch(true, false, true, 5, 17, 151) &&
                !Unstuck.CanPassHatch(true, true, false, 5, 17, 151), "上下梯與安全檢查");
            Check("梯門：偏離、還沒走到或下一點跨層太遠都照原路走",
                !Unstuck.CanPassHatch(true, true, true, 50, 17, 151) && !Unstuck.CanPassHatch(true, true, true, 5, 105, 151) &&
                !Unstuck.CanPassHatch(true, true, true, 5, 90, -151) && !Unstuck.CanPassHatch(true, true, true, 5, 90, 200) &&
                !Unstuck.CanPassHatch(true, true, true, 5, 17, 280), "距離");
        }

        /// <summary>Replay the observed dispatch times and the safety boundaries without moving any crew.</summary>
        private static void EscortDepartureChecks()
        {
            Check("護衛：乾站、空瓶、耐壓與入水氧量",
                AIObjectiveEscort.ExitGearReady(false, false, 0f) && !AIObjectiveEscort.ExitGearReady(true, false, 100f) &&
                !AIObjectiveEscort.ExitGearReady(true, true, 0f) && !AIObjectiveEscort.ExitGearReady(true, true, 19.9f) &&
                AIObjectiveEscort.ExitGearReady(true, true, 20f), "沒有合適的裝備不應開外門");
            Check("護衛：領隊已回船、可走乾路或召回時停止開門",
                AIObjectiveEscort.ExitStillNeeded(true, false, false) && !AIObjectiveEscort.ExitStillNeeded(false, false, false) &&
                !AIObjectiveEscort.ExitStillNeeded(true, true, false) && !AIObjectiveEscort.ExitStillNeeded(true, false, true),
                "出艙途中條件已變");
            Check("護衛：領隊依實際危險選定，同等危險保持原隊",
                Boarding.Water.PreferCharge(true, 0.2f, false, 8, false, 0f, true, 1) &&
                Boarding.Water.PreferCharge(true, 0.6f, false, 8, true, 0.2f, true, 1) &&
                !Boarding.Water.PreferCharge(true, 0.2f, false, 1, true, 0.2f, true, 8),
                "指派被玩家編號或既有隊伍綁住");
            Check("護衛：會合後已派人員只算一次，離開工作板後仍算在隊內",
                Boarding.Water.Vacancies(2, 1, 1) == 1 && Boarding.Water.Vacancies(1, 0, 1) == 0 &&
                Boarding.Water.Vacancies(1, 2, 2) == 0, "會合後多派或少派");
            int rescue = Escort.RetentionRank(true, false, false);
            int lead = Escort.RetentionRank(false, true, true);
            int inbound = Escort.RetentionRank(false, true, false);
            int other = Escort.RetentionRank(false, false, true);
            Check("護衛：兩組各兩人會合，優先保住拖帶和現場護衛",
                Boarding.Water.Vacancies(2, 4, 2) == 0 && rescue > lead && lead > inbound && inbound > other,
                "合隊時拖帶者或現場護衛遭到撤換");
            foreach (float seconds in new[] { 17.8f, 22.6f })
            {
                var leg = new Boarding.Water.Approach(7, null, 0, seconds, 1200f);
                leg.Progress(7, 4, 900f);
                leg.Progress(7, 9, 400f);
                bool moving = leg.Progress(7, 13, 100f);
                Check($"護衛：預計 {seconds:0.0} 秒到場，短暫失聯後保留原人選",
                    moving && Boarding.Water.KeepContact(false, 11, moving) && !Boarding.Water.KeepContact(true, 1, moving) &&
                    !leg.Progress(8, 13, 0f) && !leg.Progress(7, 18, 120f) && !leg.Progress(7, seconds + 3.1, 0f),
                    "提前取消、換人沿用、威脅解除或停滯仍續派");
            }
            var longLeg = new Boarding.Water.Approach(1, null, 0, 90f, 800f);
            Check("護衛：短暫失聯仍等候，逾時不再延期",
                Boarding.Water.KeepContact(false, 9, false) && !Boarding.Water.KeepContact(false, 10, false) &&
                longLeg.Progress(1, 29, 500f) && !longLeg.Progress(1, 30, 100f), "等候上限未生效");
            Check("護衛：返船、停用與領隊死亡取消一般增援，登艦獨立",
                Escort.RecallDue(false, false, true, true, true, false, true) &&
                Escort.RecallDue(false, false, true, true, false, false, false) &&
                Escort.RecallDue(false, false, true, false, true, true, false) &&
                !Escort.RecallDue(false, false, true, false, false, false, false), "錯誤召回或仍在出擊");
            Check("護衛：返航及召回期間不換槍，替代槍可用才收回舊槍",
                !AIObjectiveEscort.PlanUpgrade(true, false, false) && !AIObjectiveEscort.PlanUpgrade(false, true, true) &&
                AIObjectiveEscort.PlanUpgrade(false, false, false) && AIObjectiveEscort.PlanUpgrade(true, true, false) &&
                !AIObjectiveEscort.CanRetireWeapon(true, false) && AIObjectiveEscort.CanRetireWeapon(true, true), "返船換槍或未備彈就交回舊槍");
            var offer = new WorkOffer(new WorkKey(WorkKind.Job, 11, (int)ErrandSource.Sortie), "", "", 1f, needs: WorkNeeds.Far);
            var pinned = offer.WithPinnedTo(7);
            Check("護衛：只為本人延續中的增援保留席位",
                (Escort.ContinuationNeed(pinned, true).Flags & FreeFlags.AllowOrdered) != 0 &&
                (Escort.ContinuationNeed(offer, true).Flags & FreeFlags.AllowOrdered) == 0 &&
                (Escort.ContinuationNeed(pinned, false).Flags & FreeFlags.AllowOrdered) == 0, "延續任務被自己的出擊阻擋或一般工作忽略指令");
            Check("護衛：玩家解除所有命令可遣返自動護衛",
                Escort.DismissAutomatic(true, true, true, false) && !Escort.DismissAutomatic(true, true, false, false) &&
                !Escort.DismissAutomatic(false, true, true, false) && !Escort.DismissAutomatic(true, false, true, false) &&
                !Escort.DismissAutomatic(true, true, true, true), "解除其他命令不應中斷自動護衛或拖帶傷員");
            Check("護衛：拖帶活人優先，玩家新命令仍可接手",
                !Escort.RecallDue(false, true, false, true, false, true, true) &&
                Escort.RecallDue(true, true, true, true, true, false, false), "拖帶遭自動取消或忽略玩家命令");
        }

        /// <summary>
        /// The group "開放水域" (§10.3): the lines in every language; the publisher ticks; (a) every charge in need found by a
        /// direct scan has an offer or a dead letter; (b) the old rule sent nobody since the board took over; (c) every water
        /// lease runs a live escort objective; (d) no water offer for someone on an enemy vessel.
        /// </summary>
        private static void WaterSmoke()
        {
            WaterLines();
            EscortDepartureChecks();
            ExitDoorChecks();
            LadderHatchChecks();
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
            if (!Escort.Reinforcing || now - Boarding.Water.LiveSince < 5.0) { return; }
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
