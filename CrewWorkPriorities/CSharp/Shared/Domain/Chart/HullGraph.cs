// target: CrewWorkPriorities/CSharp/Shared/Domain/Chart/HullGraph.cs
// contract 2.21.0 (base commit). Owner after fan-out: WP1 core-domain. Pure: BCL only, no game type, no clock.
// IMPL.md 3.6 (rev 2): portal-to-portal walks per traveller, computed lazily per source room (HullGraph.Paths.cs); the
// straight-line room model only where a room id is unknown.
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>One room as the chart sees it (world pixels).</summary>
    internal readonly struct RoomRow
    {
        /// <summary>The hull's entity id.</summary>
        public readonly int Id;
        /// <summary>Centre x.</summary>
        public readonly float X;
        /// <summary>Centre y.</summary>
        public readonly float Y;
        /// <summary>Water fraction 0..1 (over 0.6 walking costs 1.5 times).</summary>
        public readonly float Water;
        /// <summary>Deadly without a suit now (lethal pressure soon, burning): no way through or into it for the plain traveller (a known hostile is a per-query cost of the board's chart, not topology).</summary>
        public readonly bool DeadlyPlain;
        /// <summary>Deadly even suited (burning): no way through or into it for the suited traveller.</summary>
        public readonly bool DeadlySuited;

        /// <summary>Builds a room.</summary>
        public RoomRow(int id, float x, float y, float water, bool deadlyPlain, bool deadlySuited)
        {
            Id = id;
            X = x;
            Y = y;
            Water = water;
            DeadlyPlain = deadlyPlain;
            DeadlySuited = deadlySuited;
        }
    }

    /// <summary>A way between two rooms: a door, a hatch or an opening (world pixels).</summary>
    internal readonly struct PortalRow
    {
        /// <summary>One room's id.</summary>
        public readonly int A;
        /// <summary>The other room's id.</summary>
        public readonly int B;
        /// <summary>Its x.</summary>
        public readonly float X;
        /// <summary>Its y.</summary>
        public readonly float Y;
        /// <summary>A door or hatch (a closed one costs a second).</summary>
        public readonly bool Door;
        /// <summary>Can be passed (not stuck, welded or too narrow).</summary>
        public readonly bool Passable;
        /// <summary>2.22.8 (C0, SPEC-2.22.8 §3.5): a walker in room A can open and pass it (a door's button on A's side, or no door).</summary>
        public readonly bool OpenAB;
        /// <summary>2.22.8 (C0, §3.5): a walker in room B can open and pass it.</summary>
        public readonly bool OpenBA;

        /// <summary>Builds a portal passable both ways when <paramref name="passable"/> (the side-unaware chart of 2.22.7).</summary>
        public PortalRow(int a, int b, float x, float y, bool door, bool passable)
            : this(a, b, x, y, door, passable, passable, passable) { }

        /// <summary>2.22.8 (C0, §3.5): builds a portal with its directed passability (HullChart.DoorSide; K2 fills the rule).</summary>
        public PortalRow(int a, int b, float x, float y, bool door, bool passable, bool openAB, bool openBA)
        {
            A = a;
            B = b;
            X = x;
            Y = y;
            Door = door;
            Passable = passable;
            OpenAB = openAB;
            OpenBA = openBA;
        }
    }

    /// <summary>
    /// The hull chart on plain values: rooms and the portals between them, walking distances per traveller (plain,
    /// suited) between portals, computed lazily per source room the first time a walk from it is asked (one Dijkstra from
    /// each of its portals) and dropped with the graph when the topology changes (a door stuck or welded, a room turning
    /// deadly or safe, docking: the board builds a new graph with a new version). The cost model is SuitRun's since run
    /// 128: |dx| + 2.5 |dy| pixels, 1.5 times in a room over 60 % full, 150 px (a second) per door, divided by the
    /// walker's speed. Game thread only (the rows are filled on first use).
    /// </summary>
    internal sealed partial class HullGraph
    {
        /// <summary>Walking speed in pixels per second when the caller has none (1.5 m/s).</summary>
        public const float DefaultSpeed = 150f;
        /// <summary>Vertical pixels count this much more (ladders).</summary>
        public const float Climb = 2.5f;
        /// <summary>Pixels a door or hatch costs to pass (opening it: about a second).</summary>
        public const float DoorCost = 150f;
        /// <summary>A room fuller than this is waded or swum through.</summary>
        public const float Wet = 0.6f;
        /// <summary>How much more walking costs in a room over <see cref="Wet"/>.</summary>
        public const float WetFactor = 1.5f;

        /// <summary>The rooms it was built from.</summary>
        public readonly RoomRow[] Rooms;
        /// <summary>The portals it was built from.</summary>
        public readonly PortalRow[] Portals;
        /// <summary>A number that changes whenever the topology it was built from changes.</summary>
        public readonly int Version;

        /// <summary>A chart over the given rooms and portals (the tables are filled lazily, see <see cref="Build"/>).</summary>
        public HullGraph(RoomRow[] rooms, PortalRow[] portals, int version)
        {
            Rooms = rooms ?? Array.Empty<RoomRow>();
            Portals = portals ?? Array.Empty<PortalRow>();
            Version = version;
            Index();
        }

        /// <summary>The empty chart (no sub): every query falls back to the straight-line model.</summary>
        public static readonly HullGraph Empty = new HullGraph(null, null, 0);

        /// <summary>
        /// Builds the chart: the room index and, per room, the passable portals between two known rooms; the walks are
        /// computed when first asked (per source room) and live as long as this graph (a new version is a new graph).
        /// </summary>
        public static HullGraph Build(RoomRow[] rooms, PortalRow[] portals, int version) => new HullGraph(rooms, portals, version);

        /// <summary>The walking-cost pixels of a straight move inside a room.</summary>
        public static float Inside(float dx, float dy) => Math.Abs(dx) + Climb * Math.Abs(dy);

        /// <summary>
        /// Walking seconds from a point in one room to a point in another for a traveller at <paramref name="speed"/> px/s,
        /// plain or suited: in the same room the straight move; else the best way through the portals (the walk to a portal
        /// of the first room, the portal-to-portal walk, the walk from a portal of the last room), +infinity when no way
        /// exists for that traveller (rooms deadly for it are neither crossed nor entered; one can always leave the room
        /// one is in). The straight-line model only when a room id is unknown to the chart. No allocation once the source
        /// room's walks are known.
        /// </summary>
        public float Seconds(int fromRoom, float fx, float fy, int toRoom, float tx, float ty, bool suited, float speed = DefaultSpeed)
        {
            float v = float.IsNaN(speed) || speed <= 1f ? DefaultSpeed : speed;
            if (!roomIndex.TryGetValue(fromRoom, out int a) || !roomIndex.TryGetValue(toRoom, out int b)) { return Inside(tx - fx, ty - fy) / v; }
            if (a == b) { return Inside(tx - fx, ty - fy) * WaterFactor(a) / v; }
            if (Deadly(b, suited)) { return float.PositiveInfinity; }
            int t = suited ? 1 : 0;
            Prepare(a, t);
            float best = float.PositiveInfinity;
            var fromPortals = roomPortals[a];
            var toPortals = roomPortals[b];
            for (int i = 0; i < fromPortals.Length; i++)
            {
                int p = fromPortals[i];
                float leave = Inside(portalX[p] - fx, portalY[p] - fy) * WaterFactor(a) + (portalDoor[p] ? DoorCost : 0f);
                var dist = rows[t][p];
                for (int j = 0; j < toPortals.Length; j++)
                {
                    int q = toPortals[j];
                    float d = dist[q];
                    if (float.IsPositiveInfinity(d)) { continue; }
                    float total = leave + d + Inside(tx - portalX[q], ty - portalY[q]) * WaterFactor(b);
                    if (total < best) { best = total; }
                }
            }
            return best / v;
        }

        /// <summary>
        /// Rooms that can't be reached from <paramref name="fromRoom"/> by a plain traveller (the round-start line): no way
        /// through rooms that aren't deadly, or deadly themselves. Empty for a room the chart doesn't know.
        /// </summary>
        public List<int> Unreachable(int fromRoom)
        {
            var result = new List<int>();
            if (!roomIndex.TryGetValue(fromRoom, out int a)) { return result; }
            Prepare(a, 0);
            for (int b = 0; b < Rooms.Length; b++)
            {
                if (b == a) { continue; }
                bool reached = false;
                if (!Deadly(b, false))
                {
                    foreach (int p in roomPortals[a])
                    {
                        foreach (int q in roomPortals[b])
                        {
                            if (!float.IsPositiveInfinity(rows[0][p][q])) { reached = true; break; }
                        }
                        if (reached) { break; }
                    }
                }
                if (!reached) { result.Add(Rooms[b].Id); }
            }
            return result;
        }
    }
}
