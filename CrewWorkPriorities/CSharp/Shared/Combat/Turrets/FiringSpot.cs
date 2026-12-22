// 2.25.2 (package F): where to take the sub so that our guns reach the enemy vessel and few of its guns reach us: vanilla's own
// rating for its enemy submarines (ShipCommandManager.FindFiringPositions: 20 places around the target, our turrets' coverage
// of its rooms with clear lines against its turrets' danger there), called for our sub. The manager is made for this one call
// and dropped: it is never initialised or updated, so it gives no order and steers nothing. Advice for whoever is at the helm.
// Ref R270: ShipCommandManager.cs (FindFiringPositions, FiringPosition.Priority) @ v1.15.40.0 (API use).
using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>Vanilla's firing position rating asked for our own submarine.</summary>
    internal static class FiringSpot
    {
        /// <summary>The rating casts many rays (vanilla does it once a minute per enemy submarine): not asked more often.</summary>
        private const double AskAgain = 60.0;

        private static double askedAt = double.NegativeInfinity;
        private static Submarine askedFor;
        private static Vector2? answer;

        /// <summary>Round start.</summary>
        internal static void Reset()
        {
            askedAt = double.NegativeInfinity;
            askedFor = null;
            answer = null;
        }

        /// <summary>The best place around <paramref name="enemy"/> for our guns (world position; null: none of them would reach it, or it can't be told).</summary>
        internal static Vector2? Best(Submarine enemy, IReadOnlyList<Gunnery.Gun> guns, double now)
        {
            if (enemy == null || guns.Count == 0) { return null; }
            // R20 hold: the answer's age (a full rating at most once a minute)
            if (askedFor == enemy && now - askedAt < AskAgain) { return answer; }
            (askedAt, askedFor, answer) = (now, enemy, null);
            try
            {
                var ours = guns.Where(g => !g.Item.Removed && g.Item.Condition > 0f && g.Turret != null).Select(g => g.Turret).ToList();
                // Vanilla asks a commander for its team and its sub: any bot of ours aboard will do.
                var commander = Character.CharacterList.OfType<AICharacter>().FirstOrDefault(c => Config.IsManagedBot(c) && c.Submarine == Submarine.MainSub);
                if (commander == null || ours.Count == 0) { return null; }
                var rating = new ShipCommandManager(commander);
                rating.targetSubmarines.Add(enemy);
                rating.FindFiringPositions(ours, false);
                var spots = rating.potentialFiringPositions.Where(p => p.MyTurretCoverage > 0f).ToList();
                if (spots.Count > 0) { answer = spots.OrderByDescending(p => p.Priority).ThenBy(p => Vector2.DistanceSquared(p.Position, commander.Submarine.WorldPosition)).First().Position; }
            }
            catch (Exception e) { ModLog.Error("FiringSpot", e); }
            return answer;
        }
    }
}
