using Barotrauma;
using Barotrauma.Items.Components;
using FarseerPhysics;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>The geometry of bodies, cones and blasts.</summary>
    internal static partial class CloseCombat
    {
        /// <summary>Whether any limb, by its real shape, enters the cone; <paramref name="lower"/> if a waist, leg or foot does.</summary>
        private static bool InCone(Character c, Vector2 from, Vector2 dir, float halfAngle, float length, out bool lower, float drift = 0f)
        {
            lower = false;
            bool hit = false;
            float a = MathHelper.Clamp(halfAngle, 0f, 1.2f);
            float tan = (float)Math.Tan(a), sec = 1f / (float)Math.Cos(a);
            foreach (var (limb, p, q, r) in Shapes(c))
            {
                if (!Touches(p - from, q - from, dir, tan, LaneWidth + drift + r * sec, length + r, -r)) { continue; }
                hit = true;
                if (limb == null || IsLower(limb.type))
                {
                    lower = true;
                    return true;
                }
            }
            return hit;
        }

        /// <summary>
        /// Whether segment AB (relative to the muzzle) comes within <paramref name="width"/> + t·tan of the axis for some
        /// t in [min, max]. The clearance is piecewise linear along AB, so checking the ends and where AB crosses the
        /// axis or the muzzle plane is exact.
        /// </summary>
        internal static bool Touches(Vector2 a, Vector2 b, Vector2 u, float tan, float width, float max, float min)
        {
            float ta = Vector2.Dot(a, u), tb = Vector2.Dot(b, u);
            float ca = a.X * u.Y - a.Y * u.X, cb = b.X * u.Y - b.Y * u.X;
            float s0 = 0f, s1 = 1f;
            if (Math.Abs(tb - ta) < 0.001f)
            {
                if (ta < min || ta > max) { return false; }
            }
            else
            {
                float sMin = (min - ta) / (tb - ta), sMax = (max - ta) / (tb - ta);
                s0 = Math.Max(s0, Math.Min(sMin, sMax));
                s1 = Math.Min(s1, Math.Max(sMin, sMax));
                if (s0 > s1) { return false; }
            }
            bool Inside(float s)
            {
                if (s < s0 || s > s1) { return false; }
                float t = ta + (tb - ta) * s, cross = ca + (cb - ca) * s;
                return Math.Abs(cross) < width + Math.Max(t, 0f) * tan;
            }
            return Inside(s0) || Inside(s1) ||
                (Math.Abs(cb - ca) > 0.001f && Inside(ca / (ca - cb))) ||
                (Math.Abs(tb - ta) > 0.001f && Inside(ta / (ta - tb)));
        }

        /// <summary>
        /// 2.22.0.2 (the turrets' lanes, <see cref="FiringLanes"/>): whether any limb of <paramref name="c"/>, by its physics
        /// capsule with the real radius (not capped), comes within <paramref name="margin"/> + t·<paramref name="widen"/> of the
        /// ray from <paramref name="from"/> along <paramref name="dir"/> (unit), for t from -margin to <paramref name="length"/>;
        /// <paramref name="along"/>: the nearest limb centre's distance along the ray.
        /// </summary>
        internal static bool LimbsInCone(Character c, Vector2 from, Vector2 dir, float length, float margin, float widen, out float along)
        {
            along = float.MaxValue;
            float sec = (float)Math.Sqrt(1f + widen * widen);
            bool hit = false;
            foreach (var (_, p, q, r) in Shapes(c, capRadius: false))
            {
                if (!Touches(p - from, q - from, dir, widen, margin + r * sec, length + r, -margin - r)) { continue; }
                hit = true;
                along = Math.Min(along, Vector2.Dot((p + q) / 2f - from, dir));
            }
            return hit;
        }

        /// <summary>
        /// 2.22.6.1 H5 (&lt;CombatFixes muzzlefrom&gt;, <see cref="FiringLanes"/>): whether any limb of <paramref name="c"/>
        /// reaches into a turret's lane measured from where the round leaves (<see cref="CapsuleInLane"/>); <paramref
        /// name="along"/>: the nearest limb centre's distance along the lane from <paramref name="muzzle"/> (negative: behind it).
        /// </summary>
        internal static bool LimbsInLane(Character c, Vector2 pivot, Vector2 muzzle, Vector2 dir, float length, float margin, float blast, float tail, float widen, out float along)
        {
            along = float.MaxValue;
            bool hit = false;
            foreach (var (_, p, q, r) in Shapes(c, capRadius: false))
            {
                if (!CapsuleInLane(p, q, r, pivot, muzzle, dir, length, margin, blast, tail, widen)) { continue; }
                hit = true;
                along = Math.Min(along, Vector2.Dot((p + q) / 2f - muzzle, dir));
            }
            return hit;
        }

        /// <summary>
        /// 2.22.6.1 H5: one capsule (segment pq, radius r) against the muzzle lane: the band forward of <paramref name="muzzle"/>
        /// (<paramref name="margin"/> + t·<paramref name="widen"/> wide, from one radius behind it to <paramref name="length"/>),
        /// or, for a round with a blast, within the blast of the muzzle itself (a round that bursts as it leaves); nothing
        /// whose axis lies wholly behind the pivot's plane counts. 2.26.1: the band begins <paramref name="tail"/> behind the muzzle, where
        /// the round's rear half is when it appears there.
        /// </summary>
        internal static bool CapsuleInLane(Vector2 p, Vector2 q, float r, Vector2 pivot, Vector2 muzzle, Vector2 dir, float length, float margin, float blast, float tail, float widen)
        {
            if (Math.Max(Vector2.Dot(p - pivot, dir), Vector2.Dot(q - pivot, dir)) < 0f) { return false; }
            float sec = (float)Math.Sqrt(1f + widen * widen);
            if (Touches(p - muzzle, q - muzzle, dir, widen, margin + r * sec, length + r, -r - tail)) { return true; }
            return blast > 0f && SegmentDistance(p, q, muzzle) < blast + r;
        }

        /// <summary>The distance from <paramref name="point"/> to the segment ab.</summary>
        private static float SegmentDistance(Vector2 a, Vector2 b, Vector2 point)
        {
            Vector2 ab = b - a;
            float len2 = ab.LengthSquared();
            float t = len2 < 1e-6f ? 0f : MathHelper.Clamp(Vector2.Dot(point - a, ab) / len2, 0f, 1f);
            return Vector2.Distance(point, a + ab * t);
        }

        /// <summary>Every limb as a capsule (segment and radius) in display units, as it lies right now.</summary>
        internal static IEnumerable<(Limb Limb, Vector2 A, Vector2 B, float Radius)> Shapes(Character c, bool capRadius = true)
        {
            var limbs = c.AnimController.Limbs;
            if (limbs == null || limbs.Length == 0)
            {
                yield return (null, c.WorldPosition, c.WorldPosition, 30f);
                yield break;
            }
            foreach (var limb in limbs)
            {
                if (limb == null || limb.IsSevered || limb.Removed || limb.body == null) { continue; }
                var body = limb.body;
                float sin = (float)Math.Sin(body.Rotation), cos = (float)Math.Cos(body.Rotation);
                Vector2 up = new Vector2(-sin, cos), side = new Vector2(cos, sin);
                Vector2 axis;
                float half, radius;
                switch (body.BodyShape)
                {
                    case PhysicsBody.Shape.Capsule:
                        axis = up; half = body.Height / 2f; radius = body.Radius;
                        break;
                    case PhysicsBody.Shape.HorizontalCapsule:
                        axis = side; half = body.Width / 2f; radius = body.Radius;
                        break;
                    case PhysicsBody.Shape.Rectangle:
                        // A capsule along the long side, as thick as the short side, covers the corners.
                        axis = body.Height >= body.Width ? up : side;
                        half = Math.Max(body.Width, body.Height) / 2f;
                        radius = Math.Min(body.Width, body.Height) / 2f;
                        break;
                    default:
                        axis = Vector2.Zero; half = 0f; radius = body.Radius;
                        break;
                }
                Vector2 offset = axis * ConvertUnits.ToDisplayUnits(half);
                Vector2 p = limb.WorldPosition;
                float r = ConvertUnits.ToDisplayUnits(radius);
                yield return (limb, p + offset, p - offset, capRadius ? Math.Min(r, MaxLimbRadius) : r);
            }
        }

        private static bool IsLower(LimbType type)
        {
            switch (type)
            {
                case LimbType.Waist:
                case LimbType.Legs:
                case LimbType.LeftThigh:
                case LimbType.RightThigh:
                case LimbType.LeftLeg:
                case LimbType.RightLeg:
                case LimbType.LeftFoot:
                case LimbType.RightFoot:
                    return true;
                default:
                    return false;
            }
        }

        /// <summary>Largest damaging explosion of the loaded round (cosmetic muzzle flashes carry no afflictions).</summary>
        private static float BlastRadius(RangedWeapon ranged)
        {
            return BlastRadiusOf(ranged.FindProjectile()?.Item?.Prefab);
        }

        /// <summary>
        /// The largest damaging explosion (one with an affliction) anywhere in a round's prefab (px; 0: none, or no prefab).
        /// Shared with the turrets' lanes (2.22.0.2).
        /// </summary>
        internal static float BlastRadiusOf(ItemPrefab prefab)
        {
            if (prefab == null) { return 0f; }
            if (blastRadius.TryGetValue(prefab, out float radius)) { return radius; }
            radius = 0f;
            var root = prefab.ConfigElement?.Element;
            if (root != null)
            {
                foreach (var e in root.Descendants().Where(e => e.Name.LocalName.Equals("Explosion", StringComparison.OrdinalIgnoreCase)))
                {
                    if (!e.Elements().Any(a => a.Name.LocalName.Equals("Affliction", StringComparison.OrdinalIgnoreCase))) { continue; }
                    var range = e.Attributes().FirstOrDefault(a => a.Name.LocalName.Equals("range", StringComparison.OrdinalIgnoreCase));
                    if (range != null && float.TryParse(range.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out float v)) { radius = Math.Max(radius, v); }
                }
            }
            blastRadius[prefab] = radius;
            return radius;
        }

        /// <summary>Anyone of ours (the shooter included) inside the blast around the enemy.</summary>
        private static Character InBlast(Character bot, Character enemy, float radius)
        {
            if (radius <= 0f) { return null; }
            float reach = radius + BlastMargin;
            Vector2 at = enemy.WorldPosition;
            if (Vector2.Distance(bot.WorldPosition, at) < reach) { return bot; }
            foreach (var c in Friends(bot, enemy, at, reach + MaxLimbRadius * 2f))
            {
                if (Parts(c).Any(p => Vector2.Distance(p.Pos, at) - p.Radius < reach)) { return c; }
            }
            return null;
        }
    }
}
