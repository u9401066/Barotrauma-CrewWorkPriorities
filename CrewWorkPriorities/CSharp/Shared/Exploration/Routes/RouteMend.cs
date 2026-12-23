using Barotrauma;
using Barotrauma.Items.Components;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 地點路網 (2.23.1, &lt;Sites mend offisland&gt;): the waypoints of a site (a beacon station, wreck, ruin or hostile outpost)
    /// that hang together with nothing. Vanilla starts a search at the first point it can see within 2 m; when that point belongs
    /// to such an island every search is unreachable (12-22: an escort in a beacon station's crew quarters stood six minutes beside
    /// a ladder, under a row of seven points joined to nothing). The graph is mended, vanilla's search stays as it is, so whatever
    /// finds the paths benefits. After the round starts, a slice per tick, every site's islands are looked at once
    /// (RouteMend.Edges.cs): each is joined to the rest by the best edge a body can take: along the floor or a ladder; else one
    /// drop down (vanilla's own penalty forbids the way back up without a ladder); else through open water, only while both ends
    /// are under water. Points of an island no foot reaches (no floor, ladder or stairs within a body's height) are closed while
    /// they are dry, with vanilla's own ObstructedConnections. Only levels' own subs are touched, never one of ours or anything
    /// that is saved, and all of it is undone at the round's end. Off the islands that stay: RouteMend.OffIsland.cs.
    /// </summary>
    internal static partial class RouteMend
    {
        internal static Module Register() => new Module("地點路網")
        {
            Tick = (m, c) => Update(),
            Reset = Reset,
            Patches = p => p.Patch(typeof(IndoorsSteeringManager), "CalculateSteeringSeek", typeof(RouteMend), prefix: nameof(SeekPrefix), postfix: nameof(SeekPostfix))
        };

        /// <summary>Seconds after the round's start before the first look (the level's subs are placed and flooded by then).</summary>
        private const double Settle = 5.0;
        /// <summary>How often new sites are looked for.</summary>
        private const double LookInterval = 15.0;
        /// <summary>How often the edges that need water are opened or closed.</summary>
        private const double WaterInterval = 3.0;
        /// <summary>One tick's share of the work.</summary>
        private const double SliceMs = 1.0;

        /// <summary>How a mended edge is taken.</summary>
        internal enum Way { None, Walk, Ladder, Drop, Swim }

        /// <summary>A group of a site's points joined to nothing else, with at least one of them in a room.</summary>
        private sealed class Island
        {
            public Submarine Site;
            public List<WayPoint> Points;
            /// <summary>The edge that joins it (<see cref="Way.None"/>: it could not be joined).</summary>
            public Way By;
            public Gate Joint;
            /// <summary>Not joined to the rest right now: no edge, or one that needs water while it is dry.</summary>
            public bool Cut => By == Way.None || (Joint != null && Joint.Shut);
        }

        /// <summary>An edge open only while the ends that need it are under water.</summary>
        private sealed class Gate
        {
            public WayPoint A, B;
            public bool NeedA, NeedB;
            /// <summary>Closed by us right now.</summary>
            public bool Shut;
        }

        private static readonly HashSet<Submarine> seen = new HashSet<Submarine>();
        private static readonly List<Island> islands = new List<Island>();
        private static readonly List<Gate> gates = new List<Gate>();
        /// <summary>The edges added (from the island's point to the other's), to be taken away again.</summary>
        private static readonly List<(WayPoint From, WayPoint To, Way By)> added = new List<(WayPoint, WayPoint, Way)>();
        private static readonly Dictionary<WayPoint, Island> islandOf = new Dictionary<WayPoint, Island>();
        private static IEnumerator<int> work;
        private static double nextLook, nextWater;
        private static int sites, found, floating;

        /// <summary>A new round, or CWP is unloaded: the last one's subs are gone with their points; whatever is left is undone.</summary>
        private static void Reset()
        {
            Undo();
            ResetOffIsland();
            nextLook = nextWater = 0.0;
        }

        /// <summary>The round ends (LuaCs "roundEnd", before the save and before the level goes): the graph as the level made it.</summary>
        internal static void RoundEnding() => Undo();

        private static void Undo()
        {
            work = null;
            foreach (var g in gates)
            {
                if (g.Shut) { Open(g); }
            }
            foreach (var (from, to, _) in added)
            {
                if (!from.Removed && !to.Removed) { from.RemoveConnectionTo(to); }
            }
            gates.Clear();
            added.Clear();
            islands.Clear();
            islandOf.Clear();
            seen.Clear();
            sites = found = floating = 0;
        }

        /// <summary>
        /// A sub whose points may be changed: a site of the level's own. A player's sub (an undocked shuttle, a respawn shuttle),
        /// anything on our team and anything joined to our sub is out: their links are written into the save (WayPoint.Save).
        /// </summary>
        private static bool Mendable(Submarine sub)
        {
            var main = Submarine.MainSub;
            return main != null && sub?.Info != null && WorldState.IsSite(sub) && sub.Info.Type != SubmarineType.Player && sub.TeamID != main.TeamID &&
                !HomeScope.IsHome(sub) && !sub.IsConnectedTo(main);
        }

        private static void Update()
        {
            if (!Config.Enabled || !Config.IsAuthority) { return; }
            if (!Travel.Settings.Mend)
            {
                if (seen.Count > 0) { Undo(); }
                return;
            }
            double now = GameClock.Now;
            // R20 hold: the level's first seconds
            if (now - WorldState.RoundStart < Settle || Submarine.Unloading) { return; }
            if (Cadence.Due(ref nextWater, now, WaterInterval)) { Water(); }
            if (work == null)
            {
                if (nextLook != 0.0 && now < nextLook) { return; } // R20 hold: the sites are looked for again
                nextLook = now + LookInterval;
                var site = Submarine.Loaded.FirstOrDefault(s => !seen.Contains(s) && Mendable(s));
                if (site == null) { return; }
                seen.Add(site);
                work = Mend(site);
            }
            long end = Stopwatch.GetTimestamp() + (long)(Stopwatch.Frequency * SliceMs / 1000.0);
            try
            {
                while (Stopwatch.GetTimestamp() < end)
                {
                    if (work.MoveNext()) { continue; }
                    work = null;
                    // The next site at once.
                    nextLook = 0.0;
                    break;
                }
            }
            catch (Exception e)
            {
                // The site keeps the edges made so far; the others are still looked at.
                work = null;
                ModLog.Error("RouteMend.Mend", e);
            }
        }

        /// <summary>One site, a step at a time: its islands, their edges, the points out of reach.</summary>
        private static IEnumerator<int> Mend(Submarine site)
        {
            var points = WayPoint.WayPointList.Where(w => w.Submarine == site && w.SpawnType == SpawnType.Path && !w.Removed && !w.IsDisabled).ToList();
            var groups = Groups(points);
            yield return 0;
            // The rest of the site: the group with the most points in rooms (a ring of points around the hull can be a group too).
            groups.Sort((a, b) => b.Count(InRoom).CompareTo(a.Count(InRoom)));
            var loose = groups.Skip(1).Where(g => g.Any(InRoom)).Select(g => new Island { Site = site, Points = g }).ToList();
            sites++;
            if (loose.Count == 0) { yield break; }
            var map = new Survey(site);
            var rest = groups[0];
            var stands = new Dictionary<WayPoint, bool>();
            foreach (var w in points)
            {
                stands[w] = map.Stands(w);
                yield return 0;
            }
            var pending = new List<Island>(loose);
            // The dry ways first, for every island and again while one more gets joined (an island can join through another); then the wet ones.
            foreach (bool wet in new[] { false, true })
            {
                for (bool again = true; again && pending.Count > 0;)
                {
                    again = false;
                    foreach (var island in pending.ToList())
                    {
                        var best = new Best();
                        foreach (var from in island.Points)
                        {
                            if (!InRoom(from)) { continue; }
                            map.Look(from, rest, stands, wet, best);
                            yield return 0;
                        }
                        if (best.By == Way.None) { continue; }
                        Join(island, best);
                        rest = new List<WayPoint>(rest);
                        rest.AddRange(island.Points);
                        pending.Remove(island);
                        again = true;
                        yield return 0;
                    }
                }
            }
            int out_ = 0;
            foreach (var island in loose)
            {
                islands.Add(island);
                foreach (var w in island.Points)
                {
                    islandOf[w] = island;
                    if (!stands[w] && InRoom(w)) { out_++; }
                }
                GateLoose(island, stands);
            }
            found += loose.Count;
            floating += out_;
            Water();
            Say(site, loose, out_);
        }

        private static void Join(Island island, Best best)
        {
            island.By = best.By;
            best.From.ConnectTo(best.To);
            added.Add((best.From, best.To, best.By));
            if (best.By == Way.Swim)
            {
                island.Joint = new Gate { A = best.From, B = best.To, NeedA = true, NeedB = true };
                gates.Add(island.Joint);
            }
        }

        /// <summary>The island's own edges at a point no foot reaches: only under water.</summary>
        private static void GateLoose(Island island, Dictionary<WayPoint, bool> stands)
        {
            foreach (var w in island.Points)
            {
                foreach (var next in w.linkedTo.OfType<WayPoint>().ToList())
                {
                    if (!stands.TryGetValue(next, out bool other)) { continue; }
                    bool here = stands[w];
                    if ((here && other) || gates.Any(g => (g.A == w && g.B == next) || (g.A == next && g.B == w))) { continue; }
                    gates.Add(new Gate { A = w, B = next, NeedA = !here, NeedB = !other });
                }
            }
        }

        private static bool InRoom(WayPoint w) => w.CurrentHull != null;

        /// <summary>Opens and closes the edges that need water. Vanilla skips an obstructed edge, and a point with no other one, at once.</summary>
        private static void Water()
        {
            foreach (var g in gates)
            {
                bool open = !g.A.Removed && !g.B.Removed && (!g.NeedA || g.A.IsInWater) && (!g.NeedB || g.B.IsInWater);
                if (open && g.Shut) { Open(g); }
                else if (!open && !g.Shut && !g.A.ObstructedConnections.Contains(g.B))
                {
                    g.A.ObstructedConnections.Add(g.B);
                    g.B.ObstructedConnections.Add(g.A);
                    g.Shut = true;
                }
            }
        }

        private static void Open(Gate g)
        {
            g.A.ObstructedConnections.Remove(g.B);
            g.B.ObstructedConnections.Remove(g.A);
            g.Shut = false;
        }

        /// <summary>The points in groups that hang together (a link counts both ways, as vanilla's path finder reads it).</summary>
        private static List<List<WayPoint>> Groups(List<WayPoint> points)
        {
            var next = points.ToDictionary(w => w, w => new List<WayPoint>());
            foreach (var w in points)
            {
                foreach (var other in w.linkedTo.OfType<WayPoint>())
                {
                    if (!next.TryGetValue(other, out var back)) { continue; }
                    next[w].Add(other);
                    back.Add(w);
                }
            }
            var groups = new List<List<WayPoint>>();
            var known = new HashSet<WayPoint>();
            foreach (var w in points)
            {
                if (!known.Add(w)) { continue; }
                var group = new List<WayPoint> { w };
                for (int i = 0; i < group.Count; i++)
                {
                    foreach (var other in next[group[i]])
                    {
                        if (known.Add(other)) { group.Add(other); }
                    }
                }
                groups.Add(group);
            }
            return groups;
        }

        private static string Words(Way by) => by switch
        {
            Way.Walk => "走得過去",
            Way.Ladder => "爬梯子",
            Way.Drop => "往下跳",
            Way.Swim => "淹水時游過去",
            _ => "接不上"
        };

        private static string Tally(IEnumerable<Way> ways) =>
            string.Join("、", ways.GroupBy(w => w).OrderBy(g => g.Key).Select(g => $"{Words(g.Key)} {g.Count()}"));

        private static void Say(Submarine site, List<Island> loose, int out_)
        {
            Log.Key(LogArea.Movement, $"[CWP 路網] {site.Info?.Name}：{loose.Count} 組路點和其他路不相連 → {Tally(loose.Select(i => i.By))}" +
                (out_ > 0 ? $"｜{out_} 個點懸空（腳下沒有地板、梯子），沒淹水時不用" : ""));
            foreach (var island in loose)
            {
                var edge = added.FirstOrDefault(a => island.Points.Contains(a.From) && a.By == island.By);
                var at = island.Points.First(InRoom);
                Log.Detail(LogArea.Movement, $"[CWP 路網] {site.Info?.Name} 的{Storage.HullName(at.CurrentHull)}：{island.Points.Count} 個點（#{at.ID}…）{Words(island.By)}" +
                    (edge.From == null ? "" : $"：#{edge.From.ID} → #{edge.To.ID}（{(edge.To.Position.X - edge.From.Position.X) / 100f:0.0}, {(edge.To.Position.Y - edge.From.Position.Y) / 100f:0.0} 公尺）"));
            }
        }

        /// <summary>For cwp_status and the round's report ("" with nothing to say).</summary>
        internal static string RoundLine()
        {
            if (sites == 0 && excluded + stepsDown + stepsLadder == 0) { return ""; }
            int left = islands.Count(i => i.By == Way.None);
            return $"地點 {sites} 個、孤立的路點 {found} 組（接上 {found - left}：{(found == left ? "無" : Tally(islands.Where(i => i.By != Way.None).Select(i => i.By)))}；接不上 {left}）、懸空的點 {floating} 個｜" +
                $"走跳下去的那段路 {dropsTaken} 次、離開孤立的點 {excluded} 次、沿著帶路的人跳下 {stepsDown} 次、爬梯子 {stepsLadder} 次";
        }

        /// <summary>For cwp_status.</summary>
        public static string Summary() => !Travel.Settings.Mend ? "地點路網：關閉" : $"地點路網：{(RoundLine() is { Length: > 0 } line ? line : "還沒有地點")}{(work != null ? "（還在看）" : "")}";
    }
}
