using Barotrauma;
using Barotrauma.Items.Components;
using FarseerPhysics;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>The chance that a shot hits a crewmate.</summary>
    internal static partial class CloseCombat
    {
        /// <summary>
        /// The accepted risk holds for a second of firing, not for each round of it: 10 % a shot was as good as a hit
        /// every second with a submachine gun.
        /// </summary>
        private static float RiskPerShot(RangedWeapon gun, float accepted)
        {
            float shots = MathHelper.Clamp(1f / Math.Max(gun.Reload, 0.02f), 1f, 50f);
            return 1f - MathF.Pow(1f - MathHelper.Clamp(accepted, 0f, 0.99f), 1f / shots);
        }

        /// <summary>How far a crewmate gets before the round does: out in the water, and in a crowded room (<paramref name="crowd"/>).</summary>
        private static float Drift(Character bot, Character friend, bool crowd = false)
        {
            if ((bot.CurrentHull != null && !crowd) || friend.AnimController?.Collider == null) { return 0f; }
            // A player turns and darts about (a scooter does 6 m/s): twice the berth of a bot keeping its course.
            float scale = friend.IsBot ? 1f : 2f;
            return Math.Min(ConvertUnits.ToDisplayUnits(friend.AnimController.Collider.LinearVelocity.Length()) * DriftTime * scale, MaxDrift * scale);
        }

        /// <summary>
        /// Chance that pulling the trigger now puts a round into a crewmate for nothing, using vanilla's spread
        /// (weapon and round spread each uniform, per pellet).
        /// </summary>
        private static float Risk(Character bot, Character enemy, IEnumerable<Character> friends, Vector2 muzzle, Vector2 heading,
            RangedWeapon gun, Projectile projectile, float length, bool crowd = false)
        {
            var foes = Shapes(enemy).Select(s => (s.Limb, s.A - muzzle, s.B - muzzle, s.Radius)).ToList();
            var mates = friends.SelectMany(f => Shapes(f).Select(s => (s.Limb, s.A - muzzle, s.B - muzzle, s.Radius + LaneWidth + Drift(bot, f, crowd)))).ToList();
            // Out in the water, or in a flooded room out there, there is room to move aside: never through a crewmate.
            // Nor in a crowded room: the one shot through is the one the crowd can't dodge.
            bool through = Settings.PierceFriends && !crowd && bot.CurrentHull != null && !(bot.AnimController.InWater && WorldState.IsSite(bot.Submarine));
            int pierce = Math.Max(projectile?.MaxTargetsToHit ?? 1, 1);
            float weaponHalf = gun.GetSpread(bot) / 2f;
            float roundSpread = MathHelper.ToRadians(projectile?.Spread ?? 0f);
            int pellets = projectile != null && projectile.Hitscan ? Math.Max(projectile.HitScanCount, 1) : 1;
            int shots = Math.Max(gun.ProjectileCount, 1);
            float centre = (float)Math.Atan2(heading.Y, heading.X);
            double safe = 1.0;
            if (projectile != null && projectile.StaticSpread && pellets > 1)
            {
                for (int i = 0; i < pellets; i++)
                {
                    float offset = (i - (pellets - 1) / 2f) * roundSpread;
                    safe *= 1.0 - Wasted(centre + offset, weaponHalf, 0f, foes, mates, pierce, length, through);
                }
                safe = Math.Pow(safe, shots);
            }
            else
            {
                safe = Math.Pow(1.0 - Wasted(centre, weaponHalf, Math.Abs(roundSpread) / 2f, foes, mates, pierce, length, through), pellets * shots);
            }
            return (float)(1.0 - safe);
        }

        /// <summary>Share of rounds fired around <paramref name="centre"/> (±a uniform plus ±b uniform) that are wasted on crewmates.</summary>
        private static float Wasted(float centre, float a, float b, List<(Limb, Vector2, Vector2, float)> foes,
            List<(Limb, Vector2, Vector2, float)> mates, int pierce, float length, bool through)
        {
            float half = a + b, wide = Math.Max(a, b), narrow = Math.Min(a, b);
            if (half < 0.0005f) { return Wastes(centre, foes, mates, pierce, length, through) ? 1f : 0f; }
            float total = 0f, bad = 0f;
            for (int i = 0; i < Samples; i++)
            {
                float x = -half + 2f * half * (i + 0.5f) / Samples;
                // Sum of two uniform offsets: flat in the middle, falling to zero at the edges.
                float w = Math.Abs(x) <= wide - narrow ? 1f : (half - Math.Abs(x)) / (2f * narrow);
                total += w;
                if (Wastes(centre + x, foes, mates, pierce, length, through)) { bad += w; }
            }
            return total > 0f ? bad / total : 0f;
        }

        /// <summary>
        /// One round along <paramref name="angle"/>: wasted if it misses the enemy and hits a crewmate, stops inside
        /// crewmates (each limb is a target, <paramref name="pierce"/> targets at most), or passes through a crewmate
        /// when piercing is not accepted or it is their head.
        /// </summary>
        private static bool Wastes(float angle, List<(Limb, Vector2, Vector2, float)> foes, List<(Limb, Vector2, Vector2, float)> mates,
            int pierce, float length, bool through)
        {
            var d = new Vector2((float)Math.Cos(angle), (float)Math.Sin(angle));
            float enemyAt = float.MaxValue;
            foreach (var (_, a, b, r) in foes)
            {
                if (RayHit(a, b, r, d, length, out float at)) { enemyAt = Math.Min(enemyAt, at); }
            }
            int before = 0;
            bool headBefore = false, behind = false, headBehind = false;
            foreach (var (limb, a, b, r) in mates)
            {
                if (!RayHit(a, b, r, d, length, out float at)) { continue; }
                bool head = limb != null && limb.type == LimbType.Head;
                if (at < enemyAt)
                {
                    before++;
                    headBefore |= head;
                }
                else
                {
                    behind = true;
                    headBehind |= head;
                }
            }
            if (enemyAt == float.MaxValue) { return before > 0; }
            if (before >= pierce) { return true; }
            bool throughBehind = behind && pierce - before > 1;
            if (before == 0 && !throughBehind) { return false; }
            return !through || headBefore || (throughBehind && headBehind);
        }

        /// <summary>Whether a ray from the origin along <paramref name="d"/> enters the capsule AB within <paramref name="length"/>, and roughly where.</summary>
        private static bool RayHit(Vector2 a, Vector2 b, float r, Vector2 d, float length, out float at)
        {
            float ca = d.X * a.Y - d.Y * a.X, cb = d.X * b.Y - d.Y * b.X;
            float ta = Vector2.Dot(d, a), tb = Vector2.Dot(d, b);
            float best = float.MaxValue;
            void Try(float s)
            {
                if (s < 0f || s > 1f) { return; }
                float c = ca + (cb - ca) * s;
                if (Math.Abs(c) >= r) { return; }
                float t = ta + (tb - ta) * s, h = (float)Math.Sqrt(r * r - c * c);
                if (t + h < 0f || t - h > length) { return; }
                best = Math.Min(best, Math.Max(t - h, 0f));
            }
            Try(0f);
            Try(1f);
            if (Math.Abs(cb - ca) > 0.0001f) { Try(ca / (ca - cb)); }
            at = best;
            return best < float.MaxValue;
        }

        /// <summary>Half-angle of the projectile's own spread (pellets of a static-spread shotgun fan out evenly).</summary>
        private static float ProjectileSpread(Projectile projectile)
        {
            if (projectile == null) { return 0f; }
            float spread = Math.Abs(projectile.Spread);
            return projectile.StaticSpread && projectile.HitScanCount > 1
                ? MathHelper.ToRadians((projectile.HitScanCount - 1) / 2f) * spread
                : MathHelper.ToRadians(spread) / 2f;
        }
    }
}
