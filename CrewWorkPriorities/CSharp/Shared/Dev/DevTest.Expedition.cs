using Barotrauma;
using Barotrauma.Items.Components;
using FarseerPhysics;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>Walking a team through a site, with everyone's way and gear on record.</summary>
    internal static partial class DevTest
    {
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
