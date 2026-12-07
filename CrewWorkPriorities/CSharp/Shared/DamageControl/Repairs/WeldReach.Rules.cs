using Microsoft.Xna.Framework;
using System;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The weld reach's arithmetic, without game objects (checked by cwp:selftest): how far the beam really goes, how far a
    /// breach is from the best spot under it, how much water a swimmer needs, which way of sealing it is chosen, and the
    /// way round the hull for the one who welds from outside.
    /// </summary>
    internal static partial class WeldReach
    {
        /// <summary>How a breach gets sealed, in the order they are tried.</summary>
        internal enum Method
        {
            /// <summary>From the floor: stand under it and aim at it.</summary>
            Beam,
            /// <summary>The room has enough water to swim up to it now.</summary>
            Swim,
            /// <summary>The water gets there soon: wait for it, then swim.</summary>
            WaitWater,
            /// <summary>A foam grenade under it (a crisis only).</summary>
            Foam,
            /// <summary>From outside the hull, in a diving suit.</summary>
            Outside,
            /// <summary>Nothing works now: left alone, the crew is told once.</summary>
            None
        }

        /// <summary>
        /// The share of the tool's aim position counted as held out (Holdable AimPos: the item sits that far from the
        /// shoulder along the aim; the arm's inverse kinematics lag a little, and the shoulder isn't exactly the aim point).
        /// </summary>
        internal const float HoldShare = 0.8f;
        /// <summary>A wall gap's rectangle is its wall's body plus this much on every side (Structure.SetDamage).</summary>
        internal const float GapMargin = 10f;
        internal const float MaxDepth = 40f;
        /// <summary>Water this deep and a human swims (Ragdoll: the surface 0.8 of the head's height above the floor).</summary>
        internal const float SwimDepth = 135f;
        /// <summary>A swimmer at the surface aims from this far above it (HumanoidAnimController.AimSourceSimPos adds 40 px in water; kept low).</summary>
        internal const float SwimLift = 30f;
        /// <summary>A standing human's aim point above the floor (collider 70 px up, 55 px tall, 15 px round ends).</summary>
        internal const float StandAim = 140f;

        /// <summary>Vanilla's own number (RepairTool.CalculateReach): the arm's length is in metres there, so it adds about 1 px.</summary>
        internal static float Vanilla(float range, float barrelX, float armLength) => range + barrelX + armLength * 2f;

        /// <summary>
        /// How far from the aim point the beam ends: the tool is held out by its aim position, the beam starts at the barrel
        /// and runs its range (RepairTool.Use). Never less than vanilla's number.
        /// </summary>
        internal static float BeamReach(float range, float barrelX, float aimX, float vanilla) => Math.Max(vanilla, range + barrelX + Math.Max(0f, aimX) * HoldShare);

        /// <summary>How far the wall's near face is in front of the gap's middle (half the wall's thickness).</summary>
        internal static float Depth(float gapWidth, float gapHeight) => MathHelper.Clamp(Math.Min(gapWidth, gapHeight) / 2f - GapMargin, 0f, MaxDepth);

        /// <summary>The distance to a gap's middle up to which the beam still touches its wall.</summary>
        internal static float Limit(float beam, float depth) => beam + depth;

        /// <summary>Vanilla's reach doesn't get there, the beam does: the bot is told the longer reach for this gap.</summary>
        internal static bool Extends(float distance, float vanilla, float limit) => distance >= vanilla && distance < limit - 2f;

        /// <summary>The aim point's height above the floor with this much water in the room.</summary>
        internal static float AimHeight(float standAim, float waterDepth) => waterDepth >= SwimDepth ? Math.Max(standAim, waterDepth + SwimLift) : standAim;

        /// <summary>How far a gap that high is from the aim point straight under it (<paramref name="side"/>: how near the bot gets sideways).</summary>
        internal static float FromBelow(float gapAboveFloor, float aimHeight, float side = 0f)
        {
            float up = Math.Max(0f, gapAboveFloor - aimHeight);
            return MathF.Sqrt(up * up + side * side);
        }

        /// <summary>How high above the floor a welder on it reaches.</summary>
        internal static float Top(float standAim, float limit) => standAim + limit;

        /// <summary>The water a swimmer needs to reach a gap that high (0: reached from the floor).</summary>
        internal static float WaterNeeded(float gapAboveFloor, float limit, float standAim) =>
            gapAboveFloor < Top(standAim, limit) ? 0f : Math.Max(SwimDepth, gapAboveFloor - limit - SwimLift + 5f);

        /// <summary>Seconds until the water is that deep, from when the room would be full (a box filling evenly; infinite: it isn't filling).</summary>
        internal static float WaitSeconds(float needed, float depth, float roomHeight, float fullSeconds)
        {
            if (depth >= needed) { return 0f; }
            if (float.IsInfinity(fullSeconds) || float.IsNaN(fullSeconds) || roomHeight <= depth) { return float.PositiveInfinity; }
            return fullSeconds * Math.Min(1f, (needed - depth) / (roomHeight - depth));
        }

        /// <summary>
        /// Which way a breach is sealed. From the floor first, swimming when the water is deep enough, waiting when it will
        /// be within <paramref name="maxWait"/> seconds (free, and the suit is on by then), then a foam grenade (allowed in
        /// a crisis only: never for a breach a welder reaches or will reach soon), then from outside, else nothing.
        /// </summary>
        internal static Method Choose(bool inBeam, float waterNeeded, float waterDepth, float waitSeconds, float maxWait, bool foam, bool outside)
        {
            if (inBeam) { return Method.Beam; }
            if (waterNeeded > 0f && waterDepth >= waterNeeded) { return Method.Swim; }
            if (waterNeeded > 0f && waitSeconds <= maxWait) { return Method.WaitWater; }
            if (foam) { return Method.Foam; }
            if (outside) { return Method.Outside; }
            return Method.None;
        }

        /// <summary>The segment passes through the inside of the box (touching its edge doesn't count).</summary>
        internal static bool Crosses(Vector2 min, Vector2 max, Vector2 a, Vector2 b)
        {
            Vector2 d = b - a;
            float t0 = 0f, t1 = 1f;
            for (int axis = 0; axis < 2; axis++)
            {
                float from = axis == 0 ? a.X : a.Y, dir = axis == 0 ? d.X : d.Y, lo = axis == 0 ? min.X : min.Y, hi = axis == 0 ? max.X : max.Y;
                if (Math.Abs(dir) < 0.0001f)
                {
                    if (from <= lo || from >= hi) { return false; }
                    continue;
                }
                float ta = (lo - from) / dir, tb = (hi - from) / dir;
                if (ta > tb) { (ta, tb) = (tb, ta); }
                t0 = Math.Max(t0, ta);
                t1 = Math.Min(t1, tb);
                if (t0 >= t1 - 0.0001f) { return false; }
            }
            return true;
        }

        /// <summary>The unit vector pointing out of the hull at a breach: away from the room it leads into.</summary>
        internal static Vector2 Outward(Vector2 gap, Vector2 roomMin, Vector2 roomMax, bool sideWall)
        {
            Vector2 centre = (roomMin + roomMax) / 2f;
            if (sideWall) { return new Vector2(gap.X >= centre.X ? 1f : -1f, 0f); }
            return new Vector2(0f, gap.Y >= centre.Y ? 1f : -1f);
        }
    }
}
