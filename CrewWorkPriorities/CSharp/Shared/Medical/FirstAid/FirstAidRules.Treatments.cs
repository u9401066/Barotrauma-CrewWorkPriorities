// 2.22.6 K2 (SPEC-2.22.6 §3.9 P2): the body of the GetSuitableTreatments postfix, unchanged, moved here so the memo
// (Medical/Patches/MemoSuitable.cs) can run it and know whether it called MedicalKnowledge.Asked (F28: a memo hit calls it
// again exactly then).
using Barotrauma;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>The body of the GetSuitableTreatments postfix, run through the memo (2.22.6).</summary>
    internal static partial class FirstAidRules
    {
        /// <summary>
        /// Hypoxia's identifier doubles as its affliction type, so vanilla counts every drug's oxygen penalty twice
        /// (morphine: -40 instead of -20 per point). A patient whose vitality is below zero stops breathing and sinks
        /// ever deeper into hypoxia, so with the doubled penalty a painkiller never becomes suitable again: bots only do
        /// CPR while the patient slowly dies, even with morphine in their pocket. For such patients the penalty counts
        /// once, like any other affliction, so bots use morphine to get the vitality back above zero (overdose
        /// penalties still apply, and the correction ends as soon as the patient is breathing again).
        /// Vanilla also does CPR instead of anything scoring below -oxygen × 100, so deep in hypoxia the rescuer never
        /// fetched liquid oxygenite; oxygen treatments are raised just above CPR then.
        /// Returns whether it called <see cref="MedicalKnowledge.Asked"/> (2.22.6: the memo replays that call on a hit).
        /// The caller is on the authority and catches.
        /// </summary>
        internal static bool TreatmentRules(CharacterHealth health, Dictionary<Identifier, float> treatmentSuitability,
            Character user, Limb limb, bool ignoreHiddenAfflictions, float predictFutureDuration)
        {
            // Banned items (medical.xml <Ban>, 2.20.5): no bot, ours or another team's, gives one; a player's health screen is left alone.
            if (user?.IsBot == true) { ItemBans.Drop(treatmentSuitability); }
            // Items used by their derived effects (2.20.5) are for CWP's own bots: anyone else's list never has them,
            // and nobody's has one switched off since vanilla built its lists.
            MedicalKnowledge.DropDerived(treatmentSuitability, managed: user != null && Config.IsManagedBot(user));
            if (ignoreHiddenAfflictions || user == null) { return false; }
            if (!Config.IsManagedBot(user))
            {
                // Another team's bot: CWP's entries are on every affliction's list, so their conditions hold for it too.
                if (user.IsBot && health.Character is Character target && !target.IsDead) { MedicalKnowledge.Screen(health, treatmentSuitability, limb, user); }
                return false;
            }
            var patient = health.Character;
            if (patient == null || patient.IsDead) { return false; }
            // What medical.xml and Neurotrauma know, and what mustn't be used here (before the empty check: it can add).
            MedicalKnowledge.Adjust(health, treatmentSuitability, limb, user);
            // A dweller the crew only gets air to (dwellers="air"): no medicine of the crew's or the station's on them, unless
            // their life is at stake (2.20.7, Patients.AirLife: then nothing life-saving is taken from the list).
            if (Passengers.AirOnly(patient) && !Passengers.TreatedNow(patient))
            {
                treatmentSuitability.Clear();
                return false;
            }
            // A passenger: looked over and reported first, and the crew's last supplies kept while it isn't urgent
            // (Patients.IsUrgent, the answer the rescue gate and the retry use too: nothing is taken from someone the gate
            // sent a rescuer to because they need no item).
            Passengers.Ration(patient, user, treatmentSuitability);
            // The crew's last doses: kept for whoever is in danger (Watch.Reserve.cs).
            Watch.Reserve(patient, user, health, limb, treatmentSuitability);
            // Vanilla now scores each item for the affliction it asked about (after the look-over, which asks again).
            MedicalKnowledge.Asked(user, health, limb);
            if (treatmentSuitability.Count == 0) { return true; }
            OverdoseGuard(health, patient, treatmentSuitability, user);
            // In arrest the life-savers first, fetched when not carried (2.20.7, Resuscitation.LifeFirst.cs).
            Resuscitation.LifeFirst(patient, user, treatmentSuitability);
            if (treatmentSuitability.Count == 0) { return true; }
            bool fainted = patient.Vitality < 0f, breathless = patient.Oxygen < 0f;
            if (!fainted && !breathless) { return true; }
            var hypoxia = health.GetAffliction(AfflictionPrefab.OxygenLow.Identifier, allowLimbAfflictions: false);
            if (hypoxia == null) { return true; }
            fainted &= hypoxia.Prefab.AfflictionType == hypoxia.Identifier;
            float strength = predictFutureDuration > 0f ? health.GetPredictedStrength(hypoxia, predictFutureDuration, limb) : hypoxia.Strength;
            if (strength <= 0f) { return true; }
            foreach (var id in treatmentSuitability.Keys.ToList())
            {
                if (!ItemPrefab.Prefabs.TryGet(id, out ItemPrefab item)) { continue; }
                float effect = item.GetTreatmentSuitability(hypoxia.Identifier);
                if (effect < 0f && fainted) { treatmentSuitability[id] -= effect * strength; }
                else if (effect > 0f && breathless && treatmentSuitability[id] > 0f)
                {
                    treatmentSuitability[id] = Math.Max(treatmentSuitability[id], -patient.Oxygen * 100f + 1f);
                }
            }
            return true;
        }
    }
}
