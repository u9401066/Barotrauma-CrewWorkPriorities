// 2.21.0 (WP1). Pure: BCL only, no game type, no clock. The walks between portals (IMPL.md 3.6 rev 2).
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>The chart's index (rooms, the passable portals of each room) and its lazily computed portal-to-portal walks.</summary>
    internal sealed partial class HullGraph
    {
        /// <summary>Room id → its index in <see cref="Rooms"/>.</summary>
        private Dictionary<int, int> roomIndex;
        /// <summary>Per room index: the portals (indices into the portal arrays) that lead out of it.</summary>
        private int[][] roomPortals;
        /// <summary>Per portal: x, pixels.</summary>
        private float[] portalX;
        /// <summary>Per portal: y, pixels.</summary>
        private float[] portalY;
        /// <summary>Per portal: a door or hatch.</summary>
        private bool[] portalDoor;
        /// <summary>Per portal: one room's index.</summary>
        private int[] portalA;
        /// <summary>Per portal: the other room's index.</summary>
        private int[] portalB;
        /// <summary>2.22.8 (C0, SPEC-2.22.8 §3.5): per portal, a walker in room A can pass it.</summary>
        private bool[] portalOpenAB;
        /// <summary>2.22.8 (C0, §3.5): per portal, a walker in room B can pass it.</summary>
        private bool[] portalOpenBA;
        /// <summary>Per traveller (0 plain, 1 suited) and source portal: the walk in pixels to every portal (null: not asked yet).</summary>
        private float[][][] rows;

        /// <summary>Indexes the rooms and keeps the passable portals between two different known rooms.</summary>
        private void Index()
        {
            roomIndex = new Dictionary<int, int>();
            for (int i = 0; i < Rooms.Length; i++)
            {
                if (!roomIndex.ContainsKey(Rooms[i].Id)) { roomIndex[Rooms[i].Id] = i; }
            }
            var kept = new List<int>();
            for (int i = 0; i < Portals.Length; i++)
            {
                var g = Portals[i];
                if (g.Passable && roomIndex.TryGetValue(g.A, out int a) && roomIndex.TryGetValue(g.B, out int b) && a != b) { kept.Add(i); }
            }
            int n = kept.Count;
            portalX = new float[n];
            portalY = new float[n];
            portalDoor = new bool[n];
            portalA = new int[n];
            portalB = new int[n];
            portalOpenAB = new bool[n];
            portalOpenBA = new bool[n];
            var perRoom = new List<int>[Rooms.Length];
            for (int r = 0; r < Rooms.Length; r++) { perRoom[r] = new List<int>(); }
            for (int p = 0; p < n; p++)
            {
                var g = Portals[kept[p]];
                portalX[p] = g.X;
                portalY[p] = g.Y;
                portalDoor[p] = g.Door;
                portalA[p] = roomIndex[g.A];
                portalB[p] = roomIndex[g.B];
                portalOpenAB[p] = g.OpenAB;
                portalOpenBA[p] = g.OpenBA;
                perRoom[portalA[p]].Add(p);
                perRoom[portalB[p]].Add(p);
            }
            roomPortals = new int[Rooms.Length][];
            for (int r = 0; r < Rooms.Length; r++) { roomPortals[r] = perRoom[r].ToArray(); }
            rows = new[] { new float[n][], new float[n][] };
        }

        /// <summary>The passable portals the chart kept (ways between two known rooms).</summary>
        public int PortalCount => portalX.Length;

        /// <summary>The room is deadly for the traveller (lethal pressure soon or burning without a suit; burning with one).</summary>
        private bool Deadly(int room, bool suited) => suited ? Rooms[room].DeadlySuited : Rooms[room].DeadlyPlain;

        /// <summary>How much walking in the room costs: 1.5 times over 60 % water.</summary>
        private float WaterFactor(int room) => Rooms[room].Water > Wet ? WetFactor : 1f;

        /// <summary>Computes the walks from every portal of a room for a traveller (0 plain, 1 suited), once per graph.</summary>
        private void Prepare(int room, int traveller)
        {
            var portals = roomPortals[room];
            for (int i = 0; i < portals.Length; i++)
            {
                int p = portals[i];
                if (rows[traveller][p] == null) { rows[traveller][p] = Walks(p, traveller == 1); }
            }
        }

        /// <summary>
        /// Dijkstra from one portal over the portals: an edge between two portals of a room the traveller may walk through
        /// costs the straight move inside it (x1.5 when wet) plus a door's cost when the portal it reaches is a door. 2.22.8
        /// (C0, §3.5): a portal not passable from the room the walk reaches it in is skipped (the source portal is not checked).
        /// </summary>
        private float[] Walks(int source, bool suited)
        {
            int n = portalX.Length;
            var dist = new float[n];
            var done = new bool[n];
            for (int i = 0; i < n; i++) { dist[i] = float.PositiveInfinity; }
            dist[source] = 0f;
            var heap = new Heap(n);
            heap.Push(0f, source);
            while (heap.Count > 0)
            {
                heap.Pop(out float d, out int u);
                if (done[u] || d > dist[u]) { continue; }
                done[u] = true;
                for (int side = 0; side < 2; side++)
                {
                    int room = side == 0 ? portalA[u] : portalB[u];
                    if (Deadly(room, suited)) { continue; }
                    float wet = WaterFactor(room);
                    var next = roomPortals[room];
                    for (int k = 0; k < next.Length; k++)
                    {
                        int v = next[k];
                        if (v == u || done[v]) { continue; }
                        if (!(room == portalA[v] ? portalOpenAB[v] : portalOpenBA[v])) { continue; }
                        float nd = d + Inside(portalX[v] - portalX[u], portalY[v] - portalY[u]) * wet + (portalDoor[v] ? DoorCost : 0f);
                        if (nd < dist[v])
                        {
                            dist[v] = nd;
                            heap.Push(nd, v);
                        }
                    }
                }
            }
            return dist;
        }

        /// <summary>A binary min-heap of (distance, portal) with lazy deletion (the stale entries are skipped when popped).</summary>
        private sealed class Heap
        {
            /// <summary>The keys.</summary>
            private float[] keys;
            /// <summary>The portals.</summary>
            private int[] items;
            /// <summary>Entries in the heap.</summary>
            public int Count;

            /// <summary>A heap with room for <paramref name="capacity"/> entries (it grows).</summary>
            public Heap(int capacity)
            {
                keys = new float[Math.Max(4, capacity)];
                items = new int[keys.Length];
            }

            /// <summary>Adds an entry.</summary>
            public void Push(float key, int item)
            {
                if (Count == keys.Length)
                {
                    Array.Resize(ref keys, Count * 2);
                    Array.Resize(ref items, Count * 2);
                }
                int i = Count++;
                while (i > 0)
                {
                    int parent = (i - 1) / 2;
                    if (keys[parent] <= key) { break; }
                    keys[i] = keys[parent];
                    items[i] = items[parent];
                    i = parent;
                }
                keys[i] = key;
                items[i] = item;
            }

            /// <summary>Removes the entry with the smallest key.</summary>
            public void Pop(out float key, out int item)
            {
                key = keys[0];
                item = items[0];
                Count--;
                if (Count == 0) { return; }
                float k = keys[Count];
                int it = items[Count], i = 0;
                while (true)
                {
                    int child = 2 * i + 1;
                    if (child >= Count) { break; }
                    if (child + 1 < Count && keys[child + 1] < keys[child]) { child++; }
                    if (keys[child] >= k) { break; }
                    keys[i] = keys[child];
                    items[i] = items[child];
                    i = child;
                }
                keys[i] = k;
                items[i] = it;
            }
        }
    }
}
