// contract 2.22.2 C0 (SPEC-2.22.2-ADDENDUM §6), written by K2. Frozen: Querying (K3 guards the PathCost bodies with it: no
// logging, counting or memory while it is true), Seconds and Clear. CWP102: no float literal here other than 0, 1, 0.5.
// The search itself and the invalidation: PathCache.Search.cs.
using Barotrauma;
using Barotrauma.Items.Components;
using FarseerPhysics;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Walking times from vanilla's own path finder (2.22.2 §6), per (from room, to room, class), filled a few searches per
    /// frame from a queue (Life and Ship first) and answered from memory; until a route is known the hull chart's model
    /// answers (APPROX A10). One representative bot per class walks for everyone of that class (APPROX A6).
    /// </summary>
    internal static partial class PathCache
    {
        /// <summary>The module: the per-frame pump (its time is the perf slot "路徑快取").</summary>
        internal static Module Register() => new Module("路徑快取")
        {
            Tick = (m, c) => Pump(),
        };

        /// <summary>
        /// True while the cache runs a vanilla path search: CWP's node-penalty postfixes must then have no side effect (no line,
        /// no count, no memory).
        /// </summary>
        public static bool Querying { get => Mine.Querying; private set => Mine.Querying = value; }

        /// <summary>A traveller without a suit (vanilla's path finder avoids flooded and crushing rooms and the outside for it).</summary>
        private const byte Plain = 0;
        /// <summary>A traveller in a diving suit with air and pressure protection.</summary>
        private const byte Suited = 1;
        /// <summary>Routes kept at most (all dropped when more).</summary>
        private const int MaxRoutes = 4096;
        /// <summary>Requests waiting at most (the oldest ordinary ones go first when more).</summary>
        private const int MaxQueue = 512;
        /// <summary>Seconds an unreachable answer stands before it is searched again (§6).</summary>
        private const double UnreachableFor = 10;
        /// <summary>Seconds a route stands before it is searched again in the background (it keeps answering meanwhile).</summary>
        private const double RefreshAfter = 120;

        /// <summary>One route between two rooms for one class.</summary>
        internal sealed class Route
        {
            /// <summary>The start room.</summary>
            public int From;
            /// <summary>The end room.</summary>
            public int To;
            /// <summary>The class (<see cref="Plain"/> or <see cref="Suited"/>).</summary>
            public byte Class;
            /// <summary>Vanilla's SteeringPath.TotalLength, world pixels (+infinity: unreachable).</summary>
            public float Length = float.PositiveInfinity;
            /// <summary>The bot whose node penalties were used for this search.</summary>
            public int RepresentativeId;
            /// <summary>Closed door steps at search time, for comparison reports only.</summary>
            public int DoorsAtSearch;
            /// <summary>One entry per door waypoint, including doors that were open. No list for a doorless walk.</summary>
            private List<Door> doorSteps;

            /// <summary>Keep each step the fresh path counts, even when two waypoints share a door.</summary>
            internal void AddDoor(Door door)
            {
                (doorSteps ??= new List<Door>()).Add(door);
                if (!door.IsOpen) { DoorsAtSearch++; }
            }

            /// <summary>Ordinary doors can open or close without a route invalidation. Only their delay changes.</summary>
            public int Doors
            {
                get
                {
                    if (doorSteps == null) { return 0; }
                    int closed = 0;
                    foreach (var door in doorSteps)
                    {
                        if (door.Item is { Removed: false } && !door.IsOpen) { closed++; }
                    }
                    return closed;
                }
            }
            /// <summary>The rooms it passes (each once, in order).</summary>
            public int[] Hulls = Array.Empty<int>();
            /// <summary>Pixels walked in each of <see cref="Hulls"/>.</summary>
            public float[] Lengths = Array.Empty<float>();
            /// <summary>Pixels walked outside.</summary>
            public float Outside;
            /// <summary>The outside nodes, relative to the main sub (it moves as one).</summary>
            public Vector2[] OutsideNodes = Array.Empty<Vector2>();
            /// <summary>Vanilla found no way for the representative.</summary>
            public bool Unreachable;
            /// <summary>No search is possible (a room without path waypoints, a failed call): the model answers.</summary>
            public bool NoPath;
            /// <summary>When it was found.</summary>
            public double At;
        }

        /// <summary>The routes by (from, to, class).</summary>
        private static Dictionary<(int, int, byte), Route> routes => Mine.routes;
        /// <summary>Requests for Life and Ship work (searched first).</summary>
        private static LinkedList<(int, int, byte)> urgent => Mine.urgent;
        /// <summary>The other requests.</summary>
        private static LinkedList<(int, int, byte)> normal => Mine.normal;
        /// <summary>Every request waiting.</summary>
        private static HashSet<(int, int, byte)> queued => Mine.queued;
        /// <summary>Per bot this frame: its class and its walking and running speeds (px/s).</summary>
        private static Dictionary<int, (double At, byte Class, float Walk, float Run)> travellers => Mine.travellers;

        /// <summary>Queries this round, answered from a route, searches made, unreachable answers, searches that failed.</summary>
        private static ref int queries => ref Mine.queries;
        private static ref int hits => ref Mine.hits;
        private static ref int searches => ref Mine.searches;
        private static ref int unreachable => ref Mine.unreachable;
        private static ref int failed => ref Mine.failed;
        /// <summary>The searches' total and longest milliseconds.</summary>
        private static ref double searchMs => ref Mine.searchMs;
        private static ref double maxSearchMs => ref Mine.maxSearchMs;

        /// <summary>
        /// Seconds from <paramref name="bot"/> to the room <paramref name="toHull"/> by a cached vanilla route: the straight leg
        /// to its room's anchor, the route at the bot's walking or running speed, DoorSeconds per closed door (§6). NaN: not
        /// known yet (queued; the caller uses the model), the switch off, the bot outside. +infinity: vanilla found no way.
        /// </summary>
        public static float Seconds(Character bot, int toHull, bool running)
        {
            var route = Find(bot, toHull, running, out float leg, out float speed);
            return Seconds(route, leg, speed);
        }

        /// <summary>The walk's seconds of a route <see cref="Find"/> gave (2.22.2 review: a caller that needs the route too asks once).</summary>
        internal static float Seconds(Route route, float leg, float speed)
        {
            if (route == null) { return leg; }
            if (route.Unreachable) { return float.PositiveInfinity; }
            return leg + route.Length / speed + route.Doors * Weights.Default.DoorSeconds;
        }

        /// <summary>
        /// The cached route for <paramref name="bot"/> to <paramref name="toHull"/> with the bot's leg to its room's anchor (in
        /// seconds) and its speed. Null with a NaN leg: none yet (queued) or nothing to ask; null with a finite leg: the bot is
        /// in that room (the leg is its walk there).
        /// </summary>
        internal static Route Find(Character bot, int toHull, bool running, out float leg, out float speed)
        {
            leg = float.NaN;
            speed = HullGraph.DefaultSpeed;
            if (Querying || bot == null || toHull <= 0 || bot.CurrentHull is not Hull from) { return null; }
            // 2.22.8 (8S-3, dockhulls): a docking passage's hull shares its freed id with another entity; its routes are not
            // kept under that id (the caller falls back to the chart).
            if (from.IdFreed && Fixes.BoardDockHulls.On) { return null; }
            double now = GameClock.Now;
            Sync(now);
            queries++;
            var t = Traveller(bot, now);
            speed = running ? t.Run : t.Walk;
            float legSeconds = Walk(bot.WorldPosition, Anchor(from)?.WorldPosition ?? from.WorldPosition) / speed;
            if (from.ID == toHull)
            {
                hits++;
                leg = legSeconds;
                return null;
            }
            var key = (from.ID, toHull, t.Class);
            if (!routes.TryGetValue(key, out var route))
            {
                Enqueue(key, running);
                return null;
            }
            if (route.NoPath) { return null; }
            if (now - route.At > (route.Unreachable ? UnreachableFor : RefreshAfter)) { Enqueue(key, running); }
            hits++;
            if (route.Unreachable) { unreachable++; }
            leg = legSeconds;
            return route;
        }

        /// <summary>Drops every cached route and request (a docking change, events lost).</summary>
        public static void Clear()
        {
            routes.Clear();
            urgent.Clear();
            normal.Clear();
            queued.Clear();
            anchors.Clear();
            ClearMisses();
        }

        /// <summary>"路徑快取：查 N 次、命中 h%、搜尋 K 次（平均 a 毫秒、最長 b 毫秒）、到不了 u、失敗 f[、核對 c 次、重找 d 條]" (empty: never asked).</summary>
        internal static string Summary()
        {
            if (queries == 0) { return ""; }
            double avg = searches > 0 ? searchMs / searches : 0;
            return $"路徑快取：查 {queries} 次、命中 {100 * hits / Math.Max(1, queries)}%、搜尋 {searches} 次（平均 {avg:0.00} 毫秒、最長 {maxSearchMs:0.0} 毫秒）、到不了 {unreachable}、失敗 {failed}" + (Compared > 0 ? $"、核對 {Compared} 次、重找 {Dropped} 條" : "");
        }

        /// <summary>The bot's class and speeds, once per frame (vanilla's walk and run MovementSpeed in px/s; HullGraph's speed when unknown).</summary>
        private static (double At, byte Class, float Walk, float Run) Traveller(Character bot, double now)
        {
            if (travellers.TryGetValue(bot.ID, out var t) && t.At == now) { return t; }
            byte cls = HumanAIController.HasDivingSuit(bot) ? Suited : Plain;
            float walk = HullGraph.DefaultSpeed, run = HullGraph.DefaultSpeed;
            var anim = bot.AnimController;
            if (anim != null && anim.CanWalk)
            {
                // Ref R1: AnimController.GetSpeed (sim units per second; HumanoidAnimController adds only the crouch).
                float w = ConvertUnits.ToDisplayUnits(anim.GetSpeed(AnimationType.Walk));
                float r = ConvertUnits.ToDisplayUnits(anim.GetSpeed(AnimationType.Run));
                if (w > 1) { walk = w; }
                if (r > 1) { run = r; }
            }
            if (travellers.Count > MaxQueue) { travellers.Clear(); }
            t = (now, cls, walk, run);
            travellers[bot.ID] = t;
            return t;
        }

        /// <summary>A walk inside one room in pixels (HullGraph's in-room measure: climbing counts more).</summary>
        private static float Walk(Vector2 from, Vector2 to) => HullGraph.Inside(to.X - from.X, to.Y - from.Y);

        /// <summary>Queues a search (Life and Ship work first); the oldest ordinary request makes room when the queue is full.</summary>
        private static void Enqueue((int, int, byte) key, bool urgentWork)
        {
            if (queued.Contains(key)) { return; }
            if (queued.Count >= MaxQueue)
            {
                if (normal.Count == 0) { return; }
                queued.Remove(normal.First.Value);
                normal.RemoveFirst();
            }
            queued.Add(key);
            (urgentWork ? urgent : normal).AddLast(key);
        }

        /// <summary>The next request (urgent first); false when none.</summary>
        private static bool Dequeue(out (int From, int To, byte Class) key)
        {
            var list = urgent.Count > 0 ? urgent : normal;
            if (list.Count == 0) { key = default; return false; }
            key = list.First.Value;
            list.RemoveFirst();
            queued.Remove(key);
            return true;
        }
    }
}
