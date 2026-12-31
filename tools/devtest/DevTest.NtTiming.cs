using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>cwp:nttiming. A synchronous NT case for a disposable server, never part of a live check.</summary>
    internal static partial class DevTest
    {
        /// <summary>Prime both caches, change the real markers without advancing time, then exercise a waiting medic.</summary>
        private static void NtTimingSmoke()
        {
            if (!Config.IsAuthority || !NtBridge.Present || !Triage.VitalsActive || !Triage.Settings.Arrest ||
                !Resuscitation.Settings.Cpr || !Fixes.CareMemoKey.On)
            {
                Log("情境 nttiming：略過，需有 Neurotrauma，開啟生命徵象、心跳停止預測、CPR 和選藥快取修正", Color.Orange);
                return;
            }
            var bots = ManagedBots().Where(c => c.IsHuman && !c.Removed && !c.IsDead && !c.GodMode &&
                !c.IsIncapacitated && !c.CharacterHealth.Unkillable && c.SelectedBy == null && c.SelectedCharacter == null &&
                !Triage.Held(c) && !Triage.Serious(c)).ToList();
            var medic = bots.FirstOrDefault(c => c.IsMedic);
            var patient = bots.Where(c => c != medic).OrderBy(c => medic == null ? 0f :
                Vector2.DistanceSquared(c.WorldPosition, medic.WorldPosition)).FirstOrDefault();
            if (medic?.AIController is not HumanAIController ai || patient == null)
            {
                Log("情境 nttiming：略過，要一位醫師和另一位健康的 bot", Color.Orange);
                return;
            }

            pass = fail = 0;
            var touched = new Dictionary<Affliction, float>();
            var position = medic.WorldPosition;
            var anim = medic.AnimController.Anim;
            bool moved = false;
            try
            {
                var heart = Afflict(patient, "cardiacarrest", 0.2f, touched);
                var oxygen = Afflict(patient, "hypoxemia", 48f, touched);
                var bag = Afflict(patient, "stasis", 0f, touched);
                if (heart == null || oxygen == null || bag == null) { throw new InvalidOperationException("NT 病症缺失"); }
                var initial = Triage.Of(patient);
                var quiet = Triage.VitalsOf(patient);
                // With five seconds of history the sudden 48 can already count as rising and acute.
                bool stable = !quiet.Arrest && quiet.Ids.Contains("hypoxemia");
                for (int i = 0; i < 64; i++)
                {
                    stable &= initial == Triage.Of(patient) && quiet == Triage.VitalsOf(patient);
                }
                Check("同一傷勢問 64 次，預測及徵象都沿用原結果", stable);
                oxygen.Strength = 49f;
                Check("同級的缺氧變化保留快取", Triage.VitalsOf(patient) == quiet);
                oxygen.Strength = 50f;
                var critical = Triage.VitalsOf(patient);
                Check("缺氧血症到 50，立即重評為危急", critical != quiet && critical.Critical && critical.Acute);
                oxygen.Strength = 0f;
                var before = Triage.Of(patient);
                NtTimingMemo(patient, medic, heart);
                var arrest = Triage.VitalsOf(patient);
                Check("同幀心跳停止，先讀徵象再讀預測亦立即生效", arrest.Arrest && arrest.Acute &&
                    Triage.Urgent(patient) && before != Triage.Of(patient));
                bag.Strength = 2f;
                var held = Triage.Of(patient);
                Check("同幀進入停滯，先讀預測也不再搶救", Triage.Held(patient) && double.IsInfinity(held.Death) &&
                    !Triage.VitalsOf(patient).Arrest && !Triage.Urgent(patient));
                bag.Strength = 0f;
                Check("解除停滯後馬上看見原有的心跳停止", held != Triage.Of(patient) && Triage.VitalsOf(patient).Arrest);
                heart.Strength = 0f;
                Check("心跳恢復後立即停止報警", !Triage.VitalsOf(patient).Arrest && !Resuscitation.CardiacArrest(patient));
                var lungs = Afflict(patient, "respiratoryarrest", 50f, touched);
                Check("新增呼吸停止立即生效", lungs != null && Triage.VitalsOf(patient).Arrest && Triage.VitalsOf(patient).Breath);
                if (lungs != null) { lungs.Strength = 0f; }
                var other = Triage.Of(medic);
                var old = Triage.Of(patient);
                var signs = Triage.VitalsOf(patient);
                NtTimingRead(patient, medic);
                TreatPatches.FirstPostfix(null, patient, default, false);
                Check("取消治療保留原預測", old == Triage.Of(patient) && signs == Triage.VitalsOf(patient));
                TreatPatches.FirstPostfix(null, patient, default, true);
                int hits = MemoSuitable.Hits, samples = MemoSuitable.Samples;
                NtTimingRead(patient, medic);
                Check("治療後即使病症強度未變仍重算選藥", hits == MemoSuitable.Hits && samples == MemoSuitable.Samples);
                Check("給藥後只重讀受治者，另一人保留原預測", old != Triage.Of(patient) &&
                    signs != Triage.VitalsOf(patient) && other == Triage.Of(medic));

                var down = AfflictionPrefab.Prefabs.FirstOrDefault(p => p.AfflictionType == AfflictionPrefab.ParalysisType && !p.LimbSpecific);
                if (down == null || Afflict(patient, down.Identifier.Value, down.MaxStrength, touched) == null)
                {
                    throw new InvalidOperationException("無法建立倒地狀態");
                }
                patient.CharacterHealth.CalculateVitality();
                if (!medic.CanInteractWith(patient))
                {
                    moved = true;
                    medic.TeleportTo(patient.WorldPosition);
                }
                var rescue = new AIObjectiveRescue(medic, patient, ai.ObjectiveManager) { treatmentTimer = 2.51f };
                rescue.GiveTreatment(0.02f);
                Check("給藥倒數中正常呼吸，沒有開始 CPR", !rescue.performedCpr && medic.SelectedCharacter == null);
                heart.Strength = 50f;
                bag.Strength = 2f;
                rescue.treatmentTimer = 2.51f;
                rescue.GiveTreatment(0.02f);
                Check("停滯中的心跳停止，倒數時不做 CPR", !rescue.performedCpr && medic.SelectedCharacter == null);
                bag.Strength = 0f;
                rescue.treatmentTimer = 2.26f;
                rescue.GiveTreatment(0.02f);
                Check("倒數期間心跳驟停，立即做 CPR 且保留給藥間隔", rescue.performedCpr && medic.SelectedCharacter == patient &&
                    medic.AnimController.Anim == AnimController.Animation.CPR && Math.Abs(rescue.treatmentTimer - 2.24f) < 0.001f,
                    $"倒地={patient.IsIncapacitated} 可接觸={medic.CanInteractWith(patient)} 需 CPR={Resuscitation.NeedsCpr(patient)} 倒數={rescue.treatmentTimer:0.00}");
                var breath = Afflict(patient, "respiratoryarrest", 100f, touched);
                if (breath == null) { throw new InvalidOperationException("NT 呼吸停止缺失"); }
                rescue.treatmentTimer = 2.01f;
                rescue.GiveTreatment(0.02f);
                Check("有供氧但也心跳停止時繼續 CPR", medic.AnimController.Anim == AnimController.Animation.CPR);
                heart.Strength = 0f;
                rescue.treatmentTimer = 1.76f;
                rescue.GiveTreatment(0.02f);
                Check("只有呼吸停止且氧氣已足時停止按壓", patient.Oxygen >= Surgery.AirwayBelow &&
                    medic.AnimController.Anim != AnimController.Animation.CPR && medic.SelectedCharacter == null);
                var pulse = "autocpr".ToIdentifier();
                var choices = new Dictionary<Identifier, float> { [pulse] = 1f };
                NeurotraumaCare.AirwayOrder(patient, medic, choices);
                Check("供氧已足時不反覆套 AutoPulse", !choices.ContainsKey(pulse));
                heart.Strength = 50f;
                choices[pulse] = 1f;
                NeurotraumaCare.AirwayOrder(patient, medic, choices);
                Check("心跳停止保留 AutoPulse", choices.ContainsKey(pulse));
            }
            catch (Exception e) { Check("nttiming 例外", false, e.ToString()); }
            finally
            {
                if (medic.SelectedCharacter == patient) { medic.DeselectCharacter(); }
                medic.AnimController.Anim = anim;
                if (moved) { medic.TeleportTo(position); }
                Restore(touched, patient);
                MemoSuitable.Treated(patient.CharacterHealth);
            }
            Log($"情境 nttiming 結果：通過 {pass}、失敗 {fail}", fail == 0 ? Color.LightGreen : Color.Red);
        }

        /// <summary>cwp:ntshock. Last check of a disposable NT round. The real AED applies a delayed stun.</summary>
        private static void NtShockSmoke()
        {
            var bots = ManagedBots().Where(c => c.IsHuman && !c.IsDead && !c.Removed && !c.IsIncapacitated &&
                c.CharacterHealth != null && !c.GodMode && !c.CharacterHealth.Unkillable && !Triage.Held(c) && !Triage.Serious(c)).ToList();
            var medic = bots.OrderByDescending(c => c.GetSkillLevel(Tags.MedicalSkill)).FirstOrDefault();
            var helper = bots.FirstOrDefault(c => c != medic && c.GetSkillLevel(Tags.MedicalSkill) < 60f);
            var patient = bots.FirstOrDefault(c => c != medic && c != helper);
            var spawner = Entity.Spawner;
            if (!NtBridge.Present || !MedicalKnowledge.Settings.Use || medic == null || helper == null || patient == null ||
                spawner == null || !Prefab("aed", out var aed) || !Prefab("batterycell", out var cell))
            {
                Log("NT-SHOCK DONE pass=0 fail=1，需要 NT、選藥、三名船員和 AED");
                return;
            }
            var items = new Dictionary<ItemPrefab, Item>();
            bool closed = false;
            foreach (var prefab in new[] { aed, cell })
            {
                spawner.AddItemToSpawnQueue(prefab, medic.Position, medic.Submarine, onSpawned: item =>
                {
                    if (closed) { spawner.AddEntityToRemoveQueue(item); }
                    else { items[prefab] = item; }
                });
            }
            After(1.0, "NT-SHOCK", () =>
            {
                closed = true;
                int before = pass, failed = fail;
                var touched = new Dictionary<Affliction, float>();
                var manual = "defibrillator".ToIdentifier();
                var choices = new Dictionary<Identifier, float>();
                bool Offered(Character actor, Identifier id)
                {
                    MedicalKnowledge.Lookup(patient.CharacterHealth, choices, actor, null);
                    return choices.TryGetValue(id, out float score) && score > 0f;
                }
                void CleanUp()
                {
                    if (!patient.Removed) { Restore(touched, patient); MemoSuitable.Treated(patient.CharacterHealth); }
                    foreach (var item in items.Values) { if (!item.Removed) { spawner.AddEntityToRemoveQueue(item); } }
                    Log($"NT-SHOCK DONE pass={pass - before} fail={fail - failed}");
                }
                try
                {
                    var flutter = Afflict(patient, "fibrillation", 20f, touched);
                    if (flutter == null || items.Count != 2) { throw new InvalidOperationException("缺病症或測試物品"); }
                    Check("技能不足不能用手動電擊器治心室顫動，仍能用 AED", !Offered(helper, manual) && Offered(helper, aed.Identifier));
                    if (medic.GetSkillLevel(Tags.MedicalSkill) >= 60f)
                    {
                        Check("合格醫官能用手動電擊器治心室顫動", Offered(medic, manual));
                    }
                    var arrest = Afflict(patient, "cardiacarrest", 80f, touched);
                    if (arrest == null) { throw new InvalidOperationException("缺心跳停止"); }
                    Check("心跳停止仍可用手動電擊器", Offered(helper, manual));
                    arrest.Strength = 0f;
                    var device = items[aed];
                    var battery = items[cell];
                    var torso = patient.AnimController.GetLimb(LimbType.Torso);
                    device.ApplyTreatment(medic, patient, torso);
                    Check("沒裝電池不等電擊", Offered(helper, aed.Identifier));
                    device.Condition = 100f;
                    if (!device.OwnInventory.TryPutItem(battery, medic)) { throw new InvalidOperationException("電池放不進 AED"); }
                    float charge = battery.Condition;
                    device.ApplyTreatment(medic, patient, torso);
                    Check("AED 已耗電，助手不搶在效果前再電", battery.Condition < charge && !Offered(helper, aed.Identifier));
                    var another = new Dictionary<Identifier, float> { [aed.Identifier] = 1f };
                    NeurotraumaCare.WaitForShock(medic, helper, another);
                    Check("不影響另一名患者", another.ContainsKey(aed.Identifier));
                    After(2.1, "NT-SHOCK pending", () =>
                    {
                        Check("兩秒後仍等同一名患者的電擊", flutter.Strength > 0f && !Offered(helper, aed.Identifier));
                    });
                    After(3.8, "NT-SHOCK done", () =>
                    {
                        try
                        {
                            Check("NT 延遲電擊已解除心室顫動", flutter.Strength <= 0.5f);
                            Afflict(patient, "fibrillation", 20f, touched);
                            Check("再發心室顫動時可以再電", Offered(helper, aed.Identifier));
                        }
                        finally { CleanUp(); }
                    });
                }
                catch (Exception e)
                {
                    Check("電擊時機測試", false, e.ToString());
                    CleanUp();
                }
            });
        }

        /// <summary>An empty vanilla result with hidden afflictions ignored keeps the Ask path from making nested lookups.</summary>
        private static void NtTimingRead(Character patient, Character medic)
        {
            var list = new Dictionary<Identifier, float>();
            MemoSuitable.Run(patient.CharacterHealth, list, medic, null, true, true, false, 0f);
        }

        /// <summary>Hold vanilla's answer constant. A sub-unit change must miss, but an identical request can hit.</summary>
        private static void NtTimingMemo(Character patient, Character medic, Affliction heart)
        {
            NtTimingRead(patient, medic);
            int hits = MemoSuitable.Hits;
            NtTimingRead(patient, medic);
            NtTimingRead(patient, medic);
            Check("選藥快取能重用相同查詢", MemoSuitable.Hits > hits);
            hits = MemoSuitable.Hits;
            int samples = MemoSuitable.Samples;
            heart.Strength = 0.8f;
            NtTimingRead(patient, medic);
            Check("心跳停止 0.2 到 0.8，原版答案相同仍重算選藥", MemoSuitable.Hits == hits && MemoSuitable.Samples == samples);
        }
    }
}
