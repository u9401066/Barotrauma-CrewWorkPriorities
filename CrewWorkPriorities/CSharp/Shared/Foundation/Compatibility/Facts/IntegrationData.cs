// 2.22.2 C0 (SPEC-2.22.2-ADDENDUM §24.2, §15.1 item 7): the data side of the integrations.
// medical.xml keeps <Include file="Integrations/<Mod>/medical.xml"/> where each mod's <Pack> used to be, so the packs are read
// in the same order as before the move. 2.27.0 (M20): the packs that count come from here with the mod they belong to, and every
// integration.xml is a row of the one table (Domain/Mods/ModTable.cs).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Reads the integrations' data files (CrewWorkPriorities/Integrations): the table's rows (<see cref="Rows"/>), the medicine
    /// packs of the enabled mods in their order (<see cref="MedicalPacks"/>) and the weapon rules (<see cref="WeaponRules"/>).
    /// </summary>
    internal static class IntegrationData
    {
        /// <summary>The folder of the integrations' data files (under the mod's folder).</summary>
        public static string Folder => Path.Combine(Config.ModDir ?? "", "Integrations");

        /// <summary>
        /// The &lt;Pack&gt; elements that count now, each with the name of the enabled mod it belongs to: the player's own first
        /// (<see cref="PlayerFacts"/>), then medical.xml's in document order, each &lt;Include file="…"/&gt; replaced by the packs of
        /// that file (relative to the mod's folder). A missing or unreadable include is one warning; the rest is read. Of a mod the
        /// player switched off, only the &lt;Avoid&gt; rows: its gunpowder is no medicine whatever a switch says.
        /// </summary>
        public static IEnumerable<(XElement Pack, string Mod)> MedicalPacks(XElement root, List<string> warnings)
        {
            foreach (var pack in PlayerFacts.Packs)
            {
                if (Mods.PackOf(ModOf(pack), out _) is string mod) { yield return (pack, mod); }
            }
            foreach (var pack in Shipped(root, warnings))
            {
                if (Mods.PackOf(ModOf(pack), out bool whole) is string mod) { yield return (whole ? pack : new XElement(pack.Name, pack.Elements("Avoid")), mod); }
            }
        }

        /// <summary>The mods a pack names.</summary>
        internal static string ModOf(XElement pack) => (string)pack.Attribute("mod") ?? "";

        private static List<XElement> Shipped(XElement root, List<string> warnings)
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

        /// <summary>2.25.0 (W1): the &lt;Weapon&gt; rules (tier, score, ammo of one mod's weapons): the enabled mods', then the player's own; a later rule wins.</summary>
        public static List<XElement> WeaponRules() =>
            Elements().Where(e => Mods.Of(ModTable.KeyOf(e))?.On == true).SelectMany(e => e.Elements("Weapon")).Concat(PlayerFacts.Weapons).ToList();

        /// <summary>The table's rows, nothing looked for yet: every Integrations/&lt;Mod&gt;/integration.xml, then neighbours.xml.</summary>
        internal static List<ModRow> Rows() => Elements().Select(e => ModTable.Read(e, false)).Concat(Neighbours().Select(e => ModTable.Read(e, true))).Where(r => r.Key.Length > 0).ToList();

        private static IEnumerable<XElement> Neighbours() => Load(Path.Combine(Folder, "neighbours.xml"))?.Elements("Integration") ?? Enumerable.Empty<XElement>();

        /// <summary>The &lt;Integration&gt; element of every mod's folder. Unreadable files are said and skipped.</summary>
        private static List<XElement> Elements() => !Directory.Exists(Folder) ? new List<XElement>()
            : Directory.GetDirectories(Folder).OrderBy(d => d, StringComparer.Ordinal).Select(d => Load(Path.Combine(d, "integration.xml")))
                .Where(e => e?.Name.LocalName == "Integration").ToList();

        private static XElement Load(string path)
        {
            if (!File.Exists(path)) { return null; }
            try { return XDocument.Load(path).Root; }
            catch (Exception ex)
            {
                ModLog.Error($"整合資料 {Path.GetFileName(Path.GetDirectoryName(path))}", ex);
                return null;
            }
        }
    }
}
