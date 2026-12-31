using Barotrauma;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>Recognize an NT bag separately from ordinary consumables. The bag itself resets after each use.</summary>
    internal static partial class NeurotraumaCare
    {
        internal static bool IsBreathingBag(Identifier id) => id == "bvm" && Present;

        /// <summary>NT CS: a normal bottle buys time but cannot clear the arrest. Once oxygen is up, leave a turn
        /// for an eligible brain treatment already in hand. The usual skill, dose and contraindication filters run first.
        /// Never hold a rich bottle, the only available treatment, or a bag a hypoxic patient still needs.</summary>
        internal static void AirwayOrder(Character patient, Character medic, Dictionary<Identifier, float> choices)
        {
            if (!Present || !Resuscitation.RespiratoryArrest(patient) || Resuscitation.CardiacArrest(patient)) { return; }
            // NT's powered AutoPulse can relieve oxygen loss slowly. Keep it as a fallback in hypoxia.
            var bagId = "bvm".ToIdentifier();
            var bag = AIObjectiveRescue.FindMedicalItem(medic.Inventory, bagId);
            bool ready = BagReady(bag);
            if (ready || patient.Oxygen >= Surgery.AirwayBelow ||
                MedicalKnowledge.Strongest(patient, "cpr_buff_auto".ToIdentifier()) > 0f)
            {
                choices.Remove("autocpr".ToIdentifier());
            }
            var drug = "mannitol".ToIdentifier();
            if (patient.Oxygen < 65f || !choices.TryGetValue(bagId, out float bagScore) || bagScore <= 0f ||
                !choices.TryGetValue(drug, out float score) || score <= 0f || !MedicalKnowledge.Settings.Use ||
                MedicalKnowledge.Strongest(patient, "neurotrauma".ToIdentifier()) < 100f ||
                AIObjectiveRescue.FindMedicalItem(medic.Inventory, drug) == null) { return; }
            if (ready && bag.OwnInventory.GetItemAt(0).Prefab.Identifier == "oxygentank") { choices.Remove(bagId); }
        }

        /// <summary>Only these tanks give the bag its oxygen effect in NT. Other tools keep their own supply rules.</summary>
        internal static bool BagReady(Item item)
        {
            if (item == null || item.Removed) { return false; }
            if (!IsBreathingBag(item.Prefab.Identifier)) { return true; }
            var tank = item.OwnInventory?.GetItemAt(0);
            return tank?.Prefab != null && !tank.Removed && tank.Condition > 0f &&
                (tank.Prefab.Identifier == "oxygentank" || tank.Prefab.Identifier == "oxygenitetank");
        }

        /// <summary>Empty bags and other gases do not count as oxygen. Natural recovery happens outside this same call.</summary>
        internal readonly struct Ventilation
        {
            internal readonly bool IsBag;
            private readonly Item bottle;
            private readonly float gas, oxygen;

            internal Ventilation(Item item, Character patient)
            {
                this = default;
                if (!Present || item.Prefab.Identifier != "bvm") { return; }
                IsBag = true;
                if (!BagReady(item)) { return; }
                bottle = item.OwnInventory.GetItemAt(0);
                gas = bottle.Condition;
                oxygen = patient.Oxygen;
            }

            internal bool Supplied(Character patient) =>
                bottle != null && (patient.Oxygen > oxygen || (!bottle.Removed && bottle.Condition < gas));
        }
    }
}
