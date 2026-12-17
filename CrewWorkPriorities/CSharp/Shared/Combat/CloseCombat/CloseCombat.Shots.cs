using Barotrauma;
using Microsoft.Xna.Framework;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The rounds that left a managed bot's gun (2.21.3 IA1; kept from CloseCombat.Holds.cs when 2.22.2 M1 removed the held-shot
    /// record): who fired at whom, when and from where, and a crewmate wrapped up with the target at that moment. The outcome
    /// monitor M-A1 ("纏鬥中擊發") and the stand-aside monitor M-A5n read it; nothing decides on it.
    /// </summary>
    internal static partial class CloseCombat
    {
        /// <summary>Shots kept for the outcome monitors (seconds).</summary>
        private const double ShotMemory = 5.0;

        /// <summary>Recent shots: who, at whom, when, from where, and the crewmate wrapped up with the target then.</summary>
        private static readonly List<(Character Shooter, Character Enemy, double At, Vector2 From, Character Tangled)> shots = new List<(Character, Character, double, Vector2, Character)>();

        /// <summary>Forgets the shots (round start).</summary>
        private static void ResetShots() => shots.Clear();

        /// <summary>
        /// A round left for <paramref name="enemy"/> (RangedUsePrefix, once per round: the checked frame or the held key): the
        /// shot is kept for the monitors, and a crewmate wrapped up with the target at that moment is IA1's counter "纏鬥中擊發"
        /// (never expected: Lanes' TooClose holds that shot). <paramref name="harmless"/>: friendlyfire="false" rounds (they fly
        /// through crewmates; not counted).
        /// </summary>
        private static void Fired(Character shooter, Character enemy, double now, bool harmless)
        {
            // Live, not a cache: a crewmate stepping in between two cache reads isn't a leak of the enforcer.
            var tangled = CombatRoles.Inside(enemy) ? Character.CharacterList.FirstOrDefault(c => c != shooter && c != enemy && !c.Removed && !c.IsDead &&
                !c.IsIncapacitated && c.IsHuman && Sides.IsCrew(c) && Vector2.DistanceSquared(c.WorldPosition, enemy.WorldPosition) < CombatRoles.TangledWith * CombatRoles.TangledWith) : null;
            if (tangled != null && !harmless)
            {
                Count("纏鬥中擊發");
                Audit.Count(Coord, "纏鬥中擊發");
            }
            // Old ones go first, so a full list never drops the newest.
            if (shots.Count > 0 && (now - shots[0].At > ShotMemory || shots.Count >= 512)) { shots.RemoveAll(s => now - s.At > ShotMemory); }
            if (shots.Count >= 512) { shots.RemoveRange(0, 128); }
            // A harmless round keeps no tangled crewmate: M-A1 reads this field (no false 誤傷 lines for them).
            if (shots.Count < 512) { shots.Add((shooter, enemy, now, shooter.WorldPosition, harmless ? null : tangled)); }
        }

        /// <summary>Shots let go since <paramref name="since"/> (the outcome monitors).</summary>
        internal static IEnumerable<(Character Shooter, Character Enemy, double At, Vector2 From, Character Tangled)> ShotsSince(double since) =>
            shots.Where(s => s.At > since);
    }
}
