using Barotrauma;
using FarseerPhysics;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 近距離找路: the few metres around a swimming bot that is held up on the way to its next path node. Vanilla counts a
    /// node as reached when the bot is about half a body away and turns towards the next one at once: with its body still
    /// in a hatch it then pushes against the hatch's edge for good (two ruins, all three escorts, two minutes). Searched
    /// on a small grid with rays as wide as the bot: out of the opening first, then on to the node. While there is such a
    /// way the bot swims it (<see cref="Steer"/>, from the go-to prefix) and vanilla's own steering waits.
    /// </summary>
    internal static partial class LocalPath
    {
        /// <summary>Half the width kept free, and the distance between two grid points (metres).</summary>
        private const float Half = 0.28f;
        private const float Cell = 0.45f;
        private const float Reach = 6f;
        private const int MaxNodes = 420;
        /// <summary>2.23.1: a goal this near is planned to itself, not to the next node.</summary>
        private const float TargetReach = 7.5f;
        /// <summary>2.23.1: near enough to a thing on or in the rock (nobody gets to its middle).</summary>
        internal const float NearTarget = 1f;
        /// <summary>2.23.1: with no way all the way, one that gets this much nearer is taken (the next one is looked for from there).</summary>
        private const float Gain = 1.5f;
        private const float Arrive = 0.3f;
        private const double TimePerMetre = 1.5;

        private sealed class Way
        {
            public Submarine Sub;
            /// <summary>In the frame of <see cref="Sub"/> (the world's when there is none).</summary>
            public List<Vector2> Points;
            public int Index;
            public double Until;
        }

        private static Dictionary<Character, Way> ways => Mine.ways;
        private static ref int found => ref Mine.found;
        private static ref int missing => ref Mine.missing;

        private const float PocketCell = 150f;
        private const float PocketRange = 1500f;
        private static Dictionary<Gap, bool> leadsOut => Mine.leadsOut;

        /// <summary>
        /// From just outside an opening of a wreck or ruin the sea can be reached, 15 m off: not a pocket between the hull
        /// and the rock it lies on. Neither moves, so it's worked out once.
        /// </summary>
        internal static bool LeadsOut(Gap gap, Vector2 outward)
        {
            if (leadsOut.TryGetValue(gap, out bool known)) { return known; }
            Vector2 start = gap.WorldPosition + outward * 150f;
            bool Open(Vector2 a, Vector2 b) => Submarine.PickBody(ConvertUnits.ToSimUnits(a), ConvertUnits.ToSimUnits(b),
                collisionCategory: Physics.CollisionWall | Physics.CollisionLevel) == null;
            bool result = false;
            if (Open(gap.WorldPosition + outward * 60f, start))
            {
                var seen = new HashSet<(int, int)> { (0, 0) };
                var queue = new Queue<(int X, int Y)>();
                queue.Enqueue((0, 0));
                while (queue.Count > 0 && !result)
                {
                    var cell = queue.Dequeue();
                    Vector2 here = start + new Vector2(cell.X, cell.Y) * PocketCell;
                    if (Vector2.DistanceSquared(here, start) > PocketRange * PocketRange) { result = true; }
                    foreach (var next in new[] { (cell.X + 1, cell.Y), (cell.X - 1, cell.Y), (cell.X, cell.Y + 1), (cell.X, cell.Y - 1) })
                    {
                        if (seen.Contains(next)) { continue; }
                        Vector2 there = start + new Vector2(next.Item1, next.Item2) * PocketCell;
                        if (!Open(here, there)) { continue; }
                        seen.Add(next);
                        queue.Enqueue(next);
                    }
                }
            }
            leadsOut[gap] = result;
            return result;
        }

        public static void Reset()
        {
            leadsOut.Clear();
            ways.Clear();
            found = missing = 0;
        }

        public static string Summary() => $"近距離找路：找到 {found} 次、沒有路 {missing} 次";

        internal static void Cancel(Character bot) => ways.Remove(bot);

        internal static bool Active(Character bot) => ways.ContainsKey(bot);

        /// <summary>The physics frame a bot and everything around it is in.</summary>
        private static Vector2 ToFrame(Vector2 world, Submarine sub) => ConvertUnits.ToSimUnits(sub == null ? world : world - sub.Position);

        /// <summary>Nothing solid on the straight line from the bot to the point, as wide as a body ("thin": a single ray).</summary>
        internal static bool Clear(Character bot, Vector2 world, bool thin = false)
        {
            Vector2 a = ToFrame(bot.WorldPosition, bot.Submarine);
            Vector2 b = ToFrame(world, bot.Submarine);
            return thin ? Free(a, b) : Wide(a, b);
        }

        private static bool Free(Vector2 a, Vector2 b) =>
            Vector2.DistanceSquared(a, b) < 0.0001f || Submarine.PickBody(a, b, collisionCategory: Physics.CollisionWall | Physics.CollisionLevel) == null;

        private static bool Wide(Vector2 a, Vector2 b)
        {
            Vector2 d = b - a;
            if (d.LengthSquared() < 0.0001f) { return true; }
            d = Vector2.Normalize(d);
            Vector2 side = new Vector2(-d.Y, d.X) * Half;
            return Free(a, b) && Free(a + side, b + side) && Free(a - side, b - side);
        }

        /// <summary>
        /// Looks for a way to the point (in the bot's sub, or both outside) and has the bot swim it. What was found, for
        /// the log; null: none (too far, walled off, or not swimming).
        /// </summary>
        /// <param name="near">Metres from the point that will do, with nothing solid in between (0: the point itself).</param>
        internal static string Plan(Character bot, Vector2 world, float near = 0f)
        {
            if (!bot.AnimController.InWater || bot.IsClimbing) { return null; }
            Vector2 start = ToFrame(bot.WorldPosition, bot.Submarine);
            Vector2 goal = ToFrame(world, bot.Submarine);
            float reach = near > 0f ? TargetReach : Reach;
            if (Vector2.Distance(start, goal) > reach) { goal = start + Vector2.Normalize(goal - start) * reach; }
            var points = Search(start, goal, reach, near);
            if (points == null)
            {
                missing++;
                return null;
            }
            found++;
            float length = 0f;
            Vector2 at = start;
            foreach (var p in points)
            {
                length += Vector2.Distance(at, p);
                at = p;
            }
            ways[bot] = new Way { Sub = bot.Submarine, Points = points, Until = GameClock.Now + 2.0 + length * TimePerMetre };
            return $"繞過擋住的邊緣（{points.Count} 段、{length:0.0} 公尺）";
        }

        /// <summary>The point is near enough to be planned to itself.</summary>
        internal static bool InReach(Character bot, Vector2 world) => Vector2.Distance(ToFrame(bot.WorldPosition, bot.Submarine), ToFrame(world, bot.Submarine)) <= TargetReach;

        private static List<Vector2> Search(Vector2 start, Vector2 goal, float reach, float near)
        {
            // A* over points a cell apart; a wide ray joins two of them. From the start itself a single ray will do: it is
            // pressed against something.
            var open = new PriorityQueue<(int X, int Y), float>();
            var cost = new Dictionary<(int, int), float> { [(0, 0)] = 0f };
            var from = new Dictionary<(int, int), (int, int)>();
            var closed = new HashSet<(int, int)>();
            open.Enqueue((0, 0), Vector2.Distance(start, goal));
            // 2.23.1: the nearest place to the goal it can get to. A goal cut off at the reach often lies in the rock: nothing led
            // there and the whole search was thrown away.
            (int X, int Y) nearest = (0, 0);
            float left = Vector2.Distance(start, goal);
            List<Vector2> Partial() => nearest != (0, 0) && left <= Vector2.Distance(start, goal) - Gain ? Trace(nearest, from, At, At(nearest)) : null;
            Vector2 At((int X, int Y) c) => start + new Vector2(c.X * Cell, c.Y * Cell);
            while (open.TryDequeue(out var cell, out _))
            {
                if (!closed.Add(cell)) { continue; }
                if (closed.Count > MaxNodes) { return Partial(); }
                Vector2 here = At(cell);
                bool first = cell == (0, 0);
                float away = Vector2.Distance(here, goal);
                if (away < left)
                {
                    left = away;
                    nearest = cell;
                }
                if (!first && away <= near && Free(here, here + (goal - here) * Math.Max(0f, 1f - 0.4f / Math.Max(away, 0.4f)))) { return Trace(cell, from, At, here); }
                // Not straight from where it is stuck: that is what it has been trying.
                if (!first && Wide(here, goal)) { return Trace(cell, from, At, goal); }
                for (int dx = -1; dx <= 1; dx++)
                {
                    for (int dy = -1; dy <= 1; dy++)
                    {
                        if (dx == 0 && dy == 0) { continue; }
                        var next = (cell.X + dx, cell.Y + dy);
                        if (closed.Contains(next)) { continue; }
                        Vector2 there = At(next);
                        if (Vector2.DistanceSquared(there, start) > reach * reach) { continue; }
                        float total = cost[cell] + Vector2.Distance(here, there);
                        if (cost.TryGetValue(next, out float known) && known <= total) { continue; }
                        if (first ? !Free(here, there) : !Wide(here, there)) { continue; }
                        cost[next] = total;
                        from[next] = cell;
                        open.Enqueue(next, total + Vector2.Distance(there, goal));
                    }
                }
            }
            return Partial();
        }

        private static List<Vector2> Trace((int, int) cell, Dictionary<(int, int), (int, int)> from, Func<(int X, int Y), Vector2> at, Vector2 goal)
        {
            var points = new List<Vector2> { goal, at(cell) };
            while (from.TryGetValue(cell, out var previous) && previous != (0, 0))
            {
                cell = previous;
                points.Add(at(cell));
            }
            points.Reverse();
            // Corners that can be cut aren't needed (the first one is kept: it gets the bot clear of the edge).
            for (int i = 1; i < points.Count - 1;)
            {
                if (Wide(points[i - 1], points[i + 1])) { points.RemoveAt(i); }
                else { i++; }
            }
            return points;
        }

        /// <summary>Swims the way found; false: there is none (any more).</summary>
        internal static bool Steer(Character bot, float deltaTime)
        {
            if (ways.Count == 0 || !ways.TryGetValue(bot, out var way)) { return false; }
            if (bot.Submarine != way.Sub || GameClock.Now > way.Until || !bot.AnimController.InWater || bot.IsIncapacitated ||
                bot.AIController is not HumanAIController ai)
            {
                ways.Remove(bot);
                return false;
            }
            Vector2 here = ToFrame(bot.WorldPosition, bot.Submarine);
            while (way.Index < way.Points.Count && Vector2.Distance(here, way.Points[way.Index]) < Arrive) { way.Index++; }
            if (way.Index >= way.Points.Count)
            {
                ways.Remove(bot);
                ai.PathSteering?.ResetPath();
                return false;
            }
            bot.ReleaseSecondaryItem();
            ai.SteeringManager.Reset();
            ai.SteeringManager.SteeringManual(deltaTime, Vector2.Normalize(way.Points[way.Index] - here));
            return true;
        }
    }
}
