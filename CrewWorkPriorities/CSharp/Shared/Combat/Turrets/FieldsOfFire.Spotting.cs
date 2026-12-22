// 2.25.2 (the spotter): what one turret hits, asked for the player who sits at it, and where the sub would have to go for a gun
// that hits nothing now. The same fields, profiles and tests as the cover (Hits); the rock test is always made here, because a
// player is told "yours reaches it" only when it does.
using Barotrauma;
using FarseerPhysics;
using Microsoft.Xna.Framework;
using System;

namespace CrewWorkPriorities
{
    /// <summary>The fields of fire for the spotter and the pilot (2.25.2).</summary>
    internal static partial class FieldsOfFire
    {
        /// <summary>A turret is brought at least this far inside its arc (rad), so a small drift doesn't lose the target again.</summary>
        private const float Inside = 0.26f;

        /// <summary>The turret can fire now and hits this hostile at each of these points (where it is, where it will be in a moment).</summary>
        internal static bool Hits(Gunnery.Gun gun, Character enemy, Vector2 at, Vector2 soon)
        {
            var f = FieldOf(gun);
            return f != null && Hits(f, at, Strength(enemy), true, out _) && Hits(f, soon, Strength(enemy), true, out _);
        }

        /// <summary>The turret can shoot if someone sits at it: whole, with ammunition in it or aboard, and not without power for <see cref="PowerHold"/> s (a salvo empties its capacitor for a moment).</summary>
        internal static bool CanShoot(Gunnery.Gun gun) => FieldOf(gun) is not { Unusable: not null };

        /// <summary>The turret can fire now and no rock is between it and the point (an enemy turret: TurretFirst knows the round's reach and the arc).</summary>
        internal static bool Clear(Gunnery.Gun gun, Vector2 at) =>
            FieldOf(gun) is { Unusable: null } && Submarine.CheckVisibility(ConvertUnits.ToSimUnits(gun.Item.WorldPosition), ConvertUnits.ToSimUnits(at), ignoreLevel: false, ignoreSubs: true, ignoreSensors: true) == null;

        /// <summary>A turret other than <paramref name="except"/> that hits the hostile there: one with someone at it first; null: none.</summary>
        internal static Gunnery.Gun Other(Gunnery.Gun except, Character enemy, Vector2 at, out Character gunner)
        {
            gunner = null;
            Refresh(Timing.TotalTime);
            Field best = null;
            foreach (var f in fields)
            {
                if (f.Gun == except || f.Gun.Item.Removed || !Hits(f, at, Strength(enemy), true, out _)) { continue; }
                if (best == null || (best.Seated == null && f.Seated != null)) { best = f; }
            }
            gunner = best?.Seated;
            return best?.Gun;
        }

        /// <summary>
        /// No turret hits the hostile: the one that needs the shortest move of the sub to do it, and that move (px, world).
        /// Null: none could be brought to bear.
        /// </summary>
        internal static Gunnery.Gun Nearest(Character enemy, Vector2 at, out Vector2 move)
        {
            move = Vector2.Zero;
            Refresh(Timing.TotalTime);
            Field best = null;
            foreach (var f in fields)
            {
                if (f.Gun.Item.Removed || f.Unusable != null || !Suits(f.Profile, Strength(enemy), Settings.Large)) { continue; }
                var m = MoveToBear(f.Profile, f.Gun.Item.WorldPosition, f.Min, f.Max, f.Gun.Turret.AIRange, at, Settings.Reach);
                if (best == null || m.LengthSquared() < move.LengthSquared()) { (best, move) = (f, m); }
            }
            return best?.Gun;
        }

        /// <summary>
        /// How far a gun has to move (with its sub, which doesn't turn) until the target lies well inside its arc and its reach
        /// (pure): the target goes to the nearest direction inside the arc, at the distance it has now if that is within reach.
        /// </summary>
        internal static Vector2 MoveToBear(GunProfile profile, Vector2 gun, float min, float max, float aiRange, Vector2 target, float reachFactor)
        {
            var offset = target - gun;
            float reach = Reach(profile, aiRange, reachFactor);
            float distance = Math.Clamp(offset.Length(), Math.Min(profile.MinRange * 1.2f, reach * 0.9f), reach * 0.9f);
            float angle = AngleTo(gun, target);
            if (profile.DownOnly) { angle = Down; }
            else if (IsFixed(min, max)) { angle = min; }
            else
            {
                float mid = (min + max) / 2f, half = Math.Max(0f, (max - min) / 2f - Inside);
                while (mid - angle < -MathF.PI) { angle -= TwoPi; }
                while (mid - angle > MathF.PI) { angle += TwoPi; }
                angle = Math.Clamp(angle, mid - half, mid + half);
            }
            return offset - distance * new Vector2(MathF.Cos(angle), -MathF.Sin(angle));
        }

        /// <summary>The turret's field as of this second (null: not one of ours).</summary>
        private static Field FieldOf(Gunnery.Gun gun)
        {
            Refresh(Timing.TotalTime);
            foreach (var f in fields) { if (f.Gun == gun && !gun.Item.Removed) { return f; } }
            return null;
        }
    }
}
