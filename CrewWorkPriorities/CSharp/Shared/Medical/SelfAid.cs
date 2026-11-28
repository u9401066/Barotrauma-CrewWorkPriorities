using Barotrauma;
using Microsoft.Xna.Framework;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Emergency self-treatment. Vanilla bots only treat themselves through the rescue objective, which loses to combat
    /// and fleeing and is abandoned outright while an enemy shares the room, so a bot can bleed out with a bandage in its
    /// pocket. A critical bot uses the best medicine it carries right away, like a player would, picked the same way
    /// vanilla picks treatments (predicted effects included, so no overdosing). It never goes looking for items.
    /// A bot running out of air (no air to breathe and oxygen at or below 50%) uses oxygen medicine such as liquid
    /// oxygenite to buy time, at most every <see cref="HypoxiaInterval"/> seconds.
    /// </summary>
    internal static class SelfAid
    {
        private const double Interval = 2.0;
        private const double HypoxiaInterval = 10.0;
        private const float HeavyBleeding = 10f;
        private const float HypoxiaThreshold = 50f;

        private static readonly Dictionary<Character, double> nextUse = new Dictionary<Character, double>();
        private static readonly Dictionary<Identifier, float> suitabilities = new Dictionary<Identifier, float>();

        public static void Update(AIObjectiveManager manager, Character character)
        {
            if (!Config.IsAuthority || !Config.IsManagedBot(character) || Config.GetProfile(character) == null) { return; }
            if (character.IsIncapacitated || character.BothHandsDisabled || character.Inventory == null) { return; }
            double now = Timing.TotalTime;
            if (nextUse.TryGetValue(character, out double next) && now < next) { return; }
            float vitality = AIObjectiveRescueAll.GetVitalityFactor(character);
            bool critical = vitality < Patches.CriticalVitality || character.Bleeding > HeavyBleeding;
            var hypoxia = character.CharacterHealth.GetAffliction(AfflictionPrefab.OxygenLow.Identifier, allowLimbAfflictions: false);
            bool suffocating = hypoxia != null && hypoxia.Strength >= HypoxiaThreshold &&
                character.OxygenAvailable < CharacterHealth.InsufficientOxygenThreshold;
            if (!critical && !suffocating) { return; }
            var current = manager.CurrentObjective;
            // Vanilla is already treating itself.
            if (current?.GetSubObjectivesRecursive(includingSelf: true).Any(o => o is AIObjectiveRescue r && r.Target == character) == true) { return; }

            if (nextUse.Count > 256) { nextUse.Clear(); }
            nextUse[character] = now + Interval;
            // Only short of air: only oxygen medicine (the others score below zero against hypoxia).
            var item = PickTreatment(character, critical ? null : hypoxia, out Limb limb);
            if (item == null) { return; }
            if (!critical) { nextUse[character] = now + HypoxiaInterval; }
            string name = item.Name;
            item.ApplyTreatment(character, character, limb);
            DebugConsole.NewMessage(critical ?
                $"[CWP] {character.Name}：危急自救，用身上的 {name}（生命 {character.HealthPercentage:0}%、出血 {character.Bleeding:0}，當時在 {current?.Identifier.Value ?? "閒置"}）" :
                $"[CWP] {character.Name}：缺氧自救，用身上的 {name}（氧氣 {character.Oxygen:0}%，當時在 {current?.Identifier.Value ?? "閒置"}）",
                Color.LightGreen);
            Speech.Say(character, Talk.Report, Topic.SelfAid, critical ? $"我傷得很重，先用{name}自救！" : $"快沒氧氣了，先用{name}撐一下！", "cwpselfaid", 30f, fresh: true);
        }

        /// <summary>Mirrors AIObjectiveRescue.GiveTreatment, restricted to the bot's own inventory (and to one affliction if given).</summary>
        private static Item PickTreatment(Character character, Affliction only, out Limb limb)
        {
            limb = null;
            Item best = null;
            float bestSuitability = 0f;
            var health = character.CharacterHealth;
            foreach (var affliction in AIObjectiveRescue.GetSortedAfflictions(character, excludeBuffs: true))
            {
                if (only != null && affliction != only) { continue; }
                var afflictionLimb = health.GetAfflictionLimb(affliction);
                health.GetSuitableTreatments(suitabilities, character, afflictionLimb,
                    ignoreHiddenAfflictions: false, checkTreatmentThreshold: true, checkTreatmentSuggestionThreshold: false, predictFutureDuration: 10f);
                foreach (var pair in suitabilities)
                {
                    if (pair.Value <= 0f) { continue; }
                    var item = AIObjectiveRescue.FindMedicalItem(character.Inventory, pair.Key);
                    if (item == null) { continue; }
                    float total = pair.Value * affliction.Prefab.GetTreatmentSuitability(item);
                    if (total > bestSuitability)
                    {
                        best = item;
                        limb = afflictionLimb;
                        bestSuitability = total;
                    }
                }
            }
            return best;
        }
    }
}
