using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The self-test's part for 2.20.0's medical core: Neurotrauma's vital signs on made-up affliction sets, who is taken
    /// off duty and sent back, the rescue-target override, mannitol's gates and the forbids grammar, the scanner's plan,
    /// what counts as charged and as an empty cell slot (all pure, with or without Neurotrauma); medical.xml's new rows with
    /// Neurotrauma; and with a round, the same rules on a live bot within one frame (antibiotics offered for a small
    /// abdominal infection, never a second dose while one works, the medic only for mannitol, the report naming the organs).
    /// </summary>
    internal static partial class DevTest
    {
        private static Func<string, float> Strengths(params (string Id, float Value)[] values) => id => values.FirstOrDefault(v => v.Id == id).Value;

        private static void NtCareChecks()
        {
            // The classifier (pure).
            var organs = Triage.Classify(Strengths(("heartdamage", 100f), ("lungdamage", 100f), ("liverdamage", 100f), ("kidneydamage", 100f)), null);
            Check("生命徵象：心肺肝腎 100（生命照樣 90%）→ 危急、算急救、停工", organs.Critical && organs.Acute && organs.OffDuty, organs.Text);
            var liver = Triage.Classify(Strengths(("liverdamage", 100f)), Strengths(("liverdamage", 100f)));
            Check("生命徵象：只有肝 100 → 危急、停工，但不算急救（不搶走血庫、調度的醫官）", liver.Critical && liver.OffDuty && !liver.Acute, liver.Text);
            var cavity = Triage.Classify(Strengths(("infectedcavity", 10f)), null);
            Check("生命徵象：腹腔感染 10 → 嚴重、會惡化、停工，不算危急", cavity.Serious && !cavity.Critical && cavity.OffDuty, cavity.Text);
            var sepsis = Triage.Classify(Strengths(("sepsis", 5f)), null);
            Check("生命徵象：敗血症 5 → 嚴重、停工", sepsis.Serious && sepsis.OffDuty);
            // 2.22.10.1 (wearoff, play 12-21): the lapse clock. Tamponade 7 under a needle at 15: 100 s to wear off, then 66 s to 40.
            double lapse = Triage.LapseSeconds(15f, Triage.NeedleDecay, 7f, 40f, Triage.LapseGrow);
            Check("暫時處置期限：心包填塞 7、針效 15 → 約 166 秒後危急；針已退光 → 只剩漲到 40 的 66 秒；沒有危急門檻 → 沒有期限",
                Math.Abs(lapse - 166.0) < 1.0 && Math.Abs(Triage.LapseSeconds(0f, Triage.NeedleDecay, 7f, 40f, Triage.LapseGrow) - 66.0) < 1.0 &&
                double.IsInfinity(Triage.LapseSeconds(15f, Triage.NeedleDecay, 7f, float.PositiveInfinity, Triage.LapseGrow)), $"{lapse:0}");
            // Review round 5 (medical-r5-2): the needle holds a tamponade right at 5 (4.6, 5.1 …): counted once, it stays counted.
            var latch = new HashSet<Identifier>();
            var tamponade = "tamponade".ToIdentifier();
            bool never = !Triage.Counted(latch, tamponade, 4.6f, 5f, 40f);
            bool flaps = Triage.Counted(latch, tamponade, 5.1f, 5f, 40f) && Triage.Counted(latch, tamponade, 4.6f, 5f, 40f) && Triage.Counted(latch, tamponade, 5.1f, 5f, 40f);
            bool falls = !Triage.Counted(latch, tamponade, 2.9f, 5f, 40f) && !Triage.Counted(latch, tamponade, 4.6f, 5f, 40f);
            bool critical = Triage.Counted(latch, tamponade, 7f, 5f, 40f) && !Triage.Counted(latch, tamponade, 40f, 5f, 40f) && !Triage.Counted(latch, tamponade, 4.6f, 5f, 40f);
            Check("暫時處置期限：心包填塞在 5 上下（4.6／5.1）→ 算過一次就一直算；沒算過的 4.6 不算；掉到 3 以下或到危急 40 → 不再算",
                never && flaps && falls && critical, $"沒算過={never} 上下={flaps} 掉下去={falls} 危急={critical}");
            var gangrene = Triage.Classify(Strengths(("gangrene", 16f)), Strengths(("gangrene", 16f)));
            Check("生命徵象：壞疽 16（不再惡化）→ 嚴重（醫官要看），但照常工作", gangrene.Serious && !gangrene.OffDuty, gangrene.Text);
            var steady = Triage.Classify(Strengths(("heartdamage", 70f)), Strengths(("heartdamage", 70f)));
            var rising = Triage.Classify(Strengths(("heartdamage", 70f)), Strengths(("heartdamage", 68f)));
            Check("生命徵象：心臟損傷 70 穩定 → 嚴重、照常工作；上升中 → 停工", steady.Serious && !steady.OffDuty && rising.OffDuty, $"{steady.Text}｜{rising.Text}");
            var hypoxUp = Triage.Classify(Strengths(("hypoxemia", 20f)), Strengths(("hypoxemia", 15f)));
            var hypoxDown = Triage.Classify(Strengths(("hypoxemia", 20f)), Strengths(("hypoxemia", 25f)));
            Check("生命徵象：缺氧血症 20 上升 → 危急急救；下降中 → 嚴重、不停工", hypoxUp.Acute && hypoxUp.Critical && hypoxDown.Serious && !hypoxDown.Critical && !hypoxDown.OffDuty);
            var brain = Triage.Classify(Strengths(("neurotrauma", 12f)), Strengths(("neurotrauma", 10f)));
            Check("生命徵象：腦損傷 12 上升 → 危急急救", brain.Acute && brain.Critical, brain.Text);
            var airless = Triage.Classify(Strengths(("hypoxemia", 20f), ("neurotrauma", 12f)), Strengths(("hypoxemia", 15f), ("neurotrauma", 10f)), lowAir: true);
            Check("生命徵象：沒空氣的房間裡缺氧血症、腦損傷上升 → 是房間的問題（潛水裝、新鮮空氣），不算急救、不停工",
                airless.Serious && !airless.Acute && !airless.OffDuty, airless.Text);
            var arrest = Triage.Classify(Strengths(("respiratoryarrest", 100f)), null);
            Check("生命徵象：呼吸停止 → 危急、急救、不用物品（CPR）、是呼吸的問題", arrest.Critical && arrest.Acute && arrest.Arrest && arrest.Breath);
            var needled = Triage.Classify(Strengths(("pneumothorax", 15f), ("needlec", 5f)), null);
            var open = Triage.Classify(Strengths(("pneumothorax", 15f)), null);
            Check("生命徵象：氣胸 15 插著針頭 → 嚴重、不停工；沒針頭 → 停工", needled.Serious && !needled.OffDuty && open.OffDuty);
            var none = Triage.Classify(Strengths(("heartdamage", 30f), ("sepsis", 0f)), null);
            Check("生命徵象：心臟損傷 30 → 沒事", none.Level == Triage.Gravity.None && !none.OffDuty);

            // Casualty (pure): off duty and back to work.
            Check("傷兵：器官 100、生命 75% → 不會「傷勢穩定了 → 回去工作」", !Casualty.Recovered(75f, 0f, false, organs));
            Check("傷兵：腹腔感染 10、生命 100% → 退下來治療", Casualty.Unfit(100f, 0f, false, cavity));
            Check("傷兵：壞疽 16（不再惡化）、生命 100% → 不退下來；傷好了照常回去", !Casualty.Unfit(100f, 0f, false, gangrene) && Casualty.Recovered(80f, 0f, false, gangrene));
            Check("傷兵：沒有徵象 → 照原本的生命規則（29% 退、50% 回去）",
                Casualty.Unfit(29f, 0f, false, Triage.NoVitals) && !Casualty.Unfit(31f, 0f, false, Triage.NoVitals) && Casualty.Recovered(50f, 0f, false, Triage.NoVitals));

            // The rescue-target override (pure): fleeing only for breath in a fine room.
            Check("急救目標：呼吸的問題、房間有空氣沒火沒水 → 不算在逃（醫官照去）", NeurotraumaCare.BreathOnly(true, 90f, false, false, false));
            Check("急救目標：房間著火、缺氧或淹到頭 → 照原版算在逃",
                !NeurotraumaCare.BreathOnly(true, 90f, true, false, false) && !NeurotraumaCare.BreathOnly(true, 10f, false, false, false) &&
                !NeurotraumaCare.BreathOnly(true, 90f, false, false, true) && !NeurotraumaCare.BreathOnly(false, 90f, false, false, false));

            // The forbids grammar and the medic-only rule (pure).
            Func<Identifier, float> bp60 = id => id == "bloodpressure" ? 60f : id == "hypoxemia" ? 20f : 0f;
            Func<Identifier, float> bp100 = id => id == "bloodpressure" ? 100f : id == "hypoxemia" ? 40f : 0f;
            Check("forbids：bloodpressure<70（60 成立、100 不成立、沒有算 0 成立）",
                MedicalKnowledge.ForbidHolds("bloodpressure<70", bp60) && !MedicalKnowledge.ForbidHolds("bloodpressure<70", bp100) && MedicalKnowledge.ForbidHolds("bloodpressure<70", id => 0f));
            Check("forbids：hypoxemia:30（40 成立、20 不成立）、cardiacarrest（有就成立）",
                MedicalKnowledge.ForbidHolds("hypoxemia:30", bp100) && !MedicalKnowledge.ForbidHolds("hypoxemia:30", bp60) &&
                MedicalKnowledge.ForbidHolds("cardiacarrest", id => id == "cardiacarrest" ? 1f : 0f) && !MedicalKnowledge.ForbidHolds("cardiacarrest", id => 0f));
            Check("forbids 的病症 ID 去掉門檻", MedicalKnowledge.ForbidIds("hypoxemia:30,bloodpressure<70,stroke").Select(i => i.Value).SequenceEqual(new[] { "hypoxemia", "bloodpressure", "stroke" }));

            // The scanner's plan (pure).
            Check("空閒時第一件掃描器先於例行整備，不搶命令、緊急處置或再拿第二件",
                HealthScanner.PrepareFirst(true, false, false) && !HealthScanner.PrepareFirst(false, false, false) &&
                !HealthScanner.PrepareFirst(true, true, false) && !HealthScanner.PrepareFirst(true, false, true));
            Check("掃描器途中被其他工作搶先可續接，真正拿不到仍退避",
                !HealthScanner.RetryAfter(TripEnd.Preempted, 9) && HealthScanner.RetryAfter(TripEnd.Preempted, 10) &&
                HealthScanner.RetryAfter(TripEnd.Replaced, 10) && !HealthScanner.RetryAfter(TripEnd.Abandoned, 119) &&
                !HealthScanner.RetryAfter(TripEnd.TimedOut, 10) && HealthScanner.RetryAfter(TripEnd.Abandoned, 120));
            var P = HealthScanner.Plan.Keep;
            Check("掃描器：要戴頭盔、戴著頭戴式掃描器、船上有頭盔 → 戴頭盔、掃描器收進背包",
                HealthScanner.Decide(true, true, false, true, false, true, false, true) == HealthScanner.Plan.WearHelmet);
            Check("掃描器：不用頭盔、身上沒有、頭空著、船上有頭戴式 → 戴上",
                HealthScanner.Decide(false, false, false, false, true, true, true, true) == HealthScanner.Plan.WearHead);
            Check("掃描器：要戴頭盔、身上沒有、船上有手持式 → 帶手持式",
                HealthScanner.Decide(true, false, false, false, true, true, true, true) == HealthScanner.Plan.CarryHandheld);
            Check("掃描器：要戴頭盔、只有頭戴式 → 收在背包帶著",
                HealthScanner.Decide(true, false, false, false, true, true, false, false) == HealthScanner.Plan.CarryHeadWorn);
            Check("掃描器：身上那台沒電 → 換電池，不拿第二台",
                HealthScanner.Decide(false, false, true, false, true, true, true, false) == HealthScanner.Plan.Charge);
            Check("掃描器：不用頭盔、有可用的 → 照舊", HealthScanner.Decide(false, true, false, false, true, true, true, true) == P);
            Check("掃描器：只有顯示文字的 HUD 才算（種植箱護目鏡、熱感、接線護目鏡 showtexts=false 不算）",
                HealthScanner.ShowsHealth(null) && HealthScanner.ShowsHealth("true") && !HealthScanner.ShowsHealth("false") && !HealthScanner.ShowsHealth(" False "));
            if (ItemPrefab.Prefabs.TryGet("plantergoggles".ToIdentifier(), out ItemPrefab planter) && ItemPrefab.Prefabs.TryGet("healthscanner".ToIdentifier(), out ItemPrefab scanner))
            {
                Check("掃描器：健康掃描器算、種植箱護目鏡不算", HealthScanner.IsScanner(scanner) && !HealthScanner.IsScanner(planter));
            }
            Check("掃描器：helmet=\"false\" → 不換頭盔", HealthScanner.Decide(true, true, false, true, false, true, false, true, helmetRule: false) == P);
            Check("掃描器：有電才算（不用電池的照算，電池 0%、沒裝電池不算）",
                HealthScanner.ChargedRule(false, null) && HealthScanner.ChargedRule(true, 50f) && !HealthScanner.ChargedRule(true, 0f) && !HealthScanner.ChargedRule(true, null));
            Check("充電：身上用電的裝備電池格空著 → 裝一個（不是用電的、已經有電池、沒空格、放在櫃子裡的不算）",
                Recharge.WantsCell(true, true, true, false, true) && !Recharge.WantsCell(true, false, true, false, true) && !Recharge.WantsCell(true, true, true, true, true) &&
                !Recharge.WantsCell(true, true, true, false, false) && !Recharge.WantsCell(false, true, true, false, true));
            Check("掃描器的工作排在驗血型、抽血（22）之下", HealthScanner.Settings.Priority < 22f, $"{HealthScanner.Settings.Priority}");

            if (!NtBridge.Present) { Log("略過 Neurotrauma 的 2.20.0 醫療項目（沒有安裝）", Color.Orange); return; }
            NtTableChecks();
            if (Submarine.MainSub != null) { NtLiveChecks(); }
        }

        /// <summary>medical.xml's 2.20.0 rows (with Neurotrauma).</summary>
        private static void NtTableChecks()
        {
            var cavity = MedicalKnowledge.RemediesFor("infectedcavity".ToIdentifier()).FirstOrDefault(r => r.Item == "antibiotics");
            Check("medical.xml：抗生素治腹腔感染（1 起、20 以下、藥效還在不再給）", cavity != null && cavity.From <= 1f && cavity.UpTo == 20f && Ids(cavity.Given).Contains("afantibiotics"),
                cavity == null ? "沒有條目" : $"from {cavity.From} upto {cavity.UpTo} given {cavity.Given}");
            var sepsis = MedicalKnowledge.RemediesFor("sepsis".ToIdentifier()).FirstOrDefault(r => r.Item == "antibiotics" && r.Source == MedicalKnowledge.Source.Table);
            Check("medical.xml：抗生素治敗血症，藥效還在不再給（不再疊 5 劑）", sepsis != null && Ids(sepsis.Given).Contains("afantibiotics"));
            var mannitol = MedicalKnowledge.RemediesFor("neurotrauma".ToIdentifier()).FirstOrDefault(r => r.Item == "mannitol");
            Check("medical.xml：甘露醇 strict、只有醫官、醫療 60、缺氧血症 30 以上或血壓低於 70 不打",
                mannitol != null && mannitol.Strict && mannitol.MedicOnly && mannitol.Skill == "medical:60" &&
                mannitol.Forbids.Contains("hypoxemia:30") && mannitol.Forbids.Contains("bloodpressure<70"), mannitol == null ? "沒有條目" : $"{mannitol.Skill} {mannitol.Forbids}");
            Check("甘露醇：醫官才可以（醫療 30 的船員替自己打不行）", mannitol != null && !MedicalKnowledge.MedicMay(mannitol, caregiver: false) && MedicalKnowledge.MedicMay(mannitol, caregiver: true));
            var ventilate = MedicalKnowledge.BedRows.FirstOrDefault(r => r.Kind == "ventilate");
            Check("medical.xml：呼吸停止送病床，肺損傷 99 以上不送（通氣沒用）", ventilate != null && ventilate.Forbids.Any(f => f.Id == "lungdamage" && f.Above >= 98f));
            string Chronic(string id, float strength) => AfflictionPrefab.Prefabs.TryGet(id.ToIdentifier(), out var p) ? MedicalKnowledge.Chronic(p.Instantiate(strength)) : null;
            Check("「還剩」：心臟 100 說只能移植、心臟 60 不算", Chronic("heartdamage", 100f)?.Contains("移植") == true && Chronic("heartdamage", 60f) == null, Chronic("heartdamage", 100f));
            Check("「還剩」：壞疽 16 說只能截肢、壞疽 9 說會自己退", Chronic("gangrene", 16f)?.Contains("截肢") == true && Chronic("gangrene", 9f)?.Contains("退") == true,
                $"{Chronic("gangrene", 16f)}｜{Chronic("gangrene", 9f)}");
        }
    }
}
