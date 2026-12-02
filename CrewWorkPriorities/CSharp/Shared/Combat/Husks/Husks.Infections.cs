using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>Who is infected, how far, and what is told about it.</summary>
    internal static partial class Husks
    {
        private static List<AfflictionPrefabHusk> HuskAfflictions() =>
            huskAfflictions ??= AfflictionPrefab.Prefabs.OfType<AfflictionPrefabHusk>().ToList();

        internal static float Strength(Character c, out AfflictionPrefabHusk prefab)
        {
            prefab = null;
            float max = 0f;
            foreach (var p in HuskAfflictions())
            {
                // Symbiosis is a buff, not the parasite eating someone.
                if (p.IsBuff) { continue; }
                float s = c.CharacterHealth.GetAfflictionStrengthByIdentifier(p.Identifier, true);
                if (s > max) { max = s; prefab = p; }
            }
            return max;
        }

        private static void TrackInfections(double now)
        {
            needsCure.Clear();
            if (HuskAfflictions().Count == 0) { return; }
            foreach (var c in Character.CharacterList)
            {
                if (c.Removed || !c.IsHuman || !c.IsOnPlayerTeam) { continue; }
                infected.TryGetValue(c, out var s);
                if (c.IsDead)
                {
                    if (s != null)
                    {
                        infected.Remove(c);
                        OnDeath(c, s);
                    }
                    continue;
                }
                float strength = Strength(c, out var prefab);
                float treat = Math.Max(1f, prefab?.TreatmentThreshold ?? 5f);
                if (s == null)
                {
                    if (strength < treat) { continue; }
                    s = new InfectionState { RateStrength = strength, RateTime = now };
                    infected[c] = s;
                }
                if (prefab != null)
                {
                    s.Active = prefab.ActiveThreshold;
                    s.Transform = prefab.TransformThresholdOnDeath;
                }
                if (now - s.RateTime >= RateWindow)
                {
                    s.Rate = (strength - s.RateStrength) / (float)(now - s.RateTime);
                    s.RateStrength = strength;
                    s.RateTime = now;
                }
                s.Strength = strength;
                if (strength < 1f)
                {
                    infected.Remove(c);
                    if (s.Band >= 0)
                    {
                        if (Settings.Announce) { Say(Reporter(c), Talk.Report, $"{c.Name} 的寄生蟲已經清除了。", $"cwpinfectclear{c.ID}", 30f); }
                        DebugConsole.NewMessage($"[CWP] 寄生蟲：{c.Name} 已清除", Color.LightGreen);
                    }
                    continue;
                }
                lastThreat = now;
                if (strength < treat) { continue; }
                needsCure.Add(c);
                int band = strength >= s.Active ? 3 : strength >= 50f ? 2 : strength >= 25f ? 1 : 0;
                if (band <= s.Band) { continue; }
                s.Band = band;
                Report(c, s);
            }
        }

        private static void Report(Character patient, InfectionState s)
        {
            var reporter = Reporter(patient);
            string who = reporter == patient ? "我" : patient.Name;
            string eta = "";
            if (s.Rate > 0.02f && s.Strength < s.Active) { eta = $"，約 {Duration((s.Active - s.Strength) / s.Rate)} 後進入末期"; }
            string text = s.Band switch
            {
                0 when reporter == patient => $"我被畫皮抓傷，感染了寄生蟲（{s.Strength:0}%）{eta}！",
                0 => $"{patient.Name} 感染了畫皮寄生蟲（{s.Strength:0}%）{eta}！",
                3 => $"{who}的寄生蟲已到末期（{s.Strength:0}%）！這時死掉會屍變成畫皮，{CureName} 要馬上打！",
                _ => $"{who}的寄生蟲升到 {s.Strength:0}%{eta}！"
            };
            if (Patients.IsPlayerPatient(patient))
            {
                text += WorldState.IsCaregiver(reporter) ? " 先退出戰鬥、別再近戰，到我這裡治療。" : " 先退出戰鬥、別再近戰，快找醫生。";
            }
            string cure = CureLine(patient, reporter, s);
            DebugConsole.NewMessage($"[CWP] 寄生蟲：{patient.Name} {s.Strength:0}%（每秒 +{Math.Max(0f, s.Rate):0.0}）→ {cure}", Color.Orange);
            if (!Settings.Announce || reporter == null) { return; }
            Say(reporter, Talk.Alert, text, $"cwpinfect{patient.ID}", 10f);
            Say(reporter, Talk.Alert, cure, $"cwpinfectcure{patient.ID}", 10f, 2f);
        }

        private static string CureLine(Character patient, Character reporter, InfectionState s)
        {
            if (Patients.IsPlayerPatient(patient) && patient.Inventory?.FindAllItems(i => IsCure(i.Prefab) && i.Condition > 0f, recursive: true).Count > 0)
            {
                return $"你身上就有 {CureName}，馬上自己打一針！";
            }
            if (cureAboard > 0)
            {
                return $"船上有 {cureAboard} 支 {CureName}，" + (reporter != patient && WorldState.IsCaregiver(reporter) ? "我拿去幫你打。" : "快找醫生打一針。");
            }
            string line = $"船上沒有 {CureName}！" + PlanText(MakePlan(Crafter() ?? reporter));
            if (antibiotics > 0 && s.Strength < s.Active)
            {
                line += HuskMeds.Settings.Enabled ? " 先用抗生素壓住（75% 前有效，每分鐘一劑，會有人幫忙打）。" : " 先打抗生素拖時間（75% 前有效）。";
            }
            return line;
        }

        private static void OnDeath(Character c, InfectionState s)
        {
            if (s.Strength < 50f && s.Strength < s.Transform) { return; }
            string text = s.Strength >= s.Transform
                ? $"{c.Name} 死了，寄生蟲 {s.Strength:0}%，遺體會屍變成畫皮！大家離遠一點，用槍處理，別去搜屍。"
                : $"{c.Name} 死了，體內有畫皮寄生蟲（{s.Strength:0}%），遺體可能屍變，先別靠近。";
            DebugConsole.NewMessage($"[CWP] 寄生蟲：{text}", Color.OrangeRed);
            if (Settings.Announce) { Say(Reporter(null), Talk.Alert, text, $"cwpinfectdead{c.ID}", 60f); }
        }
    }
}
