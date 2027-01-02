using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>Enemies near the one escorted or a crewmate, and what it has to fight them.</summary>
    internal sealed partial class AIObjectiveEscort
    {
        /// <summary>
        /// Hostiles near the charge (or chasing the team): guards engage the most pressing one within the leash; big
        /// monsters only when they attack. Everyone calls out what's coming.
        /// </summary>
        private void WatchThreats(double now, List<AIObjectiveEscort> team)
        {
            if (StandingDown) { return; }
            var charge = Charge;
            if (character.AIController is not HumanAIController ai) { return; }
            WarnParalysis(charge, team, now);
            WarnFading(charge, team, now);
            Character threat = null;
            float best = float.MaxValue;
            Character big = null;
            float bigGap = 0f;
            Character dark = null;
            float darkGap = float.MaxValue;
            bool threatAttacks = false;
            bool site = character.CurrentHull != null && (WorldState.IsSite(character.Submarine) || InMissionStation(character));
            var mates = site ? Escort.MatesOf(charge) : null;
            foreach (var c in Character.CharacterList)
            {
                if (!c.Enabled || !HomeScope.HostileHere(c)) { continue; }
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
            // Out in the water: the gunners stand to for what comes at the team (the turrets that reach it get manned).
            if (character.CurrentHull == null && threatAttacks) { FieldsOfFire.RequestCover(threat, character, $"陪同 {charge.Name} 在船外遇敵"); }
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
            if (character.CurrentHull == null && !InSortie(charge)) { return; }
            // Stick with the current fight (switching resets aiming and reloading) unless the new one is going for the charge.
            var current = ai.ObjectiveManager.Objectives.OfType<AIObjectiveCombat>().FirstOrDefault(o => !o.Abandon &&
                o.Mode != AIObjectiveCombat.CombatMode.Retreat && o.Enemy != null && !o.Enemy.Removed && !o.Enemy.IsDead && !o.Enemy.IsIncapacitated);
            if (current != null && WithinLeash(current.Enemy) && !(GoingFor(threat, charge) && !GoingFor(current.Enemy, charge))) { return; }
            if (!HasWeapon())
            {
                if (Note("noweapon", now)) { Escort.Log(character, $"{threat.DisplayName} 靠近 {charge.Name}，但身上沒有能用的武器", Color.Orange); }
                return;
            }
            // Badly hurt or half paralysed: no new fight (it went on attacking at paralysis 86 and 8% vitality).
            if (Hampered(character))
            {
                if (Note("hampered", now)) { Escort.Log(character, $"{threat.DisplayName} 靠近，但自己{(Triage.Paralysis(character) >= HamperedParalysis ? $"麻痹 {Triage.Paralysis(character):0}" : "重傷")} → 不迎擊", Color.Orange); }
                return;
            }
            var enemy = threat;
            ai.AddCombatObjective(AIObjectiveCombat.CombatMode.Offensive, enemy, 0f,
                abortCondition: _ => !IsOut || !Stands || StandingDown || Evacuating || enemy.Removed || enemy.IsDead || Charge == null || Charge.Removed || !WithinLeash(enemy) ||
                    (character.CurrentHull == null && !InSortie(Charge)) || Hampered(character));
            if (!calledOut.TryGetValue(enemy, out double last) || now - last > 30.0)
            {
                calledOut[enemy] = now;
                CallTarget(charge, enemy, team, threatAttacks);
            }
        }

        private const float HamperedParalysis = 50f;
        private const float ParalysisWarning = 20f;
        private static readonly Identifier ParalysisType = "paralysis".ToIdentifier();

        private static bool Hampered(Character c) => Casualty.IsWounded(c) || Triage.Paralysis(c) >= HamperedParalysis;

        /// <summary>
        /// Paralysis grows by itself once it's there and only an antidote turns it back: out in the water whoever has
        /// it calls the team home (once in a while), with the seconds left before they can't move, unless the antidote
        /// is with the team (vanilla first aid uses it). The team was 300 m out when it started; nobody said a word.
        /// </summary>
        private void WarnParalysis(Character charge, List<AIObjectiveEscort> team, double now)
        {
            if (character.CurrentHull != null || charge == null || !InSortie(charge)) { return; }
            var group = team.Select(e => e.character).Append(charge).Where(c => c != null && !c.IsDead).Distinct().ToList();
            var worst = group.OrderByDescending(Triage.Paralysis).FirstOrDefault();
            float level = Triage.Paralysis(worst);
            if (worst == null || level < ParalysisWarning) { return; }
            bool antidote = group.Any(c => c.Inventory?.FindItem(i => i.Prefab.GetTreatmentSuitability(ParalysisType) > 0f, recursive: true) != null);
            if (antidote || !Note("paralysis", now, 45.0)) { return; }
            double left = Triage.Of(worst).Unconscious;
            string when = double.IsInfinity(left) ? "" : $"約 {left:0} 秒後就動不了，";
            float home = Submarine.MainSub == null ? 0f : Vector2.Distance(worst.WorldPosition, Submarine.MainSub.WorldPosition) / 100f;
            Escort.Log(character, $"{worst.Name} 麻痹 {level:0}（{(double.IsInfinity(left) ? "還在加重" : $"{left:0} 秒後動不了")}），離船約 {home:0} 公尺，隊上沒有解藥 → 叫大家回船", Color.Orange);
            Speech.Say(character, Talk.Alert, Topic.Escort, $"{worst.DisplayName}中了麻痹毒，{when}隊上沒有解藥，船在 {home:0} 公尺外，現在回船！",
                $"cwpescortparalysis{charge.ID}", null, Speech.LifeWarning, 45f, crew: true);
        }

        /// <summary>Someone will pass out within this many seconds: said now, while they can still swim.</summary>
        private const double FadingWarn = 90.0;

        /// <summary>Worth calling the team home for (pure): a sign that is acute, or passing out soon. Checked by cwp:selftest.</summary>
        internal static bool FadingRule(bool acute, double secondsLeft, double warn) => acute || secondsLeft < warn;

        /// <summary>
        /// One of the party is going down (poison, no air, bleeding) and nobody out here carries what helps: one escort says
        /// who, what and how long, and that it is time to go home. In play a guard poisoned by a bite swam on for 50 s and
        /// collapsed 80 m from the sub; the medic's report had named the poison, nobody said "back to the sub".
        /// </summary>
        private void WarnFading(Character charge, List<AIObjectiveEscort> team, double now)
        {
            if (character.CurrentHull != null || charge == null || !InSortie(charge)) { return; }
            if (team.Any(e => e.character.ID < character.ID)) { return; }
            foreach (var c in team.Select(e => e.character).Append(charge).Distinct())
            {
                if (c == null || c.IsDead || c.IsIncapacitated) { continue; }
                double left = Triage.Of(c).Unconscious;
                if (!FadingRule(Triage.VitalsOf(c).Acute, left, FadingWarn) || team.Any(e => e.CanTreat(c))) { continue; }
                if (!Note($"fading{c.ID}", now, 30.0)) { continue; }
                string what = Triage.SignsText(c) ?? Triage.Describe(c) ?? "傷勢惡化";
                string when = double.IsInfinity(left) ? "" : $"，約 {left:0} 秒後昏迷";
                float home = Submarine.MainSub == null ? 0f : Vector2.Distance(c.WorldPosition, Submarine.MainSub.WorldPosition) / 100f;
                Escort.Log(character, $"{c.Name} 撐不住了（{what}{when}），隊上沒有能治的，離船約 {home:0} 公尺 → 叫大家回船", Color.Orange);
                Speech.Say(character, Talk.Alert, Topic.Escort, $"{c.DisplayName} 撐不住了（{what}{when}），這裡沒有能治的，船在 {home:0} 公尺外：現在回船！倒下的話我拖他。",
                    $"cwpescortfading{c.ID}", null, Speech.LifeWarning, 30f, crew: true);
            }
        }

        private static bool GoingFor(Character enemy, Character target) =>
            EnemyAIController.IsTargetBeingChasedBy(target, enemy) || EnemyAIController.IsLatchedTo(enemy, target);

        private static bool IsFighting(HumanAIController ai, Character enemy) =>
            ai.ObjectiveManager.Objectives.Any(o => o is AIObjectiveCombat combat && combat.Enemy == enemy && !combat.Abandon);

        /// <summary>Follow starts when the leader leaves, even if the escort is still at the suit locker.</summary>
        internal bool OutsideWithTeam => !Abandon && InField && Sides.IsCrew(character) && InSortie(character);

        // Do not divert the return trip into another pursuit. Vanilla self defence remains available.
        private bool StandingDown => !Escort.Settings.Enabled || TeamRecalled || Supplies.IsLeaving(character) || job == Job.Home;

        /// <summary>A returning escort and the hands carrying a casualty cannot be the party's cover.</summary>
        internal bool AvailableGuard => Role == EscortRole.Guard && OutsideWithTeam && Stands && !StandingDown &&
            job is not (Job.Home or Job.GiveAir or Job.Treat or Job.Drag or Job.Avoid or Job.Kit or Job.Suit) &&
            !character.IsIncapacitated && !Hampered(character) && HasRounds;

        /// <summary>Across a docking seam, distance alone does not mean the guard reached the leader.</summary>
        internal bool CanCover => JoinedLeader && AvailableGuard;

        private static bool CarriedGun(Item item) =>
            Weapons.Works(item) && Weapons.Get(item) is { IsWeapon: true, Ranged: true };

        internal bool HasGun => character.Inventory?.FindItem(CarriedGun, recursive: true) != null;

        /// <summary>A weapon with no known feeding rule proves neither ammunition nor a shortage.</summary>
        internal bool UnknownAmmo => character.Inventory?.FindItem(i => CarriedGun(i) && Weapons.Get(i).Ammo.Length == 0, recursive: true) != null;

        internal bool HasRounds => Armory.FieldGun(character) != null;

        private bool HasWeapon() =>
            character.Inventory?.FindItem(i => Weapons.IsWeapon(i) && Weapons.Works(i) && (Armory.IsLoaded(i, character, Weapons.Get(i)) || Armory.SpareAmmo(character, Weapons.Get(i)) > 0f), recursive: true) != null;
    }
}
