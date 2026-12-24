using Barotrauma;
using System;

namespace CrewWorkPriorities
{
    /// <summary>Who counts as a patient, from which vitality on, and who is urgent.</summary>
    internal static partial class Patients
    {
        internal const float CriticalVitality = 50f;
        /// <summary>Vanilla's threshold for first aid the player asked for (rescue order); used for the player always.</summary>
        internal const float PlayerCareVitality = 90f;
        /// <summary>Vanilla's normal threshold: below it the player's injuries are real ones, treated like critical.</summary>
        internal const float PlayerUrgentVitality = 75f;
        /// <summary>Within this distance (px) of the patient a bot is at them, and a medic goes rather than a nearer first-aider (<see cref="MedicDuty"/>).</summary>
        internal const float HandoffRange = 150f;

        /// <summary>&lt;Medical caregivers="skill"&gt;: for a life anyone may treat, not only medics and first-aiders (false = "profile", the default).</summary>
        public static bool CaregiversBySkill;

        /// <summary>A human not run by the AI: the player (or a crewmate whose AI is switched off).</summary>
        internal static bool IsPlayerPatient(Character c) => c != null && c.IsHuman && !c.IsDead && !c.IsBot;

        /// <summary>Cared for like the player (thresholds, nearest helper): players, escort-mission passengers and dwellers under dwellers="care".</summary>
        internal static bool IsVipPatient(Character c) => IsPlayerPatient(c) || Passengers.IsCared(c);

        /// <summary>Urgent (<see cref="IsUrgent"/>): the name the rest of the mod has always asked by.</summary>
        internal static bool IsUrgentPatient(Character c) => IsUrgent(c);

        /// <summary>Vanilla threshold, raised to <see cref="PlayerCareVitality"/> for the player (rescuer null = any managed bot).</summary>
        internal static float CareThreshold(AIObjectiveManager manager, Character rescuer, Character target)
        {
            float vanilla = AIObjectiveRescueAll.GetVitalityThreshold(manager, rescuer, target);
            if (rescuer == target || !IsVipPatient(target) || (rescuer != null && !Config.IsManagedBot(rescuer))) { return vanilla; }
            return Math.Max(vanilla, PlayerCareVitality);
        }
    }
}
