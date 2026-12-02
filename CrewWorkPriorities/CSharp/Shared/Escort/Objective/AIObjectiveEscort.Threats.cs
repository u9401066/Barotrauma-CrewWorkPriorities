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
    }
}
