// 2.22.6 K2 (SPEC-2.22.6 §3.9): the merged AIObjectiveRescue patches. Each old body in its old place and its own try/catch, run
// only while its module would be patched (OwnerOn). A prefix/postfix pair of one old patch shares a flag in __state, so its
// postfix runs exactly when its prefix did (as one Harmony patch did). Vanilla: FakeFishGames/Barotrauma v1.15.40.0
// AIObjectiveRescue.cs (Act :62, GiveTreatment :257, ApplyTreatment :483, CheckObjectiveState :488, GetPriority :500,
// OnAbandon :50; Ref R68).
using Barotrauma;
using System;

namespace CrewWorkPriorities
{
    /// <summary>The merged patches on AIObjectiveRescue (2.22.6, SPEC-2.22.6 §3.9).</summary>
    internal static partial class RescuePatches
    {
        /// <summary>Act's state: whether the held-patient prefix ran, and the player it took the patient from.</summary>
        internal struct ActState
        {
            /// <summary>FirstAidRules' prefix ran (its postfix runs then).</summary>
            public bool Held;
            /// <summary>FirstAidRules.RescueHeldPrefix's own state (the player who held the patient).</summary>
            public Character Holder;
        }

        /// <summary>GiveTreatment's state: whether Resuscitation's prefix ran, and vanilla's timer before it.</summary>
        internal struct GiveState
        {
            /// <summary>Resuscitation's prefix ran (its postfix runs then).</summary>
            public bool Cpr;
            /// <summary>Resuscitation.GiveTreatmentPrefix's own state (vanilla's treatment timer before the call).</summary>
            public float Timer;
        }

        /// <summary>
        /// Act's prefixes in their old order: a downed patient in a player's hands (FirstAidRules, High), the treatment bed's
        /// transfer (Surgery, Normal; may skip vanilla's Act), the drag to air (BuddyAid, Low). Returns their AND.
        /// </summary>
        public static bool ActPrefix(AIObjectiveRescue __instance, float deltaTime, out ActState __state)
        {
            __state = default;
            bool run = true;
            if (OwnerOn(Owner.FirstAid))
            {
                __state.Held = true;
                try { FirstAidRules.RescueHeldPrefix(__instance, out __state.Holder); }
                catch (Exception e) { Failed("醫療補丁 Act：急救規則", e); }
            }
            if (OwnerOn(Owner.Surgery))
            {
                try { run &= Surgery.RescueActPrefix(__instance, deltaTime); }
                catch (Exception e) { Failed("醫療補丁 Act：病床與手術", e); }
            }
            if (OwnerOn(Owner.Buddy))
            {
                try { BuddyAid.ToAirPrefix(__instance); }
                catch (Exception e) { Failed("醫療補丁 Act：同伴互助", e); }
            }
            return run;
        }

        /// <summary>Act's postfix: the patient back in the player's hands (FirstAidRules), when its prefix ran.</summary>
        public static void ActPostfix(AIObjectiveRescue __instance, ActState __state)
        {
            if (!__state.Held) { return; }
            try { FirstAidRules.RescueHeldPostfix(__instance, __state.Holder); }
            catch (Exception e) { Failed("醫療補丁 Act 後：急救規則", e); }
        }

        /// <summary>GetPriority's prefix: a wounded player behind the line (RearAid; may set the priority and skip vanilla's).</summary>
        public static bool PriorityPrefix(AIObjectiveRescue __instance, ref float __result)
        {
            if (!OwnerOn(Owner.Rear)) { return true; }
            try { return RearAid.RescuePriorityPrefix(__instance, ref __result); }
            catch (Exception e)
            {
                Failed("醫療補丁 GetPriority：後排救護", e);
                return true;
            }
        }

        /// <summary>GetPriority's postfixes in their old order: whoever dies first (FirstAidRules, Normal), then the treatment bed (Surgery, Low).</summary>
        public static void PriorityPostfix(AIObjectiveRescue __instance, ref float __result)
        {
            if (OwnerOn(Owner.FirstAid))
            {
                try { FirstAidRules.RescuePriorityPostfix(__instance, ref __result); }
                catch (Exception e) { Failed("醫療補丁 GetPriority 後：急救規則", e); }
            }
            if (OwnerOn(Owner.Surgery))
            {
                try { Surgery.RescuePriorityPostfix(__instance, ref __result); }
                catch (Exception e) { Failed("醫療補丁 GetPriority 後：病床與手術", e); }
            }
        }

        /// <summary>GiveTreatment's prefix: CPR first (Resuscitation; may skip vanilla's give for this half second).</summary>
        public static bool GivePrefix(AIObjectiveRescue __instance, out GiveState __state)
        {
            __state = default;
            if (!OwnerOn(Owner.FirstAid)) { return true; }
            __state.Cpr = true;
            try { return Resuscitation.GiveTreatmentPrefix(__instance, out __state.Timer); }
            catch (Exception e)
            {
                Failed("醫療補丁 GiveTreatment：急救規則", e);
                return true;
            }
        }

        /// <summary>GiveTreatment's postfixes in their old order: CPR when vanilla didn't (Resuscitation, High), the bed's hand-over (Surgery, Normal).</summary>
        public static void GivePostfix(AIObjectiveRescue __instance, GiveState __state)
        {
            if (__state.Cpr)
            {
                try { Resuscitation.GiveTreatmentPostfix(__instance, __state.Timer); }
                catch (Exception e) { Failed("醫療補丁 GiveTreatment 後：急救規則", e); }
            }
            if (OwnerOn(Owner.Surgery))
            {
                try { Surgery.GiveTreatmentPostfix(__instance); }
                catch (Exception e) { Failed("醫療補丁 GiveTreatment 後：病床與手術", e); }
            }
        }

        /// <summary>OnAbandon's postfixes in their old order: a failed fetch for CPR (Resuscitation), then the pause after giving up (RescueGate).</summary>
        public static void AbandonPostfix(AIObjectiveRescue __instance)
        {
            if (OwnerOn(Owner.FirstAid))
            {
                try { Resuscitation.RescueAbandonPostfix(__instance); }
                catch (Exception e) { Failed("醫療補丁 OnAbandon：急救規則", e); }
            }
            if (OwnerOn(Owner.Gate))
            {
                try { RescueGate.AbandonPostfix(__instance); }
                catch (Exception e) { Failed("醫療補丁 OnAbandon：急救不空轉", e); }
            }
        }

        /// <summary>CheckObjectiveState's prefix: when a treatment is done (FirstAidRules; may answer and skip vanilla's).</summary>
        public static bool DonePrefix(AIObjectiveRescue __instance, ref bool __result)
        {
            if (!OwnerOn(Owner.FirstAid)) { return true; }
            try { return FirstAidRules.RescueDonePrefix(__instance, ref __result); }
            catch (Exception e)
            {
                Failed("醫療補丁 CheckObjectiveState：急救規則", e);
                return true;
            }
        }

        /// <summary>CheckObjectiveState's postfix: what the medical knowledge notes when a treatment ends (MedicalKnowledge).</summary>
        public static void DonePostfix(AIObjectiveRescue __instance, bool __result)
        {
            if (!OwnerOn(Owner.Knowledge)) { return; }
            try { MedicalKnowledge.RescueDonePostfix(__instance, __result); }
            catch (Exception e) { Failed("醫療補丁 CheckObjectiveState 後：醫療知識", e); }
        }

        /// <summary>AIObjectiveRescue.ApplyTreatment's postfix: what was given to whom (Resuscitation's care log).</summary>
        public static void AppliedPostfix(AIObjectiveRescue __instance, Item item)
        {
            if (!OwnerOn(Owner.FirstAid)) { return; }
            try { Resuscitation.ApplyTreatmentPostfix(__instance, item); }
            catch (Exception e) { Failed("醫療補丁 ApplyTreatment：急救規則", e); }
        }
    }
}
