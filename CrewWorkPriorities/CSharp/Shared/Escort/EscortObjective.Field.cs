using Barotrauma;
using Barotrauma.Items.Components;
using FarseerPhysics;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
namespace CrewWorkPriorities
{
    /// <summary>Out in the field: suit, way out, threats, treating, air, picking up, mining, hauling home.</summary>
    internal sealed partial class AIObjectiveEscort
    {
        // ---------------------------------------------------------------- field work

        private Job PickFieldJob(double now, bool away)
        {
            var charge = Charge;
            CheckOwnAir(now);
            TrackCharge(now);
            var team = Escort.TeamOf(charge);
            if (!team.Contains(this)) { team.Add(this); }
            float toCharge = Vector2.Distance(character.WorldPosition, charge.WorldPosition);
            // Threats first: a guard's fight runs as its own (higher priority) objective, the rest resumes after it.
            WatchThreats(now, team);

            Job wanted;
            // Still aboard without a suit (the charge suiting up, or gone out first): a suit is the first job, its own
            // trip to a locker, not left to the follow (that went for the way out and the locker in turns).
            if (NeedsSuit(now)) { wanted = Job.Suit; }
            // Out of a fire, gas, a turret's sight… first (for a charge down there, the rescue decides).
            else if (InDanger(away && charge.IsIncapacitated)) { wanted = Job.Avoid; }
            else if (away && charge.IsIncapacitated) { wanted = DownedJob(now, team); }
            else if (PickAir(charge, now) is Character thirsty)
            {
                airTarget = thirsty;
                wanted = Job.GiveAir;
            }
            else if (MateToDrag(now, team) is Character downed)
            {
                dragTarget = downed;
                wanted = Job.Drag;
            }
            else if (PickPatient(now, team) is Character patient)
            {
                treatTarget = patient;
                wanted = Job.Treat;
            }
            // Its air only just gets it home and the leader stays: home for a fresh tank (and out again).
            else if (Supplies.IsLeaving(character)) { wanted = Job.Home; }
            else
            {
                wanted = Job.Follow;
                if (Role == EscortRole.Assist && away && toCharge < Escort.Settings.Leash)
                {
                    // Mining only where the charge stops: the cutter's tank isn't spent on every vein along the way.
                    bool onSite = ChargeOnSite(now);
                    // Keep at the item being fetched rather than switching to another one.
                    if (job == Job.Pickup && pickTarget != null && Escort.IsLoose(pickTarget) && reach != null) { return Job.Pickup; }
                    if (job == Job.Mine && mineTarget != null && Escort.IsAttachedMineral(mineTarget) && mine != null && onSite) { return Job.Mine; }
                    if (PickLoot(now) is Item loot)
                    {
                        SetPick(loot);
                        wanted = Job.Pickup;
                    }
                    else if (onSite && PickMineral(now) is Item mineral)
                    {
                        SetMine(mineral);
                        wanted = Job.Mine;
                    }
                    else if (onSite) { ExplainNoMining(now); }
                    else if (job == Job.Mine && Note("mineon", now, 120.0))
                    {
                        Escort.Log(character, $"{charge.Name} 還在移動 → 先跟著，停下來再採（路上不浪費切割器）");
                    }
                }
            }
            if (wanted != Job.Pickup) { SetPick(null); }
            if (wanted != Job.Mine) { SetMine(null); }
            return wanted;
        }

        /// <summary>
        /// The charge is down out there: the guards keep enemies off (the others stay clear while one is close), a medic
        /// treats in place (CPR, a fresh tank), and if no medic can (or the charge stays down too long) the nearest of the
        /// others drags the charge home; a lone escort does it all.
        /// </summary>
        private Job DownedJob(double now, List<AIObjectiveEscort> team)
        {
            var charge = Charge;
            var medic = team.Where(e => e.Role == EscortRole.Medic && e.CanTreat(charge))
                .OrderBy(e => Vector2.DistanceSquared(e.character.WorldPosition, charge.WorldPosition)).FirstOrDefault();
            bool gaveUp = Escort.TreatGaveUp(charge, now);
            if (Danger(charge.WorldPosition, out var enemy, out float gap))
            {
                if (Note($"danger{enemy.ID}", now, 20.0))
                {
                    Escort.Log(character, $"{charge.Name} 倒下，旁邊有 {enemy.DisplayName}（{gap / 100f:0} 公尺）→ {(Role == EscortRole.Guard ? "先清除" : "先保持距離")}", Color.Orange);
                }
                if (double.IsNaN(holdSince)) { holdSince = now; }
                // A medic still treats in place (leaving the downed to die is worse); with no guard to clear it, the
                // others only keep clear for a while, then go back to the charge (and drag once the way is clear).
                if (medic == this && !gaveUp)
                {
                    treatTarget = charge;
                    return Job.Treat;
                }
                return Role == EscortRole.Guard || now - holdSince > HoldLimit ? Job.Follow : Job.Hold;
            }
            holdSince = double.NaN;
            if (CanGiveAir(charge, now))
            {
                airTarget = charge;
                return Job.GiveAir;
            }
            bool tooLong = Escort.DownedFor(charge, now) > TreatBeforeDrag;
            // Someone is already dragging the charge home: the medic goes along instead of tugging at the same body.
            if (team.Any(e => e != this && e.Dragging == charge)) { return Job.Follow; }
            // A lone medic treats for a while, then drags; with company it keeps treating until someone starts dragging.
            if (medic == this && !gaveUp && (team.Count > 1 || !tooLong))
            {
                treatTarget = charge;
                return Job.Treat;
            }
            bool dragNow = medic == null || gaveUp || tooLong;
            if (!dragNow || now < dragRetry) { return Job.Follow; }
            // A guard keeps watch while someone else can drag.
            var dragger = team.Where(e => e != medic || team.Count == 1)
                .OrderBy(e => e.Role == EscortRole.Guard && team.Count > 2 ? 1 : 0)
                .ThenBy(e => Vector2.DistanceSquared(e.character.WorldPosition, charge.WorldPosition))
                .FirstOrDefault();
            if (dragger != this) { return Job.Follow; }
            dragTarget = charge;
            return Job.Drag;
        }

        /// <summary>
        /// A crewmate down out there (not the charge) whom nobody could get up in time, or with nobody to treat them: the
        /// one who drags them home (a helper first, then a guard; never the medic, and somebody stays with the charge).
        /// </summary>
        private Character MateToDrag(double now, List<AIObjectiveEscort> team)
        {
            if (job == Job.Drag && drag != null) { return drag.Patient == Charge ? null : drag.Patient; }
            if (now < dragRetry || team.Count < 2 || Role == EscortRole.Medic) { return null; }
            foreach (var mate in Escort.MatesOf(Charge).Where(c => c != character && c.IsIncapacitated).OrderBy(Triage.Rank))
            {
                if (team.Any(e => e.Dragging == mate) || (mate.SelectedBy != null && mate.SelectedBy != character && !team.Any(e => e.character == mate.SelectedBy))) { continue; }
                // Right after a dose nothing more seems to help for a moment: whoever treats them isn't done yet.
                double downFor = Escort.DownedFor(mate, now);
                bool treatable = team.Any(e => e.Treating == mate || e.CanTreat(mate)) || Escort.TreatedLately(mate, now);
                if (downFor < (treatable ? TreatBeforeDrag : NoHelpBeforeDrag)) { continue; }
                if (Danger(mate.WorldPosition, out _, out _)) { continue; }
                var dragger = team.Where(e => e.Role != EscortRole.Medic && !e.IsDragging).OrderBy(e => e.Role == EscortRole.Guard ? 1 : 0)
                    .ThenBy(e => Vector2.DistanceSquared(e.character.WorldPosition, mate.WorldPosition)).FirstOrDefault();
                if (dragger == this) { return mate; }
            }
            return null;
        }

        /// <summary>An active hostile near the position (a downed husk that only plays dead doesn't hold everyone off).</summary>
        private static bool Danger(Vector2 position, out Character enemy, out float distance)
        {
            enemy = null;
            distance = DangerGap;
            foreach (var c in Character.CharacterList)
            {
                if (!c.Enabled || c.IsIncapacitated || !WorldState.IsHostile(c)) { continue; }
                float d = Vector2.Distance(c.WorldPosition, position);
                if (d >= distance) { continue; }
                enemy = c;
                distance = d;
            }
            return enemy != null;
        }

        /// <summary>In a hazard of a wreck, ruin… with a way out of it; for a downed charge only what kills at once counts.</summary>
        private bool InDanger(bool rescue)
        {
            if (!Hazards.Any || !WorldState.IsSite(character.Submarine)) { return false; }
            var hazard = Hazards.At(character);
            if (hazard == null || (rescue && !hazard.Lethal)) { return false; }
            double now = Timing.TotalTime;
            if (now < noAvoidUntil) { return false; }
            // Getting nowhere (a way it can't take counts too): following the leader out of it is better than standing in it.
            if (double.IsNaN(avoidSince) || now - avoidSeen > 3.0 || Vector2.DistanceSquared(character.WorldPosition, avoidFrom) > 150f * 150f)
            {
                avoidFrom = character.WorldPosition;
                avoidSince = now;
            }
            avoidSeen = now;
            if (now - avoidSince >= AvoidStuck)
            {
                noAvoidUntil = now + 15.0;
                avoidSince = double.NaN;
                Escort.Log(character, $"退不出{hazard.Reason}（{AvoidStuck:0} 秒沒有移動）→ 先跟著 {Charge?.Name}", Color.Orange);
                return false;
            }
            if (job == Job.Avoid && avoid != null && avoidTo != null && Hazards.At(character, avoidTo.WorldPosition, avoidTo.CurrentHull) == null) { return true; }
            avoidTo = Hazards.SafeSpot(character);
            if (avoidTo == null) { return false; }
            if (Note("danger", Timing.TotalTime, 10.0)) { Hazards.Escaping(character, hazard, avoidTo); }
            return true;
        }

        private void CheckOwnAir(double now)
        {
            if (DivingGear.WornDivingGear(character, out float level) == null || level >= OwnTankLow) { return; }
            var spare = Escort.SpareTank(character, SpareTankMin);
            if (spare != null)
            {
                string done = Escort.SwapTank(character, character, spare);
                if (done != null) { Escort.Log(character, $"自己的氧氣剩 {level:0}% → {done}"); }
                return;
            }
            if (Note("ownair", now))
            {
                Speech.Say(character, Talk.Help, Topic.Escort, $"我的氧氣只剩 {level:0}%，也沒有備用瓶了，撐不久！", $"cwpescortair{character.ID}", 60f);
                Escort.Log(character, $"氧氣剩 {level:0}% 且沒有備用瓶（用完會自己回船換）", Color.Orange);
            }
        }

        /// <summary>A low reading of the charge's tank counts only after it held this long (not a suit just put on, a tank being swapped).</summary>
        private const double LowAirConfirm = 4.0;
        private double lowAirSince = double.NaN;

        private bool ChargeAirLow(Character charge, double now, out float level)
        {
            if (DivingGear.WornDivingGear(charge, out level) == null) { lowAirSince = double.NaN; return false; }
            if (level >= (charge.IsIncapacitated ? 5f : ChargeTankLow)) { lowAirSince = double.NaN; return false; }
            if (double.IsNaN(lowAirSince)) { lowAirSince = now; }
            return now - lowAirSince >= LowAirConfirm;
        }

        /// <summary>The charge's tank (in the water) is nearly empty and they carry no full one; or they're down with an empty one.</summary>
        private bool CanGiveAir(Character charge, double now)
        {
            if (charge.Inventory == null) { return false; }
            // Sampled even while waiting: the reading has to stay low for a few seconds before anyone acts on it.
            bool low = ChargeAirLow(charge, now, out _);
            if (now < giveAirUntil || !low) { return false; }
            bool downed = charge.IsIncapacitated;
            if (!downed && Escort.SpareTank(charge, SpareTankMin) != null) { return false; }
            if (charge.CurrentHull != null && !charge.AnimController.HeadInWater && charge.CurrentHull.OxygenPercentage > 30f) { return false; }
            if (Escort.SpareTank(character, SpareTankMin) == null) { return false; }
            // The nearest escort with a spare goes.
            float mine = Vector2.DistanceSquared(character.WorldPosition, charge.WorldPosition);
            return !Escort.TeamOf(charge).Any(e => e != this && Escort.SpareTank(e.character, SpareTankMin) != null &&
                Vector2.DistanceSquared(e.character.WorldPosition, charge.WorldPosition) < mine);
        }

        /// <summary>
        /// Who needs a tank: the charge first; then a crewmate nearly out with no spare, from someone who has enough
        /// left for itself.
        /// </summary>
        private Character PickAir(Character charge, double now)
        {
            if (CanGiveAir(charge, now)) { return charge; }
            if (now < giveAirUntil || Escort.SpareTank(character, SpareTankMin) == null) { return null; }
            if (job == Job.GiveAir && airTarget != null && airTarget != charge && reach != null && AirLow(airTarget)) { return airTarget; }
            if (DivingGear.WornDivingGear(character, out float own) == null || own < 40f) { return null; }
            foreach (var mate in Escort.MatesOf(charge))
            {
                if (mate == character || !AirLow(mate) || Vector2.Distance(mate.WorldPosition, character.WorldPosition) > Leash) { continue; }
                float mine = Vector2.DistanceSquared(character.WorldPosition, mate.WorldPosition);
                if (Escort.TeamOf(charge).Any(e => e != this && e.character != mate && Escort.SpareTank(e.character, SpareTankMin) != null &&
                    Vector2.DistanceSquared(e.character.WorldPosition, mate.WorldPosition) < mine)) { continue; }
                return mate;
            }
            return null;
        }

        private static bool AirLow(Character c)
        {
            if (c.Removed || c.IsDead || !c.NeedsAir || DivingGear.WornDivingGear(c, out float level) == null || level >= (c.IsIncapacitated ? 5f : ChargeTankLow)) { return false; }
            if (c.CurrentHull != null && !c.AnimController.HeadInWater && c.CurrentHull.OxygenPercentage > 30f) { return false; }
            return c.IsIncapacitated || Escort.SpareTank(c, SpareTankMin) == null;
        }

        private bool GiveAir()
        {
            var tank = Escort.SpareTank(character, SpareTankMin);
            var charge = airTarget ?? Charge;
            if (tank == null || charge == null) { return false; }
            giveAirUntil = Timing.TotalTime + 30.0;
            // Read again right at the swap: they may have put a full tank in themselves on the way.
            if (DivingGear.WornDivingGear(charge, out float before) == null || before >= (charge.IsIncapacitated ? 5f : ChargeTankLow))
            {
                Escort.Log(character, $"{charge.Name} 的氧氣其實還有 {Math.Max(before, 0f):0}%，不用換");
                return true;
            }
            string done = Escort.SwapTank(character, charge, tank);
            if (done == null)
            {
                Escort.Log(character, $"沒辦法幫 {charge.Name} 換氧氣瓶", Color.Orange);
                return false;
            }
            string was = Escort.TankText(before);
            Escort.Log(character, $"幫 {charge.Name} 的{done}（原本{was}）");
            if (!charge.IsIncapacitated) { Speech.Say(character, Talk.Report, Topic.Escort, $"{charge.DisplayName}，你的氧氣瓶{was}，幫你換了一瓶新的！", $"cwpescortgaveair{character.ID}", 20f); }
            return true;
        }

        /// <summary>The patient it is treating, for callouts.</summary>
        internal Character Treating => job == Job.Treat && treat != null ? treatTarget : null;

        private const double SwitchMargin = 30.0;
        private const double NoHelpBeforeDrag = 10.0;

        private const double AvoidStuck = 5.0;
        private Vector2 avoidFrom;
        private double avoidSince = double.NaN;
        private double avoidSeen;
        private double noAvoidUntil;

        private static bool NeedsCare(Character c, float threshold)
        {
            if (c.IsIncapacitated || Husks.NeedsCure(c)) { return true; }
            return (AIObjectiveRescueAll.GetVitalityFactor(c) < threshold || Triage.Urgent(c)) && AIObjectiveRescueAll.GetTreatableAfflictions(c, ignoreTreatmentThreshold: false).Any();
        }

        private readonly Dictionary<Identifier, float> suitabilities = new Dictionary<Identifier, float>();

        /// <summary>Carries something that treats what the patient has (anyone can do CPR on the downed).</summary>
        public bool CanTreat(Character patient)
        {
            if (patient == null || patient.IsDead || character.Inventory == null) { return false; }
            if (patient.IsIncapacitated && patient.Oxygen < 0f) { return true; }
            patient.CharacterHealth.GetSuitableTreatments(suitabilities, character, null,
                ignoreHiddenAfflictions: false, checkTreatmentThreshold: true, checkTreatmentSuggestionThreshold: false, predictFutureDuration: 10f);
            foreach (var pair in suitabilities)
            {
                if (pair.Value > 0f && AIObjectiveRescue.FindMedicalItem(character.Inventory, pair.Key) != null) { return true; }
            }
            return false;
        }

        /// <summary>Medic: the charge below the care threshold, crewmates out here below 60%. Others: the charge in a bad way with no medic along.</summary>
        private Character PickPatient(double now, List<AIObjectiveEscort> team)
        {
            var candidates = new List<(Character Who, float Threshold)>();
            if (Role == EscortRole.Medic)
            {
                // Above what the rescue itself treats to (90% for the player) it would only end at once and start again.
                candidates.Add((Charge, Math.Min(Escort.Settings.Care, Patches.CareThreshold(objectiveManager, character, Charge))));
                // The downed too (they used to be left out: no longer part of the team).
                foreach (var mate in Escort.MatesOf(Charge)) { if (mate != character) { candidates.Add((mate, TeamCare)); } }
            }
            else if (!team.Any(e => e != this && e.Role == EscortRole.Medic))
            {
                candidates.Add((Charge, HelpCare));
                // No medic along: whoever is down, by the nearest helper (a guard only without one).
                foreach (var mate in Escort.MatesOf(Charge).Where(c => c != character && c.IsIncapacitated))
                {
                    var helper = team.OrderBy(e => e.Role == EscortRole.Guard ? 1 : 0).ThenBy(e => Vector2.DistanceSquared(e.character.WorldPosition, mate.WorldPosition)).First();
                    if (helper == this) { candidates.Add((mate, 0f)); }
                }
            }
            Character best = null;
            double bestRank = double.MaxValue;
            foreach (var (who, threshold) in candidates)
            {
                if (who == null || who.Removed || who.IsDead) { continue; }
                if (treatCooldown.TryGetValue(who, out double until) && now < until) { continue; }
                if (who.SelectedBy != null && who.SelectedBy != character) { continue; }
                if (Vector2.Distance(character.WorldPosition, who.WorldPosition) > Escort.Settings.Leash) { continue; }
                if (!NeedsCare(who, threshold) || !CanTreat(who)) { continue; }
                // Whoever has the least time left.
                double rank = Triage.Rank(who);
                if (rank < bestRank)
                {
                    best = who;
                    bestRank = rank;
                }
            }
            // Stays with the one being treated, unless someone else is about to die and this one isn't.
            if (job == Job.Treat && treatTarget != null && treat != null && candidates.Any(c => c.Who == treatTarget) && NeedsCare(treatTarget, 100f) &&
                !(best != null && best != treatTarget && Triage.Of(best).Death < Triage.Settings.Horizon && Triage.Rank(treatTarget) > bestRank + SwitchMargin))
            {
                return treatTarget;
            }
            return best;
        }

        /// <summary>Another guard is on it already: as if it were this much farther away.</summary>
        private const float SharedTarget = 600f;

        /// <summary>
        /// Hostiles near the charge (or chasing the team): guards engage the most pressing one within the leash; big
        /// monsters only when they attack. Everyone calls out what's coming.
        /// </summary>
        private void WatchThreats(double now, List<AIObjectiveEscort> team)
        {
            var charge = Charge;
            if (character.AIController is not HumanAIController ai) { return; }
            Character threat = null;
            float best = float.MaxValue;
            Character big = null;
            float bigGap = 0f;
            Character dark = null;
            float darkGap = float.MaxValue;
            bool threatAttacks = false;
            bool site = character.CurrentHull != null && WorldState.IsSite(character.Submarine);
            var mates = site ? Escort.MatesOf(charge) : null;
            foreach (var c in Character.CharacterList)
            {
                if (!c.Enabled || !WorldState.IsHostile(c)) { continue; }
                // Vanilla drops a fight from inside a sub against something out in the water: don't start one.
                if (character.Submarine != null && c.Submarine == null) { continue; }
                float toCharge = Vector2.Distance(c.WorldPosition, charge.WorldPosition);
                if (toCharge > Leash) { continue; }
                // In the rooms of a site whoever comes close to any of them counts, not only to the charge.
                bool attacking = (site && mates.Any(m => Vector2.DistanceSquared(m.WorldPosition, c.WorldPosition) < AttackClose * AttackClose && m.CanSeeTarget(c))) || EnemyAIController.IsTargetBeingChasedBy(charge, c) || EnemyAIController.IsLatchedTo(c, charge) ||
                    team.Any(e => EnemyAIController.IsTargetBeingChasedBy(e.character, c) || EnemyAIController.IsLatchedTo(c, e.character)) ||
                    toCharge < AttackClose;
                float range = Escort.Settings.GuardRange * (IsFighting(ai, c) ? GuardHysteresis : 1f);
                if (!attacking && toCharge > range) { continue; }
                if (!attacking && !character.CanSeeTarget(c) && !charge.CanSeeTarget(c)) { continue; }
                if (Escort.Settings.BigHealth > 0f && c.MaxVitality >= Escort.Settings.BigHealth && !attacking)
                {
                    if (big == null || toCharge < bigGap)
                    {
                        big = c;
                        bigGap = toCharge;
                    }
                    continue;
                }
                // Not attacking, and nobody could tell what's being shot at.
                if (!attacking && Lights.Settings.HoldDark && character.CurrentHull == null && !IsFighting(ai, c) &&
                    !Lights.Seen(c, team.Select(e => e.character).Append(charge)))
                {
                    if (toCharge < darkGap)
                    {
                        dark = c;
                        darkGap = toCharge;
                    }
                    continue;
                }
                float score = toCharge - (attacking ? 1000f : 0f);
                // Several of them: one guard each, unless it's going for the charge.
                if (!GoingFor(c, charge)) { score += SharedTarget * team.Count(e => e != this && e.Role == EscortRole.Guard && Fighting(e) == c); }
                if (score < best)
                {
                    threat = c;
                    best = score;
                    threatAttacks = attacking;
                }
            }
            if (Role == EscortRole.Guard && !team.Any(e => e.Role == EscortRole.Guard && e.character.ID < character.ID)) { CallClear(charge, threat != null); }
            if (threat == null && dark != null && (Role == EscortRole.Guard || !team.Any(e => e.Role == EscortRole.Guard))) { CallDark(charge, dark); }
            if (big != null && Note($"big{big.ID}", now))
            {
                Speech.Say(character, Talk.Alert, Topic.Escort, $"注意！{big.DisplayName} 在 {bigGap / 100f:0} 公尺外，太大隻了，別靠近，必要時撤回船上。", $"cwpescortbig{big.ID}_{charge.ID}", 60f, crew: true);
                Escort.Log(character, $"大型生物 {big.DisplayName}（生命 {big.MaxVitality:0}）在 {bigGap / 100f:0} 公尺外，沒有攻擊就不主動打", Color.Orange);
            }
            if (threat == null) { return; }
            if (Role != EscortRole.Guard)
            {
                if (!team.Any(e => e.Role == EscortRole.Guard) && (!calledOut.TryGetValue(threat, out double said) || now - said > 30.0))
                {
                    calledOut[threat] = now;
                    Speech.Say(character, Talk.Alert, Topic.Escort, $"小心！{Where(charge, threat)}有 {threat.DisplayName}！", $"cwpescortwarn{threat.ID}_{charge.ID}", 30f, crew: true);
                }
                return;
            }
            if (IsFighting(ai, threat)) { return; }
            // The charge is heading (or back) home: out here, catch up instead of starting another fight.
            if (character.CurrentHull == null && !Escort.IsAway(charge)) { return; }
            // Stick with the current fight (switching resets aiming and reloading) unless the new one is going for the charge.
            var current = ai.ObjectiveManager.Objectives.OfType<AIObjectiveCombat>().FirstOrDefault(o => !o.Abandon &&
                o.Mode != AIObjectiveCombat.CombatMode.Retreat && o.Enemy != null && !o.Enemy.Removed && !o.Enemy.IsDead && !o.Enemy.IsIncapacitated);
            if (current != null && WithinLeash(current.Enemy) && !(GoingFor(threat, charge) && !GoingFor(current.Enemy, charge))) { return; }
            if (!HasWeapon())
            {
                if (Note("noweapon", now)) { Escort.Log(character, $"{threat.DisplayName} 靠近 {charge.Name}，但身上沒有能用的武器", Color.Orange); }
                return;
            }
            var enemy = threat;
            ai.AddCombatObjective(AIObjectiveCombat.CombatMode.Offensive, enemy, 0f,
                abortCondition: _ => !IsOut || !objectiveManager.IsOrder(this) || enemy.Removed || enemy.IsDead || Charge == null || Charge.Removed || !WithinLeash(enemy) ||
                    (character.CurrentHull == null && !Escort.IsAway(Charge)));
            if (!calledOut.TryGetValue(enemy, out double last) || now - last > 30.0)
            {
                calledOut[enemy] = now;
                CallTarget(charge, enemy, team, threatAttacks);
            }
        }

        private static bool GoingFor(Character enemy, Character target) =>
            EnemyAIController.IsTargetBeingChasedBy(target, enemy) || EnemyAIController.IsLatchedTo(enemy, target);

        private static bool IsFighting(HumanAIController ai, Character enemy) =>
            ai.ObjectiveManager.Objectives.Any(o => o is AIObjectiveCombat combat && combat.Enemy == enemy && !combat.Abandon);

        /// <summary>Carries a gun at all, and rounds for one (loaded or spare).</summary>
        internal bool HasGun => character.Inventory?.FindItem(i => Weapons.IsWeapon(i) && Weapons.Get(i).Ranged, recursive: true) != null;

        internal bool HasRounds => character.Inventory?.FindItem(i => Weapons.IsWeapon(i) && Weapons.Get(i).Ranged &&
            (Armory.IsLoaded(i, character, Weapons.Get(i)) || Armory.SpareAmmo(character, Weapons.Get(i)) > 0f), recursive: true) != null;

        private bool HasWeapon() =>
            character.Inventory?.FindItem(i => Weapons.IsWeapon(i) && (Armory.IsLoaded(i, character, Weapons.Get(i)) || Armory.SpareAmmo(character, Weapons.Get(i)) > 0f), recursive: true) != null;

        private Item PickLoot(double now)
        {
            if (!Escort.Settings.Collect || character.Inventory == null) { return null; }
            Item best = null;
            float bestScore = float.MaxValue;
            bool full = false;
            foreach (var item in Escort.LootNear(Charge, Escort.Settings.CollectRange, now))
            {
                if (itemCooldown.TryGetValue(item, out double until) && now < until) { continue; }
                if (Escort.ClaimedByOther(item, character)) { continue; }
                if (!CanStore(item))
                {
                    full = true;
                    continue;
                }
                float score = Vector2.DistanceSquared(item.WorldPosition, character.WorldPosition);
                if (score < bestScore)
                {
                    best = item;
                    bestScore = score;
                }
            }
            if (best == null && full && Note("full", now))
            {
                Speech.Say(character, Talk.Report, Topic.Escort, $"{Charge.DisplayName}，我的背包滿了，撿不下了。", $"cwpescortfull{character.ID}", 60f);
                Escort.Log(character, "背包滿了，旁邊的東西撿不下", Color.Orange);
            }
            return best;
        }

        private Item PickMineral(double now)
        {
            if (!Escort.Settings.Mine || !Escort.Settings.Collect) { return null; }
            // Plants need no tool; without one that cuts they're all it gathers.
            bool cutter = Cutter(ready: true) != null;
            Item best = null;
            float bestScore = float.MaxValue;
            float limit = MineReach * MineReach;
            var theirs = ChargeCutting();
            bool? room = null;
            foreach (var item in Escort.MineralsNear(Charge, Escort.Settings.CollectRange))
            {
                if (!cutter && !Gathering.ByHand(item)) { continue; }
                if (itemCooldown.TryGetValue(item, out double until) && now < until) { continue; }
                if (Escort.ClaimedByOther(item, character)) { continue; }
                // The player commands; the assistant mines. Only the one the player is cutting right now is left to them.
                if (item == theirs || ChargesMineral(item)) { continue; }
                // What comes off has to go somewhere: a backpack slot or a bag.
                room ??= Pockets.HasRoomFor(character, item);
                if (room == false) { break; }
                float score = Vector2.DistanceSquared(item.WorldPosition, character.WorldPosition);
                if (score > limit || score >= bestScore || !Visible(item)) { continue; }
                best = item;
                bestScore = score;
            }
            return best;
        }

        /// <summary>A clear line to the mineral (or to just in front of it: it sits against the rock).</summary>
        private bool Visible(Item item)
        {
            if (character.CanSeeTarget(item)) { return true; }
            Vector2 toBot = character.WorldPosition - item.WorldPosition;
            if (toBot.LengthSquared() < 1f) { return true; }
            Vector2 front = item.WorldPosition + Vector2.Normalize(toBot) * 60f;
            return Submarine.CheckVisibility(ConvertUnits.ToSimUnits(character.WorldPosition), ConvertUnits.ToSimUnits(front),
                ignoreLevel: false, ignoreSubs: false, ignoreSensors: true) == null;
        }

        /// <summary>
        /// The mineral the charge is cutting right now (a cutting tool in hand, aimed at it): the escort takes the others
        /// rather than both cutting the same one.
        /// </summary>
        private Item ChargeCutting()
        {
            var charge = Charge;
            if (charge == null || !charge.HeldItems.Any(i => i != null && i.HasTag(CuttingEquipment))) { return null; }
            Vector2 aim = charge.CursorWorldPosition;
            Item best = null;
            float bestDistance = ChargeMineral * ChargeMineral;
            foreach (var item in Escort.MineralsNear(charge, Escort.Settings.CollectRange))
            {
                float d = Vector2.DistanceSquared(item.WorldPosition, aim);
                if (d >= bestDistance) { continue; }
                best = item;
                bestDistance = d;
            }
            return best;
        }

        private void TrackCharge(double now)
        {
            chargeTrack.Enqueue((now, Charge.WorldPosition));
            while (chargeTrack.Count > 0 && now - chargeTrack.Peek().Time > SiteWindow + 1.0) { chargeTrack.Dequeue(); }
        }

        /// <summary>
        /// The charge has stopped somewhere (stayed within a few metres for a few seconds) or holds a cutting tool
        /// (mining themselves): the place to mine. On the way there the helper just keeps up.
        /// </summary>
        private bool ChargeOnSite(double now)
        {
            var charge = Charge;
            if (charge.HeldItems.Any(i => i != null && i.HasTag(CuttingEquipment))) { return true; }
            if (chargeTrack.Count == 0 || now - chargeTrack.Peek().Time < SiteWindow) { return false; }
            Vector2 here = charge.WorldPosition;
            return chargeTrack.All(p => Vector2.DistanceSquared(p.Pos, here) < SiteRadius * SiteRadius);
        }

        /// <summary>Aboard our sub, about to go out, with no suit on (pressure-proof bots and ones already suited don't).</summary>
        private bool NeedsSuit(double now)
        {
            if (character.IsImmuneToPressure || !character.NeedsAir) { return false; }
            if (character.CurrentHull == null || !WorldState.IsCrewSub(character.Submarine)) { return false; }
            // Wearing one: a tank it lacks is the kit's (or vanilla's) to fetch.
            if (HumanAIController.HasDivingSuit(character, 0f, requireOxygenTank: false, requireSuitablePressureProtection: false)) { return false; }
            // Only for the water: not to follow the charge through a docking hatch into an outpost or another sub.
            var charge = Charge;
            if (charge == null || !(charge.CurrentHull == null || charge.AnimController.InWater ||
                HumanAIController.HasDivingSuit(charge, 0f, requireOxygenTank: false, requireSuitablePressureProtection: false))) { return false; }
            if (job == Job.Suit && suitUp != null) { return true; }
            return now >= suitRetry && now >= noSuitUntil;
        }

        private static float SuitTank(Item suit) => SuitChoice.Air(suit);

        /// <summary>
        /// The suit to put on: the nearest one aboard nobody wears or has reserved, that this bot may open; one in a
        /// flooded room (the airlock the charge just left through), without air or not rated for this depth only if
        /// nothing better is left.
        /// </summary>
        private Item PickSuit()
        {
            Item best = null;
            float bestScore = float.MaxValue;
            var ai = HumanAIController;
            foreach (var item in Item.ItemList)
            {
                if (item.Removed || item.Condition <= 0f || !item.HasTag(Tags.HeavyDivingGear) || badSuits.Contains(item)) { continue; }
                if (item.GetRootInventoryOwner() is Character owner)
                {
                    // One it carries already: just put it on.
                    if (owner == character) { return item; }
                    continue;
                }
                var root = item.RootContainer ?? item;
                if (!WorldState.IsCrewSub(root.Submarine) || root.CurrentHull == null) { continue; }
                if (Outfit.IsReserved(item, character) || Armory.IsLocked(item, character) || Precious.IsPrecious(item)) { continue; }
                if (ai != null && ai.UnreachableHulls.Contains(root.CurrentHull)) { continue; }
                float score = SuitChoice.Cost(character, item);
                if (!AIObjectiveFindDivingGear.IsSuitablePressureProtection(item, Tags.HeavyDivingGear, character)) { score += 5000f; }
                if (score < bestScore)
                {
                    best = item;
                    bestScore = score;
                }
            }
            return best;
        }

        private void NoSuit(double now, string why)
        {
            suitRetry = now + 30.0;
            noSuitUntil = now + 60.0;
            if (Note("nosuit", now))
            {
                Speech.Say(character, Talk.Help, Topic.Escort, $"{Charge?.DisplayName}，我找不到能用的潛水衣，沒辦法跟你出去！", $"cwpescortnosuit{character.ID}", 60f);
                Escort.Log(character, $"跟不上：{why} → 先回去工作，1 分鐘後再試", Color.Orange);
            }
        }

        private void ActSuit()
        {
            ClearJobs(Job.Suit);
            double now = Timing.TotalTime;
            if (suitUp != null && !subObjectives.Contains(suitUp)) { suitUp = null; }
            if (suitUp != null && now - suitStarted > SuitLimit)
            {
                Escort.Log(character, $"拿 {suitTarget?.Name} 超過 {SuitLimit:0} 秒還沒穿上（卡住？）→ 換一件", Color.Orange);
                if (suitTarget != null) { badSuits.Add(suitTarget); }
                RemoveSubObjective(ref suitUp);
                suitTarget = null;
                JobDone();
                return;
            }
            if (suitUp == null)
            {
                suitTarget = PickSuit();
                if (suitTarget == null)
                {
                    badSuits.Clear();
                    NoSuit(now, "船上找不到能用的潛水衣（都有人穿、上鎖或拿不到）");
                    JobDone();
                    return;
                }
                suitStarted = now;
                var root = suitTarget.RootContainer ?? suitTarget;
                Escort.Log(character, $"還沒穿潛水衣 → 去拿 {suitTarget.Name}（{(root != suitTarget ? root.Name + " @ " : "")}{Storage.HullName(root.CurrentHull)}，氧氣 {SuitTank(suitTarget):0}%）");
            }
            var suit = suitTarget;
            Outfit.Reserve(suit, character, 30.0);
            TryAddSubObjective(ref suitUp,
                () => new AIObjectiveGetItem(character, suit, objectiveManager, equip: true)
                {
                    MustBeSpecificItem = true,
                    AllowStealing = false,
                    SpeakIfFails = false,
                    AllowToFindDivingGear = false,
                    AllowDangerousPressure = true,
                    Wear = true,
                    EquipSlotType = InvSlotType.OuterClothes | InvSlotType.InnerClothes | InvSlotType.Head
                },
                onCompleted: () =>
                {
                    RemoveSubObjective(ref suitUp);
                    JobDone();
                    Escort.Log(character, $"穿好 {suit.Name}（氧氣 {SuitTank(suit):0}%）");
                },
                onAbandon: () =>
                {
                    RemoveSubObjective(ref suitUp);
                    badSuits.Add(suit);
                    suitTarget = null;
                    JobDone();
                    Escort.Log(character, $"沒拿到 {suit.Name}（路線不通或被拿走）→ 換一件", Color.Orange);
                });
        }

        /// <summary>
        /// Aboard on the way out to the charge and getting nowhere (seen in play: opening and closing the same hatch for
        /// two minutes after the player went out first): say where it is stuck and on what, and start the way out over.
        /// </summary>
        private void WatchStuck(double now)
        {
            var charge = Charge;
            bool aboard = character.CurrentHull != null && WorldState.IsCrewSub(character.Submarine);
            if (!aboard || charge == null || !Escort.IsAway(charge) || job is not (Job.Follow or Job.Suit))
            {
                stuckSince = double.NaN;
                return;
            }
            float gap = Vector2.Distance(character.WorldPosition, charge.WorldPosition);
            if (double.IsNaN(stuckSince) || Vector2.DistanceSquared(character.WorldPosition, stuckPos) > 150f * 150f || gap < stuckGap - 150f)
            {
                stuckSince = now;
                stuckPos = character.WorldPosition;
                stuckGap = gap;
                return;
            }
            if (now - stuckSince < StuckTime) { return; }
            stuckSince = now;
            stuckCount++;
            var top = subObjectives.FirstOrDefault();
            string doing = top == null ? "沒有子工作" : string.Join(" > ", top.GetSubObjectivesRecursive(includingSelf: true).Select(o => o.Identifier.Value));
            string room = Storage.HullName(character.CurrentHull);
            Escort.Log(character, $"卡在 {room} {StuckTime:0} 秒沒有進展（{(job == Job.Suit ? "拿潛水衣" : "跟出去")}：{doing}）→ 重新找路（第 {stuckCount} 次）", Color.Orange);
            if (stuckCount == 1)
            {
                Speech.Say(character, Talk.Help, Topic.Escort, $"{charge.DisplayName}，我卡在{room}出不去，正在想辦法！", $"cwpescortstuck{character.ID}", 60f);
            }
            if (job == Job.Suit)
            {
                if (suitTarget != null) { badSuits.Add(suitTarget); }
                RemoveSubObjective(ref suitUp);
                suitTarget = null;
            }
            else
            {
                RemoveSubObjective(ref follow);
                followRetry = now + 2.0;
            }
            SteeringManager?.Reset();
            JobDone();
            if (stuckCount >= 3 && stuckCount % 3 == 0)
            {
                noSuitUntil = now + 30.0;
                Escort.Log(character, "一直出不去 → 先回去工作 30 秒再試", Color.Orange);
            }
        }

        private bool CanStore(Item item)
        {
            var inv = character.Inventory;
            if (inv == null) { return false; }
            if (Pockets.HasRoomFor(character, item)) { return true; }
            if (item.AllowedSlots.Contains(InvSlotType.Any)) { return inv.CanBePut(item); }
            // Hands only (artifacts and the like): there must be a free pair of hands or room to put the tools away.
            return inv.CanBePut(item) || character.HeldItems.All(h => h.AllowedSlots.Contains(InvSlotType.Any) && inv.IsAnySlotAvailable(h));
        }

        /// <summary>The best one it carries; ready also when it has a spare to put in.</summary>
        private RepairTool Cutter(bool ready)
        {
            var item = (ready ? Cutters.Carried(character, ready: true) : null) ?? Cutters.Carried(character, ready: false);
            if (item == null) { return null; }
            if (ready && !Cutters.Ready(item))
            {
                if (Cutters.Reload(character, item) is not string done) { return null; }
                Escort.Log(character, done);
            }
            return item.GetComponent<RepairTool>();
        }

        private void SetPick(Item item)
        {
            if (pickTarget == item) { return; }
            Escort.Release(pickTarget, character);
            pickTarget = item;
            Escort.Claim(item, character);
        }

        private void SetMine(Item item)
        {
            if (mineTarget == item) { return; }
            Escort.Release(mineTarget, character);
            mineTarget = item;
            Escort.Claim(item, character);
        }

        private bool TakePick()
        {
            var item = pickTarget;
            if (item == null || !Escort.IsLoose(item) || character.AIController is not HumanAIController ai || character.Inventory == null) { return false; }
            bool taken = ai.TakeItem(item, character.Inventory, equip: false, wear: false, dropOtherIfCannotMove: false, allowSwapping: false, storeUnequipped: true);
            // Backpack slots full: straight into the bag it wears.
            if (!taken) { taken = Pockets.TryPack(character, item); }
            if (!taken && !item.AllowedSlots.Contains(InvSlotType.Any))
            {
                taken = ai.TakeItem(item, character.Inventory, equip: true, wear: false, dropOtherIfCannotMove: false, allowSwapping: false, storeUnequipped: true);
            }
            if (!taken) { return false; }
            haul.Add(item);
            Escort.Log(character, $"撿起 {item.Name}{(Escort.IsMineral(item) ? "（礦物）" : "")}（這趟共 {haul.Count} 件）");
            return true;
        }

        /// <summary>Whatever ended up in the inventory out there that wasn't there when it left counts as haul (picked up or handed over).</summary>
        private void TrackHaul()
        {
            if (character.Inventory == null) { return; }
            var items = character.Inventory.FindAllItems(recursive: true);
            if (!departureTaken)
            {
                departureTaken = true;
                departure.Clear();
                departure.UnionWith(items);
                return;
            }
            if (!Escort.IsAway(Charge)) { return; }
            foreach (var item in items)
            {
                // Tanks swapped in and out of the suit or handed over aren't loot.
                if (departure.Contains(item) || haul.Contains(item) || IsKit(item) || DivingGear.IsDivingGear(item) || item.HasTag(Tags.OxygenSource)) { continue; }
                if (!LootSlot(item)) { continue; }
                haul.Add(item);
            }
        }

        /// <summary>
        /// Where picked-up things end up: a slot of the bot's own, or a bag it left with. Not what appears inside a gun,
        /// a magazine or a tool (every shot spawns a new round in the magazine), nor the contents of something picked
        /// up (they go wherever it goes).
        /// </summary>
        private bool LootSlot(Item item)
        {
            if (item.ParentInventory == character.Inventory) { return true; }
            var parent = item.Container;
            return parent != null && parent.ParentInventory == character.Inventory && departure.Contains(parent) &&
                parent.AllowedSlots.Contains(InvSlotType.Bag) && !Weapons.IsWeapon(parent) && parent.GetComponent<RepairTool>() == null;
        }
    }
}
