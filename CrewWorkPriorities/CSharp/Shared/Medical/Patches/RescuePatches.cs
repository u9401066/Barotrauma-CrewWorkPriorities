// 2.22.6 K2 (SPEC-2.22.6 §3.9 P1, rules 1-5): the medical patch diet. The thirteen CWP registrations on AIObjectiveRescue (six
// methods) become one merged patch per method here, the four on Item.ApplyTreatment become two (TreatPatches.cs); one module,
// 「醫療補丁」. Behaviour-equal by construction: each merged prefix calls the old prefixes, each merged postfix the old postfixes,
// in the exact order Harmony ran them at 2.22.5 (priority, then registration index = App/ModuleList.cs order, then the order
// inside a module's Patches), every prefix runs and the merged prefix returns the AND (HarmonyX 2.16
// HarmonyManipulator.WritePrefixes: every prefix is called, runOriginal &= its result; Ref R6, R71), every postfix runs
// whatever the prefixes returned. Each old body runs only while its old module would be patched now (Modules.Patched; see
// OwnerOn for a module left without patches) and inside its own try/catch. The order per method, as registered at d0fffd7:
//   Act(float)            prefixes: FirstAidRules.RescueHeldPrefix (High 600), Surgery.RescueActPrefix (Normal 400),
//                         BuddyAid.ToAirPrefix (Low 200); postfix: FirstAidRules.RescueHeldPostfix (High)   -> merged at High
//   GetPriority()         prefix: RearAid.RescuePriorityPrefix (Normal); postfixes: FirstAidRules.RescuePriorityPostfix (Normal,
//                         急救規則 registers before 病床與手術), Surgery.RescuePriorityPostfix (Low)        -> merged at Normal
//   GiveTreatment(float)  prefix: Resuscitation.GiveTreatmentPrefix (High); postfixes: Resuscitation.GiveTreatmentPostfix (High),
//                         Surgery.GiveTreatmentPostfix (Normal)                                              -> merged at High
//   OnAbandon()           postfixes: Resuscitation.RescueAbandonPostfix (Normal, 急救規則), RescueGate.AbandonPostfix
//                         (Normal, 急救不空轉 registers after it)                                             -> merged at Normal
//   CheckObjectiveState() prefix: FirstAidRules.RescueDonePrefix (Normal); postfix: MedicalKnowledge.RescueDonePostfix (Normal)
//   ApplyTreatment(..)    postfix: Resuscitation.ApplyTreatmentPostfix (Normal)
// No other mod patches AIObjectiveRescue (SPEC-2.22.6 F25: grep of the 78 installed mods); the live check 醫藥 (c) says so at
// once if one ever does inside a merged span (RescuePatches.Spans.cs).
using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 醫療補丁 (2.22.6, SPEC-2.22.6 §3.9): one merged Harmony patch per vanilla method of first aid, calling the old features'
    /// patch bodies in their old order. The features keep their bodies and their rules; only where Harmony calls them changed.
    /// </summary>
    internal static partial class RescuePatches
    {
        /// <summary>The module: both merged classes' patches (this one's and <see cref="TreatPatches"/>'), and the memo's round reset.</summary>
        internal static Module Register() => new Module("醫療補丁")
        {
            Reset = Reset,
            Patches = p =>
            {
                Resolve(true);
                // 2.22.10 (SPEC-2.22.10 §3.9, D-10.13): each merged patch names its old bodies' modules (the 17 registrations of
                // 2.22.5 listed in the header), so the binding report keeps one record per old body under its old module.
                // Harmony still applies one patch per call: a failure turns every body on that method off together (Ref R6, R71).
                p.Patch(typeof(AIObjectiveRescue), "Act", typeof(RescuePatches), prefix: nameof(ActPrefix), postfix: nameof(ActPostfix),
                    args: new[] { typeof(float) }, priority: Patcher.First, bodies: Bodies(Owner.FirstAid, Owner.Surgery, Owner.Buddy));
                p.Patch(typeof(AIObjectiveRescue), "GetPriority", typeof(RescuePatches), prefix: nameof(PriorityPrefix), postfix: nameof(PriorityPostfix),
                    bodies: Bodies(Owner.Rear, Owner.FirstAid, Owner.Surgery));
                p.Patch(typeof(AIObjectiveRescue), "GiveTreatment", typeof(RescuePatches), prefix: nameof(GivePrefix), postfix: nameof(GivePostfix),
                    args: new[] { typeof(float) }, priority: Patcher.First, bodies: Bodies(Owner.FirstAid, Owner.Surgery));
                p.Patch(typeof(AIObjectiveRescue), nameof(AIObjectiveRescue.OnAbandon), typeof(RescuePatches), postfix: nameof(AbandonPostfix),
                    bodies: Bodies(Owner.FirstAid, Owner.Gate));
                p.Patch(typeof(AIObjectiveRescue), "CheckObjectiveState", typeof(RescuePatches), prefix: nameof(DonePrefix), postfix: nameof(DonePostfix),
                    bodies: Bodies(Owner.FirstAid, Owner.Knowledge));
                p.Patch(typeof(AIObjectiveRescue), nameof(AIObjectiveRescue.ApplyTreatment), typeof(RescuePatches), postfix: nameof(AppliedPostfix),
                    bodies: Bodies(Owner.FirstAid));
                // Item.ApplyTreatment: Efficacy, NeurotraumaCare's limb and BloodBank at VeryHigh (the highest of theirs), BloodTypes at
                // Normal, where Neurotrauma's and LuaCs's own prefixes are (TreatPatches.cs).
                p.Patch(typeof(Item), nameof(Item.ApplyTreatment), typeof(TreatPatches), prefix: nameof(TreatPatches.FirstPrefix), postfix: nameof(TreatPatches.FirstPostfix),
                    args: new[] { typeof(Character), typeof(Character), typeof(Limb) }, priority: HarmonyLib.Priority.VeryHigh,
                    bodies: Bodies(Owner.Efficacy, Owner.NtCare, Owner.Bank));
                p.Patch(typeof(Item), nameof(Item.ApplyTreatment), typeof(TreatPatches), prefix: nameof(TreatPatches.TypesPrefix), postfix: nameof(TreatPatches.TypesPostfix),
                    args: new[] { typeof(Character), typeof(Character), typeof(Limb) }, bodies: Bodies(Owner.Types));
            }
        };

        /// <summary>2.22.10 (§3.9): the old modules' names of these owners, for one merged patch's binding records (install time only).</summary>
        private static string[] Bodies(params Owner[] of)
        {
            var names = new string[of.Length];
            for (int i = 0; i < of.Length; i++) { names[i] = OwnerNames[(int)of[i]]; }
            return names;
        }

        /// <summary>The features whose patch bodies were merged here (their Module names in <see cref="OwnerNames"/>).</summary>
        internal enum Owner : byte
        {
            /// <summary>急救規則: FirstAidRules and Resuscitation.</summary>
            FirstAid,
            /// <summary>急救不空轉: RescueGate.</summary>
            Gate,
            /// <summary>Neurotrauma 急救: NeurotraumaCare's limb prefix.</summary>
            NtCare,
            /// <summary>醫療知識: MedicalKnowledge.</summary>
            Knowledge,
            /// <summary>血型: BloodTypes.</summary>
            Types,
            /// <summary>血庫: BloodBank.</summary>
            Bank,
            /// <summary>病床與手術: Surgery.</summary>
            Surgery,
            /// <summary>後排救護: RearAid.</summary>
            Rear,
            /// <summary>同伴互助: BuddyAid.</summary>
            Buddy,
            /// <summary>無效治療: Efficacy.</summary>
            Efficacy,
        }

        /// <summary>The <see cref="Module.Name"/> of each <see cref="Owner"/> (as each feature's Register() names it).</summary>
        private static readonly string[] OwnerNames = { "急救規則", "急救不空轉", "Neurotrauma 急救", "醫療知識", "血型", "血庫", "病床與手術", "後排救護", "同伴互助", "無效治療" };

        /// <summary>Each owner's module object, found in the module list <see cref="resolvedFrom"/> (null: not there).</summary>
        private static readonly Module[] owners = new Module[OwnerNames.Length];
        /// <summary>The module list <see cref="owners"/> was found in (looked up again when the list changes).</summary>
        private static IReadOnlyList<Module> resolvedFrom;
        /// <summary>The owners missing from the module list (said once per list; the live check 醫藥 (c) lists them).</summary>
        internal static string MissingOwners { get; private set; }

        /// <summary>
        /// The old module's body runs now: its module is in the list, and it would be patched now (<see cref="Modules.Patched"/>:
        /// its last pass ran without a throw and the master gate keeps it; 2.22.10, §3.9, D-10.12: a module whose every patch
        /// moved here has none of its own and counts as installed while not gated, so the old workaround here is gone). No allocation.
        /// </summary>
        internal static bool OwnerOn(Owner owner)
        {
            if (!ReferenceEquals(resolvedFrom, Modules.All)) { Resolve(false); }
            var m = owners[(int)owner];
            return m != null && Modules.Patched(m.Name);
        }

        /// <summary>
        /// Finds the owners' modules in <see cref="Modules.All"/>; a name not found is said once in red (its bodies would
        /// otherwise never run, silently: a renamed module). <paramref name="say"/>: from the install, said again.
        /// </summary>
        private static void Resolve(bool say)
        {
            var all = Modules.All;
            for (int i = 0; i < owners.Length; i++) { owners[i] = null; }
            for (int n = 0; n < all.Count; n++)
            {
                var m = all[n];
                for (int i = 0; i < owners.Length; i++)
                {
                    if (owners[i] == null && string.Equals(m?.Name, OwnerNames[i], StringComparison.Ordinal)) { owners[i] = m; }
                }
            }
            bool fresh = !ReferenceEquals(resolvedFrom, all);
            resolvedFrom = all;
            string missing = null;
            for (int i = 0; i < owners.Length; i++)
            {
                if (owners[i] == null) { missing = missing == null ? OwnerNames[i] : missing + "、" + OwnerNames[i]; }
            }
            MissingOwners = missing;
            if (missing != null && (say || fresh))
            {
                Log.Problem(LogArea.Safety, $"[CWP 醫療補丁] 找不到模組「{missing}」：合併補丁裡它們的部分不會執行（模組改名了？）", Color.Red);
            }
        }

        /// <summary>Round start: the memo of the suitable treatments starts empty.</summary>
        private static void Reset() => MemoSuitable.Reset();

        /// <summary>One old body threw: said and counted as its own patch's error would have been (ModLog), the others go on.</summary>
        private static void Failed(string where, Exception e) => ModLog.Error(where, e);
    }
}
