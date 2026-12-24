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
    /// and its switch is on (2.22.10: a code adapter's core facts, what the mod's loaded code brings, at every load whatever
    /// the switch), and one detail line each ("[CWP 整合] …") whenever the set of lines changes.
    /// </summary>
    internal static class Integrations
    {
        /// <summary>Code adapters by key (2.22.2: Neurotrauma, Enhanced Armaments, HaloWeapons). An adapter without code is data-only.</summary>
        private static readonly Dictionary<string, Func<DataAdapter, IIntegration>> Code = new Dictionary<string, Func<DataAdapter, IIntegration>>(StringComparer.Ordinal)
        {
            ["neurotrauma"] = d => new NeurotraumaAdapter(d),
            ["enhancedarmaments"] = d => new EnhancedArmaments(d),
            ["haloweapons"] = d => new HaloWeapons(d),
            // 2.22.7 (K4, SPEC-2.22.7 §3.10, H1): the station's machinery and pests, declared to HomeFacts.
            ["homeandharbor"] = d => new HomeAndHarbor(d),
        };

        /// <summary>The adapters of the last load.</summary>
        private static readonly List<IIntegration> all = new List<IIntegration>();
        /// <summary>The lines printed last (printed again only when they change).</summary>
        private static string printed = "";

        /// <summary>The adapters of the last load.</summary>
        public static IReadOnlyList<IIntegration> All => all;

        /// <summary>The module: detection and declaration at each round start (no hook, no patch).</summary>
        internal static Module Register()
        {
            CompatReport.Extra = CompatLines;
            return new Module("整合")
            {
                Reset = Load,
            };
        }

        /// <summary>For cwp_compat: every enabled mod's adapter fixes and "未修" entries (§24.4), and the declared facts.</summary>
        internal static string CompatLines()
        {
            var lines = new List<string> { $"[CWP 整合] 轉接 {all.Count} 個；修正與未修：" };
            foreach (var integration in all)
            {
                // 2.22.2 review fix: an adapter whose mod isn't enabled lists nothing (no "未修" for a mod that isn't there).
                bool found;
                try { found = integration.Detect().Found; }
                catch (Exception e) { ModLog.Error($"整合 {integration.Key}", e); continue; }
                if (!found) { continue; }
                IEnumerable<ContentFix> fixes;
                try { fixes = integration.Fixes()?.ToList() ?? new List<ContentFix>(); }
                catch (Exception e) { ModLog.Error($"整合 {integration.Key}", e); continue; }
                foreach (var fix in fixes)
                {
                    string state = fix.Apply == null ? "未修" : Fixes.AdapterOn(integration.Key) ? $"已修 {fix.Applied} 次" : "關閉";
                    lines.Add($"  {integration.Key}｜{fix.Id}｜{state}｜{fix.Reason}（開關 <Integrations {(fix.Switch.Length > 0 ? fix.Switch : integration.Key)}>）");
                }
            }
            if (lines.Count == 1) { lines.Add("  沒有"); }
            lines.Add($"  已宣告：用藥修正 {TreatmentFacts.Count}、物品角色 {ItemRoles.Count}、危險源 {HazardEmitters.Count}、傷勢別名 {AfflictionAliases.Count}、能力 {Capabilities.Count}");
            return string.Join("\n", lines);
        }

        /// <summary>
        /// 2.22.2 review (consistency-4): the facts declared again mid-round, after a settings reload or cwp_board legacy (the
        /// switches are read when the facts are declared, so a fact of a switched-off adapter stayed until the next round).
        /// </summary>
        internal static void Redeclare()
        {
            try { Load(); }
            catch (Exception e) { ModLog.Error("整合", e); }
        }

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
                lines.Add(LineOf(integration, adapter.DisplayName, Core(integration)));
            }
            string text = string.Join("\n", lines);
            if (text == printed) { return; }
            printed = text;
            foreach (var line in lines) { Log.Detail(LogArea.Safety, line, Color.LightGreen); }
        }

        /// <summary>
        /// 2.22.10 (SPEC-2.22.10 §3.10, D-10.11): a code adapter's core facts (what the mod's loaded code brings), declared at
        /// every load before the switch is read and whatever the detection says (the bridge's own test decides); how many
        /// capabilities it declared.
        /// </summary>
        private static int Core(IIntegration integration)
        {
            if (integration is not CodeAdapter code) { return 0; }
            var core = new Facts();
            try { code.DeclareCore(core); }
            catch (Exception e) { ModLog.Error($"整合 {integration.Key}", e); }
            return core.CapabilitiesDeclared;
        }

        /// <summary>
        /// Detects one adapter, declares its facts when enabled and switched on, and returns its load line (with the core
        /// capabilities <paramref name="core"/> already declared, said in both cases).
        /// </summary>
        private static string LineOf(IIntegration integration, string displayName, int core)
        {
            Detection found;
            try { found = integration.Detect(); }
            catch (Exception e) { ModLog.Error($"整合 {integration.Key}", e); return $"[CWP 整合] {displayName}：偵測出錯"; }
            if (!found.Found) { return $"[CWP 整合] {displayName}：沒有啟用"; }
            string head = $"[CWP 整合] {found.Name}{(found.Version.Length > 0 ? " " + found.Version : "")}{(found.Id.Length > 0 ? $"（{found.Id}）" : "")}";
            string coreWords = core > 0 ? $"｜核心能力 {core}（不受開關影響）" : "";
            if (!Fixes.AdapterOn(integration.Key)) { return head + "：啟用｜轉接關（<Integrations " + integration.Key + "=\"false\">）" + coreWords; }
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
            return head + $"：啟用｜事實：{FactWords(facts)}{coreWords}｜修正：{fixes}｜未修：{open}{(open > 0 ? "（見 cwp_compat）" : "")}";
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
            if (f.Home > 0) { parts.Add($"母港事實 {f.Home}"); }
            return parts.Count > 0 ? string.Join("、", parts) : "沒有";
        }
    }
}
