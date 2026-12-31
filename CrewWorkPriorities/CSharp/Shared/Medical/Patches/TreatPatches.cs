// 2.22.6 K2 (SPEC-2.22.6 §3.9 P1): Item.ApplyTreatment's four CWP registrations become two. Harmony's order at 2.22.5 (priority,
// then registration index in App/ModuleList.cs order: NeurotraumaCare, BloodTypes, BloodBank, ..., Efficacy):
//   prefixes:  Efficacy.TreatmentPrefix (VeryHigh 700), NeurotraumaCare.LimbPrefix (High 600, 「Neurotrauma 急救」 registers
//              before 「血庫」), BloodBank.DrawPrefix (High 600), BloodTypes.TreatmentPrefix (Normal 400)
//   postfixes: BloodBank.DrawPostfix (High 600), BloodTypes.TreatmentPostfix (Normal 400)
// The first three merge at VeryHigh (the highest of them). BloodTypes stays at Normal: Neurotrauma's own prefix (NT 2.1.1
// assembly, NeurotraumaCS ApplyTreatment_Prefix: void, Harmony's default priority Normal) and LuaCs's Hook.Patch "Before"
// (workshop 2559634234 Lua/DefaultHook.lua :15-26; Ref R72) sit at Normal too, and its index among them does not change: CWP
// registers all its patches in one pass (Modules.PatchAll), so no other owner's patch can come in between. No foreign patch
// sits between High and VeryHigh today (F25); the live check 醫藥 (c) (RescuePatches.Spans.cs) says so at once if one does.
using Barotrauma;
using Microsoft.Xna.Framework;
using System;

namespace CrewWorkPriorities
{
    /// <summary>The merged patches on Item.ApplyTreatment (2.22.6, SPEC-2.22.6 §3.9): installed by <see cref="RescuePatches"/>' module.</summary>
    internal static class TreatPatches
    {
        /// <summary>
        /// Both patches' state. HarmonyX keeps one __state local per patching class and original (HarmonyManipulator: the
        /// variables are keyed by the patch method's DeclaringType.FullName; 2.16.0, Ref R71), so the VeryHigh and the Normal
        /// patch, both declared here, share this one: each prefix takes it by ref and sets only its own fields (the local
        /// starts zeroed; the VeryHigh prefix always runs first and sets <see cref="Draw"/>'s "not a draw").
        /// </summary>
        internal struct TreatState
        {
            /// <summary>BloodBank's prefix ran (its postfix runs then).</summary>
            public bool Bank;
            /// <summary>BloodBank.DrawPrefix's own state (blood loss and what would taint the pack; X below 0: not a draw).</summary>
            public Vector4 Draw;
            /// <summary>BloodTypes' prefix ran (its postfix runs then).</summary>
            public bool Types;
            /// <summary>BloodTypes.TreatmentPrefix's own state (the analyser's condition before the use).</summary>
            public float Charge;
            public MedBrief.Treatment Action;
            public NeurotraumaCare.Shock Shock;
        }

        /// <summary>
        /// The VeryHigh prefixes in their old order (2.22.8: after the dose log, DoseLog.Note): what a treatment was for, before the item acts (Efficacy); a treatment with
        /// no limb goes to the torso (NeurotraumaCare: changes <paramref name="targetLimb"/> for everything after it); the
        /// blood bank's draw (BloodBank).
        /// </summary>
        public static void FirstPrefix(Item __instance, Character user, Character character, ref Limb targetLimb, ref TreatState __state)
        {
            __state.Bank = false;
            __state.Draw = new Vector4(-1f, 0f, 0f, 0f);
            // 2.22.8 (FIXPLAN-1218 8M-1): the dose log first, with the limb as vanilla gave it (no switch: diagnostics only).
            try { __state.Action = new MedBrief.Treatment(__instance, user, character); }
            catch (Exception e) { ModLog.Error("MedBrief.Before", e); }
            try { DoseLog.Note(__instance, user, character, targetLimb); }
            catch (Exception e) { ModLog.Error("醫療補丁 ApplyTreatment：給藥紀錄", e); }
            if (RescuePatches.OwnerOn(RescuePatches.Owner.Efficacy))
            {
                try { Efficacy.TreatmentPrefix(__instance, user, character, targetLimb); }
                catch (Exception e) { ModLog.Error("醫療補丁 ApplyTreatment：無效治療", e); }
            }
            if (RescuePatches.OwnerOn(RescuePatches.Owner.NtCare))
            {
                try
                {
                    NeurotraumaCare.LimbPrefix(character, ref targetLimb);
                    __state.Shock = new NeurotraumaCare.Shock(__instance);
                }
                catch (Exception e) { ModLog.Error("醫療補丁 ApplyTreatment：Neurotrauma 急救", e); }
            }
            if (RescuePatches.OwnerOn(RescuePatches.Owner.Bank))
            {
                __state.Bank = true;
                try { BloodBank.DrawPrefix(__instance, character, out __state.Draw); }
                catch (Exception e) { ModLog.Error("醫療補丁 ApplyTreatment：血庫", e); }
            }
        }

        /// <summary>Refresh the treated patient's NT readings even for a player dose. BloodBank still owns its own draw.</summary>
        public static void FirstPostfix(Character user, Character character, TreatState __state, bool __runOriginal)
        {
            try
            {
                if (__runOriginal && character != null && !character.Removed && Config.Enabled && Config.IsAuthority && Triage.VitalSignsAvailable)
                {
                    Triage.Treated(character);
                    MemoSuitable.Treated(character.CharacterHealth);
                }
            }
            catch (Exception e) { ModLog.Error("TreatPatches.Refresh", e); }
            if (!__state.Bank) { return; }
            try { BloodBank.DrawPostfix(user, character, __state.Draw, __runOriginal); }
            catch (Exception e) { ModLog.Error("醫療補丁 ApplyTreatment 後：血庫", e); }
        }

        /// <summary>The Normal prefix: the blood analyser's charge before the use (BloodTypes).</summary>
        public static void TypesPrefix(Item __instance, ref TreatState __state)
        {
            __state.Types = false;
            __state.Charge = 0f;
            if (!RescuePatches.OwnerOn(RescuePatches.Owner.Types)) { return; }
            __state.Types = true;
            try { BloodTypes.TreatmentPrefix(__instance, out __state.Charge); }
            catch (Exception e) { ModLog.Error("醫療補丁 ApplyTreatment：血型", e); }
        }

        /// <summary>The Normal postfix: a blood type learnt from the analyser (BloodTypes; counts the skipped original), when its prefix ran.</summary>
        public static void TypesPostfix(Item __instance, Character user, Character character, TreatState __state, bool __runOriginal)
        {
            // A passenger may have one authorised dose even when blood typing is disabled.
            if (__runOriginal && Config.Enabled && Config.IsAuthority)
            {
                try { __state.Shock.After(character); }
                catch (Exception e) { ModLog.Error("Neurotrauma.Shock", e); }
                try { __state.Action.After(user, character); }
                catch (Exception e) { ModLog.Error("MedBrief.After", e); }
                try { Passengers.DoseGiven(character, user, __instance); }
                catch (Exception e) { ModLog.Error("Passengers.DoseGiven", e); }
            }
            if (!__state.Types) { return; }
            try { BloodTypes.TreatmentPostfix(__instance, user, character, __state.Charge, __runOriginal); }
            catch (Exception e) { ModLog.Error("醫療補丁 ApplyTreatment 後：血型", e); }
        }
    }
}
