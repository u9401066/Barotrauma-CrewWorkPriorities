using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 2.20.2's test for the session it comes from: the player, on a scooter 1.4 m beside the guard, took a burst of the
    /// guard's submachine gun in the head, went down among eight fish, and bled out in 68 s while the guard "cleared
    /// first" and four hands stood by aboard.
    /// </summary>
    internal static partial class DevTest
    {
        private static void EscortDownChecks()
        {
            Check("開火閘門：不是我們管的 bot、剛檢查過的那一發、還在裝填 → 照常；扳機按著但沒有在打的目標 → 不擊發；有目標 → 重新檢查射線",
                CloseCombat.GateRule(false, false, false, false) == "pass" && CloseCombat.GateRule(true, true, false, true) == "pass" && CloseCombat.GateRule(true, false, true, true) == "pass" &&
                CloseCombat.GateRule(true, false, false, false) == "stray" && CloseCombat.GateRule(true, false, false, true) == "check");
            Check("誤擊零容許：玩家、陪同對象、倒地或重傷的人、槍口 3 公尺內的人在射擊錐裡 → 一發都不開；3 公尺外能動的 bot 才照 risk 算（playerrisk 大於 0 時玩家也照算）",
                CloseCombat.NoRisk(true, false, false, 900f, 0f, 300f) && CloseCombat.NoRisk(false, true, false, 900f, 0f, 300f) && CloseCombat.NoRisk(false, false, true, 900f, 0f, 300f) &&
                CloseCombat.NoRisk(false, false, false, 140f, 0f, 300f) && !CloseCombat.NoRisk(false, false, false, 900f, 0f, 300f) && !CloseCombat.NoRisk(true, false, false, 900f, 0.05f, 300f));
            Check("倒地撤離：沒人能打 → 馬上拖；敵人 3 隻以上 → 馬上拖；傷患快不行，清超過 2 秒 → 拖；一般清超過 6 秒 → 拖；清 1 秒、1 隻敵人 → 繼續清",
                AIObjectiveEscort.EvacuateRule(0.0, 1, false, false) != null && AIObjectiveEscort.EvacuateRule(0.0, 3, false, true) != null &&
                AIObjectiveEscort.EvacuateRule(2.5, 1, true, true) != null && AIObjectiveEscort.EvacuateRule(6.5, 1, false, true) != null &&
                AIObjectiveEscort.EvacuateRule(1.0, 1, true, true) == null && AIObjectiveEscort.EvacuateRule(5.0, 2, false, true) == null);
            Check("增援：沒有敵人 → 不派；陪同對象倒下或隊友倒下而旁邊有敵人 → 派；敵人 3 隻以上而且超過能打的人兩倍 → 派（這次：8 隻對 2 人）；4 隻對 2 人、2 隻對 0 人 → 不派",
                Escort.HelpRule(true, 0, 0, 0) == null && Escort.HelpRule(true, 0, 1, 2) != null && Escort.HelpRule(false, 1, 1, 2) != null &&
                Escort.HelpRule(false, 0, 8, 2) != null && Escort.HelpRule(false, 0, 3, 1) != null && Escort.HelpRule(false, 0, 4, 2) == null && Escort.HelpRule(false, 0, 2, 0) == null);
            Check("增援的裝備：只拿潛水衣的氧氣瓶、槍和彈藥；備用氧氣瓶、推進器、燈、背包不等",
                AIObjectiveEscort.RushKit("suittank") && AIObjectiveEscort.RushKit("gun") && AIObjectiveEscort.RushKit("ammosmg") && AIObjectiveEscort.RushKit("weapon12") &&
                !AIObjectiveEscort.RushKit("sparetank") && !AIObjectiveEscort.RushKit("scooter") && !AIObjectiveEscort.RushKit("light") && !AIObjectiveEscort.RushKit("bag"));
            Check("射擊錐的長度：船內是敵人距離 + 15 公尺；開闊水域的即時命中子彈算到射程（最多 60 公尺），一般子彈算到敵人後方 30 公尺",
                CloseCombat.ShotReach(600f, true, 50000f, false) == 2100f && CloseCombat.ShotReach(600f, true, 50000f, true) == 6000f &&
                CloseCombat.ShotReach(600f, true, 1000f, true) == 2100f && CloseCombat.ShotReach(600f, false, 0f, true) == 3600f);
            Check("砲塔掩護（muzzlefrom 關時的舊閘門）：自己人離射線或落點 2.5 公尺內不開砲（射線旁 1 公尺、目標旁 2 公尺、目標後面 1 公尺都算；旁邊 4 公尺、砲塔後面 4 公尺不算；砲口射線見「砲口射線：砲口後、轉軸旁不算」）",
                CloseCombat.NearShot(new Vector2(500f, 100f), Vector2.Zero, new Vector2(1000f, 0f), 250f) && CloseCombat.NearShot(new Vector2(1000f, 200f), Vector2.Zero, new Vector2(1000f, 0f), 250f) &&
                CloseCombat.NearShot(new Vector2(1100f, 0f), Vector2.Zero, new Vector2(1000f, 0f), 250f) && !CloseCombat.NearShot(new Vector2(500f, 400f), Vector2.Zero, new Vector2(1000f, 0f), 250f) &&
                !CloseCombat.NearShot(new Vector2(-400f, 0f), Vector2.Zero, new Vector2(1000f, 0f), 250f));
            Check("生命徵象：上升時停工的病人，90 秒內不再上升也還是停工（不再每十幾秒退下又回去工作）；不嚴重了或過了 90 秒才恢復",
                Triage.StaysOff(true, 20.0, Triage.OffDutyHold) && !Triage.StaysOff(false, 20.0, Triage.OffDutyHold) && !Triage.StaysOff(true, 95.0, Triage.OffDutyHold));
            Check("缺藥回報：只報標成醫療或化學品的東西（繃帶算，啤酒不算）", MedicalKnowledge.IsMedicine("antibleeding1".ToIdentifier()) && !MedicalKnowledge.IsMedicine("weldingtool".ToIdentifier()));
            var (side0, ahead0) = AIObjectiveEscort.StationOffset(0, 0f);
            var (side1, ahead1) = AIObjectiveEscort.StationOffset(0, 300f);
            Check("護衛站位（2.20.3）：平常在陪同對象旁 2 公尺、前 0.3 公尺；射線被擋越久越往前往外，最多到前 3.3 公尺、旁 3.5 公尺（對象落在槍口後方）",
                side0 == 200f && ahead0 == 30f && side1 == 350f && ahead1 == 330f, $"{side0}/{ahead0} → {side1}/{ahead1}");
            Check("停靠的站點不算自己的船（2.20.3）：同隊的接駁艇算，同隊的站點不算，沒接上的不算",
                WorldState.OwnDocked(true, false, true) && !WorldState.OwnDocked(true, true, true) && !WorldState.OwnDocked(true, false, false) && !WorldState.OwnDocked(false, false, true));
            Check("「不去處理」的原因只看文字不看數字（2.20.3）：輻射病 27 和 26 是同一個原因", RescueGate.NoteKey("輻射病 27（缺消輻靈）") == RescueGate.NoteKey("輻射病 26（缺消輻靈）") &&
                RescueGate.NoteKey("輻射病 27") != RescueGate.NoteKey("肺損傷 27"));
            Check("醫官上砲：只有船上沒有其他人手、而且沒有嚴重傷患時", Gunnery.MedicMayMan(0, false) && !Gunnery.MedicMayMan(1, false) && !Gunnery.MedicMayMan(0, true));
        }

        /// <summary>
        /// escortdown [off]: a charge (its own AI off, in a suit, mortal) in open water, a guard with a submachine gun
        /// 1.4 m beside it, four hostiles that can't die around them, one straight behind the charge as seen from the
        /// guard. After 12 s the charge goes down (paralysis). Counts the hits on the charge and times the drag home, the
        /// reinforcement and the medic at a turret.
        /// </summary>
        private static void EscortDown(bool off)
        {
            const int DownAt = 15, Seconds = 140;
            string label = off ? "escortdown off" : "escortdown";
            var spawner = Entity.Spawner;
            var sub = Submarine.MainSub;
            var bots = ManagedBots().Where(c => !c.IsDead && !c.IsIncapacitated).ToList();
            var others = bots.Where(c => !WorldState.IsCaregiver(c)).ToList();
            var spot = OpenWater(700f);
            // The strongest of the ones with the fewest treatments, by name: which came first changed from round to round
            // (run 148 got one with a maximum of 1 that wore off within the second, and the charge kept coming to).
            var paralysis = AfflictionPrefab.Prefabs.Where(x => x.AfflictionType == AfflictionPrefab.ParalysisType && !x.LimbSpecific)
                .OrderBy(x => x.TreatmentSuitabilities.Count).ThenByDescending(x => x.MaxStrength).ThenBy(x => x.Identifier.Value).FirstOrDefault();
            var suit = Item.ItemList.FirstOrDefault(i => i.HasTag(Tags.HeavyDivingGear) && i.Container != null && i.Submarine == sub && i.OwnInventory?.AllItems.Any(t => t.HasTag(Tags.OxygenSource) && t.ConditionPercentage > 50f) == true);
            if (others.Count < 3 || spot == null || paralysis == null || suit == null || !Prefab("smg", out var gun) || !Prefab("smgmagazine", out var mag) ||
                !Prefab("divingsuit", out var suitPrefab) || !Prefab("oxygentank", out var tankPrefab))
            {
                Log($"情境 {label} 結果：略過（要三個不是醫師的 bot、船外路點、櫃子裡一件有氧氣瓶的潛水衣、衝鋒槍和麻痺病症）｜通過 0、失敗 0", Color.Orange);
                return;
            }
            var charge = others[0];
            var guard = others[1];
            var medic = bots.FirstOrDefault(WorldState.IsCaregiver);
            Vector2 hold = spot.WorldPosition;
            var saved = (CloseCombat.Settings.Gate, CloseCombat.Settings.CloseRange, CloseCombat.Settings.FriendlyRisk, Escort.Settings.Evacuate, Escort.Settings.Reinforce, Lights.Settings.HoldDark);
            if (off)
            {
                CloseCombat.Settings.Gate = false;
                CloseCombat.Settings.CloseRange = 0f;
                CloseCombat.Settings.FriendlyRisk = 0.1f;
                Escort.Settings.Evacuate = Escort.Settings.Reinforce = false;
            }
            Lights.Settings.HoldDark = false;
            var scratch = new Dictionary<Affliction, float>();
            // Their own suits (the ones in the lockers are for whoever is sent out to help).
            // The guard has its order before its suit (without one a suit is put back in its locker).
            guard.SetOrder(EscortOrder(Escort.OrderId, "guard", charge), isNewOrder: true, speak: false);
            var worn = new List<string>();
            foreach (var wearer in new[] { charge, guard })
            {
                if (wearer.Inventory.FindEquippedItemByTag(Tags.HeavyDivingGear) != null) { continue; }
                var mine = Item.ItemList.FirstOrDefault(i => i.HasTag(Tags.HeavyDivingGear) && i.Container != null && i.Submarine == sub && i.OwnInventory?.AllItems.Any(t => t.HasTag(Tags.OxygenSource) && t.ConditionPercentage > 50f) == true);
                var locker = mine?.Container;
                bool on = mine != null && wearer.Inventory.TryPutItem(mine, wearer, new List<InvSlotType> { InvSlotType.OuterClothes });
                worn.Add($"{wearer.Name} {(on ? "穿上 " + mine.Name : "沒穿上")}");
                // Another one in its place.
                if (on && locker?.OwnInventory != null) { spawner.AddItemToSpawnQueue(suitPrefab, locker.OwnInventory, onSpawned: it => spawner.AddItemToSpawnQueue(tankPrefab, it.OwnInventory)); }
            }
            // With its AI off the charge is no "bot" for the server, which switches off what no player is near: nothing
            // could touch or hit it. Kept on like the hostiles.
            charge.Params.DisableDistance = float.MaxValue;
            if (charge.AIController != null) { charge.AIController.Enabled = false; }
            // Out once the suits are on; the guard has its order by then (without one a suit is put back in its locker).
            After(1, "escortdown charge out", () => charge.TeleportTo(hold));
            After(3, "escortdown guard out", () => guard.TeleportTo(hold + new Vector2(-140f, 0f)));
            foreach (var old in guard.Inventory.FindAllItems(i => Weapons.IsWeapon(i), recursive: true).ToList()) { spawner.AddEntityToRemoveQueue(old); }
            spawner.AddItemToSpawnQueue(gun, guard.Inventory, onSpawned: it => spawner.AddItemToSpawnQueue(mag, it.OwnInventory));
            for (int i = 0; i < 4; i++) { spawner.AddItemToSpawnQueue(mag, guard.Inventory); }
            CloseCombat.Trace = new Dictionary<string, int>();
            int hitsBefore = InjuryLog.FriendlyHits;
            Log($"情境 {label}：{guard.Name}（護衛，衝鋒槍）在 {charge.Name}（陪同對象）旁 1.4 公尺，離船 {Vector2.Distance(hold, sub.WorldPosition) / 100f:0} 公尺；" +
                $"+8s 四隻敵人，+{DownAt}s {charge.Name} 倒下｜{string.Join("、", worn)}｜醫官 {medic?.Name ?? "沒有"}｜船上其他人 {string.Join("、", bots.Where(c => c != charge && c != guard).Select(c => c.Name))}");
            var enemies = new List<Character>();
            After(8, "escortdown enemies", () =>
            {
                // One straight behind the charge as the guard sees it, the others round about, all within 4 m of the charge.
                foreach (var offset in new[] { new Vector2(380f, 0f), new Vector2(250f, 280f), new Vector2(-100f, -360f), new Vector2(300f, -250f) })
                {
                    spawner.AddCharacterToSpawnQueue("crawler".ToIdentifier(), hold + offset, c =>
                    {
                        c.Params.DisableDistance = float.MaxValue;
                        c.Enabled = true;
                        if (c.AIController != null) { c.AIController.Enabled = false; }
                        c.GodMode = true;
                        enemies.Add(c);
                    });
                }
            });
            bool down = false, finished = false;
            int hitsUp = 0, evacAt = -1, sentAt = -1, outAt = -1, homeAt = -1, medicPost = 0, fired = 0;
            Character helper = null;
            float startVitality = charge.Vitality;
            for (int s = 1; s <= Seconds; s++)
            {
                int sec = s;
                After(s, "escortdown tick", () =>
                {
                    if (finished || charge.Removed) { return; }
                    foreach (var e in enemies.Where(e => !e.Removed && !e.IsDead)) { e.Enabled = true; }
                    if (!charge.IsDead) { charge.Enabled = true; }
                    if (sec < 4) { return; }
                    if (sec < DownAt)
                    {
                        if (Vector2.DistanceSquared(charge.WorldPosition, hold) > 60f * 60f) { charge.TeleportTo(hold); }
                    }
                    else if (!charge.IsDead)
                    {
                        if (!down) { hitsUp = InjuryLog.FriendlyHits - hitsBefore; }
                        down = true;
                        Afflict(charge, paralysis.Identifier.Value, paralysis.MaxStrength, scratch);
                        charge.CharacterHealth.CalculateVitality();
                    }
                    int after = sec - DownAt;
                    if (down && evacAt < 0 && (Escort.IsEvacuating(guard) || guard.SelectedCharacter == charge)) { evacAt = after; }
                    if (down && sentAt < 0 && Escort.SentTo(charge) > 0)
                    {
                        sentAt = after;
                        helper = bots.FirstOrDefault(c => Escort.AutoOf(c) != null);
                    }
                    if (helper != null && outAt < 0 && helper.CurrentHull == null) { outAt = after; }
                    if (down && homeAt < 0 && charge.CurrentHull != null && WorldState.IsCrewSub(charge.Submarine)) { homeAt = after; }
                    if (medic != null && Gunnery.HoldsPost(medic)) { medicPost++; }
                    fired = CloseCombat.Trace.TryGetValue("開火", out int f) ? f : 0;
                    if (sec % 10 == 0 || sec == DownAt)
                    {
                        var m = ((HumanAIController)guard.AIController).ObjectiveManager;
                        Log($"情境 {label} +{sec}s：{charge.Name} {(charge.IsDead ? "死亡" : charge.IsIncapacitated ? "倒下" : "站著")}（生命 {charge.Vitality:0}，{(charge.CurrentHull != null ? Storage.HullName(charge.CurrentHull) : $"船外，離原地 {Vector2.Distance(charge.WorldPosition, hold) / 100f:0.0} 公尺")}）" +
                            $"｜{guard.Name}：{Escort.Of(guard)?.Status ?? "沒有陪同"}，做 {string.Join(" > ", m.CurrentObjective?.GetSubObjectivesRecursive(includingSelf: true).Select(o => o.Identifier.Value) ?? Enumerable.Empty<string>())}，手上 {guard.HeldItems.FirstOrDefault()?.Name ?? "空的"}" +
                            $"｜離對象 {Vector2.Distance(guard.WorldPosition, charge.WorldPosition) / 100f:0.0} 公尺、{(guard.CanInteractWith(charge) ? "碰得到" : "碰不到")}、抓著 {guard.SelectedCharacter?.Name ?? "無"}、{(guard.AnimController.SimplePhysicsEnabled ? "簡化物理" : "完整物理")}、" +
                            $"潛水衣 {(DivingGear.WornDivingGear(guard, out float air) is Item g ? $"{g.Name} 氧氣 {air:0}%" : "沒穿")}{(HumanAIController.HasDivingSuit(guard) ? "" : "（原版判定不夠用）")}、生命 {guard.Vitality:0}、對象{(charge.Enabled ? "啟用" : "停用")}{(charge.AnimController.SimplePhysicsEnabled ? "（簡化物理）" : "")}、護衛{(guard.CurrentHull != null ? "在 " + Storage.HullName(guard.CurrentHull) : "在船外")}" +
                            $"｜誤傷 {InjuryLog.FriendlyHits - hitsBefore}｜增援 {(helper == null ? "沒有" : $"{helper.Name}（{Escort.Of(helper)?.Status ?? "已結束"}，{(helper.CurrentHull != null ? Storage.HullName(helper.CurrentHull) : "船外")}）")}" +
                            $"｜{string.Join("、", CloseCombat.Trace.OrderByDescending(p => p.Value).Take(5).Select(p => $"{p.Key} {p.Value}"))}");
                    }
                    if (sec < Seconds && !(homeAt >= 0 && after >= homeAt + 8) && !charge.IsDead) { return; }
                    finished = true;
                    int hits = InjuryLog.FriendlyHits - hitsBefore;
                    pass = fail = 0;
                    if (off)
                    {
                        // The control: nobody is sent, and the drag (if any) only comes the old way, once the guard has nothing left to shoot with.
                        Check($"{label}：關掉閘門、撤離和增援後不派人、10 秒內不拖（對照組）", sentAt < 0 && (evacAt < 0 || evacAt > 10), $"增援 {(sentAt < 0 ? "沒有" : $"+{sentAt}s")}、拖 {(evacAt < 0 ? "沒有" : $"+{evacAt}s")}、誤傷 {hits}");
                    }
                    else
                    {
                        Check($"{label}：護衛有開火（至少 5 發），陪同對象站在旁邊時一槍都沒中", fired >= 5 && hitsUp == 0, $"開火 {fired}、站著時誤傷 {hitsUp}");
                        Check($"{label}：全程沒有誤傷", hits == 0, $"{hits} 次");
                        Check($"{label}：倒下後 10 秒內開始拖（敵人還在）", evacAt >= 0 && evacAt <= 10, evacAt < 0 ? "沒有" : $"+{evacAt}s");
                        Check($"{label}：倒下後 10 秒內船上派出增援", sentAt >= 0 && sentAt <= 10, sentAt < 0 ? "沒有" : $"+{sentAt}s，{helper?.Name}");
                        Check($"{label}：增援出了艙，或人已經先被拖回來", outAt >= 0 || (homeAt >= 0 && homeAt <= 60), outAt < 0 ? "沒出艙" : $"+{outAt}s");
                        Check($"{label}：倒下後 120 秒內回到船內，還活著", homeAt >= 0 && homeAt <= 120 && !charge.IsDead, homeAt < 0 ? "沒回來" : $"+{homeAt}s");
                        Check($"{label}：醫官沒有被派上砲塔", medicPost == 0, $"{medicPost} 秒");
                    }
                    Log($"情境 {label} 結果：開火 {fired}、誤傷 {hits}（站著時 {hitsUp}）、拖 {(evacAt < 0 ? "沒有" : $"+{evacAt}s")}、增援 {(sentAt < 0 ? "沒有" : $"+{sentAt}s")}（出艙 {(outAt < 0 ? "沒有" : $"+{outAt}s")}）、回船 {(homeAt < 0 ? "沒有" : $"+{homeAt}s")}、" +
                        $"生命 {startVitality:0}→{charge.Vitality:0}、醫官在砲塔 {medicPost} 秒｜{string.Join("、", CloseCombat.Trace.OrderByDescending(p => p.Value).Select(p => $"{p.Key} {p.Value}"))}｜{InjuryLog.Summary()}｜通過 {pass}、失敗 {fail}",
                        fail == 0 ? Color.LightGreen : Color.Red);
                    CloseCombat.Trace = null;
                    (CloseCombat.Settings.Gate, CloseCombat.Settings.CloseRange, CloseCombat.Settings.FriendlyRisk, Escort.Settings.Evacuate, Escort.Settings.Reinforce, Lights.Settings.HoldDark) = saved;
                    foreach (var e in enemies) { if (!e.Removed) { spawner.AddEntityToRemoveQueue(e); } }
                    foreach (var pair in scratch) { pair.Key.Strength = pair.Value; }
                    if (!charge.IsDead)
                    {
                        charge.CharacterHealth.CalculateVitality();
                        if (charge.AIController != null) { charge.AIController.Enabled = true; }
                        if (charge.CurrentHull == null) { charge.TeleportTo(sub.WorldPosition); }
                    }
                    guard.SetOrder(new Order(OrderPrefab.Dismissal, null), isNewOrder: true, speak: false);
                    if (guard.CurrentHull == null) { guard.TeleportTo(sub.WorldPosition); }
                });
            }
        }
    }
}
