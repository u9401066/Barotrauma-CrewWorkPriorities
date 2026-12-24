using Barotrauma;
using Microsoft.Xna.Framework;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// "watch [off]": watchful waiting on a live bot (Watch, 2.20.5; needs Neurotrauma). A bot that isn't a medic gets
    /// lacerations 12 on both arms (under the limit of 25 and its fresh share; without the watch CWP's "needs care" makes
    /// them a rescue target for the medic and vanilla's 90 for the bot itself; vitality under 50 or urgent: the run is
    /// marked not valid, nothing would be watched). For 40 s
    /// nobody may take it as a rescue target (itself included) and both cuts have to be watched; then the left arm is
    /// raised to 30 (over the limit) and someone has to take it as a rescue target within 15 s (the gate's pause and cache
    /// must not hold it back). off: watching off, the control (its first check is expected to fail). The cuts are put
    /// back at the end. The last line is "情境 watch … 結果：…｜通過 N、失敗 M".
    /// </summary>
    internal static partial class DevTest
    {
        private static void WatchScenario(string[] parts)
        {
            bool off = parts.Contains("off");
            string label = off ? "watch off" : "watch";
            Watch.Settings.Enabled = !off;
            var bots = ManagedBots().Where(c => !c.IsDead && !c.IsIncapacitated).ToList();
            var patient = bots.FirstOrDefault(c => !c.IsMedic && !Triage.Critical(c));
            if (!NtBridge.Present || patient == null || !bots.Any(c => c != patient && WorldState.IsCaregiver(c)))
            {
                Log($"情境 {label} 結果：略過（要 Neurotrauma、一個醫官和另一個沒受重傷的 bot）｜通過 0、失敗 0", Color.Orange);
                return;
            }
            var touched = new Dictionary<Affliction, float>();
            var left = Afflict(patient, "lacerations", 12f, touched, LimbType.LeftArm);
            var right = Afflict(patient, "lacerations", 12f, touched, LimbType.RightArm);
            if (left == null || right == null)
            {
                Restore(touched, patient);
                Log($"情境 {label} 結果：略過（加不上撕裂傷）｜通過 0、失敗 0", Color.Orange);
                return;
            }
            patient.CharacterHealth.CalculateVitality();
            Triage.Forget(patient);
            MedicalKnowledge.Forget(patient);
            float vitality = AIObjectiveRescueAll.GetVitalityFactor(patient);
            bool invalid = vitality < Patients.CriticalVitality || Triage.Urgent(patient);
            Log($"情境 {label}：{patient.Name} 兩手撕裂傷 12，生命 {vitality:0}%{(invalid ? "（低於 50 或很急：不會觀察，結果不準）" : "")}；40 秒後左手加到 30");
            bool Taken() => Character.CharacterList.Any(c => c.AIController is HumanAIController ai && Config.IsManagedBot(c) && MedicDuty.RescueTarget(ai) == patient);
            float early = 0f;
            bool watchedBoth = false;
            double takenAt = -1;
            for (int i = 1; i <= 110; i++)
            {
                double at = i / 2.0;
                After(at, label, () =>
                {
                    if (patient.Removed || patient.IsDead) { return; }
                    bool taken = Taken();
                    if (at <= 40.0 && taken) { early += 0.5f; }
                    if (at == 5.0) { watchedBoth = Watch.Watched(patient, left, null) && Watch.Watched(patient, right, null); }
                    if (at == 40.0)
                    {
                        left.Strength = 30f;
                        Log($"情境 {label} +40s：左手撕裂傷加到 30｜{Watch.Summary()}");
                    }
                    if (at > 40.0 && takenAt < 0 && taken) { takenAt = at - 40.0; }
                    if (at % 10 == 0) { Log($"情境 {label} +{at:0}s：{patient.Name} 撕裂傷 左 {left.Strength:0.0} 右 {right.Strength:0.0}｜被當急救目標 {(taken ? "是" : "否")}｜{MedicalKnowledge.Brief(patient, patient) ?? "沒有可說的"}"); }
                    if (at < 55.0) { return; }
                    pass = fail = 0;
                    if (!invalid)
                    {
                        Check($"{label}：40 秒內沒有人去治療兩手的小傷（包括自己）{(off ? "（off：預期失敗）" : "")}", early <= 1f, $"{early:0.0} 秒");
                        if (!off) { Check($"{label}：5 秒時兩處都在觀察", watchedBoth); }
                        Check($"{label}：左手到 30 之後 15 秒內有人去治療", takenAt >= 0 && takenAt <= 15.0, takenAt < 0 ? "沒有" : $"+{takenAt:0.0}s");
                    }
                    Watch.Settings.Enabled = true;
                    Restore(touched, patient);
                    Log($"情境 {label} 結果：{(invalid ? "結果不準｜" : "")}{Watch.Summary()}｜{RescueGate.Summary()}｜通過 {pass}、失敗 {fail}", fail == 0 ? Color.LightGreen : Color.Red);
                });
            }
        }
    }
}
