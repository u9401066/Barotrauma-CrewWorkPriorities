using Barotrauma;
using HarmonyLib;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Runs the features without knowing them: installs their patches, clears them between rounds and gives each its turn
    /// per bot, one failing doesn't stop the others. Which features there are, and in which order: App/ModuleList.cs.
    /// </summary>
    internal static class Modules
    {
        /// <summary>Every feature; the per-bot hooks run in this order.</summary>
        public static IReadOnlyList<Module> All { get; private set; } = Array.Empty<Module>();

        /// <summary>Once, before anything else here.</summary>
        public static void Use(IReadOnlyList<Module> modules) => All = modules;

        public static void PatchAll(Harmony harmony)
        {
            var patcher = new Patcher(harmony);
            foreach (var module in All)
            {
                if (module.Patches == null) { continue; }
                patcher.Current = module;
                try { module.Patches(patcher); }
                catch (Exception e) { Fail(module, "安裝", e); }
            }
            patcher.Current = null;
        }

        public static void ResetAll()
        {
            foreach (var module in All)
            {
                if (module.Reset == null) { continue; }
                try { module.Reset(); }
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
