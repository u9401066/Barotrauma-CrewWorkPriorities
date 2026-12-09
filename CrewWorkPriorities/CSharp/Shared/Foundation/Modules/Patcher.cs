using Barotrauma;
using HarmonyLib;
using Microsoft.Xna.Framework;
using System;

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

        public Patcher(Harmony harmony) { this.harmony = harmony; }

        /// <summary>
        /// <paramref name="priority"/>: Harmony's order among several patches on one method (higher runs first),
        /// so the order doesn't depend on which module registers first. <paramref name="method"/> ".ctor" (written as
        /// that literal, so the patch list can read it) is the constructor with <paramref name="args"/>.
        /// <paramref name="finalizer"/> (2.21.0): runs after the original and every postfix, also when the original threw
        /// (a finalizer returning nothing lets the exception go on), with the same priority.
        /// </summary>
        public void Patch(Type type, string method, Type host, string prefix = null, string postfix = null, Type[] args = null,
            string transpiler = null, int priority = HarmonyLib.Priority.Normal, string finalizer = null)
        {
            MethodBase target = method == ".ctor" ? AccessTools.Constructor(type, args) : AccessTools.Method(type, method, args);
            if (target == null)
            {
                if (Current != null) { Current.Failed++; }
                DebugConsole.NewMessage($"[CWP] 找不到 {type.Name}.{method}，{Current?.Name ?? "此"}功能的這部分停用（遊戲版本不同？）", Color.Orange);
                return;
            }
            HarmonyMethod Make(string name) => name == null ? null : new HarmonyMethod(host, name) { priority = priority };
            // ilmanipulator named too: with only the four, the compiler picks Harmony's obsolete overload.
            harmony.Patch(target, prefix: Make(prefix), postfix: Make(postfix), transpiler: Make(transpiler), finalizer: Make(finalizer), ilmanipulator: null);
            CompatReport.Record(target, Current?.Name);
        }
    }
}
