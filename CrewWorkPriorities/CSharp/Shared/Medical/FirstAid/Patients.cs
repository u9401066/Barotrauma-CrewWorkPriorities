using Barotrauma;
using System;

namespace CrewWorkPriorities
{
    /// <summary>Who counts as a patient, from which vitality on, and who is urgent.</summary>
    internal static class Patients
    {
        internal const float CriticalVitality = 50f;
        /// <summary>Vanilla's threshold for first aid the player asked for (rescue order); used for the player always.</summary>
        internal const float PlayerCareVitality = 90f;
        /// <summary>Vanilla's normal threshold: below it the player's injuries are real ones, treated like critical.</summary>
        internal const float PlayerUrgentVitality = 75f;

        /// <summary>A human not run by the AI: the player (or a crewmate whose AI is switched off).</summary>
        internal static bool IsPlayerPatient(Character c) => c != null && c.IsHuman && !c.IsDead && !c.IsBot;

        /// <summary>Cared for like the player (thresholds, nearest helper): players, escort-mission passengers and dwellers under dwellers="care".</summary>
        internal static bool IsVipPatient(Character c) => IsPlayerPatient(c) || Passengers.IsCared(c);

        /// <summary>Down, infected, fading or badly hurt; never while paused in a stasis bag (nothing can be done then).</summary>
        internal static bool IsUrgentPatient(Character c)
        {
            if (Triage.Held(c)) { return false; }
            if (c.IsIncapacitated || Husks.NeedsCure(c) || Triage.Urgent(c)) { return true; }
            float vitality = AIObjectiveRescueAll.GetVitalityFactor(c);
            return vitality < CriticalVitality || (IsVipPatient(c) && vitality < PlayerUrgentVitality);
        }

        /// <summary>Vanilla threshold, raised to <see cref="PlayerCareVitality"/> for the player (rescuer null = any managed bot).</summary>
        internal static float CareThreshold(AIObjectiveManager manager, Character rescuer, Character target)
        {
            float vanilla = AIObjectiveRescueAll.GetVitalityThreshold(manager, rescuer, target);
            if (rescuer == target || !IsVipPatient(target) || (rescuer != null && !Config.IsManagedBot(rescuer))) { return vanilla; }
            return Math.Max(vanilla, PlayerCareVitality);
        }
    }
}
