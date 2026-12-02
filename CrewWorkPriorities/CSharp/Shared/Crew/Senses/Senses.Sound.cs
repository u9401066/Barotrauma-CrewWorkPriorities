using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>How far a sound has to go to reach someone: through the rooms, or through the walls.</summary>
    internal static partial class Senses
    {
        /// <summary>From one spot: the cheapest way into each room it reaches, and where it comes in.</summary>
        private sealed class Spread
        {
            public float Limit;
            public readonly Dictionary<Hull, (float Cost, Vector2 At)> Rooms = new Dictionary<Hull, (float, Vector2)>();
        }

        /// <summary>Worked out once per refresh and source.</summary>
        private static readonly Dictionary<(Hull, Vector2), Spread> spreads = new Dictionary<(Hull, Vector2), Spread>();

        /// <summary>
        /// Whether <paramref name="listener"/> hears a sound made at <paramref name="from"/> (in <paramref name="hull"/>,
        /// on <paramref name="sub"/>) that carries <paramref name="range"/>.
        /// </summary>
        internal static bool Hears(Character listener, Vector2 from, Hull hull, Submarine sub, float range)
        {
            if (listener == null || range <= 0f) { return false; }
            if (!Settings.Enabled)
            {
                return SameSub(listener.Submarine, sub) && Vector2.DistanceSquared(listener.WorldPosition, from) <= range * range;
            }
            return Distance(listener, from, hull, sub, range) <= range;
        }

        /// <summary>The distance the sound covers to reach the listener (float.MaxValue: not within <paramref name="range"/>).</summary>
        internal static float Distance(Character listener, Vector2 from, Hull hull, Submarine sub, float range)
        {
            var at = listener.WorldPosition;
            float straight = Vector2.Distance(at, from);
            float throughWalls = straight * Settings.Walls;
            var room = listener.CurrentHull;
            // In the water, or the sound is: only through the hull.
            if (room == null || hull == null || !SameSub(room.Submarine, sub) || !SameSub(hull.Submarine, sub)) { return throughWalls; }
            if (room == hull) { return straight; }
            if (straight > range) { return float.MaxValue; }
            var spread = Reach(from, hull, range);
            return spread.Rooms.TryGetValue(room, out var entry) ? Math.Min(throughWalls, entry.Cost + Vector2.Distance(entry.At, at)) : throughWalls;
        }

        /// <summary>Cheapest ways from <paramref name="from"/> through the rooms up to <paramref name="limit"/>.</summary>
        private static Spread Reach(Vector2 from, Hull start, float limit)
        {
            if (spreads.TryGetValue((start, from), out var spread) && spread.Limit >= limit) { return spread; }
            spread = new Spread { Limit = limit };
            spreads[(start, from)] = spread;
            var rooms = spread.Rooms;
            rooms[start] = (0f, from);
            var done = new HashSet<Hull>();
            while (true)
            {
                Hull current = null;
                float best = float.MaxValue;
                foreach (var pair in rooms)
                {
                    if (!done.Contains(pair.Key) && pair.Value.Cost < best)
                    {
                        best = pair.Value.Cost;
                        current = pair.Key;
                    }
                }
                if (current == null) { break; }
                done.Add(current);
                var entry = rooms[current];
                foreach (var gap in current.ConnectedGaps)
                {
                    if (gap == null || !gap.IsRoomToRoom) { continue; }
                    var next = (gap.linkedTo[0] == current ? gap.linkedTo[1] : gap.linkedTo[0]) as Hull;
                    if (next == null || done.Contains(next) || !SameSub(next.Submarine, start.Submarine)) { continue; }
                    // A doorway without a door is always open; a door muffles by how far it is shut.
                    float cost = entry.Cost + Vector2.Distance(entry.At, gap.WorldPosition) + Settings.Doors * (1f - Math.Clamp(gap.Open, 0f, 1f));
                    if (cost > limit) { continue; }
                    if (!rooms.TryGetValue(next, out var known) || cost < known.Cost) { rooms[next] = (cost, gap.WorldPosition); }
                }
            }
            return spread;
        }
    }
}
