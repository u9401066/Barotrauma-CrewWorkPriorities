// 2.27.0 (M14): what CWP reads off another mod's items is sometimes wrong, and the player knows better. His corrections are files of
// his own beside settings.xml, so an update of CWP leaves them alone and he can pass them on.
using Barotrauma;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The player's facts folder (ModConfigs/CrewWorkPriorities/facts/*.xml, by name): &lt;Weapon&gt; and &lt;Pack&gt; as in
    /// priorities.xml and medical.xml, &lt;Role items is&gt;. Read with the settings, where CWP decides (never a joined client's), and
    /// before CWP's own knowledge of the same thing. A fact only says what a thing is; it starts no work.
    /// </summary>
    internal static class PlayerFacts
    {
        private static List<XElement> weapons = new List<XElement>(), packs = new List<XElement>();
        private static List<(Identifier Item, ItemRole Role)> roles = new List<(Identifier, ItemRole)>();
        /// <summary>The files as last read ("" for none), to notice a change at the next round.</summary>
        private static string seen = "";
        /// <summary>&lt;Facts player&gt;, where CWP decides.</summary>
        private static bool wanted;

        /// <summary>His weapon rules, and his medicine packs.</summary>
        internal static IReadOnlyList<XElement> Weapons => weapons;
        internal static IReadOnlyList<XElement> Packs => packs;

        private static string Folder => HostFiles.Path("facts");

        private const string Example =
            "Corrections of what CWP reads off another mod's items. Put them into a file of this folder that ends in .xml.\r\n" +
            "其他模組的東西 CWP 認錯時，在這個資料夾放一個 .xml 檔更正；更新 CWP 不會動到它。\r\n\r\n" +
            "<Facts>\r\n" +
            "  <!-- tier: sidearm, heavy, special, melee -->\r\n" +
            "  <Weapon items=\"somemodrifle\" score=\"75\" tier=\"heavy\" />\r\n" +
            "  <!-- mod: the name in the mod list, or the Workshop number; the rows are medical.xml's -->\r\n" +
            "  <Pack mod=\"Imaginary Medkits\">\r\n" +
            "    <Treat item=\"somebandage\" affliction=\"bleeding\" effect=\"40\" />\r\n" +
            "  </Pack>\r\n" +
            "  <!-- is: medical, weapon, ammunition, armour, suit, valuable, tool -->\r\n" +
            "  <Role items=\"somemodkit\" is=\"medical\" />\r\n" +
            "</Facts>\r\n";

        /// <summary>Reads the folder again (<paramref name="on"/> false: nothing of it counts); what can't be read or isn't known is a warning.</summary>
        internal static void Read(bool on, List<string> warnings)
        {
            weapons = new List<XElement>();
            packs = new List<XElement>();
            roles = new List<(Identifier, ItemRole)>();
            seen = Files();
            wanted = on && Config.IsAuthority;
            if (!wanted) { return; }
            MakeFolder();
            try
            {
                if (!Directory.Exists(Folder)) { return; }
                foreach (string path in Directory.GetFiles(Folder, "*.xml").OrderBy(p => p, StringComparer.OrdinalIgnoreCase)) { ReadFile(path, warnings); }
            }
            catch (Exception e) { warnings.Add($"facts/ 讀不了：{e.Message}"); }
        }

        /// <summary>
        /// The folder with its example, once. Asked at each round's start too: in single player the settings are read in the main menu,
        /// where nothing may be written yet (<see cref="HostFiles.MayWrite"/>).
        /// </summary>
        internal static void MakeFolder()
        {
            try
            {
                if (wanted && !Directory.Exists(Folder) && HostFiles.MayWrite) { UserSettingsFile.WriteText(Path.Combine(Folder, "example.txt"), Example); }
            }
            catch (Exception e) { ModLog.Error("facts/", e); }
        }

        private static void ReadFile(string path, List<string> warnings)
        {
            string file = "facts/" + Path.GetFileName(path);
            XElement root;
            try { root = XDocument.Load(path).Root; }
            catch (Exception e)
            {
                warnings.Add($"{file} 讀不了：{e.Message}（略過這個檔）");
                return;
            }
            foreach (var e in root.Elements())
            {
                switch (e.Name.LocalName)
                {
                    case "Weapon":
                        Config.WarnUnknownItems(Config.SplitIds((string)e.Attribute("items")), file, "Weapon", warnings);
                        weapons.Add(e);
                        break;
                    case "Pack":
                        if (string.IsNullOrWhiteSpace((string)e.Attribute("mod"))) { e.SetAttributeValue("mod", "Vanilla"); }
                        if (Mods.PackOf(IntegrationData.ModOf(e), out _) == null) { warnings.Add($"{file}：<Pack mod=\"{IntegrationData.ModOf(e)}\"> 沒有啟用這個模組（名稱或工坊編號打錯？）"); }
                        else { packs.Add(e); }
                        break;
                    case "Role":
                        var items = Config.SplitIds((string)e.Attribute("items")).ToList();
                        Config.WarnUnknownItems(items, file, "Role", warnings);
                        if (!Enum.TryParse((string)e.Attribute("is"), true, out ItemRole role)) { warnings.Add($"{file}：<Role is=\"{(string)e.Attribute("is")}\"> 不認得"); }
                        else { roles.AddRange(items.Select(i => (i, role))); }
                        break;
                    default:
                        warnings.Add($"{file}：不認得 <{e.Name.LocalName}>");
                        break;
                }
            }
        }

        /// <summary>His roles over what the adapters declared, which they replace.</summary>
        internal static void DeclareRoles()
        {
            foreach (var (item, role) in roles) { ItemRoles.Set(item, role); }
        }

        /// <summary>A file was added, changed or taken away since the last read.</summary>
        internal static bool Changed() => Config.IsAuthority && Files() != seen;

        private static string Files()
        {
            try { return Directory.Exists(Folder) ? string.Join("|", Directory.GetFiles(Folder, "*.xml").OrderBy(p => p, StringComparer.Ordinal).Select(p => p + File.GetLastWriteTimeUtc(p).Ticks)) : ""; }
            catch (Exception) { return seen; }
        }

        /// <summary>For the load lines; null when he corrected nothing.</summary>
        internal static string Line() => weapons.Count + packs.Count + roles.Count == 0 ? null
            : $"[CWP 整合] 你的修正：武器 {weapons.Count}、醫療 {packs.Sum(p => p.Elements().Count())}、角色 {roles.Count}（facts/）";
    }
}
