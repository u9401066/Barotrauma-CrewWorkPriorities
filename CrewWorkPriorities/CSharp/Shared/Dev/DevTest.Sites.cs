using Barotrauma;
using Barotrauma.Items.Components;
using FarseerPhysics;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Exploring with several escorts: wrecks, beacon stations, ruins, outposts. "cwp:site ..." decides what the next
    /// round has (the same fields the client's forcewreck / forcebeaconstation commands set; a dedicated server doesn't
    /// have those commands), "cwp:sites" lists what is there, "cwp:scenario explore ..." walks a team through one.
    /// </summary>
    internal static partial class DevTest
    {
        /// <summary>site wreck|beacon|ruin|off [name] [thalamus]: what the next round's level has.</summary>
        private static void ForceSite(string[] parts)
        {
            string kind = parts.Length > 1 ? parts[1] : "";
            string wanted = parts.Skip(2).FirstOrDefault(p => p != "thalamus");
            SubmarineInfo Find(Func<SubmarineInfo, bool> type) => SubmarineInfo.SavedSubmarines.Where(type)
                .Where(s => wanted == null || s.Name.Contains(wanted, StringComparison.OrdinalIgnoreCase)).OrderBy(s => s.Name).FirstOrDefault();
            switch (kind)
            {
                case "wreck":
                    LevelData.ConsoleForceWreck = Find(s => s.IsWreck);
                    LevelData.ForceThalamus = parts.Contains("thalamus") ? LevelData.ThalamusSpawn.Forced : LevelData.ThalamusSpawn.Disabled;
                    Log($"下一回合的沉船：{LevelData.ConsoleForceWreck?.Name ?? "找不到"}（Thalamus {LevelData.ForceThalamus}）｜可選：{string.Join("、", SubmarineInfo.SavedSubmarines.Where(s => s.IsWreck).Select(s => s.Name))}");
                    break;
                case "beacon":
                    LevelData.ConsoleForceBeaconStation = Find(s => s.IsBeacon);
                    Log($"下一回合的信標站：{LevelData.ConsoleForceBeaconStation?.Name ?? "找不到"}｜可選：{string.Join("、", SubmarineInfo.SavedSubmarines.Where(s => s.IsBeacon).Select(s => s.Name))}");
                    break;
                case "ruin":
                    foreach (var p in LevelGenerationParams.LevelParams)
                    {
                        p.RuinCount = p.MinRuinCount = p.MaxRuinCount = 1;
                        p.RuinSpawnProbability = 1f;
                    }
                    Log("下一回合會有一座遺跡");
                    break;
                default:
                    LevelData.ConsoleForceWreck = LevelData.ConsoleForceBeaconStation = null;
                    LevelData.ForceThalamus = LevelData.ThalamusSpawn.Random;
                    Log("不指定沉船和信標站（遺跡的數量要重開伺服器才會還原）");
                    break;
            }
        }

        private static Submarine Site(string kind) => kind switch
        {
            "wreck" => Level.Loaded?.Wrecks?.FirstOrDefault(),
            "beacon" => Level.Loaded?.BeaconStation,
            "ruin" => Level.Loaded?.Ruins?.FirstOrDefault()?.Submarine,
            "outpost" => Level.Loaded?.StartOutpost ?? Level.Loaded?.EndOutpost,
            "ours" => Submarine.MainSub,
            _ => null
        };

        private static string SitesReport()
        {
            var sb = new System.Text.StringBuilder($"地點（主艦 {Submarine.MainSub?.Info?.Name}）：");
            foreach (var kind in new[] { "wreck", "beacon", "ruin", "outpost" })
            {
                var site = Site(kind);
                if (site == null) { sb.Append($"\n  {kind}：沒有"); continue; }
                var hulls = Hull.HullList.Where(h => h.Submarine == site).ToList();
                var items = Item.ItemList.Where(i => i.Submarine == site && !i.Removed).ToList();
                var doors = items.Select(i => i.GetComponent<Door>()).Where(d => d != null).ToList();
                var nodes = WayPoint.WayPointList.Where(w => w.Submarine == site && w.CurrentHull != null).ToList();
                sb.Append($"\n  {kind}：{site.Info?.Name}，隊伍 {site.TeamID}，離主艦 {Vector2.Distance(site.WorldPosition, Submarine.MainSub.WorldPosition) / 100f:0} 公尺，深度 {Level.Loaded.GetRealWorldDepth(site.WorldPosition.Y):0}；" +
                    $"{hulls.Count} 個房間（積水過半 {hulls.Count(h => h.WaterPercentage > 50f)}、致命水壓 {hulls.Count(h => h.LethalPressure > 0f)}、起火 {hulls.Count(h => h.FireSources.Count > 0)}），" +
                    $"{nodes.Count} 個路點（最大的一塊 {Largest(nodes).Count}），門 {doors.Count}（關著 {doors.Count(d => !d.IsOpen && !d.IsBroken)}、卡死 {doors.Count(d => d.IsStuck || d.IsJammed)}），" +
                    $"對外開口 {hulls.Count(h => AIObjectiveLeaveSub.SeaGap(h, holes: true) != null)} 個房間（能通到外海 {hulls.Count(LeadsOut)}），砲塔 {items.Count(i => i.GetComponent<Turret>() != null)}");
                var others = items.Where(i => i.Components.Any(c => c.GetType().Name is "ElectricalDischarger" or "TriggerComponent" or "Explosive" or "MotionSensor" or "Turret" or "Reactor" or "Sonar" or "PowerTransfer"))
                    .GroupBy(i => $"{i.Prefab.Identifier}").OrderByDescending(g => g.Count()).Take(14).Select(g => $"{g.Key}×{g.Count()}");
                sb.Append($"\n     裝置：{string.Join("、", others)}");
                var monsters = Character.CharacterList.Where(c => !c.Removed && !c.IsDead && c.Submarine == site && HomeScope.HostileHere(c)).GroupBy(c => c.SpeciesName).Select(g => $"{g.Key}×{g.Count()}");
                sb.Append($"\n     敵對：{string.Join("、", monsters)}");
            }
            return sb.ToString();
        }

        /// <summary>
        /// park kind: our sub next to the site, as a player would leave it (the nearest place with open water around it
        /// and in sight of one of the site's ways in), held there.
        /// </summary>
        private static void Park(string kind)
        {
            var sub = Submarine.MainSub;
            var site = Site(kind);
            if (sub == null || site == null) { Log($"沒有 {kind}", Color.Orange); return; }
            Rectangle b = sub.Borders;
            float halfW = b.Width / 2f + 300f, halfH = b.Height / 2f + 300f;
            Vector2 middle = new Vector2(b.X + b.Width / 2f, b.Y - b.Height / 2f);
            var steps = Hull.HullList.Where(h => h.Submarine == site && LeadsOut(h)).Select(h => Doorstep(h, 600f)).Where(p => p != null).Select(p => p.Value).ToList();
            bool Free(Vector2 centre)
            {
                for (int x = -4; x <= 4; x++)
                {
                    for (int y = -4; y <= 4; y++)
                    {
                        Vector2 p = centre + new Vector2(x / 4f * halfW, y / 4f * halfH);
                        if (p.Y > Level.Loaded.Size.Y || Level.Loaded.IsPositionInsideWall(p)) { return false; }
                    }
                }
                return Submarine.Loaded.All(s => s == sub || sub.IsConnectedTo(s) ||
                    Math.Abs(s.WorldPosition.X - centre.X) > (s.Borders.Width / 2f + halfW) || Math.Abs(s.WorldPosition.Y - centre.Y) > (s.Borders.Height / 2f + halfH));
            }
            var places = new List<(Vector2 Centre, float Distance, Vector2 Step)>();
            for (float x = site.WorldPosition.X - 14000f; x <= site.WorldPosition.X + 14000f; x += 500f)
            {
                for (float y = site.WorldPosition.Y - 10000f; y <= site.WorldPosition.Y + 10000f; y += 500f)
                {
                    Vector2 centre = new Vector2(x, y);
                    if (steps.Count == 0) { continue; }
                    Vector2 step = steps.OrderBy(s => Vector2.DistanceSquared(s, centre)).First();
                    if (Free(centre)) { places.Add((centre, Vector2.Distance(step, centre), step)); }
                }
            }
            // Connected with the way in by open water (the hull isn't there yet: from its middle).
            var place = places.OrderBy(p => p.Distance).Where((p, i) => i % 8 == 0).Take(40).FirstOrDefault(p => OpenWater(p.Centre, p.Step) != null);
            if (place.Distance <= 0f) { Log($"{kind} 附近沒有停得下主艦、又有水路相通的地方（試過 {Math.Min(places.Count / 8 + 1, 40)} 個）", Color.Orange); return; }
            Vector2 at = place.Centre;
            float bestDistance = place.Distance;
            sub.SetPosition(at - middle);
            sub.Velocity = Vector2.Zero;
            Submarine.LockX = Submarine.LockY = true;
            Log($"主艦停到 {kind} 旁邊：離最近的入口 {bestDistance / 100f:0} 公尺（主艦 {b.Width / 100f:0}x{b.Height / 100f:0} 公尺）");
        }

        /// <summary>The shortest way through open water (2 m steps, around rock and every hull), a point about every metre.</summary>
        private static List<Vector2> OpenWater(Vector2 from, Vector2 to)
        {
            const float Cell = 200f;
            bool Ray(Vector2 a, Vector2 b) => Submarine.PickBody(ConvertUnits.ToSimUnits(a), ConvertUnits.ToSimUnits(b), collisionCategory: Physics.CollisionWall | Physics.CollisionLevel) == null;
            // Wide enough for a diver.
            bool Free(Vector2 a, Vector2 b)
            {
                if (!Ray(a, b)) { return false; }
                Vector2 side = Vector2.Normalize(new Vector2(a.Y - b.Y, b.X - a.X)) * 50f;
                return Ray(a + side, b + side) && Ray(a - side, b - side);
            }
            Vector2 At((int X, int Y) c) => from + new Vector2(c.X, c.Y) * Cell;
            var cost = new Dictionary<(int, int), float> { [(0, 0)] = 0f };
            var previous = new Dictionary<(int, int), (int, int)>();
            var done = new HashSet<(int, int)>();
            var queue = new PriorityQueue<(int X, int Y), float>();
            queue.Enqueue((0, 0), 0f);
            while (queue.TryDequeue(out var cell, out _) && done.Count < 8000)
            {
                if (!done.Add(cell)) { continue; }
                Vector2 here = At(cell);
                if (Vector2.Distance(here, to) < Cell * 1.5f && Free(here, to))
                {
                    var points = new List<Vector2> { to };
                    for (var c = cell; ; c = previous[c])
                    {
                        points.Add(At(c));
                        if (!previous.ContainsKey(c)) { break; }
                    }
                    points.Reverse();
                    var dense = new List<Vector2>();
                    for (int i = 1; i < points.Count; i++)
                    {
                        dense.Add(points[i - 1]);
                        dense.Add((points[i - 1] + points[i]) / 2f);
                    }
                    dense.Add(to);
                    return dense;
                }
                for (int dx = -1; dx <= 1; dx++)
                {
                    for (int dy = -1; dy <= 1; dy++)
                    {
                        var next = (cell.X + dx, cell.Y + dy);
                        if ((dx == 0 && dy == 0) || done.Contains(next)) { continue; }
                        Vector2 there = At(next);
                        float total = cost[cell] + Vector2.Distance(here, there);
                        if (cost.TryGetValue(next, out float known) && known <= total) { continue; }
                        if (Level.Loaded.IsPositionInsideWall(there) || !Free(here, there) || Hull.FindHull(there, null, useWorldCoordinates: true) != null) { continue; }
                        cost[next] = total;
                        previous[next] = cell;
                        queue.Enqueue(next, total + Vector2.Distance(there, to));
                    }
                }
            }
            return null;
        }

        /// <summary>Through the level's waypoints from next to our sub to the place (as if the team had swum it).</summary>
        private static List<Vector2> SwimRoute(Vector2 to)
        {
            var sub = Submarine.MainSub;
            var exit = Hull.HullList.Where(h => h.Submarine == sub && Escort.IsExit(h) && AIObjectiveLeaveSub.SeaGap(h) != null)
                .OrderBy(h => Vector2.DistanceSquared(h.WorldPosition, to)).FirstOrDefault();
            if (exit == null) { return new List<Vector2>(); }
            var gap = AIObjectiveLeaveSub.SeaGap(exit);
            Vector2 outward = gap.IsHorizontal ? new Vector2(Math.Sign(gap.WorldPosition.X - exit.WorldPosition.X), 0f) : new Vector2(0f, Math.Sign(gap.WorldPosition.Y - exit.WorldPosition.Y));
            Vector2 from = gap.WorldPosition + outward * 300f;
            if (OpenWater(from, to) is List<Vector2> swim)
            {
                float length = 0f;
                for (int i = 1; i < swim.Count; i++) { length += Vector2.Distance(swim[i - 1], swim[i]); }
                Log($"從主艦 {Storage.HullName(exit)} 外面到起點：繞過岩壁和船殼，約 {length / 100f:0} 公尺（直線 {Vector2.Distance(from, to) / 100f:0}）");
                return swim;
            }
            var nodes = WayPoint.WayPointList.Where(w => !w.Removed && w.Submarine == null && Hull.FindHull(w.WorldPosition, null, useWorldCoordinates: true) == null).ToList();
            bool Open(Vector2 a, Vector2 b) => Submarine.CheckVisibility(ConvertUnits.ToSimUnits(a), ConvertUnits.ToSimUnits(b), ignoreLevel: false, ignoreSubs: false, ignoreSensors: true) == null;
            List<WayPoint> Near(Vector2 p) => nodes.OrderBy(w => Vector2.DistanceSquared(w.WorldPosition, p)).Take(60).Where(w => Open(p, w.WorldPosition)).Take(4).ToList();
            var goals = new HashSet<WayPoint>(Near(to));
            var starts = Near(from);
            var cost = starts.ToDictionary(w => w, w => Vector2.Distance(w.WorldPosition, from));
            var previous = new Dictionary<WayPoint, WayPoint>();
            var queue = new PriorityQueue<WayPoint, float>(starts.Select(w => (w, cost[w])));
            WayPoint end = null;
            while (end == null && queue.TryDequeue(out var node, out float length))
            {
                if (length > cost[node]) { continue; }
                if (goals.Contains(node)) { end = node; break; }
                foreach (var n in node.linkedTo.OfType<WayPoint>().Where(n => !n.Removed && n.Submarine == null))
                {
                    float d = length + Vector2.Distance(node.WorldPosition, n.WorldPosition);
                    if (cost.TryGetValue(n, out float known) && known <= d) { continue; }
                    cost[n] = d;
                    previous[n] = node;
                    queue.Enqueue(n, d);
                }
            }
            if (end == null)
            {
                Log($"從主艦 {Storage.HullName(exit)} 外面到起點：沒有相連的關卡路點（主艦旁 {starts.Count} 個、地點旁 {goals.Count} 個看得到）→ 不補路線，回主艦那段不能測", Color.Orange);
                return new List<Vector2>();
            }
            var points = new List<Vector2> { to };
            for (var n = end; n != null; n = previous.TryGetValue(n, out var p) ? p : null) { points.Add(n.WorldPosition); }
            points.Add(from);
            points.Reverse();
            // A point every metre, like the recorded ones.
            var dense = new List<Vector2>();
            for (int i = 1; i < points.Count; i++)
            {
                float length = Vector2.Distance(points[i - 1], points[i]);
                for (float d = 0f; d < length; d += 100f) { dense.Add(Vector2.Lerp(points[i - 1], points[i], d / length)); }
            }
            dense.Add(to);
            Log($"從主艦 {Storage.HullName(exit)} 外面到起點：{points.Count - 2} 個路點，約 {dense.Count} 公尺");
            return dense;
        }
    }
}
