using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>A mission passenger (FriendlyNPC, escorted) with afflictions: looked over first, one caretaker, the crew's last supplies kept.</summary>
    internal static partial class DevTest
    {
        /// <summary>
        /// "passenger [病症:強度[:部位] …] [urgent=秒]": a passenger next to the medic with the given afflictions (by default
        /// a mission patient's: organ damage, blood loss, an infected wound). At "urgent" seconds (default 60) their
        /// vitality is driven down. Every 5 s for 2 minutes: who treats them, their state, and what was kept.
        /// </summary>
        private static void PassengerScenario(string[] parts)
        {
            var medic = ManagedBots().FirstOrDefault(c => c.IsMedic && c.CurrentHull != null);
            if (medic == null) { Log("情境 passenger：要有一位在船內的醫師 bot", Color.Orange); return; }
            var specs = parts.Skip(2).Where(p => !p.StartsWith("urgent=")).ToList();
            if (specs.Count == 0) { specs = new List<string> { "kidneydamage:50", "liverdamage:45", "bloodloss:35", "infectedwound:30:LeftArm" }; }
            double urgentAt = parts.Skip(2).FirstOrDefault(p => p.StartsWith("urgent=")) is string u && double.TryParse(u.Substring(7), out double at) ? at : 60.0;
            var info = new CharacterInfo(CharacterPrefab.HumanSpeciesName, name: "測試乘客");
            var p = Character.Create(info, medic.WorldPosition + new Vector2(60f, 0f), ToolBox.RandomSeed(8), hasAi: true);
            p.TeamID = CharacterTeamType.FriendlyNPC;
            p.IsEscorted = true;
            foreach (var spec in specs)
            {
                var bits = spec.Split(':');
                if (bits.Length < 2 || !AfflictionPrefab.Prefabs.TryGet(bits[0].ToIdentifier(), out var prefab) || !float.TryParse(bits[1], out float strength))
                {
                    Log($"看不懂或沒有這個病症：{spec}", Color.Orange);
                    continue;
                }
                var limb = bits.Length > 2 && Enum.TryParse(bits[2], ignoreCase: true, out LimbType parsed) ? parsed : LimbType.Torso;
                Hurt(p, prefab.Identifier.Value, strength, limb);
            }
            Log($"情境 passenger：乘客 {p.Name} 在 {Storage.HullName(medic.CurrentHull)}（{string.Join("、", specs)}），{urgentAt:0} 秒後變危急；醫師 {medic.Name}；乘客判定 {Passengers.IsPassenger(p)}");
            After(urgentAt, "passenger urgent", () =>
            {
                if (p.Removed || p.IsDead) { return; }
                // Down to about 25%: internal damage on the torso (vanilla, every mod has it).
                Hurt(p, "internaldamage", 70f);
                Log($"情境 passenger +{urgentAt:0}s：讓乘客變危急（internaldamage 70）→ 生命 {AIObjectiveRescueAll.GetVitalityFactor(p):0}%、危急 {Passengers.Urgent(p)}");
            });
            for (int t = 5; t <= 120; t += 5)
            {
                int sec = t;
                After(t, "passenger watch", () =>
                {
                    if (p.Removed) { return; }
                    var carers = Character.CharacterList.Where(c => c.AIController is HumanAIController ai && MedicDuty.RescueTarget(ai) == p).Select(c => $"{c.Name}{(c.IsMedic ? "(醫)" : "")}").ToList();
                    var afflictions = p.CharacterHealth.GetAllAfflictions().Where(a => a.Strength >= 1f && !a.Prefab.IsBuff)
                        .GroupBy(a => a.Identifier.Value).Select(g => $"{g.Key} {g.Max(a => a.Strength):0}");
                    Log($"情境 passenger +{sec}s：生命 {AIObjectiveRescueAll.GetVitalityFactor(p):0}%{(Passengers.Urgent(p) ? " 危急" : "")}｜治療中 {carers.Count} 人：{string.Join("、", carers)}" +
                        $"｜{string.Join("、", afflictions)}｜{medic.Name} 做 {Doing(medic)}");
                });
            }
            After(125, "passenger end", () =>
            {
                Log($"情境 passenger 結束：{Passengers.Summary()}");
                if (!p.Removed) { Entity.Spawner.AddEntityToRemoveQueue(p); }
            });
        }
    }
}
