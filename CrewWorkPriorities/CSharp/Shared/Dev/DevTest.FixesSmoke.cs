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
    /// priorities.xml, and a cwp_board legacy round has every 2.21 part off together.
    /// </summary>
    internal static partial class DevTest
    {
        /// <summary>The live check's group "2.21.3 修正" (cwp:selftest runs the two content checks in FireChecks and KnowingChecks).</summary>
        private static void FixesSmoke()
        {
            FireContentChecks();
            ParasiteContentCheck();
            FixesFileCheck();
            FixesLegacyCheck();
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

        /// <summary>
        /// Edge: in a cwp_board legacy round the parts with their own round flag agree with the 2.21.3 fixes' flag (the board
        /// off, the minds neutral, the warden off, every fix off), so the round really is 2.20.7. Nothing to check otherwise.
        /// </summary>
        private static void FixesLegacyCheck()
        {
            if (!Fixes.LegacyRound) { return; }
            var on = Fixes.All.Where(s => s.On).Select(s => s.Attr).ToList();
            // Review fix 1: the 2.21.1/2.21.2 hotfixes with a switch are off too.
            var hot = new (string Name, bool On)[]
            {
                ("Surgery players", Surgery.Settings.Players), ("Surgery prep", Surgery.Settings.Prep), ("Scanner spares", HealthScanner.Settings.Spares),
                ("Scanner players", HealthScanner.Settings.Players), ("Outfit overprofile", Outfit.Settings.OverProfile), ("Outfit yield", Outfit.Settings.Yield),
                ("Hazards emitters", Hazards.Settings.Emitters), ("Medical verify", MedicalKnowledge.Settings.Verify), ("CloseCombat tooclose", CloseCombat.Settings.TooClose),
            };
            on.AddRange(hot.Where(h => h.On).Select(h => h.Name));
            bool ok = WorkBoard.Mode == BoardMode.Off && Minds.LegacyRound && ReactorFuel.Legacy && on.Count == 0;
            Check("cwp_board legacy：工作板關、心智中性、燃料留守關、2.21.1/2.21.2 有開關的 hotfix 和 2.21.3 修正全關（一起）", ok,
                $"工作板 {WorkBoard.Mode}、心智 legacy {Minds.LegacyRound}、燃料留守 legacy {ReactorFuel.Legacy}、還開著的修正 {(on.Count == 0 ? "沒有" : string.Join("、", on))}");
        }
    }
}
