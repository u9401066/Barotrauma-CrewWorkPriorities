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
        /// ("急救不空轉", "血型"…): the binding report keeps one record per old body (the merged patch's key + "|body", owner the
        /// body's module), so a merged registration lists under its old modules. Harmony still applies one patch: a failure
        /// turns every body off together and records every body as failed (Ref R6, R71: one Harmony patch
        /// cannot fail per body). 2.22.10 recheck 3 (r3b-2): the missing target still counts once on the merged module
        /// (<see cref="Module.Failed"/>); each body's record names its body in the words and the merged module as
        /// <see cref="Binding.Via"/>, so the live check counts the call once and the red lines differ per body.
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
                Records(bindingName, RecordKey(bindingName, host, prefix, postfix, transpiler, finalizer), bodies, false,
                    $"{Bindings.MissingWords}，遊戲版本不同？）→ 停用：", Hooks(prefix, postfix, transpiler, finalizer));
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
                Records(bindingName, RecordKey(bindingName, host, prefix, postfix, transpiler, finalizer), bodies, false,
                    $"（Harmony 裝不上：{e.GetType().Name}）→ 停用：", $"{Hooks(prefix, postfix, transpiler, finalizer)}，以及它還沒裝的補丁");
                throw;
            }
            Applied++;
            Records(bindingName, RecordKey(bindingName, host, prefix, postfix, transpiler, finalizer), bodies, true, null, null);
            CompatReport.Record(target, Current?.Name);
        }

        /// <summary>
        /// 2.22.10 (SPEC-2.22.10 §3.9, D-10.13): the binding records of one patch call: one under the current module without
        /// <paramref name="bodies"/>; with them, one per old body (key + "|" + body, owner the body), all with the same result,
        /// so the report lists a merged patch under its old modules (17 records, not 8 under 「醫療補丁」).
        /// A failure's words are <paramref name="cause"/> + what is off + "的 " + <paramref name="off"/>; 2.22.10 recheck 3
        /// (r3b-2): a body's words name the body (with the merged module) and its record carries the merged module as
        /// <see cref="Binding.Via"/>, so one red line per body says which feature lost what, not the same line three times.
        /// Recheck 4 (r4a-1): each body's record also carries the call's key (<see cref="Binding.Call"/>), the live check's count.
        /// </summary>
        private void Records(string bindingName, string key, string[] bodies, bool ok, string cause, string off)
        {
            string here = Current?.Name;
            if (bodies == null || bodies.Length == 0)
            {
                Bindings.Record(bindingName, BindingKind.Patch, here, ok, Words(cause, here ?? "此功能", off), key);
                return;
            }
            foreach (var body in bodies)
            {
                if (string.IsNullOrEmpty(body)) { continue; }
                Bindings.Record(bindingName, BindingKind.Patch, body, ok, Words(cause, $"{body}（{here ?? "合併補丁"}裡的部分）", off), key + "|" + body, here, key);
            }
        }

        /// <summary>A failure's words ("（找不到，遊戲版本不同？）→ 停用：急救規則的 ActPrefix（前置）"); null when it held.</summary>
        private static string Words(string cause, string what, string off) => cause == null ? null : $"{cause}{what}的 {off}";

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
