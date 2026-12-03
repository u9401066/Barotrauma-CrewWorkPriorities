using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>Any afflictions on a bot, for medical mods such as Neurotrauma: who treats it, with what, and how they change.</summary>
    internal static partial class DevTest
    {
        /// <summary>
        /// "hurt dislocation:100:LeftArm pneumothorax:60 …": the afflictions on a bot that isn't a medic (limb only for
        /// those on a limb, torso by default). Every 5 seconds for two minutes: each affliction's strength, the states the
        /// medical rules look at (a bandage, a cast, a drug still working: one dose shows as one rise and fall), how many
        /// of each known treatment were used up since the start, what the patient and the medic are doing, and the
        /// Neurotrauma line (how often a treatment got the torso).
        /// </summary>
        private static void HurtScenario(string[] parts)
        {
            var bots = ManagedBots().Where(c => c.CurrentHull != null).ToList();
            var patient = bots.FirstOrDefault(c => !c.IsMedic);
            var medic = bots.FirstOrDefault(c => c.IsMedic);
            if (patient == null || parts.Length < 3) { Log("用法：cwp:scenario hurt 病症:強度[:部位] …（要一個不是醫師的 bot）", Color.Orange); return; }
            var given = new List<string>();
            foreach (var spec in parts.Skip(2))
            {
                var bits = spec.Split(':');
                if (bits.Length < 2 || !AfflictionPrefab.Prefabs.TryGet(bits[0].ToIdentifier(), out var prefab) || !float.TryParse(bits[1], out float strength))
                {
                    Log($"看不懂：{spec}（病症 ID:強度[:部位]）", Color.Orange);
                    return;
                }
                var limb = bits.Length > 2 && Enum.TryParse(bits[2], ignoreCase: true, out LimbType parsed) ? parsed : LimbType.Torso;
                Hurt(patient, prefab.Identifier.Value, strength, limb);
                given.Add(prefab.Identifier.Value);
            }
            Log($"情境 hurt：{patient.Name}（{patient.Info?.Job?.Prefab.Identifier}）{string.Join("、", parts.Skip(2))}；醫師 {medic?.Name ?? "沒有"}");
            var states = MedicalKnowledge.ConditionAfflictions();
            var items = given.SelectMany(id => MedicalKnowledge.RemediesFor(id.ToIdentifier()).Select(r => r.Item)).Distinct().ToList();
            var before = items.ToDictionary(i => i, MedicalKnowledge.CountAboard);
            for (int t = 5; t <= 120; t += 5)
            {
                int sec = t;
                After(t, "hurt watch", () =>
                {
                    var afflictions = patient.CharacterHealth.GetAllAfflictions()
                        .Where(a => a.Strength >= 1f && !a.Prefab.IsBuff)
                        .GroupBy(a => a.Identifier.Value)
                        .Select(g => $"{g.Key} {g.Max(a => a.Strength):0}{(given.Contains(g.Key) ? "*" : "")}");
                    var health = patient.CharacterHealth;
                    var shown = health.GetAllAfflictions().Where(a => a.Strength >= 1f && a.Prefab.IsBuff && states.Contains(a.Identifier))
                        .Select(a => $"{a.Identifier} {a.Strength:0}{(a.Prefab.LimbSpecific && health.GetAfflictionLimb(a) is Limb l ? $"@{MedicalKnowledge.MainLimb(l.type)}" : "")}");
                    var used = items.Select(i => (i, n: before[i] - MedicalKnowledge.CountAboard(i))).Where(x => x.n > 0).Select(x => $"{x.i}×{x.n}");
                    Log($"情境 hurt +{sec}s：{patient.Name} 生命 {AIObjectiveRescueAll.GetVitalityFactor(patient):0}%｜{string.Join("、", afflictions)}" +
                        $"｜狀態：{string.Join("、", shown)}｜用掉：{string.Join("、", used)}" +
                        $"｜{patient.Name} 做 {Doing(patient)}｜{medic?.Name ?? "（沒有醫師）"} 做 {Doing(medic)}｜{NeurotraumaCare.Summary()}");
                });
            }
        }

        private static string Doing(Character c)
        {
            if (c?.AIController is not HumanAIController ai) { return "—"; }
            var current = ai.ObjectiveManager.CurrentObjective;
            var target = MedicDuty.RescueTarget(ai);
            return $"{current?.Identifier.Value ?? "無"}{(target != null ? $"（治療 {target.Name}）" : "")} @{Storage.HullName(c.CurrentHull)}";
        }
    }
}
