using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Who comes first: the first aid's place among a bot's jobs (a medic with a serious patient above battle stations,
    /// what takes no vitality above tidying), and the order of the patients (the dying, then those passing out soon, then
    /// Neurotrauma's serious signs, then the rest).
    /// </summary>
    internal static partial class FirstAidRules
    {
        /// <summary>
        /// Vanilla: while any medic is conscious, non-medics don't even treat themselves.
        /// With firstaid="true" they compute the normal priority instead.
        /// </summary>
        public static void RescueAllTargetPriorityPostfix(AIObjectiveRescueAll __instance, ref float __result)
        {
            try
            {
                if (!Config.IsAuthority) { return; }
                var character = __instance.character;
                if (character == null || !Config.IsManagedBot(character)) { return; }
                // Vanilla ranks first aid by the vitality missing: Neurotrauma's organ damage or a cut artery at full
                // vitality ranks 0 and nobody ever goes. A medic (or the crew's best without one awake) goes at a modest priority,
                // and so does whoever the board gave the patient to (2.27.0: it sent him, and here he was told there is nothing
                // to do; the executor lifts a priority, never a 0).
                if (__result > 100f - QuietCarePriority && __instance.Targets.Count > 0 && Goes(character, __instance.Targets))
                {
                    __result = 100f - QuietCarePriority;
                    return;
                }
                if (__result < 100f || character.IsMedic) { return; }
                if (__instance.objectiveManager.IsOrder(__instance)) { return; }
                if (Config.GetProfile(character)?.FirstAid != true) { return; }
                var targets = __instance.Targets;
                if (targets.Count == 0) { return; }
                float worst = targets.Min(t => AIObjectiveRescueAll.GetVitalityFactor(t));
                if (targets.Contains(character))
                {
                    if (character.Bleeding > 10) { worst = 0; }
                    worst /= 2;
                }
                __result = worst;
            }
            catch (Exception e) { ModLog.Error("RescueAll.GetTargetPriority", e); }
        }

        /// <summary>One of the targets is this bot's to see to whatever the vitality says: leased to it, or a medic's (or the best there is) with something to treat.</summary>
        private static bool Goes(Character bot, HashSet<Character> targets)
        {
            bool medic = bot.IsMedic || !AnyMedicAwake(bot);
            foreach (var t in targets)
            {
                if (t != bot && (Patients.LeasedTo(bot, t) || (medic && (MedicalKnowledge.NeedsCare(t) || Triage.Serious(t))))) { return true; }
            }
            return false;
        }

        /// <summary>First aid for what takes no vitality (Neurotrauma): above tidying and clean-up, below guns and repairs.</summary>
        private const float QuietCarePriority = 45f;

        private static bool AnyMedicAwake(Character except) =>
            Character.CharacterList.Any(c => c != except && c.IsMedic && Patients.IsCrew(c) && !c.IsDead && !c.IsIncapacitated);

        /// <summary>Rescue priorities of someone dying within the forecast, and of someone passing out soon (vanilla's go up to 90).</summary>
        private const float DyingPriority = 86f;
        private const float FadingPriority = 80f;
        /// <summary>Among the patients: one serious by Neurotrauma's signs, before the merely hurt.</summary>
        private const float SeriousRescuePriority = 70f;

        /// <summary>
        /// A caregiver's first aid with a serious or urgent patient (Neurotrauma's signs, or passing out soon): above battle
        /// stations (59.2), the dispatch, stowing, crafting and restocking, below the fire team, going to the medic,
        /// escaping fire or water, and the player's orders (2.20.0; in play the medic manned a gun while a crewman's organs failed).
        /// </summary>
        internal static float SeriousCarePriority => Math.Min(Config.TopPriority + 0.35f, AIObjectiveManager.LowestOrderPriority - 0.15f);

        /// <summary>Patients by the time they have left; selfcare="X": below X% vitality the bot treats itself before anyone else.</summary>
        public static void RescuePriorityPostfix(AIObjectiveRescue __instance, ref float __result)
        {
            try
            {
                if (!Config.IsAuthority || __instance.Abandon) { return; }
                var character = __instance.character;
                if (!Config.IsManagedBot(character) || __instance.Target == null) { return; }
                if (__instance.Target != character)
                {
                    // Whoever dies first goes first: vanilla only looks at the wounds now (down but stable beats bleeding out).
                    // Serious by Neurotrauma's signs at full vitality: vanilla says 0, and the patient was never reached.
                    bool serious = Triage.Serious(__instance.Target);
                    if ((__result <= 0f && !serious) || !Triage.Settings.Enabled) { return; }
                    double left = Triage.Of(__instance.Target).Death;
                    float near = 1f - MathHelper.Clamp(Vector2.Distance(character.WorldPosition, __instance.Target.WorldPosition) / 5000f, 0f, 1f);
                    float ranked = left < Triage.Settings.Horizon ? DyingPriority + 2f * (1f - (float)left / Triage.Settings.Horizon) + near
                        : Triage.Urgent(__instance.Target) ? Math.Max(__result, FadingPriority + near)
                        : serious ? Math.Min(Math.Max(__result, SeriousRescuePriority + near), DyingPriority - 1f)
                        : Math.Min(__result, DyingPriority - 1f);
                    // Getting blood for this very patient (BloodBank, an emergency): standing by them with nothing to give waits
                    // (the first aid as a whole waits too: BloodBank.HoldsFirstAid in PriorityRules).
                    if (BloodBank.WaitsForBlood(character, __instance.Target))
                    {
                        ranked = Math.Min(ranked, BloodBank.EmergencyPriority - 1f);
                    }
                    __instance.Priority = ranked;
                    __result = ranked;
                    return;
                }
                float threshold = Config.GetProfile(character)?.SelfCare ?? 0f;
                if (threshold <= 0f || AIObjectiveRescueAll.GetVitalityFactor(character) >= threshold) { return; }
                float boosted = AIObjectiveManager.EmergencyObjectivePriority - 1;
                if (__result < boosted)
                {
                    __instance.Priority = boosted;
                    __result = boosted;
                }
            }
            catch (Exception e) { ModLog.Error("Rescue.GetPriority", e); }
        }
    }
}
