// 2.22.8 review (combat-1, 8C-9): the kill line's "by this hit". Vanilla kills inside Character.DamageLimb (CharacterHealth.
// ApplyDamage → KillIfOutOfVitality → Character.Kill → OnDeath; Ref R120), before InjuryLog's DamageLimb postfix logs the hit,
// so Kills.Record asks whether the death falls inside the killer's own ApplyAttack on the victim. Recheck 3 (r3c-1): or inside
// a DamageLimb of the killer's with no attack around it (vanilla's Explosion calls it directly: a grenade, an explosive round).
using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;

namespace CrewWorkPriorities
{
    /// <summary>2.22.8 review: the attack being applied, as the kill line reads it.</summary>
    internal static partial class InjuryLog
    {
        /// <summary>Recheck 3 (r3c-1): the victim of a DamageLimb running outside an attack (a blast), null when none.</summary>
        private static ref Character directVictim => ref Mine.directVictim;
        /// <summary>The attacker of that DamageLimb.</summary>
        private static ref Character directAttacker => ref Mine.directAttacker;
        /// <summary>When it began (a stale pair from an original that threw doesn't count later).</summary>
        private static ref double directAt => ref Mine.directAt;

        /// <summary>
        /// Recheck 3 (r3c-1): a DamageLimb with an attacker and no attack around it (vanilla's Explosion damages each limb
        /// directly) is the hit being applied now; <see cref="DamagePostfix"/> clears it (<paramref name="__state"/>: set here). One
        /// already set this frame is the outer call; one left from an earlier frame (an original that threw) is replaced.
        /// </summary>
        public static void DamagePrefix(Character __instance, Character attacker, out bool __state)
        {
            __state = false;
            if (current != null || attacker == null || (directVictim != null && directAt == GameClock.Now)) { return; }
            directVictim = __instance;
            directAttacker = attacker;
            directAt = GameClock.Now;
            __state = true;
        }

        /// <summary>
        /// 2.22.8 review (combat-1): <paramref name="victim"/> dies inside <paramref name="killer"/>'s attack on it now (vanilla
        /// kills inside DamageLimb, before the DamageLimb postfix records the hit): the death is by this hit, from
        /// <paramref name="metres"/> (from the launcher for a projectile, as <see cref="CrewHit"/> measures). Recheck 3 (r3c-1):
        /// also inside the killer's own DamageLimb on it with no attack around it (a blast), from the killer.
        /// </summary>
        internal static bool HitNow(Character victim, Character killer, out float metres)
        {
            metres = 0f;
            if (victim == null || killer == null) { return false; }
            if (current == null)
            {
                if (directVictim != victim || directAttacker != killer || directAt != GameClock.Now) { return false; }
                metres = Vector2.Distance(killer.WorldPosition, victim.WorldPosition) * Physics.DisplayToRealWorldRatio;
                return true;
            }
            if (currentVictim != victim || currentAttacker != killer) { return false; }
            var launcher = current.SourceItem?.GetComponent<Projectile>()?.Launcher;
            metres = Vector2.Distance(launcher?.WorldPosition ?? killer.WorldPosition, victim.WorldPosition) * Physics.DisplayToRealWorldRatio;
            return true;
        }
    }
}
