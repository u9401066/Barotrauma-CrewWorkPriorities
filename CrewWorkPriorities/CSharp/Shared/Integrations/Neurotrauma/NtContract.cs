using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 相容檢查 (2.20.1): what CWP expects of Neurotrauma, checked when a round starts and said loudly ("[CWP 相容] …").
    /// <see cref="NtBridge"/> reads Neurotrauma by reflection and reads "empty" when a member is gone, and medical.xml and the
    /// vital signs name its afflictions and items by id: after an update of Neurotrauma (2.0.14h1 to 2.0.18 came through
    /// Steam minutes before a session) a renamed member or id would leave the medic knowing nothing, without a word.
    /// Checked: the plugin is loaded when its package is enabled; every reflected type, member, method and constructor;
    /// that its tables aren't empty; the settings CWP reads; the ids of the vital signs; medical.xml's ids. The version
    /// CWP was last checked against is <see cref="Tested"/>; a newer one is said once, as a note.
    /// </summary>
    internal static class NtContract
    {
        /// <summary>The mod's name in CWP's lines (2.22.2 §24.5: only the adapter names the mod; lint R26).</summary>
        internal const string ModName = "Neurotrauma";
        /// <summary>The Neurotrauma CS version medical.xml and the vital signs were last checked against.</summary>
        internal const string Tested = "2.1.0"; // 2.21.1: medical.xml and the vital signs checked against Neurotrauma CS 2.1.0
        private static readonly string[] Packages = { "Neurotrauma CS", "Neurotrauma" };
        private static readonly string[] SettingsRead = { "NT_disableBotAlgorithms", "NT_OpenCloseTamponade", "NT_HardmodeAorticRupture" };
        private static bool said;
        /// <summary>
        /// 2.22.0: what the last <see cref="Problems"/> looked at, each with what is lost when it is gone (null: there), for the
        /// binding report (<see cref="Bindings"/>, kind Contract); recorded once a round by <see cref="Once"/>. Records only.
        /// </summary>
        private static readonly List<(string Name, string Cost)> probed = new List<(string, string)>();

        /// <summary>Round start: the contract is said again, and its bindings are probed again (the last round's are forgotten).</summary>
        internal static void Reset()
        {
            said = false;
            Bindings.Forget(BindingKind.Contract);
        }

        /// <summary>The enabled package's version ("?": none of that name).</summary>
        internal static string PackageVersion() =>
            ContentPackageManager.EnabledPackages.All.FirstOrDefault(p => Packages.Contains(p.Name))?.ModVersion ?? "?";

        /// <summary>What is wrong, each with what it costs (empty: all as expected).</summary>
        internal static List<string> Problems(out int checkedCount)
        {
            var problems = new List<string>();
            checkedCount = 0;
            probed.Clear();
            bool enabled = Config.AnyEnabled(string.Join(",", Packages));
            if (!NtBridge.Present)
            {
                if (enabled)
                {
                    problems.Add("套件啟用了，但找不到它的程式（Neurotrauma.dll 沒載入；LuaCs 的 C# 沒開？）→ 生命徵象、開刀、血庫都不動作，急救只照 medical.xml 與物品自己的宣告");
                    probed.Add(("Neurotrauma.dll", "生命徵象、開刀、血庫都不動作"));
                }
                return problems;
            }
            foreach (var (member, cost) in NtBridge.Probe())
            {
                checkedCount++;
                probed.Add((member, cost));
                if (cost != null) { problems.Add($"找不到 {member} → {cost}"); }
            }
            foreach (var key in SettingsRead)
            {
                checkedCount++;
                bool missing = NtBridge.Setting(key) == null;
                probed.Add(($"設定 {key}", missing ? "當成關閉" : null));
                if (missing) { problems.Add($"沒有設定 {key} → 當成關閉"); }
            }
            var signs = Missing(Triage.SignIds, id => AfflictionPrefab.Prefabs.ContainsKey(id.ToIdentifier()));
            checkedCount += Triage.SignIds.Count();
            if (signs.Count > 0) { problems.Add($"生命徵象用的病症不存在：{string.Join("、", signs)} → 那幾項徵象永遠是 0"); }
            var table = MedicalKnowledge.TableWarnings.Where(w => w.Contains("沒有病症") || w.Contains("沒有物品")).ToList();
            if (table.Count > 0) { problems.Add($"medical.xml 有 {table.Count} 個 ID 在現在的模組裡找不到（{string.Join("；", table.Take(4))}{(table.Count > 4 ? "…" : "")}）→ 那些條目沒有作用，cwp_medical 列出全部"); }
            return problems;
        }

        /// <summary>Those of <paramref name="wanted"/> that <paramref name="has"/> doesn't know (pure).</summary>
        internal static List<string> Missing(IEnumerable<string> wanted, Func<string, bool> has) => wanted.Where(id => !has(id)).Distinct().ToList();

        /// <summary>Newer than what CWP was checked against (pure; numbers compared part by part, a suffix such as "h1" ignored).</summary>
        internal static bool Newer(string version, string tested)
        {
            int[] Parts(string v) => (v ?? "").Split('.').Select(p => int.TryParse(new string(p.TakeWhile(char.IsDigit).ToArray()), out int n) ? n : 0).ToArray();
            int[] a = Parts(version), b = Parts(tested);
            for (int i = 0; i < Math.Max(a.Length, b.Length); i++)
            {
                int x = i < a.Length ? a[i] : 0, y = i < b.Length ? b[i] : 0;
                if (x != y) { return x > y; }
            }
            return false;
        }

        /// <summary>The lines for the console and cwp_medical.</summary>
        internal static List<string> Report(out bool bad)
        {
            var lines = new List<string>();
            var problems = Problems(out int count);
            bad = problems.Count > 0;
            if (!NtBridge.Present && !bad) { return lines; }
            string version = PackageVersion();
            foreach (var p in problems) { lines.Add($"[CWP 相容] Neurotrauma {version}：{p}"); }
            if (!bad) { lines.Add($"[CWP 相容] Neurotrauma {version}：CWP 讀它的介面、設定和用到的病症／物品 ID 共 {count} 項都對得上（CWP 核對到 {Tested}）"); }
            if (Newer(version, Tested)) { lines.Add($"[CWP 相容] Neurotrauma {version} 比 CWP 核對過的 {Tested} 新：medical.xml 裡的數值（技能、門檻、藥效）可能已經不同，醫療行為怪怪的請回報"); }
            return lines;
        }

        /// <summary>Once per round, from the first bot tick (everything is loaded and registered by then).</summary>
        internal static void Once()
        {
            if (said || !Config.IsAuthority) { return; }
            said = true;
            try
            {
                var lines = Report(out bool bad);
                RecordBindings();
                foreach (var line in lines) { if (bad) { Log.Line(line, Color.Red); } else { bool newer = line.Contains("比 CWP 核對過"); Log.News(LogArea.Safety, newer ? "nt.newer" : "nt", line, newer ? Color.Orange : Color.LightGreen); } }
                // Each failure is one of the lines just printed ("找不到 … →", "沒有設定 … →"): not printed again by the report.
                Bindings.MarkSaid(BindingKind.Contract);
            }
            catch (Exception e) { ModLog.Error("NtContract", e); }
        }

        /// <summary>2.22.0: this round's probe into the binding report (kind Contract), replacing the last round's. Records only.</summary>
        private static void RecordBindings()
        {
            Bindings.Forget(BindingKind.Contract);
            foreach (var (name, cost) in probed)
            {
                Bindings.Record(name, BindingKind.Contract, "Neurotrauma 急救", cost == null, cost == null ? null : $"（找不到）→ {cost}");
            }
        }
    }
}
