// 2.25.2 (package F): where to take the sub so that our guns reach the enemy vessel and few of its guns reach us: vanilla's own
// rating for its enemy submarines (ShipCommandManager.FindFiringPositions: 20 places around the target, a turret's coverage of
// its rooms with clear lines against its turrets' danger there), asked for our sub. It casts a ray per place, turret and room, so
// it is asked for one turret of ours per update of the gunnery and the coverage added up per place (vanilla names a place by the
// target and its angle); the answer is there after as many updates as we have turrets, and kept per enemy. The manager is made
// for one call and dropped: never initialised or updated, so it gives no order and steers nothing. Advice for the helm.
// Ref R270: ShipCommandManager.cs (FindFiringPositions, FiringPosition) @ v1.15.40.0 (API use).
using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>Vanilla's firing position rating asked for our own submarine, a turret at a time.</summary>
    internal static class FiringSpot
    {
        /// <summary>An answer is kept this long (s); vanilla rates its own once a minute.</summary>
        private const double KeptFor = 60.0;

        /// <summary>One enemy's rating: the turrets still to ask, what was added up so far, and the answer.</summary>
        private sealed class Rating
        {
            public double At;
            public readonly Queue<Turret> Left = new Queue<Turret>();
            public readonly Dictionary<Identifier, (Vector2 Place, float Coverage, float Danger, int Turrets)> Places = new Dictionary<Identifier, (Vector2, float, float, int)>();
            public bool Ready;
            public Vector2? Best;
        }

        private static readonly Dictionary<int, Rating> ratings = new Dictionary<int, Rating>();

        /// <summary>Round start.</summary>
        internal static void Reset() => ratings.Clear();

        /// <summary>
        /// Goes on with the rating of <paramref name="enemy"/> by one turret. True once it is there: <paramref name="best"/> is the place
        /// (world position; null: none of our guns would reach it from anywhere around it, or it can't be told).
        /// </summary>
        internal static bool Ask(Submarine enemy, IReadOnlyList<Gunnery.Gun> guns, double now, out Vector2? best)
        {
            best = null;
            if (!ratings.TryGetValue(enemy.ID, out var r) || (r.Ready && now - r.At >= KeptFor))
            {
                if (ratings.Count > 8) { ratings.Clear(); }
                ratings[enemy.ID] = r = new Rating { At = now };
                foreach (var g in guns) { if (!g.Item.Removed && g.Turret != null && FieldsOfFire.CanShoot(g)) { r.Left.Enqueue(g.Turret); } }
            }
            if (!r.Ready)
            {
                try { Next(r, enemy); }
                catch (Exception e)
                {
                    ModLog.Error("FiringSpot", e);
                    r.Left.Clear();
                    r.Places.Clear();
                }
                if (r.Left.Count > 0) { return false; }
                (r.Ready, r.At, r.Best) = (true, now, Pick(r));
                r.Places.Clear();
            }
            best = r.Best;
            return true;
        }

        /// <summary>One turret's coverage of the places added.</summary>
        private static void Next(Rating r, Submarine enemy)
        {
            if (r.Left.Count == 0) { return; }
            var turret = r.Left.Dequeue();
            // Vanilla asks a commander for its team and its sub: any bot of ours aboard will do.
            var commander = Character.CharacterList.OfType<AICharacter>().FirstOrDefault(c => Config.IsManagedBot(c) && c.Submarine == Submarine.MainSub);
            if (commander == null || turret.Item.Removed) { return; }
            var manager = new ShipCommandManager(commander);
            manager.targetSubmarines.Add(enemy);
            manager.FindFiringPositions(new[] { turret }, false);
            foreach (var p in manager.potentialFiringPositions)
            {
                if (p.MyTurretCoverage <= 0f) { continue; }
                r.Places.TryGetValue(p.Identifier, out var was);
                // The distance is each turret's own range: the place is their mean.
                r.Places[p.Identifier] = ((was.Place * was.Turrets + p.Position) / (was.Turrets + 1), was.Coverage + p.MyTurretCoverage, Math.Max(was.Danger, p.EnemyTurretDanger), was.Turrets + 1);
            }
        }

        /// <summary>The place with the most of our coverage for its danger; equal: the nearest.</summary>
        private static Vector2? Pick(Rating r)
        {
            if (r.Places.Count == 0 || Submarine.MainSub is not Submarine main) { return null; }
            return r.Places.Values.OrderByDescending(p => p.Danger > 0f ? p.Coverage / p.Danger : float.PositiveInfinity)
                .ThenBy(p => Vector2.DistanceSquared(p.Place, main.WorldPosition)).First().Place;
        }
    }
}
