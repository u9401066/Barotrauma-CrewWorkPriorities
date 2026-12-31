using Barotrauma;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>NT CS 2.1.2 ItemData.cs schedules a shock after the battery is drawn. Another rescuer
    /// or a second device can otherwise repeat the same treatment before the first one acts.</summary>
    internal static partial class NeurotraumaCare
    {
        /// <summary>One ApplyTreatment. Item condition alone is not evidence of a shock, even an empty AED resets it.</summary>
        internal readonly struct Shock
        {
            private readonly Item battery;
            private readonly float before;
            private readonly double delay;

            internal Shock(Item device)
            {
                this = default;
                if (device?.Prefab == null || device.Removed || device.Condition <= 0f) { return; }
                var id = device.Prefab.Identifier;
                if ((id != "aed" && id != "defibrillator") || !Config.IsAuthority || !Config.Enabled ||
                    !MedicalKnowledge.Settings.Use || !Present) { return; }
                battery = device.OwnInventory?.GetItemAt(0);
                if (battery == null || battery.Removed) { return; }
                before = battery.Condition;
                delay = id == "aed" ? 3.2 : 2.0;
            }

            internal void After(Character patient)
            {
                if (battery == null || battery.Removed || before <= 0f || battery.Condition >= before ||
                    patient == null || patient.Removed || patient.IsDead) { return; }
                Mine.shocks[patient] = (GameClock.Now + delay, Resuscitation.CardiacArrest(patient));
            }
        }

        /// <summary>Filter only the two devices, after memo replay. A new arrest needs an immediate fresh decision.</summary>
        internal static void WaitForShock(Character patient, Character user, Dictionary<Identifier, float> choices)
        {
            if (!Config.Enabled || !MedicalKnowledge.Settings.Use || user?.IsBot != true || patient == null || !Present ||
                !Mine.shocks.TryGetValue(patient, out var pending)) { return; }
            if (GameClock.Now >= pending.Until || (!pending.Arrest && Resuscitation.CardiacArrest(patient)))
            {
                Mine.shocks.Remove(patient);
                return;
            }
            if (!Config.IsManagedBot(user)) { return; }
            choices.Remove("aed".ToIdentifier());
            choices.Remove("defibrillator".ToIdentifier());
        }
    }
}
