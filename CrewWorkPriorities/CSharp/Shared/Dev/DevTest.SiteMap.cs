using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>How a site hangs together: its rooms, the ways between them and out, and what blocks them.</summary>
    internal static partial class DevTest
    {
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
    }
}
