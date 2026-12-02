using Barotrauma;
using Barotrauma.Items.Components;
using FarseerPhysics;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>Scenarios with the escort order: what it takes along, getting out, the way back.</summary>
    internal static partial class DevTest
    {
        /// <summary>
        /// A helper with a dead scooter, its tools and little room, asked to keep more places free than it has:
        /// what goes, what stays, and that the restock doesn't bring it back while the order runs.
        /// </summary>
        private static void EscortspaceScenario(string[] parts)
        {
            var spawner = Entity.Spawner;
            var bots = ManagedBots().ToList();
            if (bots.Count < 2 || !OrderPrefab.Prefabs.TryGet(Escort.OrderId, out OrderPrefab escortPrefab)) { Log("要兩個 bot 和陪同指令", Color.Orange); return; }
            var helper = bots.FirstOrDefault(c => c.Info?.Job?.Prefab.Identifier == "assistant".ToIdentifier()) ?? bots[0];
            var charge = bots.First(c => c != helper);
            int wanted = Escort.Settings.FreeSlots;
            if (Prefab("underwaterscooter", out var scooterPrefab)) { spawner.AddItemToSpawnQueue(scooterPrefab, helper.Inventory); }
            After(2, "space order", () =>
            {
                int before = OutsideLoad.FreePlaces(helper);
                Escort.Settings.FreeSlots = before + 3;
                Log($"情境 escortspace：{helper.Name} 現在空位 {before} 格，要求 {before + 3} 格；可以收的：{string.Join("、", OutsideLoad.NotNeeded(helper, i => false, charge).Select(i => i.Name))}");
                helper.SetOrder(new Order(escortPrefab, null, null, null).WithOption("assist".ToIdentifier()).WithOrderGiver(charge).WithManualPriority(CharacterInfo.HighestManualOrderPriority), isNewOrder: true, speak: false);
            });
            for (int t = 15; t <= 180; t += 15)
            {
                int at = t;
                After(t, "space watch", () =>
                {
                    Log($"情境 escortspace +{at}s：空位 {OutsideLoad.FreePlaces(helper)}/{Escort.Settings.FreeSlots}｜助推器 {(helper.Inventory.FindItemByTag(Tags.Scooter, recursive: true) == null ? "已收起來" : "還帶著")}｜{Escort.Of(helper)?.Status ?? "沒有陪同指令"}｜" +
                        $"做 {((HumanAIController)helper.AIController).ObjectiveManager.CurrentObjective?.DebugTag}");
                    if (at >= 180) { Escort.Settings.FreeSlots = wanted; Log(Inventories()); }
                });
            }
        }

        /// <summary>A new hire with every pocket full and no bag gets the escort order: no juggling through the hands, no loop.</summary>
        private static void EscortkitScenario(string[] parts)
        {
            var spawner = Entity.Spawner;
            var bots = ManagedBots().ToList();
            if (bots.Count < 2 || !OrderPrefab.Prefabs.TryGet(Escort.OrderId, out OrderPrefab escortPrefab)) { Log("要兩個 bot 和陪同指令", Color.Orange); return; }
            string role = parts.Length > 2 ? parts[2] : "guard";
            var escort = bots.FirstOrDefault(c => c.Info?.Job?.Prefab.Identifier == "assistant".ToIdentifier()) ?? bots[0];
            var charge = bots.First(c => c != escort);
            var bag = escort.Inventory.GetItemInLimbSlot(InvSlotType.Bag);
            if (bag != null) { bag.Drop(escort); Log($"情境 escortkit：{escort.Name} 卸下 {bag.Name}"); }
            int free = Enumerable.Range(0, escort.Inventory.Capacity).Count(i => escort.Inventory.SlotTypes[i] == InvSlotType.Any && escort.Inventory.GetItemAt(i) == null);
            if (Prefab("flashlight", out var junk))
            {
                for (int i = 0; i < free; i++) { spawner.AddItemToSpawnQueue(junk, escort.Inventory); }
            }
            if (role == "assist" && OpenCabinet() is Item cabinet && Prefab("toolbelt", out var belt))
            {
                spawner.AddItemToSpawnQueue(belt, cabinet.OwnInventory, onSpawned: b => Log($"情境 escortkit：{cabinet.Name} @ {cabinet.CurrentHull?.DisplayName?.Value} 放一條 {b.Name}"));
            }
            Log($"情境 escortkit：{escort.Name} 口袋空位 {free} 格塞滿手電筒；3 秒後由 {charge.Name} 下陪同指令（{role}）");
            After(3, "escortkit order", () =>
            {
                var order = new Order(escortPrefab, null, null, null).WithOption(role.ToIdentifier()).WithOrderGiver(charge).WithManualPriority(CharacterInfo.HighestManualOrderPriority);
                escort.SetOrder(order, isNewOrder: true, speak: false);
                Log(Inventories());
            });
            for (int t = 15; t <= 150; t += 15)
            {
                int at = t;
                After(t, "escortkit watch", () =>
                {
                    var held = string.Join("、", escort.HeldItems.Where(h => h != null).Select(h => h.Name));
                    Log($"情境 escortkit +{at}s：{Escort.Of(escort)?.Status ?? "沒有陪同指令"}｜手上：{(held.Length > 0 ? held : "空")}");
                    if (at % 45 == 0) { Log(Inventories()); }
                });
            }
        }

        /// <summary>A suited bot deep in a passage the sub can't be seen from, with the way it came recorded, ordered back.</summary>
        private static void TrailScenario(string[] parts)
        {
            var sub = Submarine.MainSub;
            var bot = ManagedBots().FirstOrDefault(c => c.Inventory.FindEquippedItemByTag(Tags.HeavyDivingGear) == null);
            var lockerSuit = Item.ItemList.FirstOrDefault(i => i.HasTag(Tags.HeavyDivingGear) && i.Container != null && i.Submarine == sub && i.OwnInventory?.AllItems.Any(t => t.HasTag(Tags.OxygenSource)) == true);
            var exit = Hull.HullList.Where(h => h.Submarine == sub && Escort.IsExit(h)).OrderBy(h => h.WorldPosition.Y).FirstOrDefault();
            if (bot == null || lockerSuit == null || exit == null) { Log("要一個沒穿潛水衣的 bot、櫃子裡有氧氣的潛水衣、一個出口房間", Color.Orange); return; }
            bool Hidden(Vector2 a, Vector2 b) => Submarine.CheckVisibility(ConvertUnits.ToSimUnits(a), ConvertUnits.ToSimUnits(b), ignoreLevel: false, ignoreSubs: true, ignoreSensors: true) != null;
            var level = WayPoint.WayPointList.Where(w => w.Submarine == null).ToList();
            var start = level.OrderBy(w => Vector2.DistanceSquared(w.WorldPosition, exit.WorldPosition)).FirstOrDefault();
            if (start == null) { Log("關卡沒有路點", Color.Orange); return; }
            var prev = new Dictionary<WayPoint, WayPoint> { [start] = null };
            var length = new Dictionary<WayPoint, float> { [start] = 0f };
            var queue = new Queue<WayPoint>();
            queue.Enqueue(start);
            WayPoint far = null;
            while (queue.Count > 0)
            {
                var w = queue.Dequeue();
                foreach (var e in w.linkedTo)
                {
                    if (e is not WayPoint n || n.Submarine != null || prev.ContainsKey(n)) { continue; }
                    prev[n] = w;
                    length[n] = length[w] + Vector2.Distance(w.WorldPosition, n.WorldPosition);
                    if (length[n] > 40000f) { continue; }
                    queue.Enqueue(n);
                    // The nearest spot (along the waypoints) from which rock hides the sub, at least 15 m out.
                    if (length[n] > 1500f && Hidden(n.WorldPosition, exit.WorldPosition) && (far == null || length[n] < length[far])) { far = n; }
                }
            }
            if (far == null) { Log($"沒有被岩壁擋住看不到船的路點（關卡路點 {level.Count} 個，走得到 {prev.Count} 個）", Color.Orange); return; }
            var nodes = new List<Vector2>();
            for (var w = far; w != null; w = prev[w]) { nodes.Add(w.WorldPosition); }
            nodes.Reverse();
            var route = new List<Vector2> { nodes[0] };
            for (int i = 1; i < nodes.Count; i++)
            {
                Vector2 a = nodes[i - 1], b = nodes[i];
                int steps = Math.Max(1, (int)(Vector2.Distance(a, b) / 100f));
                for (int k = 1; k <= steps; k++) { route.Add(Vector2.Lerp(a, b, k / (float)steps)); }
            }
            bool suited = bot.Inventory.TryPutItem(lockerSuit, bot, new List<InvSlotType> { InvSlotType.OuterClothes });
            Log($"情境 trail：{bot.Name} 穿上 {lockerSuit.Name}（{(suited ? "已穿" : "沒穿上")}），路線 {route.Count} 點、約 {length[far] / 100f:0} 公尺，終點看不到船");
            After(2, "trail start", () =>
            {
                // The test is the way back, not the suit's depth rating: no crushing or drowning for this bot.
                bot.GodMode = true;
                Trail.TestRoute(bot, route);
                bot.TeleportTo(route[route.Count - 1]);
                Log($"情境 trail：{bot.Name} 傳送到路線終點（{(bot.CurrentHull == null ? "船外" : bot.CurrentHull.DisplayName.Value)}）");
            });
            // Once it is really out there (in the same frame vanilla still counts it aboard and the order completes at once).
            After(4, "trail order", () =>
            {
                // As the command menu gives it: at the top manual priority (0 would rank below everything).
                var order = new Order(OrderPrefab.Prefabs["return".ToIdentifier()], null, null, null).WithManualPriority(CharacterInfo.HighestManualOrderPriority);
                bot.SetOrder(order, isNewOrder: true, speak: false);
                Log($"情境 trail：下令 {bot.Name} 返回潛水艇（{(bot.CurrentHull == null ? "在船外" : $"在 {bot.CurrentHull.DisplayName.Value}")}）");
                Log(Orders(bot.Name));
            });
            After(5, "trail orders", () => Log(Orders(bot.Name)));
            After(15, "trail orders", () => Log(Orders(bot.Name)));
            for (int t = 10; t <= 300; t += 10)
            {
                int at = t;
                After(t, "trail watch", () =>
                {
                    var current = ((HumanAIController)bot.AIController).ObjectiveManager.CurrentObjective;
                    Log($"情境 trail +{at}s：{bot.Name} {(bot.CurrentHull != null ? $"在船內 {bot.CurrentHull.DisplayName.Value}" : $"在船外，離出口 {Vector2.Distance(bot.WorldPosition, exit.WorldPosition) / 100f:0} 公尺")}" +
                        $"｜{(bot.IsDead ? "死亡" : $"氧氣 {bot.Oxygen:0}")}｜做 {current?.Identifier.Value ?? "無"}｜{Trail.TestState(bot)}");
                    if (at >= 300 || bot.CurrentHull != null) { bot.GodMode = false; }
                });
            }
        }

        /// <summary>
        /// The player suits up and goes out first; the escort, aboard without a suit, has to get one and follow.
        /// "flood": the exit room fills with water as when the player opened the outer hatch.
        /// </summary>
        private static void EscortoutScenario(string[] parts)
        {
            var sub = Submarine.MainSub;
            var bots = ManagedBots().ToList();
            if (bots.Count < 2 || !OrderPrefab.Prefabs.TryGet(Escort.OrderId, out OrderPrefab escortPrefab)) { Log("要兩個 bot 和陪同指令", Color.Orange); return; }
            var escort = bots.FirstOrDefault(c => c.Inventory.FindEquippedItemByTag(Tags.HeavyDivingGear) == null && c.Info?.Job?.Prefab.Identifier == "assistant".ToIdentifier())
                ?? bots.FirstOrDefault(c => c.Inventory.FindEquippedItemByTag(Tags.HeavyDivingGear) == null);
            var charge = bots.FirstOrDefault(c => c != escort);
            var lockerSuit = Item.ItemList.FirstOrDefault(i => i.HasTag(Tags.HeavyDivingGear) && i.Container != null && i.Submarine == sub && i.OwnInventory?.AllItems.Any(t => t.HasTag(Tags.OxygenSource)) == true);
            var exit = Hull.HullList.Where(h => h.Submarine == sub && Escort.IsExit(h)).OrderBy(h => h.WorldPosition.Y).FirstOrDefault();
            if (escort == null || charge == null || exit == null) { Log("要一個沒穿潛水衣的 bot、另一個 bot 和一個出口房間", Color.Orange); return; }
            // Out in open water: not a level waypoint the sub happens to sit on (that is inside a hull).
            var spot = WayPoint.WayPointList.Where(w => w.Submarine == null && Hull.FindHull(w.WorldPosition, null, useWorldCoordinates: true) == null &&
                    Vector2.Distance(w.WorldPosition, sub.WorldPosition) > Math.Max(sub.Borders.Width, sub.Borders.Height) / 2f + 150f &&
                    Vector2.Distance(w.WorldPosition, exit.WorldPosition) > 600f)
                .OrderBy(w => Math.Abs(Vector2.Distance(w.WorldPosition, exit.WorldPosition) - 1000f)).FirstOrDefault();
            if (spot == null) { Log("關卡沒有路點", Color.Orange); return; }
            if (charge.Inventory.FindEquippedItemByTag(Tags.HeavyDivingGear) == null && lockerSuit != null)
            {
                charge.Inventory.TryPutItem(lockerSuit, charge, new List<InvSlotType> { InvSlotType.OuterClothes });
            }
            bool flood = parts.Length > 2 && parts[2] == "flood";
            Log($"情境 escortout：{charge.Name}（陪同對象，{(charge.Inventory.FindEquippedItemByTag(Tags.HeavyDivingGear) != null ? "穿好潛水衣" : "沒潛水衣")}）先出去到 {spot.WorldPosition}（離 {Storage.HullName(exit)} {Vector2.Distance(spot.WorldPosition, exit.WorldPosition) / 100f:0} 公尺）；" +
                $"{escort.Name} 沒穿潛水衣，3 秒後接到陪同（助手）{(flood ? "；出口房間灌滿水" : "")}");
            charge.GodMode = true;
            // Stays put like a player waiting out there (its own AI would swim back in).
            if (charge.AIController != null) { charge.AIController.Enabled = false; }
            Vector2 hold = spot.WorldPosition;
            charge.TeleportTo(hold);
            if (flood) { exit.WaterVolume = exit.Volume; }
            After(3, "escortout order", () =>
            {
                var order = new Order(escortPrefab, null, null, null).WithOption("assist".ToIdentifier()).WithOrderGiver(charge).WithManualPriority(CharacterInfo.HighestManualOrderPriority);
                escort.SetOrder(order, isNewOrder: true, speak: false);
            });
            // The charge stays out there (its own AI would swim back in).
            for (int t = 1; t <= 180; t++) { After(t, "escortout hold", () => { if (Vector2.DistanceSquared(charge.WorldPosition, hold) > 100f * 100f) { charge.TeleportTo(hold); } }); }
            for (int t = 10; t <= 180; t += 10)
            {
                int at = t;
                After(t, "escortout watch", () =>
                {
                    var m = ((HumanAIController)escort.AIController).ObjectiveManager;
                    var chain = m.CurrentObjective?.GetSubObjectivesRecursive(includingSelf: true).Select(o => o.Identifier.Value) ?? Enumerable.Empty<string>();
                    var suit = escort.Inventory.FindEquippedItemByTag(Tags.HeavyDivingGear);
                    Log($"情境 escortout +{at}s：{escort.Name} {(escort.CurrentHull != null ? $"在 {Storage.HullName(escort.CurrentHull)}" : "在船外")}，離 {charge.Name} {Vector2.Distance(escort.WorldPosition, charge.WorldPosition) / 100f:0} 公尺" +
                        $"｜{(suit != null ? $"穿著 {suit.Name}" : "沒穿潛水衣")}｜{Escort.Of(escort)?.Status ?? "沒有陪同指令"}｜做 {string.Join(" > ", chain)}");
                    if (at >= 180)
                    {
                        charge.GodMode = false;
                        if (charge.AIController != null) { charge.AIController.Enabled = true; }
                    }
                });
            }
        }
    }
}
