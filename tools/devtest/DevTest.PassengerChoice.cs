using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>A disposable round with an uninjured medic, no escort mission and at most one anti-rad dose.</summary>
    internal static partial class DevTest
    {
        private static void PassengerChoice(int waiting = 0)
        {
            var medic = ManagedBots().Where(c => c.IsMedic && !c.IsIncapacitated && WorldState.IsCrewSub(c.Submarine))
                .OrderByDescending(HealthScanner.Usable).FirstOrDefault();
            var spawner = Entity.Spawner;
            if (medic == null || spawner == null || !Passengers.Settings.Report || !Passengers.Settings.Enabled ||
                Passengers.Settings.Reserve < 1 || !Prefab("antirad", out var drug) || MedicalKnowledge.CountAboardDirect(drug.Identifier) > 1)
            {
                Log("PASSENGER-CHOICE DONE pass=0 fail=1，需船內醫官、乘客評估與保留藥品、船上最多一份 antirad");
                return;
            }
            // With NT the radiation icon is hidden. Let the real medic equip a charged scanner before creating the fixture.
            var radiation = MedicalKnowledge.Of("radiationsickness".ToIdentifier());
            if (!MedicalKnowledge.Shows(radiation, false) && MedicalKnowledge.Shows(radiation, true) && !HealthScanner.Usable(medic))
            {
                if (waiting >= 90)
                {
                    Log("PASSENGER-CHOICE DONE pass=0 fail=1，90 秒內醫官仍無可用的健康掃描器，無法辨認輻射病", Color.Red);
                    return;
                }
                if (waiting == 0) { Log("乘客用藥：輻射病須掃描，等醫官取得有電的健康掃描器（最多 90 秒）"); }
                After(1, "passenger scanner", () => PassengerChoice(waiting + 1));
                return;
            }
            Item spawned = null;
            Character passenger = null;
            bool closed = false;
            if (MedicalKnowledge.CountAboardDirect(drug.Identifier) == 0)
            {
                spawner.AddItemToSpawnQueue(drug, medic.Position, medic.Submarine, onSpawned: i =>
                {
                    if (closed) { spawner.AddEntityToRemoveQueue(i); }
                    else { spawned = i; }
                });
            }
            int waits = 0;
            void Probe()
            {
                if (MedicalKnowledge.CountAboard(drug.Identifier) == 0 && ++waits < 10)
                {
                    After(1, "passenger stock", Probe);
                    return;
                }
                int before = pass, failed = fail;
                closed = true;
                try
                {
                    var info = new CharacterInfo(CharacterPrefab.HumanSpeciesName, name: "測試用藥乘客");
                    passenger = Character.Create(info, medic.WorldPosition + new Vector2(30f, 0f), ToolBox.RandomSeed(8), hasAi: true);
                    passenger.TeamID = CharacterTeamType.FriendlyNPC;
                    passenger.IsEscorted = true;
                    var problem = Afflict(passenger, "radiationsickness", 40f, new Dictionary<Affliction, float>());
                    passenger.CharacterHealth.CalculateVitality();
                    void Collapse()
                    {
                        var paralysis = AfflictionPrefab.Prefabs.First(x => x.AfflictionType == AfflictionPrefab.ParalysisType && !x.LimbSpecific);
                        Afflict(passenger, paralysis.Identifier.Value, paralysis.MaxStrength, new Dictionary<Affliction, float>());
                        passenger.CharacterHealth.CalculateVitality();
                        Triage.Forget(passenger);
                    }
                    Passengers.ProbeDose(passenger, medic, drug.Identifier, problem, Collapse, (name, ok) => Check(name, ok));
                }
                catch (Exception e) { Check("乘客保留藥單次許可", false, e.ToString()); }
                finally
                {
                    if (passenger != null && !passenger.Removed) { spawner.AddEntityToRemoveQueue(passenger); }
                    if (spawned != null && !spawned.Removed) { spawner.AddEntityToRemoveQueue(spawned); }
                    Log($"PASSENGER-CHOICE DONE pass={pass - before} fail={fail - failed}");
                }
            }
            After(1, "passenger choice", Probe);
        }
    }

    /// <summary>The live clinical assessment and patched lookup share a frame. Never ask a real player or give a real dose.</summary>
    internal static partial class Passengers
    {
        internal static void ProbeDose(Character patient, Character medic, Identifier id, Affliction problem, Action collapse, Action<string, bool> check)
        {
            var chart = charts[patient] = new Chart { At = GameClock.Now };
            var health = patient.CharacterHealth;
            var scores = new Dictionary<Identifier, float>();
            bool Offered()
            {
                scores.Clear();
                MedicalKnowledge.Lookup(health, scores, medic, null);
                return scores.TryGetValue(id, out float score) && score > 0f;
            }
            try
            {
                check("測試乘客不危急且任務未豁免", problem != null && CanAskDose(patient, medic));
                check("同幀先查一般選藥，最後一份仍保留", !Offered() && Keeps(patient, medic, id));
                List<MedicalKnowledge.Finding> found;
                examining = true;
                try
                {
                    if (problem != null && !MedicalKnowledge.Shows(MedicalKnowledge.Of(problem.Identifier), false))
                    {
                        check("沒有掃描器時不能憑空看見隱藏的輻射病",
                            !MedicalKnowledge.Assess(patient, medic, scanner: false).Any(f => f.Affliction == problem));
                    }
                    found = MedicalKnowledge.Assess(patient, medic);
                }
                finally { examining = false; }
                DoseChoice Ask() => chart.Dose = LastDose(chart, patient, medic, found);
                var dose = Ask();
                var finding = found.FirstOrDefault(f => f.Affliction == problem);
                check($"實際評估找出僅剩的一份可用消輻靈（掃描器可用={HealthScanner.Usable(medic)}，找到病症={finding != null}，藥品={finding?.Item}，份數={finding?.Aboard}，原因={finding?.Problem}）",
                    dose != null && dose.Problem == problem && dose.Medicine == id);
                if (dose == null) { return; }
                check("評估與等候答覆時均不授權", dose.Pending() && !Offered());
                var lost = dose;
                lost.Interrupted();
                check("失聯不當作略過，十五秒後可複診且舊回覆無效", chart.Dose == null && chart.AskAfter == 0 &&
                    Math.Abs(chart.At + RecheckAfter - GameClock.Now - 15) < 0.01 && !lost.Answer(1) && !Offered());
                chart.At = GameClock.Now;
                dose = Ask();
                lost.Interrupted();
                check("遲到的舊中斷不撤回新請示", dose != null && dose.Pending() && chart.Dose == dose && !Offered());
                check("拒絕時不給藥，同傷情複查不再問，重送同意也無效", !dose.Answer(2) && !dose.Answer(1) && !Offered() && Ask() == null);
                // Independent replies to the same clinical fixture.
                chart = charts[patient] = new Chart { At = GameClock.Now };
                var skipped = Ask();
                check("略過後至少兩分鐘才可再問", !skipped.Answer(3) && chart.AskAfter >= GameClock.Now + 120 && Ask() == null && !Offered());
                chart = charts[patient] = new Chart { At = GameClock.Now };
                var stale = Ask();
                problem.Strength = 1f;
                check("病症已低於給藥門檻，舊確認無效", !stale.Answer(1));
                problem.Strength = 40f;
                dose = Ask();
                check("肯定答覆後同幀重查可用，重複評分不消耗", dose.Answer(1) && Offered() && Offered() && !Keeps(patient, medic, id));
                dose.Interrupted();
                check("已核准後收到遲到的中斷不撤銷許可", dose.Granted && Offered());
                check("許可不外溢至其他人、藥品或份數", !AllowedDose(medic, medic, id, 1) && !AllowedDose(patient, patient, id, 1) &&
                    !AllowedDose(patient, medic, "morphine".ToIdentifier(), 1) && !AllowedDose(patient, medic, id, 2));
                TreatPatches.TypesPostfix(dose.Copy, medic, patient, default, false);
                check("被取消的給藥不消耗許可", Offered());
                TreatPatches.TypesPostfix(dose.Copy, medic, patient, default, true);
                check("實際給藥回呼後同幀恢復保留，舊票不能再用", !Offered() && Keeps(patient, medic, id) && !dose.Answer(1));
                var waiting = Ask();
                collapse();
                var emergency = new Dictionary<Identifier, float> { [id] = 10f };
                Ration(patient, medic, emergency);
                check("等候期間病人倒下即解除保留，不等玩家也不接受遲到的許可", Urgent(patient) && emergency.ContainsKey(id) &&
                    !Keeps(patient, medic, id) && !waiting.Pending() && !waiting.Answer(1) && Ask() == null);
            }
            finally
            {
                charts.Remove(patient);
                keptFor.Remove((patient, id));
            }
        }
    }
}
