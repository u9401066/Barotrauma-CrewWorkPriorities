using Barotrauma;
using FarseerPhysics;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 船外找路: a way through open water from a swimmer to the spot outside a breach, round whatever is solid there (the
    /// hull as it really is, rock). Searched on a coarse grid joined by rays as wide as a swimmer. The hull's bounding box
    /// won't do: the spot outside a breach is usually inside that box (below a tower, beside a keel), and a swimmer sent
    /// from corner to corner of the box never gets in to it.
    /// </summary>
    internal static partial class WeldReach
    {
        /// <summary>Between two grid points, and half the width kept free (px).</summary>
        internal const float RouteCell = 150f;
        private const float RouteHalf = 40f;
        private const int RouteNodes = 1600;

        /// <summary>Nothing solid between two points in the water (world), as wide as a swimmer ("thin": a single ray).</summary>
        internal static bool SeaOpen(Vector2 a, Vector2 b, bool thin)
        {
            Vector2 d = b - a;
            if (d.LengthSquared() < 1f) { return true; }
            bool Free(Vector2 from, Vector2 to) => Submarine.PickBody(ConvertUnits.ToSimUnits(from), ConvertUnits.ToSimUnits(to),
                collisionCategory: Physics.CollisionWall | Physics.CollisionLevel) == null;
            if (!Free(a, b)) { return false; }
            if (thin) { return true; }
            Vector2 side = Vector2.Normalize(new Vector2(-d.Y, d.X)) * RouteHalf;
            return Free(a + side, b + side) && Free(a - side, b - side);
        }

        /// <summary>
        /// The points to swim through from <paramref name="from"/> to <paramref name="to"/> (the last one), staying inside
        /// the box <paramref name="min"/>–<paramref name="max"/>. Null: there is no way (walled in, or too far round).
        /// <paramref name="open"/>(a, b, thin): nothing solid between the two; "thin" for the first step, where the
        /// swimmer may be pressed against something.
        /// </summary>
        internal static List<Vector2> Route(Vector2 from, Vector2 to, Vector2 min, Vector2 max, Func<Vector2, Vector2, bool, bool> open)
        {
            var queue = new PriorityQueue<(int X, int Y), float>();
            var cost = new Dictionary<(int, int), float> { [(0, 0)] = 0f };
            var cameFrom = new Dictionary<(int, int), (int, int)>();
            var closed = new HashSet<(int, int)>();
            queue.Enqueue((0, 0), Vector2.Distance(from, to));
            Vector2 At((int X, int Y) c) => from + new Vector2(c.X, c.Y) * RouteCell;
            while (queue.TryDequeue(out var cell, out _))
            {
                if (!closed.Add(cell)) { continue; }
                if (closed.Count > RouteNodes) { return null; }
                Vector2 here = At(cell);
                bool first = cell == (0, 0);
                if (open(here, to, false))
                {
                    var points = new List<Vector2> { to };
                    for (var c = cell; c != (0, 0); c = cameFrom[c]) { points.Add(At(c)); }
                    points.Reverse();
                    // Corners that can be cut aren't needed.
                    for (int i = 0; i < points.Count - 1;)
                    {
                        Vector2 before = i == 0 ? from : points[i - 1];
                        if (open(before, points[i + 1], i == 0)) { points.RemoveAt(i); }
                        else { i++; }
                    }
                    return points;
                }
                for (int dx = -1; dx <= 1; dx++)
                {
                    for (int dy = -1; dy <= 1; dy++)
                    {
                        if (dx == 0 && dy == 0) { continue; }
                        var next = (cell.X + dx, cell.Y + dy);
                        if (closed.Contains(next)) { continue; }
                        Vector2 there = At(next);
                        if (there.X < min.X || there.X > max.X || there.Y < min.Y || there.Y > max.Y) { continue; }
                        float total = cost[cell] + Vector2.Distance(here, there);
                        if (cost.TryGetValue(next, out float known) && known <= total) { continue; }
                        if (!open(here, there, first)) { continue; }
                        cost[next] = total;
                        cameFrom[next] = cell;
                        queue.Enqueue(next, total + Vector2.Distance(there, to));
                    }
                }
            }
            return null;
        }

        /// <summary>The way round this gap's sub (and the rock near it) to a point in the water; null: none.</summary>
        internal static List<Vector2> RouteOutside(Gap gap, Vector2 from, Vector2 to)
        {
            Vector2 min = Vector2.Min(from, to), max = Vector2.Max(from, to);
            if (gap.Submarine is Submarine sub)
            {
                var box = sub.Borders;
                Vector2 low = new Vector2(sub.WorldPosition.X + box.X, sub.WorldPosition.Y + box.Y - box.Height);
                min = Vector2.Min(min, low);
                max = Vector2.Max(max, low + new Vector2(box.Width, box.Height));
            }
            Vector2 margin = new Vector2(RouteCell * 3f);
            return Route(from, to, min - margin, max + margin, SeaOpen);
        }
    }
}
