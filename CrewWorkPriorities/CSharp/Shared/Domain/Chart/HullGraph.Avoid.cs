// 2.21.3 (F1). Pure: BCL only, no game type, no clock. A walk that keeps out of one room (the fire coordination's flank posts).
using System;

namespace CrewWorkPriorities
{
    /// <summary>The chart's walks that never enter one given room.</summary>
    internal sealed partial class HullGraph
    {
        /// <summary>
        /// Walking seconds like <see cref="Seconds"/>, but never through <paramref name="avoidRoom"/> (+infinity when every
        /// way leads through it, or when the walk starts or ends in it). The 2.21.3 flank posts: a shooter that isn't in the
        /// enemy's room must reach its post without walking past the tangle. One Dijkstra per call over the portals (the
        /// cached walks may cross the room); the straight-line model when a room is unknown, as <see cref="Seconds"/>.
        /// </summary>
        public float SecondsAvoiding(int fromRoom, float fx, float fy, int toRoom, float tx, float ty, int avoidRoom, bool suited, float speed = DefaultSpeed)
        {
            float v = float.IsNaN(speed) || speed <= 1f ? DefaultSpeed : speed;
            if (!roomIndex.TryGetValue(fromRoom, out int a) || !roomIndex.TryGetValue(toRoom, out int b)) { return Inside(tx - fx, ty - fy) / v; }
            if (!roomIndex.TryGetValue(avoidRoom, out int x)) { return Seconds(fromRoom, fx, fy, toRoom, tx, ty, suited, speed); }
            if (a == x || b == x) { return float.PositiveInfinity; }
            if (a == b) { return Inside(tx - fx, ty - fy) * WaterFactor(a) / v; }
            if (Deadly(b, suited)) { return float.PositiveInfinity; }
            int n = portalX.Length;
            var dist = new float[n];
            var done = new bool[n];
            for (int i = 0; i < n; i++) { dist[i] = float.PositiveInfinity; }
            var heap = new Heap(n);
            foreach (int p in roomPortals[a])
            {
                if (portalA[p] == x || portalB[p] == x) { continue; }
                float leave = Inside(portalX[p] - fx, portalY[p] - fy) * WaterFactor(a) + (portalDoor[p] ? DoorCost : 0f);
                if (leave < dist[p])
                {
                    dist[p] = leave;
                    heap.Push(leave, p);
                }
            }
            while (heap.Count > 0)
            {
                heap.Pop(out float d, out int u);
                if (done[u] || d > dist[u]) { continue; }
                done[u] = true;
                for (int side = 0; side < 2; side++)
                {
                    int room = side == 0 ? portalA[u] : portalB[u];
                    if (room == x || Deadly(room, suited)) { continue; }
                    float wet = WaterFactor(room);
                    foreach (int w in roomPortals[room])
                    {
                        if (w == u || done[w]) { continue; }
                        float nd = d + Inside(portalX[w] - portalX[u], portalY[w] - portalY[u]) * wet + (portalDoor[w] ? DoorCost : 0f);
                        if (nd < dist[w])
                        {
                            dist[w] = nd;
                            heap.Push(nd, w);
                        }
                    }
                }
            }
            float best = float.PositiveInfinity;
            foreach (int q in roomPortals[b])
            {
                if (float.IsPositiveInfinity(dist[q])) { continue; }
                float total = dist[q] + Inside(tx - portalX[q], ty - portalY[q]) * WaterFactor(b);
                if (total < best) { best = total; }
            }
            return best / v;
        }
    }
}
