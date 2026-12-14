using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// SELF_DEFENCE's reasons (2.21.3; moved out of CloseCombat.StandAside.cs by review fix 2, which writes the modes): when a
    /// stood-aside bot fights back, when a pursued or shooting-back one may swing after all, whether its retreat has
    /// somewhere to go, whether the enemy is after it, and whether it can shoot back on its own.
    /// </summary>
    internal static partial class CloseCombat
    {
        /// <summary>SELF_DEFENCE: pursuit time once the enemy has hit the bot during the latch (s; review fix 2).</summary>
        private const double ChasedHit = 1.0;

        /// <summary>
        /// Why a stood-aside bot has to fight back now (null: it doesn't). 2.21.3 review (12-10 again: the first blow after
        /// turning away sent the assistant back in with a knife): hit while aside counts only hand to hand (or with the enemy
        /// within 160 px) and with no way out (no retreat room 2 s into the latch, or one it can't reach); a shot from afar
        /// sends the retreat round to another room instead. Pursued means the enemy is after this bot (its target), 4 s within
        /// 160 px (review fix 2: 1 s once it has hit the bot during the latch). Review fix 2 (12-10 again: the assistant, a
        /// loaded sidearm on him, was knifed in the back for 5 s while the guard was held by him and nobody fired): hit up close
        /// or pursued within 160 px while carrying a loaded gun, it shoots back at once (<see cref="ShootBack"/>, NO_MELEE stays).
        /// </summary>
        private static string SelfDefenceWhy(Character n, Character e, Latch l, float d, double now)
        {
            if (EnemyAIController.IsLatchedTo(e, n)) { return "被抓住"; }
            if (ShootsBack(n, e, l.LastHitByEnemy, l.LastHitMelee, now)) { return ShootBack; }
            if (now - l.LastHitByEnemy <= 2.0)
            {
                bool close = l.LastHitMelee || d < ChasedNear;
                if (close && now - l.Since >= 2.0 && !CanRetreat(n, e)) { return "退開中被打"; }
                if (!close && l.RerouteFor < l.LastHitByEnemy) { Reroute(n, e, l); }
            }
            if (d < ChasedNear && Pursues(e, n))
            {
                if (l.NearSince == double.NegativeInfinity) { l.NearSince = now; }
                if (now - l.NearSince > (l.LastHitByEnemy >= l.Since ? ChasedHit : ChasedFor)) { return Chased; }
            }
            else { l.NearSince = double.NegativeInfinity; }
            bool cornered = d <= CorneredNear && CombatRoles.CurrentCombats(n).Any(o => o.Enemy == e && o.Mode == AIObjectiveCombat.CombatMode.Retreat && o.retreatTarget == null);
            if (!cornered)
            {
                l.CorneredSince = double.NegativeInfinity;
                return null;
            }
            if (l.CorneredSince == double.NegativeInfinity) { l.CorneredSince = now; }
            return now - l.CorneredSince >= 2.0 ? "無處可退" : null;
        }

        /// <summary>A retreat of the bot from <paramref name="e"/> has a room to go to that it can reach (and isn't in it already).</summary>
        private static bool CanRetreat(Character n, Character e) =>
            CombatRoles.CurrentCombats(n).Any(o => o.Enemy == e && o.Mode == AIObjectiveCombat.CombatMode.Retreat && o.retreatTarget != null &&
                o.retreatTarget != n.CurrentHull && (o.retreatObjective == null || o.retreatObjective.CanBeCompleted));

        /// <summary>Shot from afar while aside: its retreats pick a room again now (vanilla avoids the rooms it sees), counted "退開中被遠距離打到".</summary>
        private static void Reroute(Character n, Character e, Latch l)
        {
            l.RerouteFor = l.LastHitByEnemy;
            Audit.Count(Coord, "退開中被遠距離打到：換房間");
            foreach (var o in CombatRoles.CurrentCombats(n).Where(o => o.Enemy == e && o.Mode == AIObjectiveCombat.CombatMode.Retreat).ToList())
            {
                o.retreatTarget = null;
                o.findHullTimer = 0f;
            }
        }

        /// <summary>The enemy is after this bot: its combat (a human's) or its AI target (a creature's) is the bot; a player-controlled one by distance alone.</summary>
        private static bool Pursues(Character e, Character n)
        {
            switch (e.AIController)
            {
                case HumanAIController h:
                    return h.ObjectiveManager.GetActiveObjectives<AIObjectiveCombat>().Any(o => o.Enemy == n) || h.SelectedAiTarget?.Entity == n;
                case EnemyAIController a:
                    return a.SelectedAiTarget?.Entity == n;
                default:
                    return e.IsPlayer;
            }
        }

        /// <summary>
        /// The bot can shoot back on its own (2.21.3 review: no proximity latch then; NO_MELEE still holds): beyond
        /// <see cref="CombatRoles.TangledWith"/>, a gun (combat priority above 0) with rounds on it, and its combat on the enemy hasn't picked a
        /// melee weapon. Vanilla's own Defensive / BackOff then backs away firing.
        /// </summary>
        private static bool GunReady(Character n, Character e)
        {
            if (Vector2.DistanceSquared(n.WorldPosition, e.WorldPosition) <= CombatRoles.TangledWith * CombatRoles.TangledWith) { return false; }
            if (CombatRoles.CurrentCombats(n).Any(o => o.Enemy == e && o.WeaponComponent is Barotrauma.Items.Components.MeleeWeapon)) { return false; }
            // Review fix 2: a gun vanilla fights with (a loaded syringe gun is none).
            return CombatRoles.CarriesLoadedGun(n);
        }

        /// <summary>
        /// Shoots back at once (review fix 2): it carries a loaded gun (<see cref="CombatRoles.CarriesLoadedGun"/>) and the
        /// enemy hit it up close in the last 2 s (<paramref name="hitAt"/>: hand to hand, or within 160 px) or is after it
        /// within 160 px. No proximity latch then either: vanilla's Defensive fires point blank (the guard is held by it anyway).
        /// </summary>
        private static bool ShootsBack(Character n, Character e, double hitAt, bool melee, double now)
        {
            bool near = Vector2.DistanceSquared(n.WorldPosition, e.WorldPosition) < ChasedNear * ChasedNear;
            bool hitClose = now - hitAt <= 2.0 && (melee || near);
            return (hitClose || (near && Pursues(e, n))) && CombatRoles.CarriesLoadedGun(n);
        }

        /// <summary><see cref="ShootsBack(Character, Character, double, bool, double)"/> with the injury log's last hit (no latch yet).</summary>
        private static bool ShootsBack(Character n, Character e, double now) => ShootsBack(n, e, InjuryLog.LastHitFrom(n, e, out bool melee), melee, now);

        /// <summary>
        /// A pursued or shooting-back self-defence may swing now (review fix 2; null: not yet): knifed in the last 2 s with no
        /// loaded gun and no retreat it can reach ("退開中被打"), or cornered (no retreat room, the enemy within 100 px) for 2 s.
        /// </summary>
        private static string UpgradeWhy(Character n, Character e, Latch l, float d, double now)
        {
            if (now - l.LastHitByEnemy <= 2.0 && l.LastHitMelee && !CombatRoles.CarriesLoadedGun(n) && !CanRetreat(n, e)) { return "退開中被打"; }
            bool cornered = d <= CorneredNear && CombatRoles.CurrentCombats(n).Any(o => o.Enemy == e && o.Mode == AIObjectiveCombat.CombatMode.Retreat && o.retreatTarget == null);
            if (!cornered)
            {
                l.CorneredSince = double.NegativeInfinity;
                return null;
            }
            if (l.CorneredSince == double.NegativeInfinity) { l.CorneredSince = now; }
            return now - l.CorneredSince >= 2.0 ? "無處可退" : null;
        }

        /// <summary>The enemy is on the bot: after it within <see cref="CombatRoles.TangledWith"/> (a call-back can't clear that lane, review fix 2).</summary>
        private static bool OnItsBack(Character e, Character n) =>
            Vector2.DistanceSquared(n.WorldPosition, e.WorldPosition) < CombatRoles.TangledWith * CombatRoles.TangledWith && Pursues(e, n);
    }
}
