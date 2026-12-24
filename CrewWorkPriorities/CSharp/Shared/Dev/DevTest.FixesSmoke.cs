// 2.21.1 integration: the live check's group for the 2.21.3 fixes, on the loaded content and the installed settings file
// (smoke and edge checks, not the rules again).
using Barotrauma;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The 2.21.1 fixes in this round: the fire's proxy clock sees what explodes in this game's items, the sub alert's
    /// parasite threshold is the loaded affliction's, every switch and number can be turned off from the installed
    /// priorities.xml (2.22.9: the legacy round is retired, so no legacy case).
    /// </summary>
    internal static partial class DevTest
    {
        /// <summary>The live check's group "2.21.3 修正" (cwp:selftest runs the two content checks in FireChecks and KnowingChecks).</summary>
        private static void FixesSmoke()
        {
            FireContentChecks();
            ParasiteContentCheck();
            FixesFileCheck();
        }

        /// <summary>
        /// 2.21.1, the fire's clock, on the loaded content (a smoke check, not the rule again): the items the proxy clock
        /// counts as exploding in a fire are the ones whose data says so (welding fuel and oxygen tanks: OnFire then an
        /// explosion), and a plain tool isn't one; a missing prefab (a mod replaced it) says so instead of passing.
        /// </summary>
        private static void FireContentChecks()
        {
            string Facts(string id)
            {
                if (!ItemPrefab.Prefabs.TryGet(id.ToIdentifier(), out var p)) { return $"{id}:沒載入"; }
                var f = FireFighting.FireFacts(p);
                return $"{id}:{(f.Burns ? "燒" : "-")}{(f.Explodes ? "爆" : "-")}";
            }
            bool Explodes(string id) => ItemPrefab.Prefabs.TryGet(id.ToIdentifier(), out var p) && FireFighting.FireFacts(p).Explodes;
            bool Known(string id) => ItemPrefab.Prefabs.TryGet(id.ToIdentifier(), out _);
            Check("火的代理時鐘（實際內容）：焊接燃料罐、氧氣瓶會在火裡爆；扳手不會",
                Explodes("weldingfueltank") && Explodes("oxygentank") && Known("wrench") && !Explodes("wrench"),
                string.Join("、", new[] { "weldingfueltank", "oxygentank", "wrench" }.Select(Facts)));
        }

        /// <summary>
        /// 2.21.1 (6d', parasite), on the loaded content: the sub alert's threshold for naming the infected is the parasite's
        /// own icon threshold, well past the dormant stage nobody can see (2.21.0: 5 %). Also in the live check.
        /// </summary>
        private static void ParasiteContentCheck()
        {
            bool husk = AfflictionPrefab.Prefabs.TryGet("huskinfection".ToIdentifier(), out var parasite);
            Check("船況通報（實際內容）：畫皮寄生蟲到原版的圖示門檻才說（≥ 50%，不是 5%）",
                husk && parasite.ShowIconToOthersThreshold >= 50f, husk ? $"ShowIconToOthersThreshold {parasite.ShowIconToOthersThreshold:0}" : "huskinfection 沒載入");
        }

        /// <summary>
        /// Every 2.21.1 switch and number is written on its element of the installed priorities.xml: a missing attribute
        /// silently takes its default, so a renamed or forgotten one couldn't be turned off (the typo check only warns about
        /// attributes it doesn't know, not about ones that are missing). The switches that are off are named.
        /// </summary>
        private static void FixesFileCheck()
        {
            string path = Path.Combine(Config.ModDir, "priorities.xml");
            XElement root = null;
            string why = null;
            try
            {
                if (File.Exists(path)) { root = XDocument.Load(path).Root; }
                else { why = $"找不到 {path}"; }
            }
            catch (Exception e) { why = $"{e.GetType().Name}：{e.Message}"; }
            if (root == null)
            {
                Check("2.21.3 修正（設定檔）：讀得到 priorities.xml", false, why ?? "根節點是空的");
                return;
            }
            var missing = new List<string>();
            foreach (var s in Fixes.All)
            {
                if (!HasAttribute(root, s.Section, s.Attr)) { missing.Add($"<{s.Section} {s.Attr}>"); }
            }
            foreach (var n in Fixes.Numbers)
            {
                if (!HasAttribute(root, n.Section, n.Attr)) { missing.Add($"<{n.Section} {n.Attr}>"); }
            }
            var off = Fixes.All.Where(s => !s.Value).Select(s => $"{s.Section} {s.Attr}").ToList();
            string detail = missing.Count > 0
                ? $"沒寫：{string.Join("、", missing.Take(8))}{(missing.Count > 8 ? $" 等 {missing.Count} 個" : "")}"
                : $"開關 {Fixes.All.Count}、數字 {Fixes.Numbers.Count}；關掉的：{(off.Count == 0 ? "沒有" : string.Join("、", off))}";
            Check("2.21.3 修正（設定檔）：每個開關和數字都寫在 priorities.xml 的元素上（可以從檔案關掉）", missing.Count == 0, detail);
            // Edge (2.21.3 A/B/C): every element a switch or number lives on is read and listed on the round-start line
            // (an element left out of Fixes.Sections keeps its defaults whatever the file says).
            var unread = Fixes.All.Select(s => s.Section).Concat(Fixes.Numbers.Select(n => n.Section)).Distinct()
                .Where(s => !Fixes.Sections.Contains(s)).ToList();
            Check($"2.21.3 修正（設定檔）：每個開關的元素都有讀（{string.Join("、", Fixes.Sections)}）", unread.Count == 0,
                unread.Count == 0 ? "" : $"沒讀：{string.Join("、", unread)}");
        }

        /// <summary>The element <paramref name="section"/> (anywhere in the file) has the attribute <paramref name="attr"/> (case ignored, as the reader does).</summary>
        private static bool HasAttribute(XElement root, string section, string attr) =>
            root.DescendantsAndSelf().Any(e => string.Equals(e.Name.LocalName, section, StringComparison.OrdinalIgnoreCase) &&
                e.Attributes().Any(a => string.Equals(a.Name.LocalName, attr, StringComparison.OrdinalIgnoreCase)));
    }
}
