using Barotrauma;
using HarmonyLib;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Runs the features without knowing them: installs their patches, starts every round with them and gives each its turn
    /// per bot, one failing doesn't stop the others. Which features there are, and in which order: App/ModuleList.cs.
    /// </summary>
    internal static class Modules
    {
        /// <summary>Every feature; the per-bot hooks run in this order.</summary>
        public static IReadOnlyList<Module> All { get; private set; } = Array.Empty<Module>();

        /// <summary>2.22.6 C0: the modules by name (built in <see cref="Use"/>; <see cref="Patched"/> asks it from patch bodies).</summary>
        private static Dictionary<string, Module> byName = new Dictionary<string, Module>(StringComparer.Ordinal);

        /// <summary>Once, before anything else here.</summary>
        public static void Use(IReadOnlyList<Module> modules)
        {
            All = modules;
            var names = new Dictionary<string, Module>(StringComparer.Ordinal);
            foreach (var m in modules) { names.TryAdd(m.Name, m); }
            byName = names;
        }

        /// <summary>
        /// 2.22.6 C0 (SPEC-2.22.6 §3.9 rule 2): the module named <paramref name="module"/> would be patched now: the last
        /// <see cref="PatchAll"/> pass that took it ran its Patches without a throw, and the master gate has not removed it
        /// (gated: only <see cref="Module.KeepWhenDisabled"/> ones). A merged patch runs an old module's body only then, so a
        /// body whose module failed to install, or that the gate took off, stays off. Unknown name: false. No allocation.
        /// 2.22.10 (SPEC-2.22.10 §3.9, D-10.12): a module without patches of its own (every body moved into a merged patch, as
        /// 「醫療補丁」's old modules) counts as installed while the master gate is open, so its merged bodies run; the
        /// workaround in RescuePatches.OwnerOn becomes this call alone (K2).
        /// </summary>
        internal static bool Patched(string module) =>
            module != null && byName.TryGetValue(module, out var m) && (m.Patches == null ? !Gated : m.Installed && (!Gated || m.KeepWhenDisabled));

        /// <summary>
        /// 2.22.3 C0 (§3.7): the master gate removed CWP's patches for this round (enabled="false"); only the modules that
        /// <see cref="Module.KeepWhenDisabled"/> are patched. Set by the plugin's round gate.
        /// </summary>
        public static bool Gated { get; set; }

        /// <summary>
        /// Installs the modules' patches (2.22.3: only those <paramref name="only"/> accepts; null: every one) and returns how
        /// many patches went on. A module patched again counts its missing targets afresh.
        /// </summary>
        public static int PatchAll(Harmony harmony, Func<Module, bool> only = null)
        {
            var patcher = new Patcher(harmony);
            foreach (var module in All)
            {
                if (module.Patches == null || (only != null && !only(module))) { continue; }
                module.Failed = 0;
                module.Installed = false;
                patcher.Current = module;
                try
                {
                    module.Patches(patcher);
                    module.Installed = true;
                }
                catch (Exception e) { Fail(module, "安裝", e); }
            }
            patcher.Current = null;
            return patcher.Applied;
        }

        /// <summary>
        /// A round starts (LuaCs's "roundStart": vanilla has made the level, the subs and the crew): the modules let go of the last
        /// round on its own state, the crew gets a new state, and the modules begin on that. The order is the meaning: what a
        /// Release puts into the round's state is lost, and a Begin finds nothing of the last round. Whether that one ever ended
        /// makes no difference.
        /// </summary>
        public static void NewRound()
        {
            LetGo();
            Crews.NewRound();
            Each(m => m.Begin);
        }

        /// <summary>
        /// The last round goes: what its state holds outside itself, then what is there once for every crew. Also when CWP is
        /// unloaded, and then nothing comes after it.
        /// </summary>
        public static void LetGo()
        {
            Each(m => m.Release);
            Each(m => m.Reset);
        }

        /// <summary>One step of the round's start, for every module that has it, in order; one failing doesn't stop the others.</summary>
        private static void Each(Func<Module, Action> step)
        {
            foreach (var module in All)
            {
                try { step(module)?.Invoke(); }
                catch (Exception e) { Fail(module, "重置", e); }
            }
        }

        /// <summary>Every module's per-bot hook, in order; one failing doesn't stop the others.</summary>
        public static void Tick(AIObjectiveManager manager, Character character)
        {
            foreach (var module in All)
            {
                if (module.Tick == null) { continue; }
                long started = Perf.Begin();
                try { module.Tick(manager, character); }
                catch (Exception e) { Fail(module, "更新", e); }
                Perf.End(module.Time, started);
            }
            Perf.Update();
        }

        /// <summary>
        /// A module's hook threw: counted on the module (cwp_status) and, 2.21.1 (1b), in ModLog's table of call sites
        /// ("模組「…」更新"), which prints the first three and every 100th with the top of the stack and notes it in the audit.
        /// </summary>
        private static void Fail(Module module, string stage, Exception e)
        {
            module.Errors++;
            module.LastError = e.Message;
            ModLog.Report($"模組「{module.Name}」{stage}", e, null);
        }

        /// <summary>For cwp_status: modules with errors or patches missing in this game version.</summary>
        public static string Summary()
        {
            var trouble = All.Where(m => m.Errors > 0 || m.Failed > 0).ToList();
            if (trouble.Count == 0) { return $"模組：{All.Count} 個，都正常"; }
            return $"模組：{All.Count} 個｜有狀況：" + string.Join("、", trouble.Select(m =>
                $"{m.Name}（{(m.Errors > 0 ? $"錯誤 {m.Errors} 次：{m.LastError}" : "")}{(m.Failed > 0 ? $"{(m.Errors > 0 ? "，" : "")}{m.Failed} 個補丁找不到" : "")}）"));
        }
    }
}
