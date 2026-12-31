using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 2.20.0's medical core on live bots. In the self-test, within one frame: a bot that isn't a medic gets Neurotrauma's
    /// conditions at full vitality and the medic is asked what it would give (antibiotics for a small abdominal infection,
    /// none above 20 and no second dose while one works, mannitol only by the medic with medical 60 and blood pressure and
    /// oxygen in range, the failing organs named in the report). "ntcare infection|sepsis|organs|arrestsuit [off]": the
    /// condition on a crewmate at about 100 % vitality, the medic with what it needs; watched each second for the medic's
    /// arrival, the doses and the patient's duties. off: the vital signs switched off for the control run.
    /// </summary>
    internal static partial class DevTest
    {
        /// <summary>The self-test's live part (a round with Neurotrauma): rules asked of the medic on a crewmate, all within one frame.</summary>
        private static void NtLiveChecks()
        {
            var bots = ManagedBots().Where(c => !c.IsDead && c.CharacterHealth != null && !c.GodMode).ToList();
            var medic = bots.FirstOrDefault(c => c.IsMedic);
            var patient = bots.FirstOrDefault(c => c != medic && !WorldState.IsCaregiver(c));
            if (medic == null || patient == null) { Log("略過 2.20.0 的即時醫療檢查（要一個醫師和一個不是醫師的 bot）", Color.Orange); return; }
            var t = new Dictionary<Affliction, float>();
            float hadMedic = medic.Info?.Job?.GetSkillLevel(MedicalSkillId) ?? 0f;
            float hadPatient = patient.Info?.Job?.GetSkillLevel(MedicalSkillId) ?? 0f;
            void Fresh() { Triage.Forget(patient); MedicalKnowledge.Forget(patient); }
            try
            {
                foreach (var organ in new[] { "heartdamage", "lungdamage", "liverdamage", "kidneydamage" }) { Afflict(patient, organ, 100f, t); }
                Fresh();
                var v = Triage.VitalsOf(patient);
                float vitality = AIObjectiveRescueAll.GetVitalityFactor(patient);
                Check($"即時：心肺肝腎 100 → 危急、停工（生命 {vitality:0}%）", v.Critical && v.OffDuty, v.Text);
                string left = MedicalKnowledge.Leftovers(patient, medic) ?? "";
                Check("即時：「還剩」說器官只能移植，不說「不知道怎麼治」", left.Contains("移植") && !left.Contains("不知道怎麼治"), left);
                Restore(t, patient);

                if (Afflict(patient, "infectedcavity", 10f, t) != null)
                {
                    Fresh();
                    var offered = Ask(patient, medic, null);
                    Check("即時：腹腔感染 10 → 嚴重，醫官給抗生素（原版要到 10 才看，以前沒人知道能治）",
                        Triage.Serious(patient) && Offers(offered, "antibiotics") && MedicalKnowledge.NeedsCare(patient), Offered(offered));
                    Afflict(patient, "infectedcavity", 25f, t);
                    Fresh();
                    offered = Ask(patient, medic, null);
                    string late = MedicalKnowledge.Leftovers(patient, medic) ?? "";
                    Check("即時：腹腔感染 25 → 抗生素沒用、不給，「還剩」說超過 20", !Offers(offered, "antibiotics") && late.Contains("超過 20"), $"{Offered(offered)}｜{late}");
                    Restore(t, patient);
                }
                if (Afflict(patient, "sepsis", 30f, t) != null)
                {
                    Fresh();
                    bool first = Offers(Ask(patient, medic, null), "antibiotics");
                    Afflict(patient, "afantibiotics", 20f, t);
                    Fresh();
                    var again = Ask(patient, medic, null);
                    Check("即時：敗血症 30 → 給抗生素；藥效還在（afantibiotics 20）→ 不打第二劑", first && !Offers(again, "antibiotics"), Offered(again));
                    Restore(t, patient);
                }
                if (Afflict(patient, "neurotrauma", 40f, t) != null && Afflict(patient, "bloodpressure", 100f, t) != null)
                {
                    Afflict(patient, "hypoxemia", 0f, t);
                    if (medic.Info?.Job != null) { medic.Info.SetSkillLevel(MedicalSkillId, 70f); }
                    if (patient.Info?.Job != null) { patient.Info.SetSkillLevel(MedicalSkillId, 70f); }
                    Fresh();
                    bool byMedic = Offers(Ask(patient, medic, null), "mannitol");
                    bool bySelf = Offers(Ask(patient, patient, null), "mannitol");
                    if (medic.Info?.Job != null) { medic.Info.SetSkillLevel(MedicalSkillId, 50f); }
                    Fresh();
                    bool weak = Offers(Ask(patient, medic, null), "mannitol");
                    if (medic.Info?.Job != null) { medic.Info.SetSkillLevel(MedicalSkillId, 70f); }
                    Afflict(patient, "hypoxemia", 40f, t);
                    Fresh();
                    bool hypoxic = Offers(Ask(patient, medic, null), "mannitol");
                    Afflict(patient, "hypoxemia", 0f, t);
                    Afflict(patient, "bloodpressure", 60f, t);
                    Fresh();
                    bool lowPressure = Offers(Ask(patient, medic, null), "mannitol");
                    Check("即時：甘露醇只有醫療 60 的醫官給；不是醫官、醫療 50、缺氧血症 40、血壓 60 都不給",
                        byMedic && !bySelf && !weak && !hypoxic && !lowPressure, $"醫官 {byMedic}｜自己 {bySelf}｜醫療 50 {weak}｜缺氧 {hypoxic}｜低血壓 {lowPressure}");
                    Restore(t, patient);
                }
                Check("即時：醫官的急救優先度（有嚴重傷患）高於砲塔崗位、低於玩家命令",
                    FirstAidRules.SeriousCarePriority > Gunnery.Settings.CombatPriority && FirstAidRules.SeriousCarePriority < AIObjectiveManager.LowestOrderPriority,
                    $"{FirstAidRules.SeriousCarePriority:0.00} vs 砲塔 {Gunnery.Settings.CombatPriority:0.00}");
            }
            finally
            {
                Restore(t, patient);
                if (medic.Info?.Job != null) { medic.Info.SetSkillLevel(MedicalSkillId, hadMedic); }
                if (patient.Info?.Job != null) { patient.Info.SetSkillLevel(MedicalSkillId, hadPatient); }
                Fresh();
            }
        }

        private sealed class NtRun
        {
            public string Kind;
            public bool Off;
            public Character Patient, Medic;
            public double Start;
            public int Reached = -1, FirstDose = -1, Doses, Overlaps, DutySeconds, SentBack, Wounded = -1, FleeSeen;
            public float StartStrength, LastMarker;
            public double DiagnosisBefore;
            public bool MarkerRose;
            public readonly HashSet<DoseLog.Entry> Seen = new HashSet<DoseLog.Entry>();
            public readonly HashSet<string> Notes = new HashSet<string>();
            public readonly Dictionary<Affliction, float> Injuries = new Dictionary<Affliction, float>();
            public NtAirway Airway;
        }

        private static readonly Dictionary<string, (string Id, float Strength, string Marker, string[] Items, int Seconds)> NtCases = new Dictionary<string, (string, float, string, string[], int)>
        {
            ["infection"] = ("infectedcavity", 10f, "afantibiotics", new[] { "antibiotics", "antibiotics" }, 120),
            ["sepsis"] = ("sepsis", 20f, "afantibiotics", new[] { "antibiotics", "antibiotics", "antibiotics" }, 150),
            ["organs"] = ("liverdamage", 100f, "afthiamine", new[] { "thiamine" }, 90),
            ["arrestsuit"] = ("respiratoryarrest", 100f, "", new string[0], 60),
        };

        /// <summary>"ntcare infection|sepsis|organs|arrestsuit [off]".</summary>
        private static void NtCareScenario(string[] parts)
        {
            string kind = NtCases.Keys.FirstOrDefault(parts.Contains) ?? "infection";
            bool off = parts.Contains("off");
            string label = $"ntcare {kind}{(off ? " off" : "")}";
            if (!NtBridge.Present) { Log($"情境 {label} 結果：略過（要有 Neurotrauma）｜通過 0、失敗 0", Color.Orange); return; }
            var bots = ManagedBots().Where(c => !c.IsDead && !c.GodMode && !c.IsIncapacitated && !Triage.Serious(c)).ToList();
            var medic = bots.FirstOrDefault(c => c.IsMedic);
            var patient = bots.Where(c => c != medic && !WorldState.IsCaregiver(c)).OrderByDescending(c => medic == null ? 0f : Vector2.Distance(c.WorldPosition, medic.WorldPosition)).FirstOrDefault();
            if (medic == null || patient == null) { Log($"情境 {label} 結果：略過（要一個醫師和一個不是醫師的 bot）｜通過 0、失敗 0", Color.Orange); return; }
            if (parts.Contains("collapse"))
            {
                if (parts.Contains("crew")) { NtStaffedCollapse(medic, bots); }
                else { NtCollapse(medic, patient); }
                return;
            }
            if (kind == "arrestsuit" && parts.Contains("bagtest")) { NtBagTest(medic, patient); return; }
            var c = NtCases[kind];
            var run = new NtRun { Kind = kind, Off = off, Patient = patient, Medic = medic };
            // NT's UpdateHuman returns early without luabotomy. Clearing every affliction disabled its simulation.
            if (kind == "arrestsuit") { run.Airway = new NtAirway(); }
            foreach (var id in c.Items) { if (Prefab(id, out var p)) { Entity.Spawner.AddItemToSpawnQueue(p, medic.Inventory); } }
            if (kind == "arrestsuit" && Prefab("divingsuit", out var suit))
            {
                Entity.Spawner.AddItemToSpawnQueue(suit, patient.Inventory, onSpawned: s => patient.Inventory.TryPutItem(s, patient, s.AllowedSlots.Where(slot => slot != InvSlotType.Any).ToList()));
            }
            bool vitals = Triage.Settings.Vitals;
            if (off) { Triage.Settings.Vitals = false; }
            Log($"情境 {label}：病人 {patient.Name}（{Doing(patient)}），醫官 {medic.Name}（醫療 {medic.GetSkillLevel(MedicalSkillId):0}）；醫官身上放 {string.Join("、", c.Items)}；{c.Seconds} 秒");
            After(1, label, () =>
            {
                run.Start = GameClock.Now;
                run.DiagnosisBefore = Speech.DiagnosisStamp(medic, patient);
                if (c.Marker.Length > 0) { run.LastMarker = MedicalKnowledge.Strongest(patient, c.Marker.ToIdentifier()); }
                if (kind == "organs")
                {
                    Afflict(patient, "heartdamage", 92f, run.Injuries);
                    Afflict(patient, "lungdamage", 92f, run.Injuries);
                    Afflict(patient, "kidneydamage", 100f, run.Injuries);
                }
                if (kind == "arrestsuit") { Afflict(patient, "hypoxemia", 75f, run.Injuries); }
                Afflict(patient, c.Id, c.Strength, run.Injuries);
                run.StartStrength = c.Strength;
                Triage.Forget(patient);
                run.Airway?.Sample(patient, run.Start);
                Log($"情境 {label} +0s：{patient.Name} 生命 {AIObjectiveRescueAll.GetVitalityFactor(patient):0}%｜{Triage.SignsText(patient) ?? "（生命徵象關閉）"}");
            });
            for (int s = 2; s <= c.Seconds + 1; s++)
            {
                int sec = s - 1;
                After(s, label, () => NtSample(run, c.Id, c.Marker, sec, sec == c.Seconds));
            }
            After(c.Seconds + 2, label, () =>
            {
                try { NtVerdict(run, label, c.Id, c.Seconds); }
                finally
                {
                    Triage.Settings.Vitals = vitals;
                    if (!patient.Removed && !patient.IsDead) { Restore(run.Injuries, patient); }
                }
            });
        }

        private static void NtSample(NtRun run, string id, string marker, int sec, bool last)
        {
            var p = run.Patient;
            var m = run.Medic;
            if (p.Removed || p.IsDead) { run.Notes.Add($"病人 +{sec}s 死亡"); return; }
            run.Airway?.Sample(p, run.Start);
            if (run.Reached < 0 && m.AIController is HumanAIController ai && MedicDuty.RescueTarget(ai) == p) { run.Reached = sec; }
            float mark = marker.Length > 0 ? MedicalKnowledge.Strongest(p, marker.ToIdentifier()) : 0f;
            // An assistant can administer the dose while the named medic examines the patient.
            // The doctor's own diagnosis for this patient is separate from another responder's drug use.
            if (marker.Length > 0)
            {
                if (run.Reached < 0 && MedBrief.ExaminedSince(p, run.Start) && Speech.DiagnosisStamp(m, p) > run.DiagnosisBefore)
                {
                    run.Reached = sec;
                    run.Notes.Add($"+{sec}s {m.Name} 到場確診");
                }
                string item = marker == "afthiamine" ? "thiamine" : "antibiotics";
                foreach (var dose in DoseLog.Attempts(p, run.Start, item))
                {
                    if (!run.Seen.Add(dose)) { continue; }
                    run.Doses++;
                    if (run.FirstDose < 0) { run.FirstDose = sec; }
                    run.Notes.Add($"+{sec}s {dose.Bot.Name} 使用 {item}");
                    if (run.LastMarker > 1f || run.Seen.Any(e => e != dose && Math.Abs(e.At - dose.At) < 1.0))
                    {
                        run.Overlaps++;
                        run.Notes.Add($"+{sec}s 藥效 {run.LastMarker:0} 時又給一劑");
                    }
                }
                // Never count a call alone as proof of effect. NT can apply the medicine over several seconds.
                if (run.Doses > 0 && mark > run.LastMarker) { run.MarkerRose = true; }
            }
            run.LastMarker = mark;
            bool wounded = Casualty.IsWounded(p);
            if (wounded && run.Wounded < 0) { run.Wounded = sec; }
            if (run.Wounded >= 0 && !wounded && Triage.OffDuty(p)) { run.SentBack++; }
            var current = (p.AIController as HumanAIController)?.ObjectiveManager.CurrentObjective;
            bool duty = current is AIObjectiveOperateItem or AIObjectiveFixLeaks or AIObjectiveRepairItems or AIObjectiveLoadItems || (current != null && Gunnery.IsPost(current));
            if (duty && Triage.OffDuty(p)) { run.DutySeconds++; }
            if ((p.AIController as HumanAIController)?.ObjectiveManager.HasActiveObjective<AIObjectiveFindSafety>() == true) { run.FleeSeen++; }
            if (sec % 10 == 0 || last)
            {
                Log($"情境 ntcare {run.Kind} +{sec}s：{p.Name} 生命 {AIObjectiveRescueAll.GetVitalityFactor(p):0}%｜{id} {MedicalKnowledge.Strongest(p, id.ToIdentifier()):0}" +
                    $"{(marker.Length > 0 ? $"｜{marker} {mark:0}" : "")}{run.Airway?.Status}｜{Triage.SignsText(p) ?? "徵象：無"}｜傷兵 {(wounded ? "是" : "否")}｜{p.Name} 做 {Doing(p)}｜{m.Name} 做 {Doing(m)}");
            }
        }

        private static void NtVerdict(NtRun run, string label, string id, int seconds)
        {
            pass = fail = 0;
            var p = run.Patient;
            bool alive = !p.Removed && !p.IsDead;
            if (alive) { run.Airway?.Sample(p, run.Start); }
            float end = alive ? MedicalKnowledge.Strongest(p, id.ToIdentifier()) : -1f;
            int reachLimit = run.Kind == "arrestsuit" ? 30 : 60;
            Check($"{label}：醫官 {reachLimit} 秒內來處理", run.Reached >= 0 && run.Reached <= reachLimit, run.Reached < 0 ? "沒來" : $"+{run.Reached}s");
            Check($"{label}：病人退下來（傷兵），不在嚴重時被說「穩定了 → 回去工作」", run.Wounded >= 0 && run.SentBack == 0, $"傷兵 {(run.Wounded < 0 ? "沒有" : $"+{run.Wounded}s")}、被送回去 {run.SentBack} 秒");
            Check($"{label}：嚴重時沒在做砲塔、駕駛、補洞、維修（超過 3 秒算失敗）", run.DutySeconds <= 3, $"{run.DutySeconds} 秒");
            if (run.Kind is "infection" or "sepsis")
            {
                Check($"{label}：給了抗生素、一次一劑（藥效還在時沒再給）", run.Doses >= 1 && run.MarkerRose && run.Overlaps == 0, $"使用 {run.Doses} 次，藥效上升 {run.MarkerRose}，重疊 {run.Overlaps} 次");
                Check($"{label}：{id} 在退（{run.StartStrength:0} → {end:0}）", alive && end < run.StartStrength, $"{end:0}");
            }
            if (run.Kind == "organs")
            {
                string left = alive ? MedicalKnowledge.Leftovers(p, run.Medic) ?? "" : "";
                Check($"{label}：「還剩」說肝、腎只能移植", left.Contains("移植"), left);
            }
            if (run.Kind == "arrestsuit") { Log($"{label}：病人原版找安全處 {run.FleeSeen} 秒（只看記錄）"); }
            Check($"{label}：病人活著", alive);
            string care = run.Airway?.Report(label) ?? $"用藥 {run.Doses} 次（藥效上升 {run.MarkerRose}，重疊 {run.Overlaps}）";
            string summary = $"醫官 {(run.Reached < 0 ? "沒來" : $"+{run.Reached}s")}、{care}、傷兵 {(run.Wounded < 0 ? "沒有" : $"+{run.Wounded}s")}、" +
                $"嚴重時做工作 {run.DutySeconds} 秒、{id} {run.StartStrength:0}→{end:0}{(run.Notes.Count > 0 ? "｜" + string.Join("；", run.Notes.Take(4)) : "")}";
            Log($"情境 {label} 結果：{summary}｜{NeurotraumaCare.Summary()}｜通過 {pass}、失敗 {fail}", fail == 0 ? Color.LightGreen : Color.Red);
        }
    }
}
