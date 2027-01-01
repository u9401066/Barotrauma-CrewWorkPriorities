using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>Scenarios aboard: putting things away, charging, pockets.</summary>
    internal static partial class DevTest
    {
        /// <summary>A storage cabinet of ours anyone may open, with room, not a refiller.</summary>
        private static Item OpenCabinet(Func<Item, bool> extra = null) => Item.ItemList
            .Where(i => Storage.IsStorage(i) && i.Submarine == Submarine.MainSub && !i.HasTag("securecontainer".ToIdentifier()) &&
                !Storage.IsRefiller(i, false) && !Storage.IsRefiller(i, true) && i.OwnInventory != null &&
                Enumerable.Range(0, i.OwnInventory.Capacity).Any(s => i.OwnInventory.GetItemAt(s) == null) && (extra?.Invoke(i) ?? true))
            .OrderBy(i => i.ID).FirstOrDefault();

        /// <summary>Ordered to prepare for an expedition, suited up, then called off ("算了"): the suit must go back.</summary>
        private static void SuitScenario(string[] parts)
        {
            var bot = ManagedBots().FirstOrDefault(c => c.Inventory.FindEquippedItemByTag(Tags.HeavyDivingGear) == null);
            // A suit out of a locker (as when it's really put on), so a locker has room for it again.
            var lockerSuit = Item.ItemList.FirstOrDefault(i => i.HasTag(Tags.HeavyDivingGear) && i.Container != null && i.Container.HasTag("divingsuitcontainer".ToIdentifier()) && i.Submarine == Submarine.MainSub);
            if (bot == null || lockerSuit == null) { Log("沒有可用的 bot 或櫃子裡沒有潛水衣", Color.Orange); return; }
            var from = lockerSuit.Container;
            {
                var suit = lockerSuit;
                bool worn = bot.Inventory.TryPutItem(suit, bot, new List<InvSlotType> { InvSlotType.OuterClothes });
                Log($"情境 suit：從 {from.Name} @ {from.CurrentHull?.DisplayName?.Value} 拿出 {suit.Name}");
                // As in play: CWP's chores keep vanilla's own unequip from ever running, so only CWP can take it off.
                DivingGear.TestBlockVanilla = bot;
                var order = new Order(OrderPrefab.Prefabs["prepareforexpedition".ToIdentifier()], null, null, null);
                bot.SetOrder(order, isNewOrder: true, speak: false);
                Log($"情境 suit：{bot.Name} 穿上 {suit.Name}（{(worn ? "已穿" : "沒穿上")}），下令準備出艙；15 秒後取消");
                After(15, "suit dismiss", () =>
                {
                    bot.SetOrder(order.GetDismissal(), isNewOrder: true, speak: false);
                    Log($"情境 suit：取消 {bot.Name} 的出艙命令（剩 {((HumanAIController)bot.AIController).ObjectiveManager.CurrentOrders.Count} 道命令）");
                });
                for (int t = 25; t <= 150; t += 15)
                {
                    int at = t;
                    After(t, "suit watch", () =>
                    {
                        var worn2 = bot.Inventory.FindEquippedItemByTag(Tags.HeavyDivingGear);
                        Log($"情境 suit +{at}s：{bot.Name} {(worn2 != null ? "還穿著潛水衣" : "已脫下")}；潛水衣在 {suit.Container?.Name ?? (suit.ParentInventory?.Owner as Character)?.Name ?? "地上"}" +
                            $"{(suit.Container == from ? "（放回原來的櫃子）" : "")}｜CWP：{DivingGear.StowReason(bot) ?? "還沒判斷"}");
                        if (at >= 150) { DivingGear.TestBlockVanilla = null; }
                    });
                }
            }
        }

        /// <summary>A scooter with a nearly dead cell put away in a cabinet: someone swaps the cell, the old one goes to a dock.</summary>
        private static void RechargeScenario(string[] parts)
        {
            var spawner = Entity.Spawner;
            var cabinet = OpenCabinet();
            if (cabinet == null || !Prefab("underwaterscooter", out var scooterPrefab) || !Prefab("batterycell", out var cellPrefab)) { Log("沒有可用的櫃子", Color.Orange); return; }
            spawner.AddItemToSpawnQueue(scooterPrefab, cabinet.OwnInventory, onSpawned: scooter =>
            {
                foreach (var old in scooter.OwnInventory.AllItems.ToList()) { Entity.Spawner.AddItemToRemoveQueue(old); }
                spawner.AddItemToSpawnQueue(cellPrefab, scooter.OwnInventory, condition: 8f, onSpawned: cell =>
                    Log($"情境 recharge：{cabinet.Name} @ {cabinet.CurrentHull?.DisplayName?.Value} 放了 {scooter.Name}，電池剩 {cell.ConditionPercentage:0}%"));
                for (int t = 30; t <= 240; t += 30)
                {
                    int at = t;
                    After(t, "recharge watch", () =>
                    {
                        var cell = scooter.OwnInventory.AllItems.FirstOrDefault();
                        Log($"情境 recharge +{at}s：{scooter.Name} 的電池 {(cell == null ? "沒有" : $"{cell.ConditionPercentage:0}%")}｜{Recharge.Summary()}");
                    });
                }
            });
        }

        /// <summary>A 20% tank and a 10% cell left in an ordinary cabinet: reshelving takes them to a shelf / dock.</summary>
        private static void RefillScenario(string[] parts)
        {
            var spawner = Entity.Spawner;
            var cabinet = OpenCabinet();
            if (cabinet == null || !Prefab("oxygentank", out var tankPrefab) || !Prefab("batterycell", out var cellPrefab)) { Log("沒有可用的櫃子", Color.Orange); return; }
            Item tank = null, cell = null;
            spawner.AddItemToSpawnQueue(tankPrefab, cabinet.OwnInventory, condition: 20f, onSpawned: i => tank = i);
            spawner.AddItemToSpawnQueue(cellPrefab, cabinet.OwnInventory, condition: 10f, onSpawned: i => cell = i);
            Log($"情境 refill：{cabinet.Name} @ {cabinet.CurrentHull?.DisplayName?.Value} 放 20% 氧氣瓶、10% 電池");
            for (int t = 30; t <= 300; t += 30)
            {
                int at = t;
                After(t, "refill watch", () => Log($"情境 refill +{at}s：氧氣瓶在 {tank?.Container?.Name ?? "?"}（{tank?.ConditionPercentage:0}%）、電池在 {cell?.Container?.Name ?? "?"}（{cell?.ConditionPercentage:0}%）"));
            }
        }

        /// <summary>Every charging dock full of charged cells, a dead one in a cabinet: one charged cell must make room.</summary>
        private static void RotateScenario(string[] parts)
        {
            var spawner = Entity.Spawner;
            var cabinet = OpenCabinet();
            if (cabinet == null || !Prefab("batterycell", out var cellPrefab)) { Log("沒有可用的櫃子", Color.Orange); return; }
            int added = 0;
            foreach (var dock in Storage.Refillers(battery: true).ToList())
            {
                var inv = dock.OwnInventory;
                if (inv == null) { continue; }
                for (int s = 0; s < inv.Capacity; s++)
                {
                    if (inv.GetItemAt(s) != null) { continue; }
                    spawner.AddItemToSpawnQueue(cellPrefab, inv, condition: 100f);
                    added++;
                }
            }
            Item dead = null;
            spawner.AddItemToSpawnQueue(cellPrefab, cabinet.OwnInventory, condition: 10f, onSpawned: i => dead = i);
            Log($"情境 rotate：充電座補滿 {added} 顆充飽的電池；{cabinet.Name} @ {cabinet.CurrentHull?.DisplayName?.Value} 放一顆 10% 的");
            for (int t = 30; t <= 300; t += 30)
            {
                int at = t;
                After(t, "rotate watch", () => Log($"情境 rotate +{at}s：沒電的電池在 {dead?.Container?.Name ?? (dead?.ParentInventory?.Owner as Character)?.Name ?? "?"}（{dead?.ConditionPercentage:0}%）"));
            }
        }

        /// <summary>Things on the floor next to a bot: the cleanup puts each into its zone.</summary>
        private static void FloorScenario(string[] parts)
        {
            var spawner = Entity.Spawner;
            var bot = ManagedBots().FirstOrDefault();
            if (bot == null) { return; }
            foreach (var id in new[] { "weldingfueltank", "batterycell", "fuelrod", "iron", "smgmagazine", "antibleeding1", "wrench" })
            {
                if (Prefab(id, out var p)) { spawner.AddItemToSpawnQueue(p, bot.WorldPosition + new Vector2(Rand.Range(-60f, 60f), 0f)); }
            }
            Log($"情境 floor：在 {bot.Name} 旁邊（{bot.CurrentHull?.DisplayName?.Value}）丟了 7 樣東西");
        }

        /// <summary>A bot with a toolbelt and loose tools/medicine: they go into the belt.</summary>
        private static void PocketsScenario(string[] parts)
        {
            if (parts.Contains("packed")) { PackedBagScenario(); return; }
            var spawner = Entity.Spawner;
            var bot = ManagedBots().FirstOrDefault(c => c.Inventory.GetItemInLimbSlot(InvSlotType.Bag) == null);
            if (bot == null || !Prefab("toolbelt", out var belt)) { Log("每個 bot 都有背包欄的東西了", Color.Orange); return; }
            spawner.AddItemToSpawnQueue(belt, bot.Inventory, slot: InvSlotType.Bag, onSpawned: b => Log($"情境 pockets：{bot.Name} 背上 {b.Name}（{bot.Inventory.GetItemInLimbSlot(InvSlotType.Bag)?.Name ?? "沒背上"}）"));
            After(20, "pockets", () => Log(Inventories()));
        }

        /// <summary>A duffel bag with things in it and a modded item without a preferred container on the floor.</summary>
        private static void Floor2Scenario(string[] parts)
        {
            var spawner = Entity.Spawner;
            var bot = ManagedBots().FirstOrDefault();
            if (bot == null || !Prefab("duffelbag", out var duffel)) { return; }
            var plain = ItemPrefab.Prefabs.Where(p => !p.PreferredContainers.Any() && p.Tags.Contains("smallitem".ToIdentifier()) && p.ConfigElement?.Element != null &&
                    p.ConfigElement.Element.Elements().Any(e => e.Name.LocalName.Equals("Holdable", StringComparison.OrdinalIgnoreCase) || e.Name.LocalName.Equals("Pickable", StringComparison.OrdinalIgnoreCase)) &&
                    !Weapons.Get(p).WeaponLike && ItemCatalog.Of(p)?.TurretAmmo != true && !p.HideInMenus)
                .OrderBy(p => p.Identifier.Value).Take(2).ToList();
            Vector2 at = bot.WorldPosition;
            spawner.AddItemToSpawnQueue(duffel, at + new Vector2(40f, 0f), onSpawned: bag =>
            {
                foreach (var id in new[] { "wrench", "antibleeding1", "batterycell" })
                {
                    if (Prefab(id, out var p)) { Entity.Spawner.AddItemToSpawnQueue(p, bag.OwnInventory); }
                }
                Log($"情境 floor2：{bot.CurrentHull?.DisplayName?.Value} 地上放 {bag.Name}（裡面 扳手、繃帶、電池）");
            });
            foreach (var p in plain) { spawner.AddItemToSpawnQueue(p, at + new Vector2(-50f, 0f)); }
            Log($"情境 floor2：再丟沒有指定收納櫃的 {string.Join("、", plain.Select(p => $"{p.Name.Value}[{p.Identifier}]"))}");
            for (int t = 30; t <= 240; t += 30)
            {
                int sec = t;
                After(t, "floor2 watch", () => Log($"情境 floor2 +{sec}s：{FloorSweep.Summary()}"));
            }
        }

        /// <summary>One bracket empty, one with a nearly spent extinguisher, two full spares in a cabinet (or on the floor).</summary>
        private static void BracketsScenario(string[] parts)
        {
            var spawner = Entity.Spawner;
            var brackets = Item.ItemList.Where(i => i.Submarine == Submarine.MainSub && i.HasTag("extinguisherholder".ToIdentifier()) &&
                i.OwnInventory?.AllItems.Any(x => x.HasTag(Tags.FireExtinguisher)) == true).Take(2).ToList();
            if (brackets.Count < 2 || !Prefab("extinguisher", out var extinguisherPrefab)) { Log("要有兩個放著滅火器的架子", Color.Orange); return; }
            Entity.Spawner.AddEntityToRemoveQueue(brackets[0].OwnInventory.AllItems.First());
            var low = brackets[1].OwnInventory.AllItems.First();
            low.Condition = low.MaxCondition * 0.15f;
            var floor = Hull.HullList.First(h => h.Submarine == Submarine.MainSub && !h.IsWetRoom && !Escort.IsExit(h) && h.Rect.Width > 250);
            for (int i = 0; i < 2; i++) { spawner.AddItemToSpawnQueue(extinguisherPrefab, floor.WorldPosition + new Vector2(i * 40f, 0f)); }
            Log($"情境 brackets：{Storage.HullName(brackets[0].CurrentHull)} 的架子清空、{Storage.HullName(brackets[1].CurrentHull)} 的剩 15%，{Storage.HullName(floor)} 地上放兩支全新的｜{Extinguishers.Shortage() ?? "不缺"}");
            for (int t = 15; t <= 120; t += 15)
            {
                int sec = t;
                After(t, "brackets watch", () => Log($"情境 brackets +{sec}s：{string.Join("、", brackets.Select(b => $"{Storage.HullName(b.CurrentHull)}：{(b.OwnInventory.AllItems.FirstOrDefault() is Item x ? $"{x.ConditionPercentage:0}%" : "空的")}"))}｜{Extinguishers.Summary()}"));
            }
        }
    }
}
