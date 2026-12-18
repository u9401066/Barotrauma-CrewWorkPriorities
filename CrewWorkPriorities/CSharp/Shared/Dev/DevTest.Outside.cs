using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Test scenarios for going outside (see <see cref="DevTest"/>): cutters and plants, suits, guards, repair tools, the
    /// way out of a spot. "off" is the control, run it in the same round.
    /// </summary>
    internal static partial class DevTest
    {
        private static Order EscortOrder(Identifier id, string option, Character giver) =>
            OrderPrefab.Prefabs.TryGet(id, out OrderPrefab prefab)
                ? new Order(prefab, null, null, null).WithOption(option.ToIdentifier()).WithOrderGiver(giver).WithManualPriority(CharacterInfo.HighestManualOrderPriority)
                : null;

        private static WayPoint OpenWater(float distance)
        {
            var sub = Submarine.MainSub;
            float edge = Math.Max(sub.Borders.Width, sub.Borders.Height) / 2f;
            return WayPoint.WayPointList.Where(w => w.Submarine == null && Hull.FindHull(w.WorldPosition, null, useWorldCoordinates: true) == null &&
                    Vector2.Distance(w.WorldPosition, sub.WorldPosition) > edge + distance)
                .OrderBy(w => Vector2.DistanceSquared(w.WorldPosition, sub.WorldPosition)).FirstOrDefault();
        }

        private static string Place(Item i) =>
            i.Removed ? "不見了" : Escort.IsAttachedMineral(i) ? "還黏著" : i.GetRootInventoryOwner() is Character c ? $"在 {c.Name} 身上" :
            i.Container != null ? $"在 {i.Container.Name}" : i.CurrentHull != null ? $"{Storage.HullName(i.CurrentHull)} 地上" : "漂在船外";

        /// <summary>
        /// gather [ion] [lend]: 3 minerals, 3 plants and 1 fake (never comes off) near an exit, then the mining order.
        /// "ion": every cutter aboard goes, an ion cutter without a battery and three batteries take their place.
        /// "lend": every cutter aboard goes, the only plasma cutter is in another bot's inventory.
        /// </summary>
        private static void Gather(string[] parts)
        {
            bool ion = parts.Contains("ion"), lend = parts.Contains("lend");
            var sub = Submarine.MainSub;
            var spawner = Entity.Spawner;
            var bots = ManagedBots().ToList();
            var miner = bots.FirstOrDefault(c => c.Info?.Job?.Prefab.Identifier == "assistant".ToIdentifier()) ?? bots.FirstOrDefault();
            var other = bots.FirstOrDefault(c => c != miner);
            if (miner == null || other == null || !Prefab("titanite", out var ore) || !Prefab("fiberplant", out var plant)) { Log("要兩個 bot", Color.Orange); return; }
            var exit = Hull.HullList.Where(h => h.Submarine == sub && Escort.IsExit(h)).OrderBy(h => h.WorldPosition.Y).FirstOrDefault();
            var spot = exit == null ? null : WayPoint.WayPointList.Where(w => w.Submarine == null && Hull.FindHull(w.WorldPosition, null, useWorldCoordinates: true) == null &&
                    Vector2.Distance(w.WorldPosition, sub.WorldPosition) > Math.Max(sub.Borders.Width, sub.Borders.Height) / 2f + 150f && Vector2.Distance(w.WorldPosition, exit.WorldPosition) > 600f)
                .OrderBy(w => Math.Abs(Vector2.Distance(w.WorldPosition, exit.WorldPosition) - 1000f)).FirstOrDefault();
            if (spot == null) { Log("找不到船外的位置", Color.Orange); return; }
            if (ion || lend)
            {
                int gone = 0;
                foreach (var c in Item.ItemList.Where(i => !i.Removed && i.HasTag(Cutters.Tag) && WorldState.IsCrewSub(i.Submarine ?? i.GetRootInventoryOwner()?.Submarine)).ToList())
                {
                    spawner.AddEntityToRemoveQueue(c);
                    gone++;
                }
                var cabinet = OpenCabinet();
                string id = ion ? "ekutility_ioncutter" : "plasmacutter";
                if (!Prefab(id, out var cutter) || cabinet == null) { Log($"沒有 {id} 或櫃子", Color.Orange); return; }
                // No starting kit in the tool: it has to get its own fuel.
                spawner.AddItemToSpawnQueue(cutter, lend ? other.Inventory : cabinet.OwnInventory, onSpawned: it =>
                {
                    if (ion) { foreach (var b in it.OwnInventory.AllItems.ToList()) { spawner.AddEntityToRemoveQueue(b); } }
                    Log($"情境 gather：拿掉 {gone} 支切割器，只剩 {it.Name}（{Place(it)}，{(Cutters.Ready(it) ? "能用" : Cutters.NotReady(it))}，要 {Cutters.FuelName(it)}，採 12 秒要帶備用 {Cutters.Spares(it, 12f)} 個）");
                });
                if (ion && Prefab("batterycell", out var cell)) { for (int i = 0; i < 4; i++) { spawner.AddItemToSpawnQueue(cell, cabinet.OwnInventory); } }
            }
            var things = new List<Item>();
            void Put(ItemPrefab prefab, Vector2 offset) => spawner.AddItemToSpawnQueue(prefab, spot.WorldPosition + offset, onSpawned: it =>
            {
                it.GetComponent<Holdable>()?.AttachToWall();
                things.Add(it);
            });
            for (int i = 0; i < 3; i++)
            {
                Put(ore, new Vector2((i - 1) * 150f, 0f));
                Put(plant, new Vector2((i - 1) * 150f, 170f));
            }
            if (Prefab("lithomorphspawnergalena", out var fake)) { Put(fake, new Vector2(0f, -170f)); }
            After(4, "gather order", () =>
            {
                Log($"情境 gather：{string.Join("、", things.Select(t => $"{t.Name}（{Gathering.WayOf(t)}）"))} → 叫 {miner.Name} 採礦");
                miner.SetOrder(EscortOrder(Mining.OrderId, "sub", miner), isNewOrder: true, speak: false);
            });
            bool done = false;
            for (int t = 15; t <= 300; t += 15)
            {
                int sec = t;
                After(t, "gather watch", () =>
                {
                    if (done) { return; }
                    var haul = Haul.Of(miner);
                    var manager = ((HumanAIController)miner.AIController).ObjectiveManager;
                    Log($"情境 gather +{sec}s：{miner.Name} {(miner.CurrentHull != null ? $"在 {Storage.HullName(miner.CurrentHull)}" : "在船外")}｜{haul?.Status ?? "指令已結束"}｜{string.Join("、", things.GroupBy(i => $"{i.Name} {Place(i)}").Select(g => $"{g.Key} ×{g.Count()}"))}" +
                        $"｜{string.Join(" > ", manager.CurrentObjective?.GetSubObjectivesRecursive(includingSelf: true).Select(o => o.Identifier.Value) ?? Enumerable.Empty<string>())}");
                    if (haul != null && sec < 300) { return; }
                    done = true;
                    After(25, "gather doors", () => Log($"情境 gather 結果：{string.Join("、", things.GroupBy(i => $"{i.Name} {Place(i)}").Select(g => $"{g.Key} ×{g.Count()}"))}｜{Lending.Summary()}｜{Doorways.Summary()}"));
                });
            }
        }

        /// <summary>
        /// suits [off]: a plain suit with a full tank near the bot, an empty one nearer still, and a combat suit (vanilla
        /// counts it double) at the other end of the sub. Which one does vanilla's find-diving-gear fetch, and how far is the walk?
        /// </summary>
        private static void Suits(bool off)
        {
            var spawner = Entity.Spawner;
            var bot = ManagedBots().FirstOrDefault(c => !HumanAIController.HasDivingSuit(c, requireSuitablePressureProtection: false));
            if (bot == null || !Prefab("divingsuit", out var plain) || !Prefab("combatdivingsuit", out var combat) || !Prefab("oxygentank", out var tank)) { Log("要一個沒穿潛水衣的 bot", Color.Orange); return; }
            // Only these three count: the ones aboard are locked away for the test.
            var others = Item.ItemList.Where(i => !i.Removed && i.HasTag(Tags.HeavyDivingGear) && i.GetRootInventoryOwner() is not Character && WorldState.IsCrewSub((i.RootContainer ?? i).Submarine)).ToList();
            foreach (var i in others) { i.NonInteractable = true; }
            var rooms = Hull.HullList.Where(h => h.Submarine == bot.Submarine && !Escort.IsExit(h) && h.WaterPercentage < 5f && h.RectWidth > 200).ToList();
            var far = rooms.OrderByDescending(h => Math.Abs(h.WorldPosition.X - bot.WorldPosition.X)).First();
            Vector2 Floor(Hull h, float x) => new Vector2(MathHelper.Clamp(x, h.WorldRect.X + 60f, h.WorldRect.Right - 60f), h.WorldRect.Y - h.WorldRect.Height + 60f);
            var here = bot.CurrentHull;
            var spawned = new List<Item>();
            void Put(ItemPrefab prefab, Hull room, float x, bool full, string label) => spawner.AddItemToSpawnQueue(prefab, Floor(room, x) - room.Submarine.Position, room.Submarine, onSpawned: suit =>
            {
                foreach (var t in suit.OwnInventory.AllItems.ToList()) { spawner.AddEntityToRemoveQueue(t); }
                if (full) { spawner.AddItemToSpawnQueue(tank, suit.OwnInventory); }
                suit.DescriptionTag = label;
                spawned.Add(suit);
            });
            Put(plain, here, bot.WorldPosition.X + 80f, false, "腳邊的空瓶");
            Put(plain, here, bot.WorldPosition.X + 350f, true, "附近的滿瓶");
            Put(combat, far, far.WorldPosition.X, true, "另一頭的戰鬥潛水服");
            SuitChoice.Settings.Enabled = !off;
            double started = 0;
            float walked = 0f;
            Vector2 last = Vector2.Zero;
            AIObjectiveFindDivingGear find = null;
            void End(string result)
            {
                SuitChoice.Settings.Enabled = true;
                foreach (var i in others) { if (!i.Removed) { i.NonInteractable = false; } }
                Log($"情境 suits 結果{(off ? "（對照：原版）" : "（CWP）")}：{result}");
                var worn = DivingGear.WornDivingGear(bot, out _);
                foreach (var s in spawned) { if (!s.Removed) { spawner.AddEntityToRemoveQueue(s); } }
                if (find != null) { find.Abandon = true; }
            }
            After(3, "suits start", () =>
            {
                string List() => string.Join("、", spawned.Select(s => $"{s.DescriptionTag}（{s.Name}，{Vector2.Distance(s.WorldPosition, bot.WorldPosition) / 100f:0.0} 公尺，氧氣 {SuitChoice.Air(s):0}%，深度{(AIObjectiveFindDivingGear.IsSuitablePressureProtection(s, Tags.HeavyDivingGear, bot) ? "夠" : "不夠")}，原版優先 {s.Prefab.BotPriority:0.#}）"));
                Log($"情境 suits{(off ? "（對照：原版）" : "（CWP）")}：{bot.Name} 在 {Storage.HullName(bot.CurrentHull)}｜{List()}");
                var manager = ((HumanAIController)bot.AIController).ObjectiveManager;
                find = new AIObjectiveFindDivingGear(bot, needsDivingSuit: true, manager);
                Executor.Trips.Add(manager, find, new TripInfo(GearKind.Carry, "測試潛水衣", 69f, Cond.None));
                started = Timing.TotalTime;
                last = bot.WorldPosition;
            });
            bool over = false;
            for (int k = 0; k < 400; k++)
            {
                After(3.2 + k * 0.2, "suits watch", () =>
                {
                    if (over || find == null) { return; }
                    walked += Vector2.Distance(bot.WorldPosition, last);
                    last = bot.WorldPosition;
                    var worn = DivingGear.WornDivingGear(bot, out float air);
                    if (worn != null && air > 5f)
                    {
                        over = true;
                        End($"穿上 {worn.DescriptionTag}（{worn.Name}，氧氣 {air:0}%），花了 {Timing.TotalTime - started:0} 秒，走了 {walked / 100f:0} 公尺");
                    }
                    else if (Timing.TotalTime - started > 75)
                    {
                        over = true;
                        End($"75 秒還沒穿好（{(worn == null ? "沒穿" : $"穿了 {worn.DescriptionTag}，氧氣 {air:0}%")}），走了 {walked / 100f:0} 公尺");
                    }
                });
            }
        }

        /// <summary>
        /// light [head]: a flashlight with a battery in a cabinet, a guard with a submachine gun (it has a place for one)
        /// or, "head", a harpoon gun (it doesn't): on the gun, or on the head?
        /// </summary>
        private static void LightTest(bool head)
        {
            var spawner = Entity.Spawner;
            var bots = ManagedBots().ToList();
            var cabinet = OpenCabinet();
            var guard = bots.FirstOrDefault(b => b.Inventory.GetItemInLimbSlot(InvSlotType.Head) == null);
            var charge = bots.FirstOrDefault(b => b != guard);
            if (guard == null || charge == null || cabinet == null || !Prefab(head ? "harpoongun" : "smg", out var gun) || !Prefab(head ? "spear" : "smgmagazine", out var ammo) ||
                !Prefab("flashlight", out var lamp) || !Prefab("batterycell", out var cell)) { Log("要兩個 bot（護衛頭上沒東西）、櫃子和道具", Color.Orange); return; }
            foreach (var old in guard.Inventory.FindAllItems(i => Weapons.IsWeapon(i) || Lights.IsFlashlight(i), recursive: true).ToList()) { spawner.AddEntityToRemoveQueue(old); }
            foreach (var old in Item.ItemList.Where(i => Lights.IsFlashlight(i) && WorldState.IsCrewSub(i.Submarine)).ToList()) { spawner.AddEntityToRemoveQueue(old); }
            After(1, "light items", () =>
            {
                spawner.AddItemToSpawnQueue(gun, guard.Inventory, onSpawned: it =>
                {
                    spawner.AddItemToSpawnQueue(ammo, it.OwnInventory);
                    Log($"情境 light：{guard.Name} 拿 {it.Name}（{(Lights.Mount(it, out int slot, out _) == null ? "不能裝手電筒" : $"手電筒插槽是第 {slot} 格")}）");
                });
                for (int i = 0; i < 2; i++) { spawner.AddItemToSpawnQueue(ammo, guard.Inventory); }
                spawner.AddItemToSpawnQueue(lamp, cabinet.OwnInventory, onSpawned: it =>
                {
                    if (it.OwnInventory.IsEmpty()) { spawner.AddItemToSpawnQueue(cell, it.OwnInventory); }
                    Log($"情境 light：{cabinet.Name} @ {Storage.HullName(cabinet.CurrentHull)} 放一支 {it.Name}");
                });
            });
            After(4, "light order", () => guard.SetOrder(EscortOrder(Escort.OrderId, "guard", charge), isNewOrder: true, speak: false));
            for (int t = 15; t <= 75; t += 15)
            {
                int sec = t;
                After(t, "light watch", () =>
                {
                    var lamps = Item.ItemList.Where(i => Lights.IsFlashlight(i) && WorldState.IsCrewSub(i.Submarine ?? i.GetRootInventoryOwner()?.Submarine)).ToList();
                    Log($"情境 light +{sec}s：{string.Join("、", lamps.Select(l => $"{l.Name}（{(Lights.Works(l) ? "有電" : "沒電")}）{(l.Container != null ? $"在 {l.Container.Name} 裡" : guard.HasEquippedItem(l) ? (guard.Inventory.GetItemInLimbSlot(InvSlotType.Head) == l ? "戴在頭上" : "拿在手上") : Place(l))}").DefaultIfEmpty("沒有手電筒"))}" +
                        $"｜{(Lights.Has(guard) ? "護衛有燈" : "護衛沒有燈")}｜{Escort.Of(guard)?.Status ?? "沒有陪同"}");
                    if (sec == 75 && Escort.Of(guard) != null) { guard.SetOrder(EscortOrder(Escort.OrderId, "guard", charge).GetDismissal(), isNewOrder: true, speak: false); }
                });
            }
        }

        /// <summary>toolkit: an assistant with a wrench and a screwdriver, a repair pack and a heavy wrench in a cabinet.</summary>
        private static void ToolkitTest()
        {
            var spawner = Entity.Spawner;
            var bot = ManagedBots().FirstOrDefault(c => c.Info?.Job?.Prefab.Identifier == "assistant".ToIdentifier());
            var cabinet = OpenCabinet();
            if (bot == null || cabinet == null || !Prefab("wrench", out var wrench) || !Prefab("screwdriver", out var screwdriver) || !Prefab("repairpack", out var pack)) { Log("要一個助手和櫃子", Color.Orange); return; }
            foreach (var old in bot.Inventory.FindAllItems(Toolkit.Is, recursive: true).ToList()) { spawner.AddEntityToRemoveQueue(old); }
            After(1, "toolkit items", () =>
            {
                spawner.AddItemToSpawnQueue(wrench, bot.Inventory);
                spawner.AddItemToSpawnQueue(screwdriver, bot.Inventory);
                for (int i = 0; i < 2; i++) { spawner.AddItemToSpawnQueue(pack, cabinet.OwnInventory); }
                spawner.AddItemToSpawnQueue(pack, cabinet.OwnInventory, onSpawned: it => Log($"情境 toolkit：{bot.Name} 有扳手和螺絲起子，{cabinet.Name} @ {Storage.HullName(cabinet.CurrentHull)} 放三支 {it.Name}（修理速度 +{it.Prefab.AddedRepairSpeedMultiplier * 100f:0}%）"));
            });
            for (int t = 15; t <= 180; t += 15)
            {
                int sec = t;
                After(t, "toolkit watch", () => Log($"情境 toolkit +{sec}s：" + string.Join("｜", ManagedBots().Select(b =>
                    $"{b.Name}[{b.Info?.Job?.Prefab.Identifier}] {string.Join("+", b.Inventory.FindAllItems(Toolkit.Is, recursive: true).Select(i => i.Name).DefaultIfEmpty("沒有"))}（空位 {OutsideLoad.FreePlaces(b)}）"))));
            }
        }
    }
}
