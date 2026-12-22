using Barotrauma;
using Barotrauma.Items.Components;
using FarseerPhysics;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>What a body can do between two points of a site: rays in the site's own frame, against its walls, platforms, stairs and doors.</summary>
    internal static partial class RouteMend
    {
        /// <summary>The farthest two points an edge joins (px).</summary>
        private const float Reach = 450f;
        /// <summary>
        /// A point higher than this over the floor is never "reached" on foot: GetDiffAndAdvance wants it at most 1.61 m over the
        /// feet (the generator puts them 1.1 m up).
        /// </summary>
        internal const float FootReach = 165f;
        /// <summary>Along a walk the floor is looked for this far down, every <see cref="FloorStep"/>, and may rise or fall this much between two looks.</summary>
        private const float FloorLook = 220f;
        private const float FloorStep = 40f;
        private const float FloorRise = 48f;
        /// <summary>A drop at least this steep and deep: vanilla then calls the way back up a climb (60 px and steeper than 45°: GetNodePenalty).</summary>
        private const float DropLeast = 60f;
        /// <summary>The deepest drop: a bot lets go of a platform for a point less than 3.75 m under it (HumanAIController, "ignorePlatforms").</summary>
        private const float DropMost = 340f;
        /// <summary>From a ladder's point sideways to the floor beside it.</summary>
        private const float LadderSide = 160f;
        private const float LadderRise = 75f;
        /// <summary>Half a swimmer's width.</summary>
        private const float Shoulder = 28f;

        /// <summary>The best edge found so far for one island.</summary>
        private sealed class Best
        {
            public WayPoint From, To;
            public Way By;
            public int Rank = int.MaxValue;
            public float Length = float.MaxValue;
        }

        /// <summary>One site while it is looked at.</summary>
        private sealed class Survey
        {
            private readonly List<Door> doors;

            public Survey(Submarine site) => doors = Door.DoorList.Where(d => d?.Item != null && d.Item.Submarine == site && !d.IsBroken).ToList();

            /// <summary>Someone on foot can be at the point: a ladder, stairs, a doorway, or a floor right under it.</summary>
            public bool Stands(WayPoint w) =>
                w.Ladders != null || w.Stairs != null || w.ConnectedGap != null || Floor(w.Position, FootReach) != null;

            /// <summary>The best edge from the island's point to any of the others, when it beats what was found (dry ways, or with <paramref name="wet"/> the swim).</summary>
            public void Look(WayPoint from, List<WayPoint> others, Dictionary<WayPoint, bool> stands, bool wet, Best best)
            {
                foreach (var to in others)
                {
                    if (!InRoom(to)) { continue; }
                    Vector2 d = to.Position - from.Position;
                    float length = d.Length();
                    if (length > Reach) { continue; }
                    bool foot = stands[from] && stands[to];
                    if (wet)
                    {
                        if (Better(best, 2, length) && Swim(from, to)) { Take(best, from, to, Way.Swim, 2, length); }
                        continue;
                    }
                    if (!foot) { continue; }
                    if (Better(best, 0, length))
                    {
                        if (Ladder(from, to)) { Take(best, from, to, Way.Ladder, 0, length); continue; }
                        if (Walk(from, to)) { Take(best, from, to, Way.Walk, 0, length); continue; }
                    }
                    if (Better(best, 1, length) && Drop(from, to)) { Take(best, from, to, Way.Drop, 1, length); }
                }
            }

            private static bool Better(Best best, int rank, float length) => rank < best.Rank || (rank == best.Rank && length < best.Length);

            private static void Take(Best best, WayPoint from, WayPoint to, Way by, int rank, float length)
            {
                best.From = from;
                best.To = to;
                best.By = by;
                best.Rank = rank;
                best.Length = length;
            }

            /// <summary>Head and knees pass, and there is floor all along with no step a leg can't take.</summary>
            private bool Walk(WayPoint a, WayPoint b)
            {
                Vector2 d = b.Position - a.Position;
                bool stairs = a.Stairs != null || b.Stairs != null;
                // Steeper than 45° without stairs is a climb.
                if (Math.Abs(d.Y) >= Math.Abs(d.X) && Math.Abs(d.Y) > FloorRise && !stairs) { return false; }
                foreach (float height in new[] { -40f, 0f, 30f })
                {
                    var up = new Vector2(0f, height);
                    if (!Clear(a.Position + up, b.Position + up, a, b)) { return false; }
                }
                int steps = Math.Max(1, (int)(Math.Abs(d.X) / FloorStep));
                float? last = null;
                for (int i = 0; i <= steps; i++)
                {
                    Vector2 at = a.Position + d * (i / (float)steps);
                    if (Floor(at, FloorLook) is not float floor)
                    {
                        // The sill of the doorway one of them stands in.
                        if ((a.ConnectedGap != null && Math.Abs(at.X - a.Position.X) < 60f) || (b.ConnectedGap != null && Math.Abs(at.X - b.Position.X) < 60f)) { continue; }
                        return false;
                    }
                    if (last is float before && Math.Abs(floor - before) > FloorRise * (stairs ? 2f : 1f)) { return false; }
                    last = floor;
                }
                return true;
            }

            /// <summary>Along one ladder, from one ladder onto the next, or off a ladder to the floor beside it.</summary>
            private bool Ladder(WayPoint a, WayPoint b)
            {
                if (a.Ladders == null && b.Ladders == null) { return false; }
                float x = Math.Abs(b.Position.X - a.Position.X), y = Math.Abs(b.Position.Y - a.Position.Y);
                bool close = a.Ladders == b.Ladders ? x < 40f : a.Ladders != null && b.Ladders != null ? x < 60f && y < 260f : x <= LadderSide && y <= LadderRise;
                return close && Clear(a.Position, b.Position, a, b);
            }

            /// <summary>Down only: through the platform the upper point stands on, or off its edge, onto the floor of the lower one.</summary>
            private bool Drop(WayPoint upper, WayPoint lower)
            {
                float down = upper.Position.Y - lower.Position.Y, side = Math.Abs(lower.Position.X - upper.Position.X);
                if (down <= DropLeast || down > DropMost || down <= side) { return false; }
                Vector2 under = new Vector2(upper.Position.X, lower.Position.Y), over = new Vector2(lower.Position.X, upper.Position.Y);
                if (Clear(upper.Position, under, upper, lower) && Clear(under, lower.Position, upper, lower) && Floor(under, FloorLook) != null) { return true; }
                return Clear(upper.Position, over, upper, lower) && Clear(over, lower.Position, upper, lower);
            }

            /// <summary>A straight line as wide as a swimmer.</summary>
            private bool Swim(WayPoint a, WayPoint b)
            {
                Vector2 d = b.Position - a.Position;
                if (d.LengthSquared() < 1f) { return true; }
                d.Normalize();
                Vector2 side = new Vector2(-d.Y, d.X) * Shoulder;
                return Clear(a.Position, b.Position, a, b) && Clear(a.Position + side, b.Position + side, a, b) && Clear(a.Position - side, b.Position - side, a, b);
            }

            /// <summary>
            /// No wall in between and no door either, open or shut (a door without its own point is never opened by vanilla), except
            /// the doors the two points belong to.
            /// </summary>
            private bool Clear(Vector2 from, Vector2 to, WayPoint a, WayPoint b)
            {
                if (Vector2.DistanceSquared(from, to) < 1f) { return true; }
                Door one = a.ConnectedDoor, two = b.ConnectedDoor;
                foreach (var door in doors)
                {
                    if (door != one && door != two && Crosses(door.Item.Rect, from, to)) { return false; }
                }
                return Submarine.PickBody(ConvertUnits.ToSimUnits(from), ConvertUnits.ToSimUnits(to), collisionCategory: Physics.CollisionWall,
                    customPredicate: f => f.Body?.UserData is not Item item || item.GetComponent<Door>() == null) == null;
            }

            /// <summary>The height of the first floor, platform or stair under a place, no farther down than <paramref name="depth"/>; null: none.</summary>
            private static float? Floor(Vector2 at, float depth) => RouteMend.Floor(at, depth);
        }

        /// <summary>The height (in the sub's frame) of the first floor, platform or stair under a place; null: none within <paramref name="depth"/>.</summary>
        private static float? Floor(Vector2 at, float depth, bool platforms = true)
        {
            var hit = Submarine.PickBody(ConvertUnits.ToSimUnits(at), ConvertUnits.ToSimUnits(at - new Vector2(0f, depth)),
                collisionCategory: platforms ? Physics.CollisionWall | Physics.CollisionPlatform | Physics.CollisionStairs : Physics.CollisionWall);
            return hit == null ? null : at.Y - depth * Submarine.LastPickedFraction;
        }

        /// <summary>The line touches the rectangle (Y up, the rectangle's Y its top).</summary>
        private static bool Crosses(Rectangle r, Vector2 a, Vector2 b)
        {
            float enter = 0f, leave = 1f;
            bool Side(float from, float delta, float low, float high)
            {
                if (Math.Abs(delta) < 0.001f) { return from >= low && from <= high; }
                float t1 = (low - from) / delta, t2 = (high - from) / delta;
                enter = Math.Max(enter, Math.Min(t1, t2));
                leave = Math.Min(leave, Math.Max(t1, t2));
                return enter <= leave;
            }
            return Side(a.X, b.X - a.X, r.X, r.Right) && Side(a.Y, b.Y - a.Y, r.Y - r.Height, r.Y);
        }
    }
}
