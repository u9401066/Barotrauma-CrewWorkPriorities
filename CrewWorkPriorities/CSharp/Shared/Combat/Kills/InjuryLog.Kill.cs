// 2.22.8 review (combat-1, 8C-9): the kill line's "by this hit". Vanilla kills inside Character.DamageLimb (CharacterHealth.
// ApplyDamage → KillIfOutOfVitality → Character.Kill → OnDeath; Ref R120), before InjuryLog's DamageLimb postfix logs the hit,
// so Kills.Record asks whether the death falls inside the killer's own ApplyAttack on the victim.
using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;

namespace CrewWorkPriorities
{
    /// <summary>2.22.8 review: the attack being applied, as the kill line reads it.</summary>
    internal static partial class InjuryLog
    {
        /// <summary>
        /// 2.22.8 review (combat-1): <paramref name="victim"/> dies inside <paramref name="killer"/>'s attack on it now (vanilla
        /// kills inside DamageLimb, before the DamageLimb postfix records the hit): the death is by this hit, from
        /// <paramref name="metres"/> (from the launcher for a projectile, as <see cref="CrewHit"/> measures).
        /// </summary>
        internal static bool HitNow(Character victim, Character killer, out float metres)
        {
            metres = 0f;
            if (current == null || victim == null || killer == null || currentVictim != victim || currentAttacker != killer) { return false; }
            var launcher = current.SourceItem?.GetComponent<Projectile>()?.Launcher;
            metres = Vector2.Distance(launcher?.WorldPosition ?? killer.WorldPosition, victim.WorldPosition) * Physics.DisplayToRealWorldRatio;
            return true;
        }
    }
}
