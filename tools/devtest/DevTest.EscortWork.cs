using Barotrauma;
using Barotrauma.Items.Components;
using FarseerPhysics;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>Scenarios outside: hauling, mining, staying out of the line of fire.</summary>
    internal static partial class DevTest
    {
        /// <summary>
        /// Two diving suits and an ammo box out in the water (things that don't fit in a backpack): ordered to
        /// haul the first suit, the bot takes both suits (same kind), then the box added by a second order.
        /// </summary>
        private static void HaulScenario(string[] parts)
        {
            var spawner = Entity.Spawner;
            var sub = Submarine.MainSub;
            var bots = ManagedBots().ToList();
            if (bots.Count < 2 || !OrderPrefab.Prefabs.TryGet(Haul.OrderId, out OrderPrefab haulPrefab)) { Log("要兩個 bot 和搬運指令", Color.Orange); return; }
            var hauler = bots.FirstOrDefault(c => c.Info?.Job?.Prefab.Identifier == "assistant".ToIdentifier()) ?? bots[0];
            var giver = bots.First(c => c != hauler);
            var exit = Hull.HullList.Where(h => h.Submarine == sub && Escort.IsExit(h)).OrderBy(h => h.WorldPosition.Y).FirstOrDefault();
            var spot = exit == null ? null : WayPoint.WayPointList.Where(w => w.Submarine == null && Hull.FindHull(w.WorldPosition, null, useWorldCoordinates: true) == null &&
                    Vector2.Distance(w.WorldPosition, sub.WorldPosition) > Math.Max(sub.Borders.Width, sub.Borders.Height) / 2f + 150f &&
                    Vector2.Distance(w.WorldPosition, exit.WorldPosition) > 600f)
                .OrderBy(w => Math.Abs(Vector2.Distance(w.WorldPosition, exit.WorldPosition) - 1000f)).FirstOrDefault();
            if (spot == null || !Prefab("divingsuit", out var suitPrefab) || !Prefab("coilgunammobox", out var boxPrefab)) { Log("找不到船外的位置或物品", Color.Orange); return; }
            if (parts.Contains("trace")) { Doorways.Trace = true; After(200, "haul trace off", () => Doorways.Trace = false); }
            var items = new List<Item>();
            Vector2 at = spot.WorldPosition;
            for (int i = 0; i < 2; i++) { spawner.AddItemToSpawnQueue(suitPrefab, at + new Vector2(i * 60f, 0f), onSpawned: it => items.Add(it)); }
            spawner.AddItemToSpawnQueue(boxPrefab, at + new Vector2(-60f, 0f), onSpawned: it => items.Add(it));
            Log($"情境 haul：船外 {Vector2.Distance(at, exit.WorldPosition) / 100f:0} 公尺（{Storage.HullName(exit)} 外）放 2 件潛水服、1 個彈藥箱；3 秒後 {giver.Name} 叫 {hauler.Name} 搬潛水服，8 秒後再加彈藥箱");
            // Let go, they sink to the bottom of the abyss at a metre or two a second. No god mode (counts as immune
            // to pressure: no suit needed).
            var places = new Dictionary<Item, Vector2>();
            for (int k = 0; k < 600; k++)
            {
                After(k * 0.5, "haul hold", () =>
                {
                    foreach (var i in items)
                    {
                        if (i.Removed || i.ParentInventory != null || i.CurrentHull != null || i.body == null) { places.Remove(i); continue; }
                        if (!places.TryGetValue(i, out var place)) { places[i] = place = i.WorldPosition; }
                        if (Vector2.DistanceSquared(i.WorldPosition, place) > 20f * 20f) { i.SetTransform(ConvertUnits.ToSimUnits(place), 0f); }
                        i.body.ResetDynamics();
                    }
                });
            }
            After(3, "haul order", () =>
            {
                var suit = items.FirstOrDefault(i => i.Prefab == suitPrefab);
                if (suit == null) { Log("潛水服沒生成", Color.Orange); return; }
                hauler.SetOrder(new Order(haulPrefab, suit, suit.GetComponent<Pickable>(), giver).WithManualPriority(CharacterInfo.HighestManualOrderPriority), isNewOrder: true, speak: false);
            });
            After(8, "haul order 2", () =>
            {
                var box = items.FirstOrDefault(i => i.Prefab == boxPrefab);
                if (box == null) { Log("彈藥箱沒生成", Color.Orange); return; }
                hauler.SetOrder(new Order(haulPrefab, box, box.GetComponent<Pickable>(), giver).WithManualPriority(CharacterInfo.HighestManualOrderPriority), isNewOrder: true, speak: false);
            });
            for (int t = 10; t <= 300; t += 10)
            {
                int sec = t;
                After(t, "haul watch", () =>
                {
                    var m = ((HumanAIController)hauler.AIController).ObjectiveManager;
                    var haul = m.CurrentOrders.Select(o => o?.Objective).OfType<AIObjectiveHaul>().FirstOrDefault();
                    string Where(Item i) => i.Removed ? "不見了" : i.GetRootInventoryOwner() is Character c ? $"在 {c.Name} 身上" : i.Container != null ? $"在 {i.Container.Name}" : i.CurrentHull != null ? $"{Storage.HullName(i.CurrentHull)} 地上" :
                        $"船外（離 {hauler.Name} {Vector2.Distance(i.WorldPosition, hauler.WorldPosition) / 100f:0.0} 公尺，比放的位置低 {(at.Y - i.WorldPosition.Y) / 100f:0.0} 公尺）";
                    Log($"情境 haul +{sec}s：{hauler.Name} {(hauler.CurrentHull != null ? $"在 {Storage.HullName(hauler.CurrentHull)}" : "在船外")}｜{haul?.Status ?? "沒有搬運指令"}｜命令 {m.CurrentOrders.Count}｜{PathInfo(hauler)}｜" +
                        string.Join("、", items.Select(i => $"{i.Name}：{Where(i)}")) + $"｜做 {string.Join(" > ", m.CurrentObjective?.GetSubObjectivesRecursive(includingSelf: true).Select(o => o.Identifier.Value) ?? Enumerable.Empty<string>())}");
                });
            }
        }

        /// <summary>
        /// Minerals stuck to nothing but attached like the level's, out in the water near an exit: "near" (a giver
        /// out there) or "sub". "threat": a hostile shows up next to the miner once it's out.
        /// </summary>
        private static void MineScenario(string[] parts)
        {
            var spawner = Entity.Spawner;
            var sub = Submarine.MainSub;
            var bots = ManagedBots().ToList();
            if (bots.Count < 2 || !OrderPrefab.Prefabs.TryGet(Mining.OrderId, out OrderPrefab minePrefab)) { Log("要兩個 bot 和採礦指令", Color.Orange); return; }
            bool near = parts.Contains("near"), threat = parts.Contains("threat");
            var miner = bots.FirstOrDefault(c => c.Info?.Job?.Prefab.Identifier == "assistant".ToIdentifier()) ?? bots[0];
            var giver = bots.First(c => c != miner);
            var exit = Hull.HullList.Where(h => h.Submarine == sub && Escort.IsExit(h)).OrderBy(h => h.WorldPosition.Y).FirstOrDefault();
            var spot = exit == null ? null : WayPoint.WayPointList.Where(w => w.Submarine == null && Hull.FindHull(w.WorldPosition, null, useWorldCoordinates: true) == null &&
                    Vector2.Distance(w.WorldPosition, sub.WorldPosition) > Math.Max(sub.Borders.Width, sub.Borders.Height) / 2f + 150f &&
                    Vector2.Distance(w.WorldPosition, exit.WorldPosition) > 600f)
                .OrderBy(w => Math.Abs(Vector2.Distance(w.WorldPosition, exit.WorldPosition) - 1000f)).FirstOrDefault();
            if (spot == null || !Prefab("titanite", out var orePrefab)) { Log("找不到船外的位置或礦物", Color.Orange); return; }
            Vector2 at = spot.WorldPosition;
            var ores = new List<Item>();
            for (int i = 0; i < 6; i++)
            {
                spawner.AddItemToSpawnQueue(orePrefab, at + new Vector2((i % 3 - 1) * 130f, (i / 3) * 130f), onSpawned: it =>
                {
                    it.GetComponent<Holdable>()?.AttachToWall();
                    ores.Add(it);
                });
            }
            // No god mode: it counts as immune to pressure, the miner would go out without a suit.
            int freeBefore = OutsideLoad.FreePlaces(miner);
            Log($"情境 mine：離 {Storage.HullName(exit)} {Vector2.Distance(at, exit.WorldPosition) / 100f:0} 公尺放 6 個礦；3 秒後叫 {miner.Name} 採礦（{(near ? "我附近" : "潛艇周圍")}{(threat ? "，出去後旁邊出現敵人" : "")}），現在空位 {freeBefore} 格");
            if (near)
            {
                if (giver.AIController != null) { giver.AIController.Enabled = false; }
                giver.GodMode = true;
                giver.TeleportTo(at);
            }
            After(3, "mine order", () =>
            {
                Log($"情境 mine：黏著的礦 {ores.Count(Escort.IsAttachedMineral)}/{ores.Count}");
                var order = new Order(minePrefab, null, null, null).WithOption((near ? "near" : "sub").ToIdentifier()).WithOrderGiver(giver).WithManualPriority(CharacterInfo.HighestManualOrderPriority);
                miner.SetOrder(order, isNewOrder: true, speak: false);
                if (near)
                {
                    giver.TeleportTo(exit.WorldPosition);
                    giver.GodMode = false;
                    if (giver.AIController != null) { giver.AIController.Enabled = true; }
                }
            });
            bool threatSent = false;
            for (int t = 5; t <= 420; t += 5)
            {
                int sec = t;
                After(t, "mine watch", () =>
                {
                    if (threat && !threatSent && miner.CurrentHull == null)
                    {
                        threatSent = true;
                        spawner.AddCharacterToSpawnQueue("mudraptor".ToIdentifier(), miner.WorldPosition + new Vector2(0f, 900f), c =>
                        {
                            if (c.AIController != null) { c.AIController.Enabled = false; }
                            // Without players the server disables every monster, and a disabled one is no threat.
                            float disable = c.Params.DisableDistance;
                            c.Params.DisableDistance = float.MaxValue;
                            c.Enabled = true;
                            Log($"情境 mine：{c.DisplayName} 出現在 {miner.Name} 上方 9 公尺（不會動）");
                            After(60, "mine threat gone", () => { c.Params.DisableDistance = disable; if (!c.Removed) { Entity.Spawner.AddEntityToRemoveQueue(c); Log("情境 mine：敵人離開"); } });
                        });
                    }
                    if (sec % 5 == 0 && sec % 15 != 0 && miner.CurrentHull == null && Haul.Of(miner)?.Target == null) { Log($"情境 mine +{sec}s：{PathInfo(miner)}"); }
                    if (sec % 15 != 0) { return; }
                    if (miner.IsDead || miner.Removed) { Log($"情境 mine +{sec}s：{miner.Name} 死了（{miner.CauseOfDeath?.Type}）", Color.Red); return; }
                    var m = ((HumanAIController)miner.AIController).ObjectiveManager;
                    var haul = Haul.Of(miner);
                    var worn = DivingGear.WornDivingGear(miner, out float air);
                    int attached = ores.Count(Escort.IsAttachedMineral);
                    string Where(Item i) => i.Removed ? "不見了" : Escort.IsAttachedMineral(i) ? "還黏著" : i.GetRootInventoryOwner() is Character c ? $"在 {c.Name} 身上" : i.Container != null ? $"在 {i.Container.Name}" : i.CurrentHull != null ? $"{Storage.HullName(i.CurrentHull)} 地上" : "漂在船外";
                    Log($"情境 mine +{sec}s：{miner.Name} {(miner.CurrentHull != null ? $"在 {Storage.HullName(miner.CurrentHull)}" : "在船外")}（{(worn == null ? "沒穿潛水裝" : $"{worn.Name} 氧氣 {air:0}%")}，深度{(HumanAIController.HasDivingSuit(miner) ? "夠" : "不夠")}，血 {miner.HealthPercentage:0}%）｜{haul?.Status ?? "沒有採礦指令"}｜空位 {OutsideLoad.FreePlaces(miner)}｜" +
                        string.Join("、", ores.GroupBy(Where).Select(g => $"{g.Key} {g.Count()}")) + $"｜做 {string.Join(" > ", m.CurrentObjective?.GetSubObjectivesRecursive(includingSelf: true).Select(o => o.Identifier.Value) ?? Enumerable.Empty<string>())}");
                    if (sec >= 420)
                    {
                        miner.GodMode = false;
                        Log($"情境 mine 結果：{string.Join("、", ores.GroupBy(Where).Select(g => $"{g.Key} {g.Count()}"))}、指令 {(haul == null ? "已結束" : "還在")}");
                    }
                });
            }
        }

        /// <summary>
        /// The charge (its own AI off) holds a cutter and aims at the helper out in the water: time spent in the
        /// line of fire. "off": the control, without making way.
        /// </summary>
        private static void AsideScenario(string[] parts)
        {
            var spawner = Entity.Spawner;
            var sub = Submarine.MainSub;
            var bots = ManagedBots().ToList();
            if (bots.Count < 2 || !OrderPrefab.Prefabs.TryGet(Escort.OrderId, out OrderPrefab escortPrefab) || !Prefab("plasmacutter", out var cutterPrefab)) { Log("要兩個 bot、陪同指令和切割器", Color.Orange); return; }
            bool off = parts.Contains("off");
            var helper = bots.FirstOrDefault(c => c.Info?.Job?.Prefab.Identifier == "assistant".ToIdentifier()) ?? bots[0];
            var charge = bots.First(c => c != helper);
            var spot = WayPoint.WayPointList.Where(w => w.Submarine == null && Hull.FindHull(w.WorldPosition, null, useWorldCoordinates: true) == null &&
                    Vector2.Distance(w.WorldPosition, sub.WorldPosition) > Math.Max(sub.Borders.Width, sub.Borders.Height) / 2f + 800f)
                .OrderBy(w => Vector2.DistanceSquared(w.WorldPosition, sub.WorldPosition)).FirstOrDefault();
            if (spot == null) { Log("關卡沒有路點", Color.Orange); return; }
            Escort.Settings.KeepClear = !off;
            Vector2 hold = spot.WorldPosition;
            if (charge.AIController != null) { charge.AIController.Enabled = false; }
            charge.GodMode = helper.GodMode = true;
            charge.TeleportTo(hold);
            helper.TeleportTo(hold + new Vector2(150f, 0f));
            spawner.AddItemToSpawnQueue(cutterPrefab, charge.Inventory, onSpawned: it =>
                charge.Inventory.TryPutItem(it, charge, new List<InvSlotType> { InvSlotType.RightHand | InvSlotType.LeftHand, InvSlotType.RightHand }));
            After(2, "aside order", () =>
            {
                helper.SetOrder(new Order(escortPrefab, null, null, null).WithOption("assist".ToIdentifier()).WithOrderGiver(charge).WithManualPriority(CharacterInfo.HighestManualOrderPriority), isNewOrder: true, speak: false);
                Log($"情境 aside{(off ? "（對照：不讓開）" : "")}：{charge.Name} 拿著 {string.Join("、", charge.HeldItems.Select(i => i.Name))}，每 10 秒換方向瞄準 {helper.Name}，共 60 秒");
            });
            int samples = 0, inLine = 0, longest = 0, current = 0;
            Vector2 aim = Vector2.UnitX;
            // Ten samples a second from the fifth second on (the order has settled in).
            for (int k = 0; k < 600; k++)
            {
                int tick = k;
                After(5 + k * 0.1, "aside sample", () =>
                {
                    if (Vector2.DistanceSquared(charge.WorldPosition, hold) > 50f * 50f) { charge.TeleportTo(hold); }
                    // A new target every ten seconds: the helper's place at that moment, then held.
                    if (tick % 100 == 0)
                    {
                        Vector2 d = helper.WorldPosition - charge.WorldPosition;
                        aim = d.LengthSquared() > 1f ? Vector2.Normalize(d) : Vector2.UnitX;
                    }
                    charge.CursorPosition = charge.Position + aim * 300f;
                    samples++;
                    Vector2 offset = helper.WorldPosition - charge.WorldPosition;
                    float along = Vector2.Dot(offset, aim);
                    bool hit = along > 0f && along < 500f && (offset - aim * along).Length() < 60f;
                    if (hit) { inLine++; current++; longest = Math.Max(longest, current); } else { current = 0; }
                    if (tick % 100 == 99) { Log($"情境 aside +{(tick + 1) / 10}s：離 {offset.Length() / 100f:0.0} 公尺，射線偏離 {(offset - aim * along).Length() / 100f:0.0} 公尺｜{Escort.Of(helper)?.Status ?? "沒有陪同"}"); }
                    if (tick == 599)
                    {
                        Escort.Settings.KeepClear = true;
                        charge.GodMode = helper.GodMode = false;
                        if (charge.AIController != null) { charge.AIController.Enabled = true; }
                        Log($"情境 aside 結果{(off ? "（不讓開）" : "（會讓開）")}：在射線上 {inLine / 10f:0.0}/{samples / 10f:0} 秒，最久一次 {longest / 10f:0.0} 秒");
                    }
                });
            }
        }
    }
}
