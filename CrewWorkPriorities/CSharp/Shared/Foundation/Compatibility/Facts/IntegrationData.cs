// contract 2.22.2 C0 (SPEC-2.22.2-ADDENDUM §24.2, §15.1 item 7): the data side of the integrations. Owner after fan-out: K1.
// medical.xml keeps <Include file="Integrations/<Mod>/medical.xml"/> where each mod's <Pack> used to be, so the packs are read
// in the same order as before the move and the pack readers (MedicalKnowledge.Table, ItemBans) run unchanged on them.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Reads the integrations' data files (CrewWorkPriorities/Integrations/&lt;Mod&gt;/*.xml): the medical packs in their
    /// original order (<see cref="MedicalPacks"/>) and each adapter's detection data (<see cref="Adapters"/>).
    /// </summary>
    internal static class IntegrationData
    {
        /// <summary>The folder of the integrations' data files (under the mod's folder).</summary>
        public static string Folder => Path.Combine(Config.ModDir ?? "", "Integrations");

        /// <summary>
        /// The &lt;Pack&gt; elements of medical.xml's root in document order, each &lt;Include file="…"/&gt; replaced by the
        /// packs of that file (relative to the mod's folder). A missing or unreadable include is one warning; the rest is read.
        /// </summary>
        public static List<XElement> MedicalPacks(XElement root, List<string> warnings)
        {
            var packs = new List<XElement>();
            if (root == null) { return packs; }
            foreach (var e in root.Elements())
            {
                string name = e.Name.LocalName;
                if (name == "Pack") { packs.Add(e); continue; }
                if (name != "Include") { continue; }
                string file = ((string)e.Attribute("file") ?? "").Trim();
                string path = Path.Combine(Config.ModDir ?? "", file.Replace('/', Path.DirectorySeparatorChar));
                if (file.Length == 0 || !File.Exists(path))
                {
                    warnings?.Add($"medical.xml：找不到 <Include file=\"{file}\" />");
                    continue;
                }
                try { packs.AddRange(XDocument.Load(path).Root?.Elements("Pack") ?? Enumerable.Empty<XElement>()); }
                catch (Exception ex) { warnings?.Add($"medical.xml：{file} 讀不了：{ex.Message}"); }
            }
            return packs;
        }

        /// <summary>2.25.0 (W1): the &lt;Weapon&gt; rules of every integration.xml (tier, score, ammo of one mod's weapons).</summary>
        public static List<XElement> WeaponRules() => Adapters().SelectMany(e => e.Elements("Weapon")).ToList();

        /// <summary>
        /// Every adapter's detection data, from Integrations/&lt;Mod&gt;/integration.xml (&lt;Integration key name packages
        /// workshop dlc owns /&gt;): the same file lint R26 reads for the mod identifiers. Unreadable files are skipped.
        /// </summary>
        public static List<XElement> Adapters()
        {
            var list = new List<XElement>();
            if (!Directory.Exists(Folder)) { return list; }
            foreach (string dir in Directory.GetDirectories(Folder).OrderBy(d => d, StringComparer.Ordinal))
            {
                string path = Path.Combine(dir, "integration.xml");
                if (!File.Exists(path)) { continue; }
                try
                {
                    if (XDocument.Load(path).Root is XElement e && e.Name.LocalName == "Integration") { list.Add(e); }
                }
                catch (Exception ex) { ModLog.Error($"整合資料 {Path.GetFileName(dir)}", ex); }
            }
            return list;
        }
    }
}
