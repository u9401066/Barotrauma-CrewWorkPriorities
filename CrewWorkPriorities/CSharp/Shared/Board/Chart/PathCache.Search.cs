// 2.22.2 (K2, SPEC-2.22.2-ADDENDUM §6). The path cache's searches (a dedicated vanilla PathFinder, called as
// IndoorsSteeringManager calls its own), the per-frame budget and the invalidation by the ship's events. CWP102: no float
// literal here other than 0, 1, 0.5.
using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Diagnostics;

namespace CrewWorkPriorities
{
    /// <summary>The path cache's searches, budget and invalidation.</summary>
    internal static partial class PathCache
    {
        /// <summary>Milliseconds of searches per frame at most (§6).</summary>
        private const int BudgetMs = 1;

        /// <summary>
        /// The cache's own path finder over every path waypoint, made on the first search of a round. Its own, not a bot's:
        /// a search never touches the state of a path a bot is following (vanilla's objectives may search a bot's own finder
        /// from inside its update; ours can run from the same place without disturbing it).
        /// </summary>
        private static ref PathFinder finder => ref Mine.finder;
        /// <summary>Each room's anchor: the path waypoint nearest its centre (made per chart structure).</summary>
        private static Dictionary<int, WayPoint> anchors => Mine.anchors;
        /// <summary>The ship's events read so far.</summary>
        private static ref long cursor => ref Mine.cursor;
        /// <summary>The chart structure (docking) the routes belong to.</summary>
        private static ref int structure => ref Mine.structure;
        /// <summary>The events read by one sync (reused).</summary>
        private static readonly List<ShipEvent> events = new List<ShipEvent>();
        /// <summary>Routes dropped by one sync (reused).</summary>
        private static readonly List<(int, int, byte)> dropped = new List<(int, int, byte)>();
        /// <summary>Pixels per room of the route being stored (reused).</summary>
        private static readonly Dictionary<int, float> perHull = new Dictionary<int, float>();
        /// <summary>The order the route enters its rooms (reused).</summary>
        private static readonly List<int> hullOrder = new List<int>();
        /// <summary>The outside nodes of the route being stored (reused).</summary>
        private static readonly List<Vector2> outsideNodes = new List<Vector2>();
        /// <summary>The frame the budget counts (Timing.TotalTime is one value per frame), its searches and its stopwatch ticks.</summary>
        private static ref double frameAt => ref Mine.frameAt;
        private static ref int frameSearches => ref Mine.frameSearches;
        private static ref long frameTicks => ref Mine.frameTicks;

        /// <summary>
        /// The per-frame pump (every managed bot's heartbeat): at most &lt;BoardFixes pathsperframe&gt; searches and
        /// <see cref="BudgetMs"/> per frame, Life and Ship requests first. Never inside a search of its own.
        /// </summary>
        private static void Pump()
        {
            if (Querying || !Config.Enabled || !Config.IsAuthority) { return; }
            double now = GameClock.Now;
            if (now != frameAt)
            {
                frameAt = now;
                frameSearches = 0;
                frameTicks = 0;
            }
            int perFrame = Math.Max(1, (int)Fixes.PathsPerFrame.Value);
            long budget = Stopwatch.Frequency * BudgetMs / 1000;
            if (frameSearches >= perFrame || frameTicks >= budget) { return; }
            Sync(now);
            if (Leases.Count > 0) { Audit(now); }
            if (queued.Count == 0) { return; }
            while (frameSearches < perFrame && frameTicks < budget && Dequeue(out var key))
            {
                long started = Perf.Now();
                frameSearches++;
                Search(key, now);
                long took = Perf.Now() - started;
                frameTicks += took;
                double ms = took * 1000.0 / Stopwatch.Frequency;
                searchMs += ms;
                maxSearchMs = Math.Max(maxSearchMs, ms);
            }
        }

        /// <summary>
        /// Drops what changed since the last sync (§6): a docking change clears everything; a door, a breach, a flood level or
        /// a fire drops the routes through that room; a lane, an avoided edge or the stay-inside window drops the routes with
        /// an outside leg and the unreachable ones (the outside may have been what blocked them).
        /// </summary>
        private static void Sync(double now)
        {
            if (structure != HullChart.Structure)
            {
                structure = HullChart.Structure;
                Clear();
            }
            if (cursor == ShipEvents.Published) { return; }
            events.Clear();
            if (ShipEvents.Read(ref cursor, events) > 0) { Clear(); return; }
            foreach (var e in events)
            {
                switch (e.Kind)
                {
                    case ShipEventKind.DockingChanged: Clear(); return;
                    case ShipEventKind.DoorChanged:
                    case ShipEventKind.GapChanged:
                    case ShipEventKind.HullFlooded:
                    case ShipEventKind.FireStarted:
                    case ShipEventKind.FireOut:
                        if (e.Hull > 0) { DropWhere(r => r.From == e.Hull || r.To == e.Hull || Array.IndexOf(r.Hulls, e.Hull) >= 0); }
                        break;
                    case ShipEventKind.LanesChanged:
                    case ShipEventKind.RouteAvoided:
                    case ShipEventKind.StayWindow:
                        DropWhere(r => r.Outside > 0 || r.Unreachable);
                        break;
                }
            }
        }

        /// <summary>Drops the routes that match.</summary>
        private static void DropWhere(Func<Route, bool> which)
        {
            dropped.Clear();
            foreach (var p in routes) { if (which(p.Value)) { dropped.Add(p.Key); } }
            foreach (var k in dropped) { routes.Remove(k); }
        }

        /// <summary>
        /// One search, as IndoorsSteeringManager.CalculateSteeringSeek makes it (Ref R1: IndoorsSteeringManager.cs:82 the
        /// finder over SpawnType.Path waypoints with the bot's own node penalties, :209-216 InsideSubmarine,
        /// ApplyPenaltyToOutsideNodes and FindPath in the host sub's frame; PathFinder.cs:182 FindPath; SteeringPath.cs
        /// TotalLength), from the start room's anchor to the end room's, with the representative's node penalties (vanilla's
        /// GetNodePenalty and GetSingleNodePenalty and every CWP postfix on them, which see <see cref="Querying"/>).
        /// </summary>
        private static void Search((int From, int To, byte Class) key, double now)
        {
            var fromHull = Leases.HullOf(key.From);
            var toHull = Leases.HullOf(key.To);
            var a = Anchor(fromHull);
            var b = Anchor(toHull);
            if (a == null || b == null) { Store(key, null, now, noPath: true); return; }
            var rep = Representative(key.Class);
            var own = (rep?.AIController as HumanAIController)?.PathSteering?.PathFinder;
            // Nobody of that class to walk for it now: asked again on the next query.
            if (own == null) { return; }
            finder ??= new PathFinder(WayPoint.WayPointList.FindAll(wp => wp.SpawnType == SpawnType.Path), isCharacter: true);
            finder.GetNodePenalty = own.GetNodePenalty;
            finder.GetSingleNodePenalty = own.GetSingleNodePenalty;
            var host = a.Submarine;
            finder.InsideSubmarine = host != null && !(host.Info?.IsRuin ?? false);
            finder.ApplyPenaltyToOutsideNodes = host != null && key.Class == Plain;
            var end = Submarine.GetRelativeSimPosition(b.SimPosition, host, b.Submarine);
            SteeringPath path;
            searches++;
            Querying = true;
            try { path = Compat.FindPath(finder, a.SimPosition, end, host, null, null, fromHull); }
            finally { Querying = false; }
            if (path == null) { failed++; }
            Store(key, path, now, noPath: path == null);
        }

        /// <summary>Keeps a search's answer: its length, closed doors, rooms with their pixels, the outside part.</summary>
        private static void Store((int From, int To, byte Class) key, SteeringPath path, double now, bool noPath)
        {
            if (routes.Count >= MaxRoutes) { routes.Clear(); }
            var route = new Route { From = key.From, To = key.To, Class = key.Class, At = now, NoPath = noPath };
            routes[key] = route;
            if (noPath || path == null) { return; }
            if (path.Unreachable || path.Nodes.Count == 0) { route.Unreachable = true; return; }
            perHull.Clear();
            hullOrder.Clear();
            outsideNodes.Clear();
            var main = Submarine.MainSub;
            var origin = main?.WorldPosition ?? Vector2.Zero;
            var nodes = path.Nodes;
            int doors = 0;
            for (int i = 0; i < nodes.Count; i++)
            {
                var wp = nodes[i];
                if (wp.ConnectedDoor is Door door && !door.IsOpen) { doors++; }
                float step = i == 0 ? 0f : Vector2.Distance(nodes[i - 1].WorldPosition, wp.WorldPosition);
                if (wp.CurrentHull is Hull h)
                {
                    if (!perHull.ContainsKey(h.ID)) { perHull[h.ID] = 0f; hullOrder.Add(h.ID); }
                    perHull[h.ID] += step;
                }
                else
                {
                    route.Outside += step;
                    outsideNodes.Add(wp.WorldPosition - origin);
                }
            }
            route.Length = path.TotalLength;
            route.Doors = doors;
            route.Hulls = hullOrder.ToArray();
            route.Lengths = new float[route.Hulls.Length];
            for (int i = 0; i < route.Hulls.Length; i++) { route.Lengths[i] = perHull[route.Hulls[i]]; }
            route.OutsideNodes = outsideNodes.ToArray();
        }

        /// <summary>A room's anchor: the path waypoint nearest its centre (null: the room has none).</summary>
        private static WayPoint Anchor(Hull hull)
        {
            if (hull == null) { return null; }
            if (anchors.Count == 0) { BuildAnchors(); }
            return anchors.TryGetValue(hull.ID, out var wp) ? wp : null;
        }

        /// <summary>Every room's anchor, from one pass over the waypoints.</summary>
        private static void BuildAnchors()
        {
            var best = new Dictionary<int, float>();
            foreach (var wp in WayPoint.WayPointList)
            {
                if (wp == null || wp.Removed || wp.SpawnType != SpawnType.Path || wp.CurrentHull is not Hull h) { continue; }
                float d = Vector2.DistanceSquared(wp.WorldPosition, h.WorldPosition);
                if (best.TryGetValue(h.ID, out float was) && was <= d) { continue; }
                best[h.ID] = d;
                anchors[h.ID] = wp;
            }
            // A round without path waypoints: one empty marker, so the pass isn't made on every query.
            if (anchors.Count == 0) { anchors[0] = null; }
        }

        /// <summary>
        /// The representative of a class (APPROX A6): the lowest-id managed bot aboard, up, able to climb and open doors
        /// (vanilla's ladder step needs CanClimb, a closed door free hands: 2.22.2 review fix, a stunned or cuffed
        /// representative stored every route of its class as unreachable for 10 s), and of that class.
        /// </summary>
        private static Character Representative(byte cls)
        {
            Character best = null;
            double now = GameClock.Now;
            foreach (var bot in Roster.Bots)
            {
                if (bot == null || bot.Removed || bot.IsDead || bot.IsIncapacitated || bot.CurrentHull == null || !Config.IsManagedBot(bot)) { continue; }
                if (!bot.CanClimb || bot.BothHandsDisabled || bot.LockHands) { continue; }
                if (Traveller(bot, now).Class != cls) { continue; }
                if (best == null || bot.ID < best.ID) { best = bot; }
            }
            return best;
        }

        /// <summary>
        /// The comparison of a cached route with one fresh vanilla search (§15.3 "within 25 %"; 2.22.10 selfcheck-11, SPEC-2.22.10
        /// §3.8): both from the start room's anchor to the end room's, so the cache's straight leg to the anchor is not part
        /// of the difference, with the node penalties the cache searched with: the class's representative's (2.22.10 recheck 4,
        /// r4b-1: vanilla's penalties are per bot, e.g. the ID card a restricted door asks for, so <paramref name="bot"/>'s
        /// own made a route the representative found shorter miss every audit and be dropped and searched again all round). <paramref name="cached"/> and
        /// <paramref name="fresh"/> are that walk's seconds (route plus closed doors). A pair off by more than the tolerance
        /// <see cref="MissesToDrop"/> times in a row is dropped and searched again (<see cref="Note"/>). False: nothing to
        /// compare (no route cached yet, no anchor, no path). Runs one search: from the live check and the audit only (set up as
        /// <see cref="Search"/> is, Ref R1: IndoorsSteeringManager.cs :209-216, PathFinder.cs :182).
        /// </summary>
        internal static bool Verify(Character bot, Hull toHull, out float cached, out float fresh)
        {
            cached = fresh = float.NaN;
            if (bot?.CurrentHull is not Hull fromHull || toHull == null || Querying) { return false; }
            var route = Find(bot, toHull.ID, running: false, out _, out float speed);
            if (route == null || route.Unreachable || route.NoPath) { return false; }
            var own = (Representative(route.Class)?.AIController as HumanAIController)?.PathSteering?.PathFinder;
            var a = Anchor(fromHull);
            var b = Anchor(toHull);
            if (own == null || a == null || b == null) { return false; }
            cached = route.Length / speed + route.Doors * Weights.Default.DoorSeconds;
            finder ??= new PathFinder(WayPoint.WayPointList.FindAll(wp => wp.SpawnType == SpawnType.Path), isCharacter: true);
            finder.GetNodePenalty = own.GetNodePenalty;
            finder.GetSingleNodePenalty = own.GetSingleNodePenalty;
            // As Search sets them (the host is the start anchor's sub, the outside penalty by the route's class).
            var host = a.Submarine;
            finder.InsideSubmarine = host != null && !(host.Info?.IsRuin ?? false);
            finder.ApplyPenaltyToOutsideNodes = host != null && route.Class == Plain;
            var end = Submarine.GetRelativeSimPosition(b.SimPosition, host, b.Submarine);
            SteeringPath path;
            Querying = true;
            try { path = Compat.FindPath(finder, a.SimPosition, end, host, null, null, fromHull); }
            finally { Querying = false; }
            if (path == null || path.Unreachable) { return false; }
            fresh = path.TotalLength / speed + DoorsOn(path) * Weights.Default.DoorSeconds;
            Note((route.From, route.To, route.Class), cached, fresh);
            return true;
        }

        /// <summary>Percent the cached walk may differ from the fresh one (the live check's 25 %).</summary>
        private const int MissPercent = 25;
        /// <summary>Seconds the cached walk may differ from the fresh one at least (the live check's 2 s).</summary>
        private const int MissSlackSeconds = 2;
        /// <summary>2.22.10 (selfcheck-11, APPROX A-10.11): misses in a row after which a room pair's route is dropped and searched again.</summary>
        internal const int MissesToDrop = 3;
        /// <summary>Seconds between two audits (one compared route each, while bots hold leases).</summary>
        private const double AuditGap = 30;
        /// <summary>Misses in a row per room pair and class (cleared with the routes).</summary>
        private static Dictionary<(int, int, byte), int> misses => Mine.misses;
        /// <summary>The next audit's game time.</summary>
        private static ref double nextAudit => ref Mine.nextAudit;
        /// <summary>The lease table index the next audit starts at (round-robin).</summary>
        private static ref int auditAt => ref Mine.auditAt;
        /// <summary>Routes dropped this round after <see cref="MissesToDrop"/> misses in a row.</summary>
        internal static int Dropped { get => Mine.Dropped; private set => Mine.Dropped = value; }
        /// <summary>Comparisons with vanilla made this round (the audit and the live check).</summary>
        internal static int Compared { get => Mine.Compared; private set => Mine.Compared = value; }

        /// <summary>
        /// Counts one comparison: a miss (off by more than <see cref="MissPercent"/> % and <see cref="MissSlackSeconds"/> s)
        /// adds to the pair's run, a match ends it; the <see cref="MissesToDrop"/>-th miss in a row drops the route (the next
        /// query searches it again, with the current doors and penalties).
        /// </summary>
        private static void Note((int, int, byte) key, float cached, float fresh)
        {
            Compared++;
            bool off = Math.Abs(cached - fresh) > Math.Max(fresh * MissPercent / 100, MissSlackSeconds);
            if (!off) { misses.Remove(key); return; }
            misses.TryGetValue(key, out int run);
            if (++run < MissesToDrop) { misses[key] = run; return; }
            misses.Remove(key);
            routes.Remove(key);
            Dropped++;
        }

        /// <summary>
        /// 2.22.10 (selfcheck-11): every <see cref="AuditGap"/> s one leased bot's cached walk to its work's room is compared
        /// with vanilla (<see cref="Verify"/>), round-robin over the lease table, so a persistently-off pair is dropped within
        /// a few minutes rather than only by the round's live check. One search per audit, inside the pump's frame budget.
        /// </summary>
        private static void Audit(double now)
        {
            if (!Cadence.Due(ref nextAudit, now, AuditGap)) { return; }
            var table = Leases.Table;
            for (int tried = 0; tried < table.Count; tried++)
            {
                var lease = table[(auditAt + tried) % table.Count];
                var bot = lease?.Bot;
                if (bot == null || bot.IsPlayer || lease.Offer.SiteHull <= 0 || bot.CurrentHull == null || bot.CurrentHull.ID == lease.Offer.SiteHull) { continue; }
                if (Leases.HullOf(lease.Offer.SiteHull) is not Hull site) { continue; }
                auditAt = (auditAt + tried + 1) % Math.Max(1, table.Count);
                long started = Perf.Now();
                Verify(bot, site, out _, out _);
                frameTicks += Perf.Now() - started;
                frameSearches++;
                return;
            }
        }

        /// <summary>Forgets the misses (the routes were dropped).</summary>
        private static void ClearMisses() => misses.Clear();

        /// <summary>Round start: the audit's clock and counters from zero.</summary>
        private static void ResetAudit()
        {
            misses.Clear();
            nextAudit = 0;
            auditAt = 0;
            Dropped = Compared = 0;
        }

        /// <summary>Closed doors on a path.</summary>
        private static int DoorsOn(SteeringPath path)
        {
            int n = 0;
            foreach (var wp in path.Nodes) { if (wp.ConnectedDoor is Door door && !door.IsOpen) { n++; } }
            return n;
        }
    }
}
