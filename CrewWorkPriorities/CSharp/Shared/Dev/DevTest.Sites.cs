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
        private static bool Sites(string name, string[] parts)
        {
            switch (name)
            {
                case "explore": Explore(parts); return true;
                case "hazard": HazardTest(parts); return true;
                case "depth": DepthTest(parts.Contains("off")); return true;
                case "casualty": CasualtyTest(parts); return true;
                case "restore": WorkTest(parts, restore: true); return true;
                case "search": WorkTest(parts, restore: false); return true;
                case "air": AirTest(parts); return true;
                case "fight": SiteFight(parts); return true;
                case "weld": WeldTest(parts); return true;
                case "share": ShareTest(parts); return true;
                default: return false;
            }
        }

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
                var monsters = Character.CharacterList.Where(c => !c.Removed && !c.IsDead && c.Submarine == site && WorldState.IsHostile(c)).GroupBy(c => c.SpeciesName).Select(g => $"{g.Key}×{g.Count()}");
                sb.Append($"\n     敵對：{string.Join("、", monsters)}");
            }
            return sb.ToString();
        }

        // ---------------------------------------------------------------- the way through

        private static IEnumerable<WayPoint> Neighbours(WayPoint w) =>
            // Between a ruin's modules some are in no room; around a wreck those are outside its hull.
            w.linkedTo.OfType<WayPoint>().Where(n => !n.Removed && n.Submarine == w.Submarine && (n.CurrentHull != null || w.Submarine?.Info?.IsRuin == true));

        /// <summary>A closed door only counts as a way if it has buttons of its own or a button on the near side.</summary>
        private static string Why(WayPoint a, WayPoint b)
        {
            if (b.CurrentHull == null || b.Submarine != a.Submarine) { return $"在{(b.Submarine == null ? "海裡" : b.Submarine.Info?.Name)}（艙室 {Storage.HullName(b.CurrentHull)}）"; }
            var hit = Submarine.PickBody(a.SimPosition, b.SimPosition, collisionCategory: Physics.CollisionWall);
            string wall = hit?.UserData switch
            {
                Structure s => $"牆 {s.Prefab.Identifier}（能打壞：{(s.Indestructible ? "否" : "是")}，缺口 {s.SectionCount} 段中 {Enumerable.Range(0, s.SectionCount).Count(s.SectionBodyDisabled)} 段破）",
                Item it => $"物品 {it.Prefab.Identifier}#{it.ID}",
                null => "沒有東西",
                _ => hit.UserData.GetType().Name
            };
            return $"差 ({(b.WorldPosition.X - a.WorldPosition.X) / 100f:0.0},{(b.WorldPosition.Y - a.WorldPosition.Y) / 100f:0.0}) 擋：{wall}{(b.ConnectedDoor is Door d ? $"，{d.Item.Prefab.Identifier}#{d.Item.ID}（{(d.IsHorizontal ? "艙口" : "門")}，{(d.IsOpen ? "開" : "關")}，門上按鈕 {(d.HasIntegratedButtons ? "有" : "沒有")}）" : "")}";
        }

        private static bool PlayerCanPass(WayPoint from, WayPoint to)
        {
            // Openings with a wall across them.
            var hit = Submarine.PickBody(from.SimPosition, to.SimPosition, collisionCategory: Physics.CollisionWall);
            if (hit?.UserData is Structure s && !s.IsPlatform && s.StairDirection == Direction.None) { return false; }
            if (to.ConnectedDoor is not Door door || door.IsOpen || door.IsBroken || door.HasIntegratedButtons) { return true; }
            if (!passable.TryGetValue((door, from), out bool ok))
            {
                Vector2 at = door.Item.WorldPosition;
                int Side(Vector2 p) => door.IsHorizontal ? Math.Sign(p.Y - at.Y) : Math.Sign(p.X - at.X);
                ok = Item.ItemList.Any(i => i.Submarine == door.Item.Submarine && i.GetComponent<Controller>() != null && Vector2.Distance(i.WorldPosition, at) < 500f &&
                    Side(i.WorldPosition) == Side(from.WorldPosition) && i.GetConnectedComponents<Door>(recursive: true).Contains(door));
                passable[(door, from)] = ok;
            }
            return ok;
        }

        private static readonly Dictionary<(Door, WayPoint), bool> passable = new Dictionary<(Door, WayPoint), bool>();

        private static List<WayPoint> Largest(List<WayPoint> nodes)
        {
            var left = new HashSet<WayPoint>(nodes);
            var best = new List<WayPoint>();
            while (left.Count > 0)
            {
                var part = Distances(left.First()).Keys.ToList();
                left.ExceptWith(part);
                if (part.Count > best.Count) { best = part; }
            }
            return best;
        }

        /// <summary>Metres along the waypoints (and the node before) from the start to everything that can be reached.</summary>
        private static Dictionary<WayPoint, (float Length, WayPoint From)> Distances(WayPoint start)
        {
            var result = new Dictionary<WayPoint, (float, WayPoint)> { [start] = (0f, null) };
            var queue = new PriorityQueue<WayPoint, float>();
            queue.Enqueue(start, 0f);
            while (queue.TryDequeue(out var node, out float length))
            {
                if (length > result[node].Item1) { continue; }
                foreach (var n in Neighbours(node))
                {
                    if (!PlayerCanPass(node, n)) { continue; }
                    float d = length + Vector2.Distance(node.WorldPosition, n.WorldPosition);
                    if (result.TryGetValue(n, out var old) && old.Item1 <= d) { continue; }
                    result[n] = (d, node);
                    queue.Enqueue(n, d);
                }
            }
            return result;
        }

        /// <summary>From the way in that reaches deepest to the room farthest from it.</summary>
        private static List<WayPoint> SiteRoute(Submarine site, float limit, bool fromWater)
        {
            var all = WayPoint.WayPointList.Where(w => !w.Removed && w.Submarine == site && w.CurrentHull != null).ToList();
            // From the water the part a way in leads to, however small.
            var part = fromWater ? all : Largest(all);
            if (part.Count == 0) { return part; }
            var entries = part.Where(w => w.CurrentHull != null && AIObjectiveLeaveSub.SeaGap(w.CurrentHull, holes: true) != null).GroupBy(w => w.CurrentHull)
                .Select(g => g.OrderBy(w => Vector2.DistanceSquared(w.WorldPosition, AIObjectiveLeaveSub.SeaGap(g.Key, holes: true).WorldPosition)).First()).Take(12).ToList();
            // Open water outside (a wreck lies on the rock: some of its openings lead straight into it).
            if (fromWater) { entries.RemoveAll(w => !LeadsOut(w.CurrentHull) || Doorstep(w.CurrentHull, 600f) == null); }
            if (entries.Count == 0 && fromWater) { return new List<WayPoint>(); }
            if (entries.Count == 0) { entries.Add(part.Where(w => w.CurrentHull != null).OrderBy(w => w.WorldPosition.X).First()); }
            List<WayPoint> best = new List<WayPoint>();
            float bestLength = 0f;
            foreach (var gate in entries)
            {
                // On a floor: whoever waits in a shaft falls down it.
                var entry = fromWater ? gate : Distances(gate).Keys.Where(w => w.Ladders == null && w.Stairs == null && w.ConnectedDoor == null && OnFloor(w))
                    .OrderBy(w => Vector2.DistanceSquared(w.WorldPosition, gate.WorldPosition)).FirstOrDefault() ?? gate;
                var reach = Distances(entry);
                var (goal, info) = reach.Where(p => p.Key.CurrentHull != null && p.Value.Length <= limit).OrderByDescending(p => p.Value.Length).Select(p => (p.Key, p.Value)).First();
                if (fromWater)
                {
                    Log($"　　入口 {Storage.HullName(gate.CurrentHull)}（#{gate.ID}，起點 #{entry.ID}）：走得到 {reach.Count} 個路點，最遠 {reach.Values.Max(v => v.Length) / 100f:0} 公尺｜" +
                        $"到此為止：{string.Join("；", reach.Keys.SelectMany(a => a.linkedTo.OfType<WayPoint>().Where(n => !reach.ContainsKey(n)).Select(n => $"#{a.ID}→#{n.ID} {Why(a, n)}")).Take(8))}");
                }
                if (info.Length <= bestLength) { continue; }
                bestLength = info.Length;
                best = new List<WayPoint>();
                for (var n = goal; n != null; n = reach[n].From) { best.Add(n); }
                best.Reverse();
            }
            return best;
        }

        private static bool OnFloor(WayPoint w) => w.CurrentHull != null && w.WorldPosition.Y - (w.CurrentHull.WorldRect.Y - w.CurrentHull.WorldRect.Height) < 250f;

        private static WayPoint NodeAt(Submarine site, Vector2 position, Hull hull) =>
            WayPoint.WayPointList.Where(w => !w.Removed && w.Submarine == site && w.CurrentHull != null && (hull == null || w.CurrentHull == hull))
                .OrderBy(w => Vector2.DistanceSquared(w.WorldPosition, position)).FirstOrDefault();

        /// <summary>How far a member is from the leader along the waypoints of the site (straight line if one of them is outside it).</summary>
        private static float Gap(Expedition e, Character c)
        {
            float straight = Vector2.Distance(c.WorldPosition, e.Position);
            var here = Hull.FindHull(e.Position, null, useWorldCoordinates: true);
            if (c.CurrentHull == here && here != null) { return straight; }
            if (here?.Submarine != e.Site) { return straight; }
            // Outside while the leader is in the site (or the other way round): not with them.
            if (c.Submarine != e.Site) { return Math.Max(straight, LagDistance + 1f); }
            if (e.FromNode == null || e.FromHull != here || Vector2.DistanceSquared(e.FromPosition, e.Position) > 100f * 100f)
            {
                e.FromNode = NodeAt(e.Site, e.Position, here);
                e.FromHull = here;
                e.FromPosition = e.Position;
                e.Reach = e.FromNode == null ? null : Distances(e.FromNode);
            }
            var node = NodeAt(e.Site, c.WorldPosition, c.CurrentHull);
            return node != null && e.Reach != null && e.Reach.TryGetValue(node, out var info) ? Math.Max(straight, info.Length) : Math.Max(straight, LagDistance + 1f);
        }

        /// <summary>What lies between a member and the leader on the way the leader went.</summary>
        private static string Blockers(Expedition e, Character c)
        {
            if (e.Reach == null || c.Submarine != e.Site) { return "不在這個地點裡"; }
            var node = NodeAt(e.Site, c.WorldPosition, c.CurrentHull);
            if (node == null || !e.Reach.ContainsKey(node)) { return "附近沒有相連的路點"; }
            var list = new List<string>();
            var steering = (c.AIController as HumanAIController)?.PathSteering;
            for (int i = 0; node != null && i < 60 && list.Count < 3; i++)
            {
                var next = e.Reach[node].From;
                if (next == null) { break; }
                if (!next.IsTraversable) { list.Add($"#{next.ID} 不能通行{(next.BlockingItems.Count > 0 ? $"（{string.Join("、", next.BlockingItems.Select(b => b.Name))}）" : "（水不夠深？）")}"); }
                if (node.ObstructedConnections.Contains(next)) { list.Add($"#{node.ID}→#{next.ID} 被擋住"); }
                if (next.ConnectedDoor is Door door && !door.IsOpen && !door.IsBroken)
                {
                    var buttons = Item.ItemList.Where(i2 => i2.Submarine == door.Item.Submarine && i2.GetComponent<Controller>() != null && Vector2.Distance(i2.WorldPosition, door.Item.WorldPosition) < 600f &&
                        i2.GetConnectedComponents<Door>(recursive: true).Contains(door)).ToList();
                    list.Add($"#{next.ID} {door.Item.Prefab.Identifier}#{door.Item.ID}{(door.IsHorizontal ? "（艙口）" : "")}關著：{(steering?.CanAccessDoor(door) == true ? "原版說開得了" : "原版說開不了")}" +
                        $"{(door.IsStuck ? "，卡死" : "")}{(door.IsJammed ? "，鎖死" : "")}{(door.HasIntegratedButtons ? "，門上有按鈕" : "")}，權限{(door.HasAccess(c) ? "有" : "沒有")}，可互動{(door.Item.IsInteractable(c) ? "是" : "否")}，" +
                        $"按鈕 {buttons.Count}（{string.Join("、", buttons.Select(b => $"{b.Prefab.Identifier}{(b.GetComponent<Controller>().HasAccess(c) ? "" : " 沒權限")} 差({(b.WorldPosition.X - c.WorldPosition.X) / 100f:0.0},{(b.WorldPosition.Y - c.WorldPosition.Y) / 100f:0.0})"))}）" +
                        $"{(door.Item.GetDirectlyConnectedComponent<MotionSensor>() is MotionSensor ms ? $"，感應器（{(ms.TriggersOn(c) ? "會感應他" : "不感應他")}）" : "")}，耐久 {door.Item.ConditionPercentage:0}%");
                }
                node = next;
            }
            return list.Count == 0 ? "路上沒有障礙" : string.Join("；", list);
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

        /// <summary>look name: what is around a bot (its collider, the nearest solid things in 16 directions, the node it heads for).</summary>
        private static void Look(string name)
        {
            var c = Character.CharacterList.FirstOrDefault(x => Config.IsManagedBot(x) && x.Name.Contains(name));
            if (c == null) { Log($"沒有 {name}", Color.Orange); return; }
            var body = c.AnimController.Collider;
            Log($"look {c.Name}：碰撞體 {body.Width:0.00}x{body.Height:0.00} 半徑 {body.Radius:0.00}，角度 {MathHelper.ToDegrees(body.Rotation):0}，碰撞 {body.CollidesWith}，速度 {body.LinearVelocity.X:0.0},{body.LinearVelocity.Y:0.0}，爬梯 {c.IsClimbing}，水 {c.CurrentHull?.WaterPercentage:0}%，位置（船內座標）{c.Position.X:0},{c.Position.Y:0}｜{PathInfo(c)}");
            Vector2 from = c.SimPosition;
            var lines = new List<string>();
            for (int i = 0; i < 16; i++)
            {
                double a = i * Math.PI / 8;
                Vector2 to = from + new Vector2((float)Math.Cos(a), (float)Math.Sin(a)) * 3f;
                var hit = Submarine.PickBody(from, to, collisionCategory: body.CollidesWith);
                if (hit == null) { continue; }
                float d = Vector2.Distance(from, Submarine.LastPickedPosition);
                string what = hit.UserData switch
                {
                    Structure s => $"{s.Prefab.Identifier}{(s.IsPlatform ? "（平台）" : "")}",
                    Item it => $"{it.Prefab.Identifier}#{it.ID}",
                    Limb l => $"{l.character.Name} 的{l.type}",
                    null => "？",
                    _ => hit.UserData.GetType().Name
                };
                lines.Add($"{i * 22.5f:0}° {d:0.0} 公尺 {what}");
            }
            Log("　　周圍：" + string.Join("｜", lines));
            foreach (var other in Character.CharacterList.Where(o => o != c && !o.Removed && Vector2.Distance(o.WorldPosition, c.WorldPosition) < 250f))
            {
                Log($"　　附近的人：{other.Name}{(other.IsDead ? "（屍體）" : "")} 差 ({(other.WorldPosition.X - c.WorldPosition.X) / 100f:0.0}, {(other.WorldPosition.Y - c.WorldPosition.Y) / 100f:0.0})");
            }
        }

        /// <summary>doors kind [room]: the doors of a site (next to a room): state, buttons, tools needed, what is wired to them.</summary>
        private static void Doors(string[] parts)
        {
            var site = Site(parts.Length > 1 ? parts[1] : "beacon");
            if (site == null) { Log("沒有這個地點", Color.Orange); return; }
            string room = parts.Length > 2 ? parts[2] : "";
            var bot = Character.CharacterList.FirstOrDefault(Config.IsManagedBot);
            foreach (var item in Item.ItemList.Where(i => i.Submarine == site && i.GetComponent<Door>() != null))
            {
                var door = item.GetComponent<Door>();
                var rooms = door.LinkedGap?.linkedTo.OfType<Hull>().ToList() ?? new List<Hull>();
                if (room.Length > 0 && !rooms.Any(h => Storage.HullName(h).Contains(room))) { continue; }
                var buttons = item.GetConnectedComponents<Controller>(recursive: true).Select(b => b.Item).Distinct().ToList();
                string Where(Item b) => $"{b.Prefab.Identifier}#{b.ID}（差 {(b.WorldPosition.X - item.WorldPosition.X) / 100f:0.0},{(b.WorldPosition.Y - item.WorldPosition.Y) / 100f:0.0}{(bot != null && !b.GetComponent<Controller>().HasAccess(bot) ? "，沒權限" : "")}）";
                var wired = item.GetComponent<ConnectionPanel>()?.Connections.Where(c => !c.IsOutput && c.Wires.Any())
                    .SelectMany(c => c.Wires.Select(w => w.OtherConnection(c)?.Item).Where(i => i != null).Select(i => $"{c.Name}←{i.Prefab.Identifier}")).Distinct().ToList() ?? new List<string>();
                var tools = door.RequiredItems.SelectMany(p => p.Value.Select(r => $"{p.Key}:{string.Join("/", r.Identifiers.Take(3))}")).ToList();
                Log($"　{item.Prefab.Identifier}#{item.ID}（{(door.IsHorizontal ? "艙口" : "門")}，{string.Join("↔", rooms.Select(h => Storage.HullName(h)))}{(rooms.Count < 2 ? "↔海" : "")}）{(door.IsOpen ? "開" : "關")}{(door.IsStuck ? "，卡死" : "")}{(door.IsBroken ? "，壞了" : "")}，" +
                    $"門上按鈕 {(door.HasIntegratedButtons ? "有" : "沒有")}，NPC 權限 {(bot != null && door.HasAccess(bot) ? "有" : "沒有")}，按鈕：{string.Join("、", buttons.Select(Where))}｜接線：{string.Join("、", wired)}｜工具：{string.Join("、", tools)}");
            }
        }

        /// <summary>What lets the sea into a site: open doors to it and holes, and how many wall sections are damaged.</summary>
        private static string SeaWays(Submarine site)
        {
            var open = Barotrauma.Gap.GapList.Where(g => g.Submarine == site && !g.IsRoomToRoom && g.Open > 0.05f).ToList();
            int damaged = 0, broken = 0;
            foreach (var wall in Structure.WallList.Where(w => w.Submarine == site && !w.Removed))
            {
                for (int i = 0; i < wall.SectionCount; i++)
                {
                    if (wall.SectionDamage(i) > 0.5f) { damaged++; }
                    if (wall.SectionBodyDisabled(i)) { broken++; }
                }
            }
            string Room(Barotrauma.Gap g) => Storage.HullName(g.linkedTo.OfType<Hull>().FirstOrDefault());
            return $"通海的門開著 {open.Count(g => g.ConnectedDoor != null)}（{string.Join("、", open.Where(g => g.ConnectedDoor != null).Take(4).Select(g => $"{g.ConnectedDoor.Item.Name}#{g.ConnectedDoor.Item.ID}@{Room(g)}"))}）、" +
                $"破洞 {open.Count(g => g.ConnectedDoor == null)}（{string.Join("、", open.Where(g => g.ConnectedDoor == null).OrderByDescending(g => g.Open).Take(4).Select(g => $"{Room(g)} {g.Open:0.0}"))}）、受損的牆段 {damaged}、打穿的 {broken}，" +
                $"深度 {site.RealWorldDepth:0}（撐不住這個深度的牆 {Structure.WallList.Count(w => w.Submarine == site && !w.Removed && w.CrushDepth < site.RealWorldDepth)}/{Structure.WallList.Count(w => w.Submarine == site && !w.Removed)}，" +
                $"最弱的 {Structure.WallList.Where(w => w.Submarine == site && !w.Removed).Select(w => w.CrushDepth).DefaultIfEmpty(0f).Min():0}），開局 {GameMain.GameSession?.RoundDuration ?? 0f:0} 秒";
        }

        private static string Hurt(Character c) => string.Join("、", c.CharacterHealth.GetAllAfflictions().Where(a => a.Strength > 1f && a.GetVitalityDecrease(c.CharacterHealth) > 0.5f)
            .OrderByDescending(a => a.GetVitalityDecrease(c.CharacterHealth)).Take(3).Select(a => $"{a.Identifier} {a.Strength:0}"));

        // ---------------------------------------------------------------- a team in a site

        /// <summary>A leader (its own AI off) that is moved along a route, and the team that has to keep up.</summary>
        private sealed class Expedition
        {
            public Submarine Site;
            public string Label;
            public bool Plain;
            /// <summary>Control: this version's rules for sites off.</summary>
            public bool Off;
            public Character Leader;
            public List<Character> Team = new List<Character>();
            public List<WayPoint> Route = new List<WayPoint>();
            public Vector2 Position;
            public bool Done;
            /// <summary>It starts outside ("enter"), so the doors to the sea on its way are opened as well.</summary>
            public bool SeaDoors;
            /// <summary>Doors the leader leaves alone (tests with a door shut behind it).</summary>
            public readonly HashSet<Door> Leave = new HashSet<Door>();
            /// <summary>Shut again afterwards: the next run starts from the same place.</summary>
            public readonly HashSet<Door> Opened = new HashSet<Door>();
            public readonly Dictionary<Character, Lag> Lags = new Dictionary<Character, Lag>();
            public float Speed = 150f;
            /// <summary>The waypoints around the leader, for the distance along the way.</summary>
            public WayPoint FromNode;
            public Hull FromHull;
            public Vector2 FromPosition;
            public Dictionary<WayPoint, (float Length, WayPoint From)> Reach;
        }

        private sealed class Lag
        {
            public int Samples, Far;
            public float Max;
            public int Run, LongestRun;
            public double NextNote;
        }

        private const double Tick = 0.1;
        private const float LagDistance = 1000f;

        private static void Equip(Character bot, EscortRole role)
        {
            var spawner = Entity.Spawner;
            Prefab("oxygentank", out var tank);
            if (!HumanAIController.HasDivingSuit(bot, 0f, requireOxygenTank: false, requireSuitablePressureProtection: false))
            {
                if (!ItemPrefab.Prefabs.TryGet("abyssdivingsuit".ToIdentifier(), out ItemPrefab suit)) { Prefab("divingsuit", out suit); }
                spawner.AddItemToSpawnQueue(suit, bot.Position, bot.Submarine, onSpawned: it =>
                {
                    foreach (var old in new[] { InvSlotType.OuterClothes, InvSlotType.Head })
                    {
                        if (bot.Inventory.GetItemInLimbSlot(old) is Item worn) { worn.Drop(bot); spawner.AddEntityToRemoveQueue(worn); }
                    }
                    bot.Inventory.TryPutItem(it, bot, it.AllowedSlots.Where(s => s != InvSlotType.Any).ToList());
                    spawner.AddItemToSpawnQueue(tank, it.OwnInventory);
                });
            }
            else
            {
                foreach (var t in bot.Inventory.FindAllItems(i => i.HasTag(Tags.OxygenSource), recursive: true)) { t.Condition = t.MaxCondition; }
            }
            if (Escort.SpareTank(bot, 50f) == null) { spawner.AddItemToSpawnQueue(tank, bot.Inventory); }
            void Give(string id, int count)
            {
                if (!Prefab(id, out var p)) { return; }
                int have = bot.Inventory.FindAllItems(i => i.Prefab == p, recursive: true).Count();
                for (int i = have; i < count; i++) { spawner.AddItemToSpawnQueue(p, bot.Inventory); }
            }
            if (role == EscortRole.Medic)
            {
                Give("antibleeding1", 4);
                Give("antidama1", 4);
            }
            if (role == EscortRole.Guard && bot.Inventory.FindItemByIdentifier("smg".ToIdentifier(), recursive: true) == null && Prefab("smg", out var smg) && Prefab("smgmagazine", out var mag))
            {
                spawner.AddItemToSpawnQueue(smg, bot.Inventory, onSpawned: it => spawner.AddItemToSpawnQueue(mag, it.OwnInventory));
                for (int i = 0; i < 2; i++) { spawner.AddItemToSpawnQueue(mag, bot.Inventory); }
            }
        }

        /// <summary>
        /// hazard fire|gas|acid [in] [off] wreck|beacon|ruin: a fire (or a gas vent switched on; "acid": one that burns
        /// instead of making sick) in a room halfway along the route. The leader (nothing hurts it) walks through to the end, then it's put out. How long is each bot really in
        /// it, how hurt, do they come along afterwards? "in": it starts in the room where they all stand.
        /// </summary>
        private static void HazardTest(string[] parts)
        {
            bool off = parts.Contains("off"), inside = parts.Contains("in"), acid = parts.Contains("acid"), gas = parts.Contains("gas") || acid;
            var e = StartExpedition(parts.Where(p => p != "off").ToArray(), 3);
            if (e == null) { return; }
            Hazards.Settings.Enabled = !off;
            var rooms = e.Route.Select(w => w.CurrentHull).Where(h => h != null).Distinct().ToList();
            var start = rooms[0];
            // Not next to where they start, and not the last one.
            var room = inside ? start : rooms.Skip(2).Take(Math.Max(1, rooms.Count - 3)).OrderByDescending(h => h.WaterPercentage < 20f ? h.Rect.Width : -1).First();
            if (!gas && room.WaterPercentage > 30f) { Log($"{Storage.HullName(room)} 積水 {room.WaterPercentage:0}%，點不著火（換信標站）", Color.Orange); EndExpedition(e); return; }
            Vector2 spot = e.Route.First(w => w.CurrentHull == room).WorldPosition;
            float radius = 0f;
            Item vent = null;
            var fires = new List<FireSource>();
            var seconds = e.Team.ToDictionary(c => c, c => 0);
            var entered = e.Team.ToDictionary(c => c, c => double.NaN);
            double began = double.NaN;
            // Where it really burns (vanilla's own range), not the room it started in: fires spread.
            bool In(Character c) => gas ? vent != null && Vector2.Distance(c.WorldPosition, vent.WorldPosition) < radius
                : c.CurrentHull?.FireSources.Any(f => f.IsInDamageRange(c, f.DamageRange)) == true;
            var rooming = e.Team.ToDictionary(c => c, c => 0);
            void Begin()
            {
                began = Timing.TotalTime;
                if (!gas)
                {
                    float y = room.WorldRect.Y - room.WorldRect.Height + 20f;
                    for (float x = room.WorldRect.X + 100f; x < room.WorldRect.Right - 60f; x += 200f) { fires.Add(new FireSource(new Vector2(x, y), room)); }
                    Log($"情境 hazard：{Storage.HullName(room)} 起火（{fires.Count} 處，寬 {room.Rect.Width / 100f:0.0} 公尺）");
                    return;
                }
                if (!Prefab("toxinsvent", out var prefab)) { return; }
                Entity.Spawner.AddItemToSpawnQueue(prefab, spot - e.Site.Position, e.Site, onSpawned: it =>
                {
                    vent = it;
                    foreach (var light in it.GetComponents<LightComponent>()) { light.IsOn = true; light.IsActive = true; }
                    if (acid)
                    {
                        var burn = AfflictionPrefab.Prefabs["burn".ToIdentifier()];
                        foreach (var effect in it.Components.Where(c => c.statusEffectLists != null).SelectMany(c => c.statusEffectLists.Values).SelectMany(l => l)
                            .Where(s => s.HasTargetType(StatusEffect.TargetType.NearbyCharacters)))
                        {
                            effect.Afflictions.Clear();
                            effect.Afflictions.Add(burn.Instantiate(3f));
                        }
                    }
                    radius = it.Components.Where(c => c.statusEffectLists != null).SelectMany(c => c.statusEffectLists.Values).SelectMany(l => l)
                        .Where(s => s.HasTargetType(StatusEffect.TargetType.NearbyCharacters)).Select(s => s.Range).DefaultIfEmpty(0f).Max();
                    Log($"情境 hazard：{Storage.HullName(room)} 放毒氣（半徑 {radius / 100f:0.0} 公尺）");
                });
            }
            void Sample()
            {
                if (e.Done) { return; }
                if (!gas && !double.IsNaN(began))
                {
                    // Keeps burning until it's put out on purpose.
                    foreach (var f in fires.Where(f => !f.Removed)) { f.Size = new Vector2(Math.Max(f.Size.X, 80f), f.Size.Y); }
                }
                foreach (var c in e.Team.Where(c => !gas && !c.Removed && !c.IsDead && c.CurrentHull?.FireSources.Count > 0)) { rooming[c]++; }
                foreach (var c in e.Team.Where(c => !c.Removed && !c.IsDead && !double.IsNaN(began) && In(c)))
                {
                    seconds[c]++;
                    if (double.IsNaN(entered[c])) { entered[c] = Timing.TotalTime - began; }
                }
                After(0.1, "hazard sample", Sample);
            }
            string Result() => string.Join("｜", e.Team.Select(c =>
                $"{c.Name} 在{(gas ? "毒氣範圍" : "會燒傷的範圍")} {seconds[c] * 0.1:0.0} 秒{(gas ? "" : $"（起火的房間 {rooming[c] * 0.1:0.0} 秒）")}，{(c.IsDead ? "死亡" : c.IsIncapacitated ? "倒地" : $"生命 {c.HealthPercentage:0}%")}{(Hurt(c) is string h && h.Length > 0 ? $"（{h}）" : "")} @{Storage.HullName(c.CurrentHull)}，離隊長 {Gap(e, c) / 100f:0.0} 公尺，{Escort.Of(c)?.Status}"));
            Sample();
            After(10, "hazard begin", () =>
            {
                Begin();
                Log($"情境 hazard {(acid ? "acid" : gas ? "gas" : "fire")}{(inside ? " in" : "")}{(off ? "（對照：關閉）" : "")}：{e.Site.Info?.Name}，{Storage.HullName(room)}（第 {rooms.IndexOf(room) + 1}/{rooms.Count} 間）");
                if (inside)
                {
                    After(3, "hazard known", () => Log($"　　已知危害：{Hazards.TestList(e.Team[0])}"));
                    After(15, "hazard in result", () =>
                    {
                        Log($"情境 hazard in 結果{(off ? "（對照）" : "")}（15 秒後）：{Result()}", Color.LightGreen);
                        Put();
                        EndExpedition(e);
                    });
                    return;
                }
                // A round of the trap list first (every 10 s).
                After(13, "hazard walk", () =>
                {
                    Log($"　　已知危害：{Hazards.TestList(e.Team[0])}");
                    Walk(e, e.Route.Select(w => w.WorldPosition).ToList(), 1, () => After(20, "hazard there", () =>
                    {
                        Log($"情境 hazard 隊長到終點 20 秒後{(off ? "（對照）" : "")}：{Result()}", Color.LightGreen);
                        Put();
                        After(30, "hazard after", () =>
                        {
                            Leg(e, "危險解除 30 秒後");
                            EndExpedition(e);
                        });
                    }));
                });
            });
            void Put()
            {
                foreach (var f in fires.Where(f => !f.Removed)) { f.Remove(); }
                foreach (var h in Hull.HullList.Where(h => h.Submarine == e.Site)) { foreach (var f in h.FireSources.ToList()) { f.Remove(); } }
                if (vent != null && !vent.Removed) { Entity.Spawner.AddEntityToRemoveQueue(vent); }
                Hazards.Settings.Enabled = true;
            }
        }

        /// <summary>depth [off]: the leader swims 60 m down in open water; with the limit set to 25 m deeper than the start, the guards stop there.</summary>
        private static void DepthTest(bool off)
        {
            var bots = Character.CharacterList.Where(c => Config.IsManagedBot(c) && !c.IsDead && !c.IsIncapacitated).Take(3).ToList();
            var spot = WayPoint.WayPointList.Where(w => w.Submarine == null && Hull.FindHull(w.WorldPosition, null, useWorldCoordinates: true) == null)
                .OrderByDescending(w => Enumerable.Range(0, 13).TakeWhile(i => !Level.Loaded.IsPositionInsideWall(w.WorldPosition - new Vector2(0f, i * 500f))).Count()).FirstOrDefault();
            if (bots.Count < 3 || spot == null) { Log("要三個 bot 和一段夠深的水", Color.Orange); return; }
            var leader = bots[0];
            var guards = bots.Skip(1).ToList();
            Vector2 at = spot.WorldPosition;
            leader.AIController.Enabled = false;
            leader.GodMode = true;
            foreach (var c in bots) { Equip(c, EscortRole.Assist); c.TeleportTo(at); }
            float margin = Hazards.Settings.DepthMargin;
            Hazards.Settings.Enabled = !off;
            float deepest = 0f;
            After(4, "depth order", () =>
            {
                float depth = Level.Loaded.GetRealWorldDepth(at.Y);
                Hazards.Settings.DepthMargin = guards.Min(g => g.PressureProtection) - depth - 25f;
                foreach (var g in guards) { g.SetOrder(EscortOrder(Escort.OrderId, "guard", leader), isNewOrder: true, speak: false); }
                Log($"情境 depth{(off ? "（對照：關閉）" : "")}：起點深度 {depth:0}，潛水衣撐到 {guards.Min(g => g.PressureProtection):0}，測試上限 {depth + 25f:0}");
            });
            for (int i = 0; i < 900; i++)
            {
                int tick = i;
                After(4 + i * 0.1, "depth swim", () =>
                {
                    Vector2 goal = at - new Vector2(0f, Math.Min(Math.Max(tick - 40, 0) * 12f, 6000f));
                    if (Level.Loaded.IsPositionInsideWall(goal)) { goal = leader.WorldPosition; }
                    leader.TeleportTo(goal);
                    foreach (var g in guards) { deepest = Math.Max(deepest, Level.Loaded.GetRealWorldDepth(g.WorldPosition.Y)); }
                    if (tick != 899) { return; }
                    Log($"情境 depth 結果{(off ? "（對照）" : "")}：隊長在深度 {Level.Loaded.GetRealWorldDepth(leader.WorldPosition.Y):0}，護衛最深到 {deepest:0}，現在 {string.Join("、", guards.Select(g => $"{Level.Loaded.GetRealWorldDepth(g.WorldPosition.Y):0}"))}", Color.LightGreen);
                    Hazards.Settings.DepthMargin = margin;
                    Hazards.Settings.Enabled = true;
                    foreach (var g in guards) { g.SetOrder(new Order(OrderPrefab.Dismissal, null), isNewOrder: true, speak: false); }
                    foreach (var c in bots) { c.TeleportTo(Submarine.MainSub.WorldPosition); }
                    leader.GodMode = false;
                    leader.AIController.Enabled = true;
                });
            }
        }

        /// <summary>
        /// casualty [nomedic] [bad] wreck|beacon|ruin: in the farthest room one of the team goes down (not the leader).
        /// Who treats them, who drags them, do they live? "bad": more hurt, and nobody has any medicine.
        /// </summary>
        private static void CasualtyTest(string[] parts)
        {
            bool nomedic = parts.Contains("nomedic"), bad = parts.Contains("bad");
            var e = StartExpedition(parts, 3);
            if (e == null) { return; }
            After(6, "casualty roles", () =>
            {
                if (bad)
                {
                    foreach (var c in e.Team)
                    {
                        foreach (var item in c.Inventory.FindAllItems(i => i.HasTag("medical".ToIdentifier()), recursive: true).ToList()) { Entity.Spawner.AddEntityToRemoveQueue(item); }
                    }
                }
                if (!nomedic) { return; }
                // The medic becomes a second helper without medicine.
                var medic = e.Team[1];
                foreach (var item in medic.Inventory.FindAllItems(i => i.HasTag("medical".ToIdentifier()), recursive: true).ToList()) { Entity.Spawner.AddEntityToRemoveQueue(item); }
                medic.SetOrder(EscortOrder(Escort.OrderId, "assist", e.Leader), isNewOrder: true, speak: false);
            });
            OutsideRescue.Settings.Grip = !parts.Contains("nogrip");
            After(10, "casualty walk", () => Walk(e, e.Route.Select(w => w.WorldPosition).ToList(), 1, () => After(8, "casualty hurt", () =>
            {
                var victim = e.Team[0];
                Hurt(victim, "lacerations", 70f);
                Hurt(victim, "gunshotwound", bad ? 50f : 40f);
                double start = Timing.TotalTime;
                Log($"情境 casualty{(nomedic ? " nomedic" : "")}{(bad ? " bad" : "")}：{victim.Name}（護衛）倒在 {Storage.HullName(victim.CurrentHull)}（{e.Site.Info?.Name}），生命 {victim.Vitality:0}，{Triage.Describe(victim) ?? "穩定"}；隊長離 {Gap(e, victim) / 100f:0} 公尺");
                double treated = double.NaN, up = double.NaN, dragged = double.NaN, outside = double.NaN, aboard = double.NaN;
                void Watch()
                {
                    double t = Timing.TotalTime - start;
                    if (e.Done) { return; }
                    // "steady": stays out cold without suffocating, to see whether the dragging itself gets there.
                    if (parts.Contains("steady") && !victim.IsDead) { victim.Oxygen = 100f; }
                    if (double.IsNaN(treated) && e.Team.Any(c => Escort.Of(c)?.Treating == victim && c.SelectedCharacter == victim)) { treated = t; Log($"　　+{t:0} 秒：{e.Team.First(c => c.SelectedCharacter == victim).Name} 開始治療"); }
                    if (double.IsNaN(up) && !victim.IsIncapacitated && !victim.IsDead) { up = t; Log($"　　+{t:0} 秒：{victim.Name} 站起來了（生命 {victim.Vitality:0}）"); }
                    if (double.IsNaN(dragged) && e.Team.FirstOrDefault(c => Escort.Of(c)?.Dragging == victim && c.SelectedCharacter == victim) is Character dragger) { dragged = t; Log($"　　+{t:0} 秒：{dragger.Name} 開始拖"); }
                    if (double.IsNaN(outside) && victim.Submarine != e.Site && !double.IsNaN(dragged)) { outside = t; Log($"　　+{t:0} 秒：拖出 {e.Site.Info?.Name}（{victim.Submarine?.Info?.Name ?? "水裡"}）"); }
                    if (double.IsNaN(aboard) && WorldState.IsCrewSub(victim.Submarine) && victim.CurrentHull != null) { aboard = t; }
                    if ((int)(t * 2) % 10 == 0 && e.Team.FirstOrDefault(c => c.SelectedCharacter == victim) is Character tower)
                    {
                        var path = (tower.AIController as HumanAIController)?.PathSteering?.CurrentPath;
                        Log($"　　+{t:0} 秒 {tower.Name} 在 ({tower.WorldPosition.X:0},{tower.WorldPosition.Y:0}) {Storage.HullName(tower.CurrentHull)}，路點 " +
                            (path?.CurrentNode == null ? "無" : $"#{path.CurrentNode.ID} ({path.CurrentNode.WorldPosition.X:0},{path.CurrentNode.WorldPosition.Y:0})") + AIObjectiveOutsideRescue.TowState(tower));
                    }
                    if (e.Label == "beacon" && ((int)(t * 2) == 120 || (int)(t * 2) == 300) && victim.Submarine == e.Site) { Doors(new[] { "doors", "beacon" }); }
                    bool done = victim.IsDead || victim.Removed || !double.IsNaN(aboard) || (!double.IsNaN(up) && t - up > 15.0) || t > 300.0;
                    if (!done) { After(0.5, "casualty watch", Watch); return; }
                    string At(double v) => double.IsNaN(v) ? "沒有" : $"{v:0} 秒";
                    Log($"情境 casualty 結果{(parts.Contains("real") ? "（real：附近沒有玩家）" : "")}{(parts.Contains("nofix") ? "（nofix：拖人時不擋簡化物理）" : "")}{(parts.Contains("nogrip") ? "（原版的抓法）" : "")}{(parts.Contains("steady") ? "（steady：測試中一直補氧）" : "")}{(nomedic ? "（nomedic）" : "")}{(bad ? "（bad）" : "")}：{(victim.IsDead ? "死亡" : victim.IsIncapacitated ? "還倒著" : "活著")}（{t:0} 秒），開始治療 {At(treated)}、站起來 {At(up)}、開始拖 {At(dragged)}、拖出地點 {At(outside)}、回到主艦 {At(aboard)}｜" +
                        string.Join("｜", e.Team.Skip(1).Select(c => $"{c.Name} {(c.IsDead ? "死亡" : "")}離隊長 {Gap(e, c) / 100f:0} 公尺 {Escort.Of(c)?.Status}")), victim.IsDead ? Color.Orange : Color.LightGreen);
                    EndExpedition(e);
                }
                Watch();
            })));
        }

        /// <summary>
        /// air wreck|beacon|ruin enter: in the farthest room everybody's air is cut down to just above what the way back
        /// takes (no spares). The leader stays: who says what, who leaves when, do they get home alive and come back out?
        /// </summary>
        private static void AirTest(string[] parts)
        {
            var e = StartExpedition(parts, 3);
            if (e == null) { return; }
            var way = e.Route.Select(w => w.WorldPosition).ToList();
            if (parts.Contains("enter") && Doorstep(e.Route[0].CurrentHull, 0f) is Vector2 sill) { way.Insert(0, sill); way.Insert(0, e.Position); }
            After(12, "air walk", () => Walk(e, way, 1, () => After(8, "air cut", () =>
            {
                Log($"情境 air：現在 " + string.Join("｜", e.Team.Select(c => $"{c.Name} 氧氣還能撐 {Supplies.AirLeft(c):0} 秒，回船 {Supplies.WayHome(c):0} 秒（{Trail.LengthHome(c) / 100f:0} 公尺），還能再待 {Supplies.Spare(c):0} 秒")));
                foreach (var c in e.Team)
                {
                    var gear = DivingGear.WornDivingGear(c, out float level);
                    var worn = gear?.OwnInventory?.AllItems.FirstOrDefault(i => i.HasTag(Tags.OxygenSource));
                    foreach (var tank in c.Inventory.FindAllItems(i => i.HasTag(Tags.OxygenSource) && i != worn, recursive: true).ToList()) { tank.Drop(c); Entity.Spawner.AddEntityToRemoveQueue(tank); }
                    if (worn == null) { continue; }
                    // 40 s more than it has to turn back with.
                    float percent = (Supplies.WayHome(c) * Supplies.Settings.Margin + Supplies.Settings.Reserve + 40f) / Math.Max(Supplies.AirLeft(c) / Math.Max(level, 1f), 0.1f);
                    worn.Condition = worn.MaxCondition * MathHelper.Clamp(percent / 100f, 0.02f, 1f);
                }
                double start = Timing.TotalTime;
                After(3, "air now", () => Log($"　　扣氧氣之後：" + string.Join("｜", e.Team.Select(c => $"{c.Name} 還能撐 {Supplies.AirLeft(c):0} 秒，還能再待 {Supplies.Spare(c):0} 秒"))));
                var home = new Dictionary<Character, double>();
                var again = new HashSet<Character>();
                void Watch(int n)
                {
                    if (e.Done) { return; }
                    double t = Timing.TotalTime - start;
                    foreach (var c in e.Team.Where(c => !c.IsDead))
                    {
                        bool aboard = c.CurrentHull != null && WorldState.IsCrewSub(c.Submarine);
                        if (aboard && !home.ContainsKey(c)) { home[c] = t; Log($"　　+{t:0} 秒：{c.Name} 回到主艦（氧氣還能撐 {Supplies.AirLeft(c):0} 秒）"); }
                        if (!aboard && home.ContainsKey(c) && again.Add(c)) { Log($"　　+{t:0} 秒：{c.Name} 又出來了（氧氣還能撐 {Supplies.AirLeft(c):0} 秒）"); }
                    }
                    if (n % 60 == 59) { Log($"　　+{t:0} 秒：" + string.Join("｜", e.Team.Select(c => $"{c.Name} {(c.IsDead ? "死亡" : $"{c.HealthPercentage:0}%")} 還能撐 {Supplies.AirLeft(c):0} 秒 {Escort.Of(c)?.Status}"))); }
                    if (t < 330.0 && !(e.Team.All(c => c.IsDead || again.Contains(c)))) { After(1, "air watch", () => Watch(n + 1)); return; }
                    Log($"情境 air 結果：{home.Count}/{e.Team.Count} 人回到主艦（{string.Join("、", home.Select(p => $"{p.Key.Name} {p.Value:0} 秒"))}），{again.Count} 人換好再出來，死亡 {e.Team.Count(c => c.IsDead)}", e.Team.Any(c => c.IsDead) ? Color.Orange : Color.LightGreen);
                    EndExpedition(e);
                }
                Watch(0);
            })));
        }

        /// <summary>
        /// restore beacon [notools]: the station is damaged (devices, walls, wires), the reactor emptied; a helper with
        /// tools, welder and a fuel rod gets the order. search wreck|beacon|ruin: the room on the route with the most in
        /// it. Both: what was done, what is left, and whether it escorts again afterwards.
        /// </summary>
        private static void WorkTest(string[] parts, bool restore)
        {
            var e = StartExpedition(parts, 1);
            if (e == null) { return; }
            var bot = e.Team[0];
            bool tools = !parts.Contains("notools");
            var rooms = e.Route.Select(w => w.CurrentHull).Where(h => h != null).Distinct().ToList();
            After(5, "work setup", () =>
            {
                bot.SetOrder(EscortOrder(Escort.OrderId, "assist", e.Leader), isNewOrder: true, speak: false);
                if (!restore) { return; }
                Level.Loaded.DamageBeaconStationDevices(1f);
                foreach (var item in Item.ItemList.Where(i => i.Submarine == e.Site && i.Repairables.Any()).OrderBy(i => i.ID).Take(5)) { item.Condition = item.MaxCondition * 0.1f; }
                Level.Loaded.DamageBeaconStationWalls(0.15f);
                Level.Loaded.DisconnectBeaconStationWires(0.2f);
                foreach (var rod in Item.ItemList.Where(i => i.HasTag(ReactorFuel.FuelTag) && i.Container?.Submarine == e.Site && i.Container.GetComponent<Reactor>() != null).ToList()) { Entity.Spawner.AddEntityToRemoveQueue(rod); }
                if (!tools)
                {
                    foreach (var item in bot.Inventory.FindAllItems(i => ItemCatalog.Of(i.Prefab)?.ToolTags.Count > 0 || i.HasTag(ReactorFuel.FuelTag) || i.HasTag("weldingequipment".ToIdentifier()), recursive: true).ToList()) { Entity.Spawner.AddEntityToRemoveQueue(item); }
                    return;
                }
                foreach (var id in new[] { "wrench", "screwdriver", "fuelrod" }) { if (Prefab(id, out var p)) { Entity.Spawner.AddItemToSpawnQueue(p, bot.Inventory); } }
                if (Prefab("weldingtool", out var welder) && Prefab("weldingfueltank", out var fuel)) { Entity.Spawner.AddItemToSpawnQueue(welder, bot.Inventory, onSpawned: it => Entity.Spawner.AddItemToSpawnQueue(fuel, it.OwnInventory)); }
                foreach (var skill in new[] { "mechanical", "electrical" }) { bot.Info?.SetSkillLevel(skill.ToIdentifier(), 80f); }
            });
            After(10, "work go", () =>
            {
                var room = restore ? rooms[0] : rooms.OrderByDescending(r => Item.ItemList.Where(i => i.CurrentHull == r && SiteWork.Openable(i, bot)).Sum(i => i.OwnInventory.AllItems.Count(x => SiteWork.Wanted(x, bot)))).First();
                // The room searched is the one the leader is in: well inside it, not at its door (run 95 searched the airlock).
                int goal = restore ? e.Route.FindIndex(w => w.CurrentHull == room)
                    : Enumerable.Range(0, e.Route.Count).Where(i => e.Route[i].CurrentHull == room).OrderBy(i => Vector2.DistanceSquared(e.Route[i].WorldPosition, room.WorldPosition)).First();
                Walk(e, e.Route.Take(goal + 1).Select(w => w.WorldPosition).ToList(), 1, () => After(6, "work order", () =>
                {
                    int before = bot.Inventory.FindAllItems(recursive: true).Count();
                    Log($"情境 {(restore ? "restore" : "search")}{(tools ? "" : " notools")}：{bot.Name} 在 {Storage.HullName(bot.CurrentHull)}，" + (restore
                        ? $"要修：{string.Join("、", SiteWork.Missing(e.Site).DefaultIfEmpty("沒有"))}"
                        : $"搜 {Storage.HullName(room)}（{SiteWork.RoomOf(room).Count} 個艙室，隊長在其中：{(SiteWork.RoomOf(room).Contains(e.Leader.CurrentHull) ? "是" : "否")}）：" +
                            string.Join("；", Item.ItemList.Where(i => SiteWork.RoomOf(room).Contains(i.CurrentHull) && SiteWork.Openable(i, bot)).Select(i =>
                                $"{i.Name} {i.OwnInventory.AllItems.Count(x => SiteWork.Wanted(x, bot))} 件"))));
                    if (!restore && !SiteWork.RoomOf(room).Contains(e.Leader.CurrentHull)) { Log($"情境 search 無效：隊長在 {Storage.HullName(e.Leader.CurrentHull)}，不在要搜的房間", Color.Red); }
                    if (!restore)
                    {
                        // Known things besides whatever is in there: three that are wanted, one that isn't.
                        if (Item.ItemList.FirstOrDefault(i => i.CurrentHull == room && SiteWork.Openable(i, bot)) is Item cabinet)
                        {
                            foreach (var id in new[] { "fulguriumbatterycell", "antibiotics", "fuelrod", "steel" }) { if (Prefab(id, out var p)) { Entity.Spawner.AddItemToSpawnQueue(p, cabinet.OwnInventory); } }
                            After(0.5, "work contents", () => Log($"　　{cabinet.Name} 現在有：{string.Join("、", cabinet.OwnInventory.AllItems.Select(i => $"{i.Name}（值 {SiteWork.Worth(i):0}{(SiteWork.Wanted(i, bot) ? "，要" : "")}）"))}"));
                        }
                    }
                    double start = Timing.TotalTime;
                    After(1, "work give", () => bot.SetOrder(EscortOrder(SiteWork.OrderId, restore ? "restore" : "search", e.Leader), isNewOrder: true, speak: false));
                    void Watch()
                    {
                        double t = Timing.TotalTime - start;
                        if (e.Done) { return; }
                        bool going = t < 4.0 || SiteWork.Of(bot) != null;
                        if (going && t < 400.0 && !bot.IsDead) { After(1, "work watch", Watch); return; }
                        After(6, "work after", () =>
                        {
                            Log($"情境 {(restore ? "restore" : "search")} 結果{(tools ? "" : "（notools）")}：{t:0} 秒，{(restore ? $"剩下：{string.Join("、", SiteWork.Missing(e.Site).DefaultIfEmpty("沒有"))}" : $"身上多了 {bot.Inventory.FindAllItems(recursive: true).Count() - before} 件")}，" +
                                $"{(bot.IsDead ? "死亡" : $"生命 {bot.HealthPercentage:0}%")}，之後：{Escort.Of(bot)?.Status ?? "沒有陪同"}", going ? Color.Orange : Color.LightGreen);
                            EndExpedition(e);
                        });
                    }
                    Watch();
                }));
            });
        }

        private static void SiteRules(bool on) =>
            Travel.Settings.Leave = Travel.Settings.FollowTrail = Travel.Settings.Unsnag = Travel.Settings.WatchFollow = on;

        /// <summary>The leader and the team (guard, medic, helper, guard) suited up at the start of the route.</summary>
        private static Expedition StartExpedition(string[] parts, int teamSize)
        {
            string kind = new[] { "wreck", "beacon", "ruin", "outpost", "ours" }.FirstOrDefault(parts.Contains) ?? "wreck";
            var site = Site(kind);
            var bots = Character.CharacterList.Where(c => Config.IsManagedBot(c) && !c.IsDead && !c.IsIncapacitated).ToList();
            passable.Clear();
            if (site == null || bots.Count < teamSize + 1) { Log($"沒有 {kind}，或 bot 不到 {teamSize + 1} 個", Color.Orange); return null; }
            float limit = parts.Select(p => p.StartsWith("len=") && float.TryParse(p.Substring(4), out float l) ? l * 100f : 0f).Max();
            var route = SiteRoute(site, limit > 0f ? limit : 8000f, parts.Contains("enter"));
            if (route.Count < 5) { Log($"{kind} 的路點不夠（{route.Count}）", Color.Orange); return null; }
            var e = new Expedition { Site = site, Label = kind, Plain = parts.Contains("plain"), Route = route, Leader = bots[0], Position = route[0].WorldPosition };
            if (parts.Contains("enter") && (Doorstep(route[0].CurrentHull, 1200f) ?? Doorstep(route[0].CurrentHull, 900f) ?? Doorstep(route[0].CurrentHull, 600f)) is Vector2 outside)
            {
                e.Position = outside;
                var gate = AIObjectiveLeaveSub.SeaGap(route[0].CurrentHull, holes: true);
                Log($"起點在 {Storage.HullName(route[0].CurrentHull)} 的{(gate.ConnectedDoor != null ? "門" : "開口")}外 {Vector2.Distance(gate.WorldPosition, outside) / 100f:0.0} 公尺，開口 {gate.Size:0}，在岩石裡：{(Level.Loaded.IsPositionInsideWall(outside) ? "是" : "否")}");
            }
            var roles = new[] { EscortRole.Guard, EscortRole.Medic, EscortRole.Assist, EscortRole.Guard };
            e.Team.AddRange(bots.Skip(1).Take(teamSize));
            if (e.Leader.AIController != null) { e.Leader.AIController.Enabled = false; }
            e.Leader.GodMode = true;
            if (e.Plain) { Config.Enabled = false; }
            e.SeaDoors = parts.Contains("enter");
            e.Off = parts.Contains("off");
            SiteRules(!e.Off);
            Equip(e.Leader, EscortRole.Assist);
            e.Leader.TeleportTo(e.Position);
            for (int i = 0; i < e.Team.Count; i++)
            {
                var c = e.Team[i];
                e.Lags[c] = new Lag();
                Equip(c, roles[i % roles.Length]);
                c.TeleportTo(e.Position);
            }
            float length = 0f;
            for (int i = 1; i < route.Count; i++) { length += Vector2.Distance(route[i - 1].WorldPosition, route[i].WorldPosition); }
            Log($"情境 {kind}{(e.Plain ? "（對照：CWP 關閉、原版跟隨）" : e.Off ? "（對照：地點規則關閉）" : "")}：{e.Leader.Name} 帶 {string.Join("、", e.Team.Select((c, i) => $"{c.Name}（{Escort.RoleName(roles[i % roles.Length])}）"))} 進 {site.Info?.Name}，" +
                $"路線 {length / 100f:0} 公尺、{route.Select(w => w.CurrentHull).Distinct().Count()} 個房間、" +
                $"{route.Count(w => w.ConnectedDoor != null)} 扇門、梯子 {route.Count(w => w.Ladders != null)} 點，起點 {Storage.HullName(route[0].CurrentHull)}");
            After(3, "expedition order", () =>
            {
                foreach (var c in e.Team) { c.TeleportTo(e.Position); }
                if (parts.Contains("enter"))
                {
                    var way = SwimRoute(e.Position);
                    if (way.Count > 0) { foreach (var c in e.Team.Append(e.Leader)) { Trail.TestPrepend(c, way); } }
                }
                for (int i = 0; i < e.Team.Count; i++)
                {
                    var order = e.Plain
                        ? new Order(OrderPrefab.Prefabs["follow".ToIdentifier()], null, null, null).WithOrderGiver(e.Leader).WithManualPriority(CharacterInfo.HighestManualOrderPriority)
                        : EscortOrder(Escort.OrderId, roles[i % roles.Length] switch { EscortRole.Guard => "guard", EscortRole.Medic => "medic", _ => "assist" }, e.Leader);
                    e.Team[i].SetOrder(order, isNewOrder: true, speak: false);
                }
            });
            Hold(e);
            return e;
        }

        /// <summary>Every 0.1 s: the leader stays where it was put, closed doors next to it are opened, the team's lag is noted.</summary>
        private static void Hold(Expedition e)
        {
            if (e.Done) { return; }
            var leader = e.Leader;
            if (Vector2.DistanceSquared(leader.WorldPosition, e.Position) > 30f * 30f) { leader.TeleportTo(e.Position); }
            foreach (var item in Item.ItemList)
            {
                if (item.Submarine != e.Site || item.GetComponent<Door>() is not Door door || door.IsOpen || door.IsBroken || e.Leave.Contains(door)) { continue; }
                // Never one to the sea: standing near it inside, the harness flooded the place by itself.
                if (!e.SeaDoors && door.LinkedGap is Barotrauma.Gap sea && !sea.IsRoomToRoom) { continue; }
                if (Vector2.DistanceSquared(item.WorldPosition, e.Position) < 200f * 200f)
                {
                    door.TrySetState(true, false, true);
                    e.Opened.Add(door);
                }
            }
            double now = Timing.TotalTime;
            foreach (var c in e.Team)
            {
                if (c.Removed || c.IsDead || c.IsIncapacitated) { continue; }
                var lag = e.Lags[c];
                float gap = Gap(e, c);
                lag.Samples++;
                lag.Max = Math.Max(lag.Max, gap);
                if (gap > LagDistance) { lag.Far++; lag.Run++; lag.LongestRun = Math.Max(lag.LongestRun, lag.Run); }
                else { lag.Run = 0; }
                if (lag.Run > 100 && now >= lag.NextNote)
                {
                    lag.NextNote = now + 20.0;
                    Log($"　　落後：{c.Name} {gap / 100f:0} 公尺，@{Storage.HullName(c.CurrentHull)}（{c.Submarine?.Info?.Name ?? "船外"}，水 {c.CurrentHull?.WaterPercentage ?? 100f:0}%）｜{Escort.Of(c)?.Status ?? "原版跟隨"}｜" +
                        $"{string.Join(" > ", ((HumanAIController)c.AIController).ObjectiveManager.CurrentObjective?.GetSubObjectivesRecursive(includingSelf: true).Select(o => o.Identifier.Value) ?? Enumerable.Empty<string>())}｜{PathInfo(c)}\n　　　　　擋路：{Blockers(e, c)}｜{Trail.TestState(c)}", Color.Orange);
                }
            }
            After(Tick, "expedition hold", () => Hold(e));
        }

        /// <summary>Moves the leader along the points at its walking speed, with a stop every few rooms, then calls back.</summary>
        private static void Walk(Expedition e, List<Vector2> points, int next, Action done, float stop = 5f, Action<int> at = null)
        {
            if (e.Done) { return; }
            if (next >= points.Count) { done(); return; }
            Vector2 to = points[next] - e.Position;
            float step = (float)(e.Speed * Tick);
            if (to.Length() <= step)
            {
                e.Position = points[next];
                at?.Invoke(next);
                bool rest = next > 0 && next % 12 == 0;
                After(rest ? stop : Tick, "expedition walk", () => Walk(e, points, next + 1, done, stop, at));
                return;
            }
            e.Position += Vector2.Normalize(to) * step;
            After(Tick, "expedition walk", () => Walk(e, points, next, done, stop, at));
        }

        private static string Gaps(Expedition e) => string.Join("｜", e.Team.Select(c =>
            c.Removed ? "不見了" : $"{c.Name} {(c.IsDead ? "死亡" : c.IsIncapacitated ? "倒地" : $"生命 {c.HealthPercentage:0}%")}，離 {Gap(e, c) / 100f:0.0} 公尺 @{Storage.HullName(c.CurrentHull)}{(c.Submarine == e.Site ? "" : $"（{c.Submarine?.Info?.Name ?? "船外"}）")}{(Hurt(c) is string h && h.Length > 0 ? $"，{h}" : "")}"));

        private static void Leg(Expedition e, string name)
        {
            int near = e.Team.Count(c => !c.Removed && !c.IsDead && Gap(e, c) < 600f);
            Log($"情境 {e.Label}{(e.Plain ? "（對照）" : "")} {name}：{near}/{e.Team.Count} 人在 6 公尺內｜{Gaps(e)}", near == e.Team.Count ? Color.LightGreen : Color.Orange);
        }

        private static void EndExpedition(Expedition e)
        {
            e.Done = true;
            Log($"情境 {e.Label}{(e.Plain ? "（對照）" : e.Off ? "（規則關）" : "")} 結果：" + string.Join("｜", e.Team.Select(c =>
            {
                var l = e.Lags[c];
                return $"{c.Name} 超過 10 公尺 {l.Far * Tick:0}/{l.Samples * Tick:0} 秒（最長連續 {l.LongestRun * Tick:0} 秒，最遠 {l.Max / 100f:0} 公尺）{(c.IsDead ? "，死亡" : c.IsIncapacitated ? "，倒地" : "")}";
            })), Color.LightGreen);
            if (e.Plain) { Config.Enabled = true; }
            SiteRules(true);
            foreach (var door in e.Opened.Where(d => !d.Item.Removed)) { door.TrySetState(false, false, true); }
            foreach (var c in e.Team.Where(c => !c.Removed && !c.IsDead))
            {
                c.SetOrder(new Order(OrderPrefab.Dismissal, null), isNewOrder: true, speak: false);
                c.TeleportTo(Submarine.MainSub.WorldPosition);
                c.CharacterHealth.RemoveAllAfflictions();
            }
            e.Leader.TeleportTo(Submarine.MainSub.WorldPosition);
            e.Leader.GodMode = false;
            if (e.Leader.AIController != null) { e.Leader.AIController.Enabled = true; }
        }

        /// <summary>
        /// explore wreck|beacon|ruin|outpost|ours [plain] [len=metres] [enter] [oneway|leave]: in to the farthest room (from 12 m outside with "enter"), back the same
        /// way, and out into the water through the way in ("leave": the leader is suddenly back aboard instead). "plain": CWP off, vanilla's follow order.
        /// </summary>
        private static bool LeadsOut(Hull hull) =>
            AIObjectiveLeaveSub.SeaGap(hull, holes: true) is Gap gap && LocalPath.LeadsOut(gap, AIObjectiveLeaveSub.Outward(gap, hull));

        private static Vector2? Doorstep(Hull hull, float distance)
        {
            var gap = AIObjectiveLeaveSub.SeaGap(hull, holes: true);
            if (gap == null) { return null; }
            Vector2 outward = gap.IsHorizontal ? new Vector2(Math.Sign(gap.WorldPosition.X - hull.WorldPosition.X), 0f) : new Vector2(0f, Math.Sign(gap.WorldPosition.Y - hull.WorldPosition.Y));
            Vector2 at = gap.WorldPosition + outward * distance;
            if (distance <= 0f) { return at; }
            // In the water, with room around it and nothing between it and the opening.
            if (Hull.FindHull(at, null, useWorldCoordinates: true) != null) { return null; }
            foreach (var side in new[] { Vector2.Zero, new Vector2(0f, 150f), new Vector2(0f, -150f), new Vector2(150f, 0f), new Vector2(-150f, 0f) })
            {
                if (Level.Loaded.IsPositionInsideWall(at + side)) { return null; }
            }
            return Submarine.CheckVisibility(ConvertUnits.ToSimUnits(gap.WorldPosition + outward * 120f), ConvertUnits.ToSimUnits(at), ignoreLevel: false, ignoreSubs: true, ignoreSensors: true) == null ? at : (Vector2?)null;
        }

        private static void Explore(string[] parts)
        {
            var e = StartExpedition(parts, 3);
            if (e == null) { return; }
            var way = e.Route.Select(w => w.WorldPosition).ToList();
            if (parts.Contains("enter") && Doorstep(e.Route[0].CurrentHull, 0f) is Vector2 sill) { way.Insert(0, sill); way.Insert(0, e.Position); }
            var gap = AIObjectiveLeaveSub.SeaGap(e.Route[0].CurrentHull, holes: true);
            After(10, "explore start", () =>
            {
                Leg(e, "出發");
                Walk(e, way, 1, () => After(15, "explore in", () =>
                {
                    Leg(e, "到最裡面 15 秒後");
                    if (parts.Contains("oneway")) { EndExpedition(e); return; }
                    if (parts.Contains("leave"))
                    {
                        // Left behind: the leader is back aboard, the team in the farthest room.
                        e.Position = Submarine.MainSub.WorldPosition;
                        Log($"情境 {e.Label}：{e.Leader.Name} 突然回到主艦，隊員還在最裡面");
                        for (int t = 30; t <= 240; t += 30)
                        {
                            int at = t;
                            After(t, "explore left", () =>
                            {
                                if (e.Done) { return; }
                                int aboard = e.Team.Count(c => WorldState.IsCrewSub(c.Submarine) && c.CurrentHull != null);
                                Log($"情境 {e.Label}{(e.Plain ? "（對照）" : "")} 留在裡面 +{at} 秒：{aboard}/{e.Team.Count} 人回到主艦｜" + string.Join("｜", e.Team.Select(c =>
                                    $"{c.Name} {(c.IsDead ? "死亡" : $"{c.HealthPercentage:0}%")} @{c.Submarine?.Info?.Name ?? "船外"} {Escort.Of(c)?.Status ?? ""}")), aboard == e.Team.Count ? Color.LightGreen : Color.Orange);
                                // Still someone in there: which doors are shut, and what works them.
                                if (e.Label == "beacon" && (at == 60 || at == 150) && e.Team.Any(c => c.Submarine == e.Site)) { Doors(new[] { "doors", "beacon" }); }
                                if (aboard == e.Team.Count || at >= 240) { EndExpedition(e); }
                            });
                        }
                        return;
                    }
                    var back = way.AsEnumerable().Reverse().ToList();
                    Walk(e, back, 1, () => After(15, "explore back", () =>
                    {
                        Leg(e, "回到入口 15 秒後");
                        if (gap == null) { EndExpedition(e); return; }
                        Vector2 hull = e.Route[0].CurrentHull.WorldPosition;
                        Vector2 outward = gap.IsHorizontal ? new Vector2(Math.Sign(gap.WorldPosition.X - hull.X), 0f) : new Vector2(0f, Math.Sign(gap.WorldPosition.Y - hull.Y));
                        Walk(e, new List<Vector2> { gap.WorldPosition, gap.WorldPosition + outward * 600f }, 0, () => After(40, "explore out", () =>
                        {
                            Leg(e, $"游到船外 40 秒後（{e.Team.Count(c => c.CurrentHull == null)} 人在水裡）");
                            EndExpedition(e);
                        }));
                    }));
                }));
            });
        }
    }
}
