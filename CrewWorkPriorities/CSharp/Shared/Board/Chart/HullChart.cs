// contract 2.21.0 (base commit), filled by WP2 core-runtime: the rooms and portals of the main sub and what is docked to it
// as a HullGraph, rebuilt only when its topology version changes (at most every 2 s), with the straight-line room model
// as the fallback whenever the graph has no answer (off the sub, an unknown room).
using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The hull chart of the main sub and what is docked to it (DESIGN D.3): walking seconds between rooms from the pure
    /// <see cref="HullGraph"/>, rebuilt only when its topology changes (checked once a second by the board's tick). The
    /// one travel estimate every 2.21 feature uses instead of its own (Gunnery.Distance, Dispatch's, MedicDuty's).
    /// </summary>
    internal static partial class HullChart
    {
        /// <summary>Seconds added for a plain traveller whose start or end room has a known hostile in it (a query cost, not topology).</summary>
        public const float HostileSeconds = 10f;
        /// <summary>A door-less opening narrower than this (pixels) can't be walked through (a hole in a wall).</summary>
        public const float NarrowGap = 50f;
        /// <summary>Seconds between two rebuilds at least.</summary>
        public const double RebuildGap = 2.0;

        /// <summary>
        /// 2.22.8 (C0, SPEC-2.22.8 §3.5): whether a walker in the hull can open and pass the door (its button on that side). Set
        /// in App/Wiring.cs to Doorways.OpenableFrom (K2 fills the rule; true with &lt;BoardFixes doorboard="false"&gt;). The
        /// default, true, is the side-unaware chart of 2.22.7.
        /// </summary>
        internal static Func<Door, Hull, bool> DoorSide = (door, hull) => true;

        /// <summary>The graph in use.</summary>
        private static HullGraph graph = HullGraph.Empty;
        /// <summary>The rooms the graph knows (their chart keys, <see cref="KeyOf"/>: entity ids, or 8S-3's own keys).</summary>
        private static readonly HashSet<int> known = new HashSet<int>();
        /// <summary>The subs in the chart (the main sub and what is docked to it), refreshed every check.</summary>
        private static readonly List<Submarine> subs = new List<Submarine>();
        /// <summary>The topology signature the graph was built from.</summary>
        private static int builtSignature;
        /// <summary>When it was last built.</summary>
        private static double lastBuild = double.NegativeInfinity;
        /// <summary>Rebuilds this round.</summary>
        private static int version;
        /// <summary>The round-start line was said.</summary>
        private static bool announced;

        /// <summary>The chart failed this round: every query uses the straight-line model (said once, no retry every second).</summary>
        private static bool broken;

        /// <summary>
        /// Checks the topology and rebuilds when it changed (the board's tick, whatever the board's mode). An exception
        /// leaves the straight-line model for the round with one red line: it never counts against the board (the chart runs
        /// with the board off too) and never repeats every second.
        /// </summary>
        public static void Refresh()
        {
            if (broken) { return; }
            try { RefreshNow(); }
            catch (Exception e)
            {
                ModLog.Error("海圖", e);
                Reset();
                broken = true;
                Journal.Problem($"海圖出錯，本回合改用直線距離：{e.GetType().Name} {e.Message}");
            }
        }

        /// <summary>The check and rebuild itself.</summary>
        private static void RefreshNow()
        {
            var main = Submarine.MainSub;
            if (main == null)
            {
                if (graph != HullGraph.Empty) { Reset(); }
                return;
            }
            subs.Clear();
            foreach (var s in main.GetConnectedSubs()) { subs.Add(s); }
            if (!subs.Contains(main)) { subs.Add(main); }
            Docking();
            int signature = Signature();
            if (graph != HullGraph.Empty && signature == builtSignature) { return; }
            double now = Timing.TotalTime;
            if (graph != HullGraph.Empty && now - lastBuild < RebuildGap) { return; }
            Build(main, signature, now);
        }

        /// <summary>The chart's version (changes on every rebuild).</summary>
        public static int Version => graph.Version;

        /// <summary>The current graph (the empty one before the first build or without a sub).</summary>
        public static HullGraph Graph => graph;

        /// <summary>
        /// Walking seconds for <paramref name="who"/> from where it stands to <paramref name="to"/>'s centre (+infinity: no way
        /// for it). 2.22.2 (&lt;BoardFixes paths&gt;): vanilla's own route when the path cache knows it (walking speed), the
        /// graph's model until then (APPROX A10).
        /// </summary>
        public static float Seconds(Character who, Hull to) => Seconds(who, to, running: false, out _);

        /// <summary>
        /// <see cref="Seconds(Character, Hull)"/> at the bot's running speed when <paramref name="running"/> (2.22.2 review fix,
        /// APPROX A7: the board's Life and Ship appraisals run, as the shared appraisal of WorkBoard.Cells does).
        /// <paramref name="exact"/>: the path cache answered (vanilla's route), not the graph's model.
        /// </summary>
        public static float Seconds(Character who, Hull to, bool running, out bool exact)
        {
            exact = false;
            if (who == null || to == null) { return float.PositiveInfinity; }
            var from = who.CurrentHull;
            bool suited = who.IsProtectedFromPressure;
            // 2.22.8 (8S-3, dockhulls): the path cache is keyed by entity ids; a room whose id vanilla freed is the graph's.
            float s = Fixes.Paths.On && CacheKnows(to) && CacheKnows(from) ? PathCache.Seconds(who, to.ID, running) : float.NaN;
            if (float.IsNaN(s)) { s = Query(from, who.WorldPosition, to, to.WorldPosition, suited); }
            else { exact = true; }
            return suited ? s : s + HostileCost(from, to);
        }

        /// <summary>
        /// 2.22.2: the docking structure's version: bumped when the set of subs in the chart changes (a docking or an undocking),
        /// which publishes DockingChanged (the path cache starts again). Not bumped by fires or water (those drop single
        /// routes through their events), so the cache isn't emptied every time a room's flags flip.
        /// </summary>
        public static int Structure { get; private set; }

        /// <summary>The subs' ids at the last check (the docking structure).</summary>
        private static int dockedSignature;

        /// <summary>Bumps <see cref="Structure"/> and publishes DockingChanged when the subs in the chart changed.</summary>
        private static void Docking()
        {
            // Order-free (GetConnectedSubs gives no fixed order): the count and the sum of the ids, spread.
            int signature = 17 + subs.Count;
            unchecked { foreach (var s in subs) { signature += (s.ID + 1) * 40503; } }
            if (signature == dockedSignature) { return; }
            bool first = dockedSignature == 0;
            dockedSignature = signature;
            Structure++;
            if (!first && Fixes.Events.On) { ShipEvents.Publish(ShipEventKind.DockingChanged, Submarine.MainSub?.ID ?? 0); }
        }

        /// <summary>Walking seconds between two rooms' centres for a plain traveller.</summary>
        public static float Seconds(Hull from, Hull to)
        {
            if (from == null || to == null) { return float.PositiveInfinity; }
            if (from == to) { return 0f; }
            return Query(from, from.WorldPosition, to, to.WorldPosition, suited: false) + HostileCost(from, to);
        }

        /// <summary>Walking seconds between two world points (through the rooms they are in when the chart knows both, else straight).</summary>
        public static float Seconds(Vector2 from, Vector2 to, bool suited)
        {
            Hull a = null, b = null;
            if (known.Count > 0)
            {
                a = Hull.FindHull(from, null, useWorldCoordinates: true);
                b = Hull.FindHull(to, a, useWorldCoordinates: true);
            }
            return Query(a, from, b, to, suited);
        }

        /// <summary>
        /// 2.21.3: walking seconds between two world points that never enter <paramref name="avoid"/> (+infinity: every way
        /// leads through it, or a point is in it); like <see cref="Seconds(Vector2, Vector2, bool)"/> when the chart doesn't
        /// know the rooms (the straight line, as for every query).
        /// </summary>
        public static float SecondsAvoiding(Vector2 from, Vector2 to, Hull avoid, bool suited)
        {
            Hull a = null, b = null;
            if (known.Count > 0)
            {
                a = Hull.FindHull(from, null, useWorldCoordinates: true);
                b = Hull.FindHull(to, a, useWorldCoordinates: true);
            }
            var main = Submarine.MainSub;
            if (main == null || avoid == null || a == null || b == null || !known.Contains(KeyOf(a)) || !known.Contains(KeyOf(b))) { return Query(a, from, b, to, suited); }
            var o = main.WorldPosition;
            return graph.SecondsAvoiding(KeyOf(a), from.X - o.X, from.Y - o.Y, KeyOf(b), to.X - o.X, to.Y - o.Y, KeyOf(avoid), suited);
        }

        /// <summary>Forgets the graph (round start; the next round tries the chart again).</summary>
        public static void Reset()
        {
            broken = false;
            graph = HullGraph.Empty;
            known.Clear();
            subs.Clear();
            builtSignature = 0;
            lastBuild = double.NegativeInfinity;
            version = 0;
            announced = false;
            dockedSignature = 0;
            ResetKeys();
        }

        /// <summary>The graph's answer when it knows both rooms (positions relative to the main sub, which moves as one), else straight.</summary>
        private static float Query(Hull fromHull, Vector2 from, Hull toHull, Vector2 to, bool suited)
        {
            var main = Submarine.MainSub;
            if (main != null && fromHull != null && toHull != null && known.Contains(KeyOf(fromHull)) && known.Contains(KeyOf(toHull)))
            {
                var o = main.WorldPosition;
                return graph.Seconds(KeyOf(fromHull), from.X - o.X, from.Y - o.Y, KeyOf(toHull), to.X - o.X, to.Y - o.Y, suited);
            }
            return HullGraph.Inside(to.X - from.X, to.Y - from.Y) / HullGraph.DefaultSpeed;
        }

        /// <summary>A known hostile in the start or end room costs a plain traveller <see cref="HostileSeconds"/> (once).</summary>
        private static float HostileCost(Hull from, Hull to)
        {
            var hostiles = WorldState.Intruders;
            for (int i = 0; i < hostiles.Count; i++)
            {
                var h = hostiles[i]?.CurrentHull;
                if (h != null && (h == from || h == to)) { return HostileSeconds; }
            }
            return 0f;
        }

        /// <summary>2.22.2: the room is in the chart (the main sub or what is docked to it), for the board's 1 Hz hull scan.</summary>
        internal static bool Charted(Hull h) => InChart(h);

        /// <summary>The room is part of the chart (the main sub or something docked to it).</summary>
        private static bool InChart(Hull h) => h != null && !h.Removed && h.Submarine != null && subs.Contains(h.Submarine);

        /// <summary>Burning (known to the crew) or about to crush: removed for the plain traveller.</summary>
        private static bool DeadlyPlain(Hull h) => h.LethalPressure > 0f || Burning(h);

        /// <summary>A fire the crew knows about.</summary>
        private static bool Burning(Hull h) => h.FireSources != null && h.FireSources.Count > 0 && Awareness.Known(Awareness.Kind.Fire, h);

        /// <summary>A gap between two rooms of the chart (null: not a portal).</summary>
        private static bool Portal(Gap g, out Hull a, out Hull b)
        {
            a = b = null;
            if (g == null || g.Removed || !g.IsRoomToRoom) { return false; }
            a = g.linkedTo[0] as Hull;
            b = g.linkedTo[1] as Hull;
            return InChart(a) && InChart(b);
        }

        /// <summary>A portal can be walked through: its door isn't stuck, jammed or impassable; a door-less opening is wide enough.</summary>
        private static bool Passable(Gap g)
        {
            var door = g.ConnectedDoor;
            if (door != null) { return !door.IsStuck && !door.IsJammed && !door.Impassable; }
            return g.Size >= NarrowGap;
        }

        /// <summary>
        /// 2.22.8 (C0, §3.5): a passable portal's directed passability through <see cref="DoorSide"/> (a door-less opening and
        /// an impassable portal: both the same as <paramref name="passable"/>). Bits: 1 not from a, 2 not from b (0: both ways).
        /// </summary>
        private static int Sides(Gap g, Hull a, Hull b, bool passable)
        {
            var door = g.ConnectedDoor;
            if (!passable || door == null) { return 0; }
            return (DoorSide(door, a) ? 0 : 1) | (DoorSide(door, b) ? 0 : 2);
        }

        /// <summary>The topology as one number: rooms (deadly for each traveller, over 60 % water), portals (passable), docking.</summary>
        private static int Signature()
        {
            unchecked
            {
                int h = 17;
                foreach (var hull in Hull.HullList)
                {
                    if (!InChart(hull)) { continue; }
                    int flags = (DeadlyPlain(hull) ? 1 : 0) | (Burning(hull) ? 2 : 0) | (hull.WaterPercentage > 60f ? 4 : 0);
                    h = h * 31 + KeyOf(hull) * 8 + flags;
                }
                foreach (var gap in Gap.GapList)
                {
                    if (!Portal(gap, out var a, out var b)) { continue; }
                    bool passable = Passable(gap);
                    h = h * 31 + gap.ID * 2 + (passable ? 1 : 0);
                    // 2.22.8 (C0, §3.5): a one-way door changes the topology; both ways open leaves the 2.22.7 number unchanged.
                    int sides = Sides(gap, a, b, passable);
                    if (sides != 0) { h = h * 31 + sides; }
                }
                return h;
            }
        }

        /// <summary>Builds the rooms and portals, hands them to <see cref="HullGraph.Build"/>, says the round-start line once.</summary>
        private static void Build(Submarine main, int signature, double now)
        {
            var o = main.WorldPosition;
            var rooms = new List<RoomRow>();
            var portals = new List<PortalRow>();
            known.Clear();
            foreach (var hull in Hull.HullList)
            {
                if (!InChart(hull)) { continue; }
                var p = hull.WorldPosition;
                bool burning = Burning(hull);
                rooms.Add(new RoomRow(KeyOf(hull), p.X - o.X, p.Y - o.Y, MathHelper.Clamp(hull.WaterPercentage / 100f, 0f, 1f), DeadlyPlain(hull), burning));
                known.Add(KeyOf(hull));
            }
            foreach (var gap in Gap.GapList)
            {
                if (!Portal(gap, out var a, out var b)) { continue; }
                var p = gap.WorldPosition;
                bool passable = Passable(gap);
                int sides = Sides(gap, a, b, passable);
                portals.Add(new PortalRow(KeyOf(a), KeyOf(b), p.X - o.X, p.Y - o.Y, gap.ConnectedDoor != null, passable, passable && (sides & 1) == 0, passable && (sides & 2) == 0));
            }
            CheckKeys();
            builtSignature = signature;
            lastBuild = now;
            version++;
            graph = HullGraph.Build(rooms.ToArray(), portals.ToArray(), version);
            if (!announced)
            {
                announced = true;
                Journal.Note(Journal.Board, Announcement(main, rooms.Count, portals.Count));
            }
            else { Journal.Verbose(Journal.Board, $"海圖重建（第 {version} 次）：房間 {rooms.Count}、通道 {portals.Count}"); }
        }

        /// <summary>"海圖：房間 31、通道 48，船內每間都走得到" or the rooms a plain traveller can't reach from the main sub's best-connected room.</summary>
        private static string Announcement(Submarine main, int roomCount, int portalCount)
        {
            int from = 0, most = -1;
            var degree = new Dictionary<int, int>();
            foreach (var p in graph.Portals)
            {
                degree[p.A] = degree.TryGetValue(p.A, out int n) ? n + 1 : 1;
                degree[p.B] = degree.TryGetValue(p.B, out n) ? n + 1 : 1;
            }
            foreach (var hull in Hull.HullList)
            {
                if (hull.Submarine != main || !known.Contains(KeyOf(hull))) { continue; }
                int d = degree.TryGetValue(KeyOf(hull), out int n) ? n : 0;
                if (d > most) { most = d; from = KeyOf(hull); }
            }
            var lost = from == 0 ? new List<int>() : graph.Unreachable(from);
            if (lost.Count == 0) { return $"海圖：房間 {roomCount}、通道 {portalCount}，船內每間都走得到"; }
            var names = new List<string>();
            foreach (int id in lost)
            {
                if (names.Count >= 5) { break; }
                names.Add(HullOfKey(id) is Hull h ? RoomName(h) : $"#{id}");
            }
            return $"海圖：房間 {roomCount}、通道 {portalCount}；走不到的 {lost.Count} 間：{string.Join("、", names)}{(lost.Count > names.Count ? "…" : "")}";
        }

        /// <summary>A room's name as the game shows it.</summary>
        internal static string RoomName(Hull h)
        {
            if (h == null) { return "船外"; }
            string name = h.DisplayName?.Value;
            return string.IsNullOrEmpty(name) ? h.RoomName ?? $"#{h.ID}" : name;
        }
    }
}
