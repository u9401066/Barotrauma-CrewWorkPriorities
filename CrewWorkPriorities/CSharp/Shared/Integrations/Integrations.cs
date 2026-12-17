// contract 2.22.2 C0 (SPEC-2.22.2-ADDENDUM §24). Owner after fan-out: K1 (code adapters per mod in Integrations/<Mod>/<Mod>.cs,
// registered in Code below; the facts; cwp_compat's listing). The detection table is the data: one
// CrewWorkPriorities/Integrations/<Mod>/integration.xml per adapter (also read by lint R26).
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The integrations (2.22.2 §24): one adapter per other mod, built from its integration.xml (a code adapter when one is
    /// registered for its key, else a data-only adapter), detected at the round start, its facts declared when it is enabled
    /// and its switch is on, and one load line each ("[CWP 整合] …") whenever the set of lines changes.
    /// </summary>
    internal static class Integrations
    {
        /// <summary>Code adapters by key (C0: none; K1 adds them). An adapter without code is data-only.</summary>
        private static readonly Dictionary<string, Func<DataAdapter, IIntegration>> Code = new Dictionary<string, Func<DataAdapter, IIntegration>>(StringComparer.Ordinal);

        /// <summary>The adapters of the last load.</summary>
        private static readonly List<IIntegration> all = new List<IIntegration>();
        /// <summary>The lines printed last (printed again only when they change).</summary>
        private static string printed = "";

        /// <summary>The adapters of the last load.</summary>
        public static IReadOnlyList<IIntegration> All => all;

        /// <summary>The module: detection and declaration at each round start (no hook, no patch).</summary>
        internal static Module Register() => new Module("整合")
        {
            Reset = Load,
        };

        /// <summary>Builds the adapters, detects them, declares the facts of the enabled ones, and prints their lines when they changed.</summary>
        private static void Load()
        {
            all.Clear();
            Facts.ClearAll();
            var lines = new List<string>();
            foreach (var data in IntegrationData.Adapters())
            {
                var adapter = new DataAdapter(data);
                if (adapter.Key.Length == 0) { continue; }
                IIntegration integration = Code.TryGetValue(adapter.Key, out var make) ? make(adapter) : adapter;
                all.Add(integration);
                lines.Add(LineOf(integration, adapter.DisplayName));
            }
            string text = string.Join("\n", lines);
            if (text == printed) { return; }
            printed = text;
            foreach (var line in lines) { Log.Key(LogArea.Safety, line, Color.LightGreen); }
        }

        /// <summary>Detects one adapter, declares its facts when enabled and switched on, and returns its load line.</summary>
        private static string LineOf(IIntegration integration, string displayName)
        {
            Detection found;
            try { found = integration.Detect(); }
            catch (Exception e) { ModLog.Error($"整合 {integration.Key}", e); return $"[CWP 整合] {displayName}：偵測出錯"; }
            if (!found.Found) { return $"[CWP 整合] {displayName}：沒有啟用"; }
            string head = $"[CWP 整合] {found.Name}{(found.Version.Length > 0 ? " " + found.Version : "")}{(found.Id.Length > 0 ? $"（{found.Id}）" : "")}";
            if (!Fixes.AdapterOn(integration.Key)) { return head + "：啟用｜轉接關（<Integrations " + integration.Key + "=\"false\">）"; }
            var facts = new Facts();
            int fixes = 0, open = 0;
            try
            {
                integration.Declare(facts);
                foreach (var fix in integration.Fixes() ?? Enumerable.Empty<ContentFix>())
                {
                    if (fix.Apply == null) { open++; } else { fixes++; }
                }
            }
            catch (Exception e) { ModLog.Error($"整合 {integration.Key}", e); }
            return head + $"：啟用｜事實：{FactWords(facts)}｜修正：{fixes}｜未修：{open}";
        }

        /// <summary>The declared facts in words ("只對自己用 1、物品角色 23"; "沒有").</summary>
        private static string FactWords(Facts f)
        {
            var parts = new List<string>();
            if (f.Treatments > 0) { parts.Add($"用藥修正 {f.Treatments}"); }
            if (f.Roles > 0) { parts.Add($"物品角色 {f.Roles}"); }
            if (f.Emitters > 0) { parts.Add($"危險源 {f.Emitters}"); }
            if (f.Aliases > 0) { parts.Add($"傷勢別名 {f.Aliases}"); }
            if (f.CapabilitiesDeclared > 0) { parts.Add($"能力 {f.CapabilitiesDeclared}"); }
            return parts.Count > 0 ? string.Join("、", parts) : "沒有";
        }
    }
}
