using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>In a site: a fight, a door welded shut between the leader and the team, a mate out of air and guards out of rounds.</summary>
    internal static partial class DevTest
    {
        private static WayPoint RouteNode(Expedition e, int from, int step, float length)
        {
            float gone = 0f;
            var last = e.Route[from];
            for (int i = from + step; i >= 0 && i < e.Route.Count; i += step)
            {
                gone += Vector2.Distance(last.WorldPosition, e.Route[i].WorldPosition);
                last = e.Route[i];
                if (gone >= length && last.CurrentHull != null && last.CurrentHull != e.Route[from].CurrentHull) { return last; }
            }
            return null;
        }

        /// <summary>
        /// fight wreck|beacon|ruin [loose] [species=crawler]: halfway in, two monsters (their own AI, they can die) come
        /// from a room ahead and 20 s later two from a room behind. Who hurt whom (from the attack event), how far the
        /// team strays from the leader, how long until they're dead. "loose": the formation rules off.
        /// </summary>
        private static void SiteFight(string[] parts)
        {
            bool loose = parts.Contains("loose");
            string species = parts.FirstOrDefault(p => p.StartsWith("species="))?.Substring(8) ?? "crawler";
            var e = StartExpedition(parts, Math.Min(4, ManagedBots().Count() - 1));
            if (e == null) { return; }
            Escort.Settings.Formation = !loose;
            string label = $"fight{(loose ? "（對照：隊形規則關）" : "")}";
            var enemies = new List<Character>();
            var byEnemy = e.Team.ToDictionary(c => c, c => 0f);
            var byFriend = e.Team.ToDictionary(c => c, c => 0f);
            var byOther = e.Team.ToDictionary(c => c, c => 0f);
            var farthest = e.Team.ToDictionary(c => c, c => 0f);
            var elsewhere = e.Team.ToDictionary(c => c, c => 0);
            foreach (var member in e.Team)
            {
                var c = member;
                c.OnAttacked += (attacker, result) =>
                {
                    if (e.Done || result.Damage <= 0f) { return; }
                    if (attacker != null && attacker.IsHuman && attacker.IsOnPlayerTeam) { byFriend[c] += result.Damage; }
                    else if (attacker != null && enemies.Contains(attacker)) { byEnemy[c] += result.Damage; }
                    else { byOther[c] += result.Damage; }
                };
            }
            int goal = e.Route.Count / 2;
            while (goal > 1 && e.Route[goal].CurrentHull == null) { goal--; }
            void Wave(string side, int step)
            {
                var node = RouteNode(e, goal, step, 700f);
                if (node == null) { Log($"情境 {label}：{side}沒有夠遠的房間，這波跳過", Color.Orange); return; }
                for (int i = goal; i >= 0 && i < e.Route.Count && e.Route[i] != node; i += step)
                {
                    if (e.Route[i].ConnectedDoor is Door door && !door.IsOpen && !door.IsBroken) { door.TrySetState(true, false, true); e.Opened.Add(door); }
                }
                for (int i = 0; i < 2; i++)
                {
                    Entity.Spawner.AddCharacterToSpawnQueue(species.ToIdentifier(), node.WorldPosition, c =>
                    {
                        c.Params.DisableDistance = float.MaxValue;
                        c.Enabled = true;
                        enemies.Add(c);
                    });
                }
                Log($"情境 {label}：{side} {Vector2.Distance(node.WorldPosition, e.Position) / 100f:0} 公尺的 {Storage.HullName(node.CurrentHull)} 出現 2 隻 {species}（水 {node.CurrentHull.WaterPercentage:0}%）");
            }
            After(12, "fight walk", () => Walk(e, e.Route.Take(goal + 1).Select(w => w.WorldPosition).ToList(), 1, () => After(6, "fight begin", () =>
            {
                Log($"情境 {label}：隊長在 {Storage.HullName(e.Leader.CurrentHull)}（水 {e.Leader.CurrentHull?.WaterPercentage ?? 0f:0}%），" + string.Join("、", e.Team.Select(c => $"{c.Name} {Gap(e, c) / 100f:0.0} 公尺")));
                foreach (var c in e.Team) { byEnemy[c] = byFriend[c] = byOther[c] = 0f; }
                CloseCombat.Trace = new Dictionary<string, int>();
                double start = Timing.TotalTime, cleared = double.NaN;
                Wave("前方", 1);
                After(20, "fight rear", () => Wave("後方", -1));
                void Sample()
                {
                    if (e.Done) { return; }
                    double t = Timing.TotalTime - start;
                    var room = SiteWork.RoomOf(e.Leader.CurrentHull);
                    bool alive = false;
                    foreach (var m in enemies)
                    {
                        if (m.Removed || m.IsDead) { continue; }
                        m.Enabled = true;
                        alive = true;
                    }
                    if (alive)
                    {
                        foreach (var c in e.Team.Where(c => !c.Removed && !c.IsDead))
                        {
                            farthest[c] = Math.Max(farthest[c], Gap(e, c));
                            if (!room.Contains(c.CurrentHull)) { elsewhere[c]++; }
                        }
                        cleared = double.NaN;
                    }
                    else if (double.IsNaN(cleared)) { cleared = t; }
                    if (t < 90.0 && !(t > 25.0 && !alive && t - cleared > 5.0)) { After(Tick, "fight sample", Sample); return; }
                    int dead = enemies.Count(m => m.Removed || m.IsDead);
                    Log($"情境 {label} 結果：敵人 {dead}/{enemies.Count} 隻死亡，{(alive ? $"{t:0} 秒還沒清光" : $"{cleared:0} 秒清光")}｜" + string.Join("｜", e.Team.Select(c =>
                        $"{c.Name}（{Escort.Of(c)?.Status ?? "沒有陪同"}）{(c.IsDead ? "死亡" : c.IsIncapacitated ? "倒地" : $"生命 {c.HealthPercentage:0}%")}，受傷：怪物 {byEnemy[c]:0}、隊友 {byFriend[c]:0}、其他 {byOther[c]:0}，" +
                        $"離隊長最遠 {farthest[c] / 100f:0.0} 公尺，不在隊長的房間 {elsewhere[c] * Tick:0} 秒")) +
                        $"｜開火：{string.Join("、", CloseCombat.Trace.OrderByDescending(p => p.Value).Take(6).Select(p => $"{p.Key} {p.Value}"))}",
                        enemies.Count > 0 && !alive && byFriend.Values.Sum() < 1f && e.Team.All(c => !c.IsDead) ? Color.LightGreen : Color.Orange);
                    CloseCombat.Trace = null;
                    Escort.Settings.Formation = true;
                    foreach (var m in enemies.Where(m => !m.Removed)) { Entity.Spawner.AddEntityToRemoveQueue(m); }
                    EndExpedition(e);
                }
                Sample();
            })));
        }

        /// <summary>
        /// weld wreck|beacon|ruin [nocutter]: once the leader is through, a door on the way is shut and welded behind it.
        /// The team has plasma cutters (or not). Cut open, round another way or stuck, and did a drier room get water?
        /// </summary>
        private static void WeldTest(string[] parts)
        {
            bool cutters = !parts.Contains("nocutter");
            var e = StartExpedition(parts, 3);
            if (e == null) { return; }
            if (cutters && Prefab("plasmacutter", out var cutter) && Prefab("oxygentank", out var tank))
            {
                foreach (var c in e.Team.Where(c => c.Inventory.FindItemByIdentifier("plasmacutter".ToIdentifier(), recursive: true) == null))
                {
                    Entity.Spawner.AddItemToSpawnQueue(cutter, c.Inventory, onSpawned: it => { if (it.OwnInventory.IsEmpty()) { Entity.Spawner.AddItemToSpawnQueue(tank, it.OwnInventory); } });
                }
            }
            int at = Enumerable.Range(2, Math.Max(0, e.Route.Count - 4)).Where(i => e.Route[i].ConnectedDoor is Door d && !d.IsBroken && d.LinkedGap?.IsRoomToRoom == true)
                .OrderBy(i => Math.Abs(i - e.Route.Count / 2)).DefaultIfEmpty(-1).First();
            if (at < 0) { Log("情境 weld：路線上沒有房間之間的門", Color.Orange); EndExpedition(e); return; }
            var door = e.Route[at].ConnectedDoor;
            int stop = Math.Min(e.Route.Count - 1, at + 4);
            After(12, "weld walk", () => Walk(e, e.Route.Take(at).Select(w => w.WorldPosition).ToList(), 1, () => After(6, "weld shut", () =>
            {
                // The team waits before it; only the leader goes on.
                e.Leave.Add(door);
                e.Position = e.Route[stop].WorldPosition;
                e.Leader.TeleportTo(e.Position);
                // Welded the moment it's shut: with a pause in between, someone on the way through opened it again.
                int tries = 0;
                void Shut(Action then)
                {
                    if (!door.IsClosed && ++tries < 60)
                    {
                        door.TrySetState(false, false, true);
                        After(Tick, "weld shut", () => Shut(then));
                        return;
                    }
                    door.Stuck = 100f;
                    then();
                }
                Shut(() =>
                {
                    var sides = door.LinkedGap.linkedTo.OfType<Hull>().ToList();
                    var water = sides.ToDictionary(h => h, h => h.WaterPercentage);
                    var dry = Hull.HullList.Where(h => h.Submarine == e.Site && h.WaterPercentage < 10f).ToList();
                    string name = $"{door.Item.Name}#{door.Item.ID}";
                    Log($"情境 weld{(cutters ? "" : " nocutter")}：{name} 焊死（{door.Stuck:0}%，關著：{(door.IsClosed ? "是" : "否")}），兩側水 {string.Join("/", sides.Select(h => $"{Storage.HullName(h)} {h.WaterPercentage:0}%"))}，" +
                        $"可以切：{(SelfRescue.CanCut(door, e.Team[0], false) ? "是" : "否")}（會讓水灌進乾的房間：{(SelfRescue.SafeToOpen(door, false) ? "否" : "是")}），隊長在門後 {Vector2.Distance(door.Item.WorldPosition, e.Position) / 100f:0.0} 公尺；" +
                        string.Join("、", e.Team.Select(c => $"{c.Name} {Gap(e, c) / 100f:0.0} 公尺")));
                    Log($"情境 weld 開始時：{SeaWays(e.Site)}｜測試自己開過的門：{string.Join("、", e.Opened.Select(d => $"{d.Item.Name}#{d.Item.ID}{(d.LinkedGap?.IsRoomToRoom == false ? "（通海）" : "")}"))}");
                    if (!door.IsClosed || door.Stuck < 99f) { Log($"情境 weld 結果：無效，門沒有焊死（開著 {door.IsOpen}，開度 {door.OpenState:0.00}，卡死 {door.IsJammed}）", Color.Red); EndExpedition(e); return; }
                    for (int t = 30; t <= 150; t += 30)
                    {
                        int sec = t;
                        After(t, "weld check", () =>
                        {
                            if (e.Done) { return; }
                            // Near the leader isn't enough: the other side of the door is near as well.
                            int near = e.Team.Count(c => !c.IsDead && Gap(e, c) < 600f && c.CanSeeTarget(e.Leader));
                            bool done = near == e.Team.Count || sec >= 150;
                            Log($"情境 weld{(cutters ? "" : " nocutter")} {(done ? "結果" : "")} +{sec} 秒：{near}/{e.Team.Count} 人到隊長身邊（看得到他），門 {(door.IsBroken ? "切開了" : $"焊住 {door.Stuck:0}%、耐久 {door.Item.ConditionPercentage:0}%")}，" +
                                $"新淹水的乾房間 {dry.Count(h => !h.Removed && h.WaterPercentage > 20f)}/{dry.Count}，兩側水 {string.Join("/", sides.Select(h => $"{water[h]:0}→{h.WaterPercentage:0}%"))}｜{Gaps(e)}", near == e.Team.Count ? Color.LightGreen : Color.Orange);
                            Log($"　　{SeaWays(e.Site)}");
                            if (!done) { return; }
                            door.Stuck = 0f;
                            door.Item.Condition = door.Item.MaxCondition;
                            EndExpedition(e);
                        });
                    }
                });
            })));
        }

        /// <summary>
        /// share wreck|ruin: one of three has 8 % left and no spare, the others have one each; 45 s later the guards' rounds
        /// are taken away. Does a teammate change its tank, is there a warning?
        /// </summary>
        private static void ShareTest(string[] parts)
        {
            var e = StartExpedition(parts, 3);
            if (e == null) { return; }
            var thirsty = e.Team[2];
            After(15, "share low", () =>
            {
                var gear = DivingGear.WornDivingGear(thirsty, out _);
                var worn = gear?.OwnInventory?.AllItems.FirstOrDefault(i => i.HasTag(Tags.OxygenSource));
                foreach (var spare in thirsty.Inventory.FindAllItems(i => i.HasTag(Tags.OxygenSource) && i != worn, recursive: true).ToList()) { spare.Drop(thirsty); Entity.Spawner.AddEntityToRemoveQueue(spare); }
                if (worn == null) { Log("情境 share 無效：沒有穿著的氧氣瓶", Color.Red); EndExpedition(e); return; }
                worn.Condition = worn.MaxCondition * 0.08f;
                Log($"情境 share：{thirsty.Name} 的氧氣瓶剩 8%，沒有備用瓶（頭在水裡：{(thirsty.AnimController.HeadInWater ? "是" : "否")}）｜" + string.Join("、", e.Team.Where(c => c != thirsty).Select(c =>
                    $"{c.Name} 備用瓶 {(Escort.SpareTank(c, 50f) != null ? "有" : "沒有")}")));
                After(45, "share result", () =>
                {
                    DivingGear.WornDivingGear(thirsty, out float now);
                    Log($"情境 share 結果：45 秒後 {thirsty.Name} 的氧氣瓶 {now:0}%，{(Supplies.IsLeaving(thirsty) ? "還在回船" : "沒有要回船")}（氧氣還能撐 {Supplies.AirLeft(thirsty):0} 秒；從隊長那裡回船 {Supplies.WayHome(e.Leader):0} 秒 × {Supplies.Settings.Margin:0.0} ＋ {Supplies.Settings.Reserve:0}，夠用要再多 {Supplies.Settings.Notice:0}），離隊長 {Gap(e, thirsty) / 100f:0} 公尺，{(thirsty.IsDead ? "死亡" : thirsty.IsIncapacitated ? "倒地" : $"生命 {thirsty.HealthPercentage:0}%")}，" +
                        $"{string.Join("、", e.Team.Where(c => c != thirsty).Select(c => $"{c.Name} 備用瓶 {(Escort.SpareTank(c, 50f) != null ? "還在" : "用掉了")}"))}", now > 30f ? Color.LightGreen : Color.Orange);
                    foreach (var c in e.Team)
                    {
                        foreach (var mag in c.Inventory.FindAllItems(i => i.Prefab.Identifier == "smgmagazine".ToIdentifier(), recursive: true).ToList()) { mag.Drop(c); Entity.Spawner.AddEntityToRemoveQueue(mag); }
                    }
                    After(10, "share ammo", () =>
                    {
                        Log($"情境 share 彈藥：拿走彈匣 10 秒後 {string.Join("、", e.Team.Select(Escort.Of).Where(o => o?.Role == EscortRole.Guard).Select(o => $"{o.character.Name} 槍 {(o.HasGun ? "有" : "沒有")}、彈藥 {(o.HasRounds ? "有" : "沒有")}"))}｜{Supplies.Summary()}");
                        EndExpedition(e);
                    });
                });
            });
        }
    }
}
