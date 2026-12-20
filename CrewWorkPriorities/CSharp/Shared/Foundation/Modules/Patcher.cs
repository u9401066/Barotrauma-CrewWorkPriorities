using Barotrauma;
using HarmonyLib;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>Applies one module's patches; a method missing in this game version only disables that patch.</summary>
    internal sealed class Patcher
    {
        internal const string HarmonyId = "com.local.crewworkpriorities";

        // Several of our patches on one vanilla method: an explicit order, whichever registers first.
        internal const int First = HarmonyLib.Priority.High;
        internal const int Middle = HarmonyLib.Priority.Normal;
        internal const int Last = HarmonyLib.Priority.Low;

        private readonly Harmony harmony;
        public Module Current;
        /// <summary>2.22.3: how many patches this patcher put on (the master gate's line).</summary>
        public int Applied { get; private set; }

        public Patcher(Harmony harmony) { this.harmony = harmony; }

        /// <summary>
        /// <paramref name="priority"/>: Harmony's order among several patches on one method (higher runs first),
        /// so the order doesn't depend on which module registers first. <paramref name="method"/> ".ctor" (written as
        /// that literal, so the patch list can read it) is the constructor with <paramref name="args"/>.
        /// <paramref name="finalizer"/> (2.21.0): runs after the original and every postfix, also when the original threw
        /// (a finalizer returning nothing lets the exception go on), with the same priority.
        /// <paramref name="bodies"/> (2.22.10 C0, SPEC-2.22.10 §3.9, D-10.13): the old modules whose bodies a merged patch runs
        /// ("急救不空轉", "血型"…), so the binding report can keep one record per old body; C0 records as before (one record
        /// per call) and K1 records per body. Harmony still applies one patch: a failure turns every body off together.
        /// </summary>
        public void Patch(Type type, string method, Type host, string prefix = null, string postfix = null, Type[] args = null,
            string transpiler = null, int priority = HarmonyLib.Priority.Normal, string finalizer = null, string[] bodies = null)
        {
            MethodBase target = method == ".ctor" ? AccessTools.Constructor(type, args) : AccessTools.Method(type, method, args);
            // 2.22.0: every target is recorded for the load-time binding report (Bindings), bound or not; records only.
            string bindingName = BindingName(type, method, args);
            if (target == null)
            {
                if (Current != null) { Current.Failed++; }
                Log.Line($"[CWP] 找不到 {type.Name}.{method}，{Current?.Name ?? "此"}功能的這部分停用（遊戲版本不同？）", Color.Orange);
                Bindings.Record(bindingName, BindingKind.Patch, Current?.Name, false,
                    $"{Bindings.MissingWords}，遊戲版本不同？）→ 停用：{Current?.Name ?? "此功能"}的 {Hooks(prefix, postfix, transpiler, finalizer)}",
                    RecordKey(bindingName, host, prefix, postfix, transpiler, finalizer));
                return;
            }
            HarmonyMethod Make(string name) => name == null ? null : new HarmonyMethod(host, name) { priority = priority };
            try
            {
                // ilmanipulator named too: with only the four, the compiler picks Harmony's obsolete overload.
                harmony.Patch(target, prefix: Make(prefix), postfix: Make(postfix), transpiler: Make(transpiler), finalizer: Make(finalizer), ilmanipulator: null);
            }
            catch (Exception e)
            {
                // Recorded, then thrown on as before: Modules.PatchAll counts it on the module and skips the module's other patches.
                Bindings.Record(bindingName, BindingKind.Patch, Current?.Name, false,
                    $"（Harmony 裝不上：{e.GetType().Name}）→ 停用：{Current?.Name ?? "此功能"}的 {Hooks(prefix, postfix, transpiler, finalizer)}，以及它還沒裝的補丁",
                    RecordKey(bindingName, host, prefix, postfix, transpiler, finalizer));
                throw;
            }
            Applied++;
            Bindings.Record(bindingName, BindingKind.Patch, Current?.Name, true, null, RecordKey(bindingName, host, prefix, postfix, transpiler, finalizer));
            CompatReport.Record(target, Current?.Name);
        }

        /// <summary>
        /// 2.22.3 C0 (§3.7): a patch's identity for the binding report (target with its arguments, host, hooks, kind), so the
        /// master gate's re-patch replaces its record instead of adding a second one.
        /// </summary>
        private static string RecordKey(string bindingName, Type host, string prefix, string postfix, string transpiler, string finalizer) =>
            $"{bindingName}|{host?.FullName}|{prefix}|{postfix}|{transpiler}|{finalizer}|{BindingKind.Patch}";

        /// <summary>2.22.3 (§3.7, §8.3): how many vanilla methods carry a patch of CWP's own Harmony id now (the master gate's self-check).</summary>
        internal static int OwnPatchedMethods()
        {
            int n = 0;
            foreach (var method in Harmony.GetAllPatchedMethods())
            {
                if (Harmony.GetPatchInfo(method)?.Owners.Contains(HarmonyId) == true) { n++; }
            }
            return n;
        }

        /// <summary>A patch target's name for the binding report ("Item.ApplyTreatment(Character, Character, Limb)" when the overload is named).</summary>
        internal static string BindingName(Type type, string method, Type[] args) =>
            $"{type?.Name}.{method}{(args == null ? "" : $"({string.Join(", ", args.Select(a => a?.Name))})")}";

        /// <summary>The patch methods in words, for what a missing target switches off ("FixLeaksValidPostfix（後置）").</summary>
        private static string Hooks(string prefix, string postfix, string transpiler, string finalizer)
        {
            var parts = new List<string>();
            if (prefix != null) { parts.Add($"{prefix}（前置）"); }
            if (postfix != null) { parts.Add($"{postfix}（後置）"); }
            if (transpiler != null) { parts.Add($"{transpiler}（改寫）"); }
            if (finalizer != null) { parts.Add($"{finalizer}（收尾）"); }
            return parts.Count == 0 ? "補丁" : string.Join("、", parts);
        }
    }
}
