using Microsoft.Xna.Framework;
using System;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The geometry of a field of fire, without the game: angles as vanilla's turret measures them, its arc test, what a
    /// flipped turret's limits become, and whether one gun's profile reaches a point. Kept pure for the self-test.
    /// </summary>
    internal static partial class FieldsOfFire
    {
        private const float TwoPi = MathF.PI * 2f;
        /// <summary>Straight down in vanilla's turret angles (y points up in the world, the angle is mirrored).</summary>
        internal const float Down = MathF.PI / 2f;

        /// <summary>Vanilla's angle from a turret to a target: -atan2(dy, dx), in radians (Turret.IsWithinAimingRadius).</summary>
        internal static float AngleTo(Vector2 from, Vector2 to) => -MathF.Atan2(to.Y - from.Y, to.X - from.X);

        /// <summary>Vanilla's arc test (Turret.IsWithinAimingRadius(float)): the angle brought next to the arc's middle, then min..max.</summary>
        internal static bool InArc(float angle, float min, float max)
        {
            float mid = (min + max) / 2f;
            while (mid - angle < -MathF.PI) { angle -= TwoPi; }
            while (mid - angle > MathF.PI) { angle += TwoPi; }
            return angle >= min && angle <= max;
        }

        /// <summary>The smallest difference between two angles (0..π).</summary>
        internal static float Apart(float a, float b)
        {
            float d = (a - b) % TwoPi;
            if (d < 0f) { d += TwoPi; }
            return d > MathF.PI ? TwoPi - d : d;
        }

        /// <summary>The limits of a turret flipped left to right, as vanilla's Turret.FlipX turns them (a full circle stays).</summary>
        internal static (float Min, float Max) FlipX(float min, float max)
        {
            if (FullCircle(min, max)) { return (min, max); }
            float a = MathF.PI - max, b = MathF.PI - min;
            while (a < 0f) { a += TwoPi; b += TwoPi; }
            return (a, b);
        }

        /// <summary>The limits of a turret flipped upside down (Turret.FlipY).</summary>
        internal static (float Min, float Max) FlipY(float min, float max)
        {
            if (FullCircle(min, max)) { return (min, max); }
            float a = -max, b = -min;
            while (a < 0f) { a += TwoPi; b += TwoPi; }
            return (a, b);
        }

        private static bool FullCircle(float min, float max) => MathF.Abs(min) < 0.001f && MathF.Abs(max - TwoPi) < 0.001f;

        /// <summary>A turret whose barrel doesn't turn (min = max): it only hits along that line.</summary>
        internal static bool IsFixed(float min, float max) => MathF.Abs(max - min) < 0.001f;

        /// <summary>
        /// Can a gun at <paramref name="gun"/> with these limits (radians) and vanilla's AI range hit <paramref name="target"/>,
        /// as far as direction and distance go? <paramref name="why"/>: what's in the way (null when it can).
        /// <paramref name="reachFactor"/>: the settings' factor on top of the profile's.
        /// </summary>
        internal static bool CanAim(GunProfile profile, Vector2 gun, float min, float max, float aiRange, Vector2 target, float reachFactor, out string why)
        {
            float distance = Vector2.Distance(gun, target);
            float reach = Reach(profile, aiRange, reachFactor);
            if (distance > reach)
            {
                why = $"射程外（{distance / 100f:0}/{reach / 100f:0} 公尺）";
                return false;
            }
            if (distance < profile.MinRange)
            {
                why = $"太近（{distance / 100f:0.#} 公尺，至少 {profile.MinRange / 100f:0.#}）";
                return false;
            }
            float angle = AngleTo(gun, target);
            if (profile.DownOnly)
            {
                // A depth charge sinks: only what is below, within the cone, whichever way the tube was placed.
                why = Apart(angle, Down) <= profile.Cone ? null : "不在下方";
                return why == null;
            }
            if (IsFixed(min, max))
            {
                why = Apart(angle, min) <= profile.Cone ? null : "不在砲口方向";
                return why == null;
            }
            why = InArc(angle, min, max) ? null : "射界外";
            return why == null;
        }

        /// <summary>How far a gun reaches: vanilla's AI range (where bots fire it) times the profile's and the settings' factor.</summary>
        internal static float Reach(GunProfile profile, float aiRange, float reachFactor) => Math.Max(aiRange, 0f) * profile.Reach * reachFactor;

        /// <summary>Is it a match for this hostile: small and quick ones, large ones, or both (combat strength against &lt;FieldsOfFire large&gt;).</summary>
        internal static bool Suits(GunProfile profile, float strength, float large) => strength >= large ? profile.Large : profile.Small;
    }
}
