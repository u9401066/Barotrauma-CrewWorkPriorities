using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 2.20.4's test for the session it comes from: a guard poisoned by a bite stopped breathing 80 m from the sub; the
    /// other two "treated" him in the water for 40 s, the player dismissed their orders to go on mining, and they swam home
    /// past him.
    /// </summary>
    internal static partial class DevTest
    {
        private static void RescueChainChecks()
        {
            Check("船外倒下多久才拖（2.20.4）：有人能就地治 → 40 秒；癲癇 → 10 秒；其他（水裡停止呼吸、沒有能治的）→ 3 秒",
                AIObjectiveEscort.DragWait(true, false) == 40.0 && AIObjectiveEscort.DragWait(false, true) == 10.0 && AIObjectiveEscort.DragWait(false, false) == 3.0);
            Check("拖隊友回船：隊上還有別人陪著才去；隊友快不行時，最後一個護衛也去", AIObjectiveEscort.MayLeaveCharge(2, false) && AIObjectiveEscort.MayLeaveCharge(1, true) && !AIObjectiveEscort.MayLeaveCharge(1, false));
            Check("CPR 要在地上做：救的人或傷患在水裡都不算能治", AIObjectiveEscort.CprPossible(false, false) && !AIObjectiveEscort.CprPossible(true, false) && !AIObjectiveEscort.CprPossible(false, true));
            Check("撐不住的警告：生命徵象危急，或 90 秒內會昏迷 → 叫大家回船；還有 5 分鐘 → 不叫",
                AIObjectiveEscort.FadingRule(true, double.PositiveInfinity, 90.0) && AIObjectiveEscort.FadingRule(false, 40.0, 90.0) && !AIObjectiveEscort.FadingRule(false, 300.0, 90.0));
            Check("玩家抓著的傷患：倒地的照樣急救；清醒的留給玩家；自己抓著的不算", FirstAidRules.HelpsAlongside(true, true, false) && !FirstAidRules.HelpsAlongside(true, false, false) &&
                !FirstAidRules.HelpsAlongside(false, true, false) && !FirstAidRules.HelpsAlongside(true, true, true));
            Check("死亡回報：有人剛死 3 分鐘內不說「目前沒有重傷病的人」", !MedBrief.AllClearAllowed(10.0) && MedBrief.AllClearAllowed(MedBrief.DeathQuiet));
            Check("射擊紀律：打得中的機會不到 minhit 就不開火；貼身（2.5 公尺內）或被咬住照開",
                !CloseCombat.FireRule(0.05f, 0.15f, 1000f, false) && CloseCombat.FireRule(0.2f, 0.15f, 1000f, false) && CloseCombat.FireRule(0.05f, 0.15f, 200f, false) && CloseCombat.FireRule(0f, 0.15f, 1000f, true));
            Check("點發：熟練度 0 → 一次 3 發、停 0.75 秒；熟練度 1 → 6 發、停 0.35 秒",
                CloseCombat.BurstRounds(0f) == 3 && CloseCombat.BurstRounds(1f) == 6 && Near((float)CloseCombat.BurstPause(0f), 0.75f, 0.001f) && Near((float)CloseCombat.BurstPause(1f), 0.35f, 0.001f));
            Vector2 push = LevelDangers.Push(new Vector2(200f, 0f), Vector2.Zero, 100f, 150f);
            Check("危險迴避：半徑 100、留 150 的危險點，在 200 處往外推 1/3、在裡面全力推、250 以外不推",
                Near(push.X, 1f / 3f, 0.01f) && push.Y == 0f && Near(LevelDangers.Push(new Vector2(50f, 0f), Vector2.Zero, 100f, 150f).X, 1f, 0.001f) &&
                LevelDangers.Push(new Vector2(260f, 0f), Vector2.Zero, 100f, 150f) == Vector2.Zero);
            Vector2 steered = LevelDangers.Steer(new Vector2(-1f, 0f), new Vector2(1f, 0f));
            Check("危險迴避：正往危險點游時，往裡的分量拿掉、改成往外，速度不變", steered.X > 0.9f && Near(steered.Length(), 1f, 0.01f), $"{steered.X:0.00},{steered.Y:0.00}");
        }

        /// <summary>
        /// escortmate [dismiss]: a charge (its own AI off) and two guards in open water about 29 m from the sub; the second
        /// guard carries a charged scooter. After 12 s the first guard goes down and stops breathing (no hostile anywhere).
        /// To pass: someone has hold of him within 10 s and he is inside, alive, within 90 s. "dismiss": two seconds after
        /// he goes down both escort orders are dismissed, as the player did; the same has to happen.
        /// </summary>
        private static void EscortMate(bool dismiss)
        {
            const int DownAt = 12, Seconds = 150;
            string label = dismiss ? "escortmate dismiss" : "escortmate";
            var spawner = Entity.Spawner;
            var sub = Submarine.MainSub;
            var others = ManagedBots().Where(c => !c.IsDead && !c.IsIncapacitated && !WorldState.IsCaregiver(c)).ToList();
            var spot = OpenWater(700f);
            var paralysis = AfflictionPrefab.Prefabs.Where(x => x.AfflictionType == AfflictionPrefab.ParalysisType && !x.LimbSpecific)
                .OrderBy(x => x.TreatmentSuitabilities.Count).ThenByDescending(x => x.MaxStrength).ThenBy(x => x.Identifier.Value).FirstOrDefault();
            if (others.Count < 3 || spot == null || paralysis == null || !Prefab("divingsuit", out var suitPrefab) || !Prefab("oxygentank", out var tankPrefab) ||
                !Prefab("underwaterscooter", out var scooterPrefab) || !Prefab("batterycell", out var cellPrefab))
            {
                Log($"情境 {label} 結果：略過（要三個不是醫師的 bot、船外路點、麻痺病症、潛水衣和助推器）｜通過 0、失敗 0", Color.Orange);
                return;
            }
            Character charge = others[0], victim = others[1], buddy = others[2];
            Vector2 hold = spot.WorldPosition;
            foreach (var g in new[] { victim, buddy }) { g.SetOrder(EscortOrder(Escort.OrderId, "guard", charge), isNewOrder: true, speak: false); }
            var worn = new List<string>();
            foreach (var wearer in new[] { charge, victim, buddy })
            {
                if (wearer.Inventory.FindEquippedItemByTag(Tags.HeavyDivingGear) != null) { continue; }
                var mine = Item.ItemList.FirstOrDefault(i => i.HasTag(Tags.HeavyDivingGear) && i.Container != null && i.Submarine == sub && i.OwnInventory?.AllItems.Any(t => t.HasTag(Tags.OxygenSource) && t.ConditionPercentage > 50f) == true);
                var locker = mine?.Container;
                bool on = mine != null && wearer.Inventory.TryPutItem(mine, wearer, new List<InvSlotType> { InvSlotType.OuterClothes });
                worn.Add($"{wearer.Name} {(on ? "穿上" : "沒穿上")}");
                if (on && locker?.OwnInventory != null) { spawner.AddItemToSpawnQueue(suitPrefab, locker.OwnInventory, onSpawned: it => spawner.AddItemToSpawnQueue(tankPrefab, it.OwnInventory)); }
            }
            foreach (var old in buddy.Inventory.FindAllItems(i => i.HasTag(Tags.Scooter), recursive: true).ToList()) { spawner.AddEntityToRemoveQueue(old); }
            spawner.AddItemToSpawnQueue(scooterPrefab, buddy.Inventory, onSpawned: it => { if (it.OwnInventory.IsEmpty()) { spawner.AddItemToSpawnQueue(cellPrefab, it.OwnInventory); } });
            charge.Params.DisableDistance = float.MaxValue;
            if (charge.AIController != null) { charge.AIController.Enabled = false; }
            After(1, "escortmate charge out", () => charge.TeleportTo(hold));
            After(3, "escortmate guards out", () =>
            {
                victim.TeleportTo(hold + new Vector2(-160f, 0f));
                buddy.TeleportTo(hold + new Vector2(160f, 0f));
            });
            Log($"情境 {label}：{victim.Name} +{DownAt}s 在水裡倒下、停止呼吸；{buddy.Name}（帶助推器）和他一起陪 {charge.Name}，離船 {Vector2.Distance(hold, sub.WorldPosition) / 100f:0} 公尺｜{string.Join("、", worn)}" +
                (dismiss ? $"｜+{DownAt + 2}s 解除兩人的陪同指令" : ""));
            var scratch = new Dictionary<Affliction, float>();
            bool finished = false;
            int grabAt = -1, homeAt = -1, scooterSeconds = 0;
            Character dragger = null;
            for (int s = 1; s <= Seconds; s++)
            {
                int sec = s;
                After(s, "escortmate tick", () =>
                {
                    if (finished || victim.Removed) { return; }
                    if (!charge.IsDead) { charge.Enabled = true; }
                    if (sec >= 4 && Vector2.DistanceSquared(charge.WorldPosition, hold) > 60f * 60f) { charge.TeleportTo(hold); }
                    int after = sec - DownAt;
                    if (after >= 0 && !victim.IsDead)
                    {
                        Afflict(victim, paralysis.Identifier.Value, paralysis.MaxStrength, scratch);
                        // Not breathing: Neurotrauma's arrest when it is there, else out of air.
                        if (Afflict(victim, "respiratoryarrest", 30f, scratch) == null) { victim.Oxygen = -50f; }
                        victim.CharacterHealth.CalculateVitality();
                    }
                    if (dismiss && after == 2)
                    {
                        foreach (var g in new[] { victim, buddy }) { g.SetOrder(new Order(OrderPrefab.Dismissal, null), isNewOrder: true, speak: false); }
                        Log($"情境 {label}：解除了 {victim.Name}、{buddy.Name} 的陪同指令");
                    }
                    var holder = victim.SelectedBy;
                    if (after >= 0 && grabAt < 0 && holder != null)
                    {
                        grabAt = after;
                        dragger = holder;
                    }
                    if (holder != null && holder.HeldItems.Any(i => i != null && i.HasTag(Tags.Scooter))) { scooterSeconds++; }
                    if (after >= 0 && homeAt < 0 && victim.CurrentHull != null && WorldState.IsCrewSub(victim.Submarine)) { homeAt = after; }
                    if (sec % 10 == 0 || after == 0)
                    {
                        var m = ((HumanAIController)buddy.AIController).ObjectiveManager;
                        Log($"情境 {label} +{sec}s：{victim.Name} {(victim.IsDead ? "死亡" : victim.IsIncapacitated ? "倒下" : "站著")}（{(victim.CurrentHull != null ? Storage.HullName(victim.CurrentHull) : $"船外，離船 {Vector2.Distance(victim.WorldPosition, sub.WorldPosition) / 100f:0} 公尺")}，" +
                            $"抓著他的：{holder?.Name ?? "沒有"}）｜{buddy.Name}：{Escort.Of(buddy)?.Status ?? "沒有陪同"}，做 {string.Join(" > ", m.CurrentObjective?.GetSubObjectivesRecursive(includingSelf: true).Select(o => o.Identifier.Value) ?? Enumerable.Empty<string>())}，" +
                            $"手上 {buddy.HeldItems.FirstOrDefault()?.Name ?? "空的"}，{(buddy.CurrentHull != null ? Storage.HullName(buddy.CurrentHull) : "船外")}｜{OutsideRescue.Status(victim) ?? "出艙救援：沒有"}");
                    }
                    if (sec < Seconds && !(homeAt >= 0 && after >= homeAt + 5) && !victim.IsDead) { return; }
                    finished = true;
                    pass = fail = 0;
                    Check($"{label}：倒下後 10 秒內有人抓住他", grabAt >= 0 && grabAt <= 10, grabAt < 0 ? "沒有" : $"+{grabAt}s，{dragger?.Name}");
                    Check($"{label}：倒下後 90 秒內回到船內，還活著", homeAt >= 0 && homeAt <= 90 && !victim.IsDead, homeAt < 0 ? "沒回來" : $"+{homeAt}s");
                    Log($"情境 {label} 結果：抓住 {(grabAt < 0 ? "沒有" : $"+{grabAt}s（{dragger?.Name}）")}、回船 {(homeAt < 0 ? "沒有" : $"+{homeAt}s")}、拖的人手上有助推器 {scooterSeconds} 秒｜{OutsideRescue.Status(victim) ?? ""}｜通過 {pass}、失敗 {fail}",
                        fail == 0 ? Color.LightGreen : Color.Red);
                    foreach (var pair in scratch) { pair.Key.Strength = pair.Value; }
                    if (!victim.IsDead) { victim.CharacterHealth.CalculateVitality(); }
                    foreach (var g in new[] { victim, buddy })
                    {
                        g.SetOrder(new Order(OrderPrefab.Dismissal, null), isNewOrder: true, speak: false);
                        if (g.CurrentHull == null && !g.IsDead) { g.TeleportTo(sub.WorldPosition); }
                    }
                    if (!charge.IsDead)
                    {
                        if (charge.AIController != null) { charge.AIController.Enabled = true; }
                        charge.TeleportTo(sub.WorldPosition);
                    }
                });
            }
        }
    }
}
