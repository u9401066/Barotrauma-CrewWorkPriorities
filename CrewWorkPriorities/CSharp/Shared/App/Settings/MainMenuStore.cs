// 2.25.0 S1: the settings the main menu shows, those players change most (tools/mainmenu.py names them; the others are in the
// full window only). CWP's code doesn't run there (LuaCs runs mods in a lobby, a round or an editor),
// but LuaCs lists settings a package declares: Config/MainMenu.xml, made from the schema by tools/mainmenu.py, named in
// ModConfig.xml. LuaCs keeps their values in a file of its own, Data/Mods/<package>/SettingsData.xml. Two files that could
// disagree, so one rule: settings.xml is the truth and LuaCs's file is only the main menu's copy of it.
//   1. Every value CWP writes there carries a second attribute with the same value (LuaCs keeps attributes it doesn't know).
//      A value that differs from its mark, or an unmarked one that differs from the declared default, was changed by the
//      player in the main menu since CWP last ran.
//   2. When CWP starts as the authority (single player, or the server of a hosted game, which shares the game's folder), those
//      changes go into settings.xml through SettingsService (validated, logged, a new revision). So for one key the main
//      menu's change wins over what settings.xml holds; every other key is settings.xml's.
//   3. Then, and after every later change of the settings, the copy is written from the settings in force.
// A client on someone else's server neither carries over nor writes: its main-menu changes wait for its own next game. With
// <RuntimeFixes usersettings="false"> or an unreadable settings.xml nothing is carried over and the copy stays as it is. A
// lost copy (the package was renamed) is an empty one: all defaults, no marks, so nothing is carried over.
// Ref R262: LuaCs 1.0.125 client ConfigService (SaveConfigValue sets the Value attribute of
// Configuration/<encoded package name>/<setting name>, LoadSavedValueForConfig), StorageServiceConfig (Data/Mods/<encoded
// package name>), SettingEntry, SettingRangeFloat; the values are only read when LuaCs loads its package list.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Xml;
using System.Xml.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The main menu's copy of the settings (2.25.0 S1): what the player changed there goes into settings.xml when CWP starts,
    /// and the copy follows settings.xml from then on.
    /// </summary>
    internal static class MainMenuStore
    {
        /// <summary>The name the carried-over changes get in the settings lines.</summary>
        private const string Who = "主選單的模組設定";

        /// <summary>The attribute that holds the value as CWP last wrote it.</summary>
        private const string Mark = "Cwp";

        /// <summary>The first row of the main menu's page is no setting: it says where the full menu is (tools/mainmenu.py NOTE).</summary>
        private const string Note = "fullmenu";

        /// <summary>The settings Config/MainMenu.xml declares: key and default (null: not read yet).</summary>
        private static List<(string Key, string Default)> declared;

        /// <summary>
        /// Called when CWP has read its settings for the first time after LuaCs loaded it: on the authority the player's
        /// main-menu changes are carried over and the copy starts to follow the settings.
        /// </summary>
        internal static void Start()
        {
            try
            {
                if (!Config.IsAuthority || !Config.LastLoadOk || UserSettings.SwitchedOff || Declared().Count == 0) { return; }
                if (!CarryOver()) { return; }
                SettingsService.Changed += Write;
                Write();
            }
            catch (Exception e) { ModLog.Error("主選單設定", e); }
        }

        /// <summary>Puts the values changed in the main menu into settings.xml; false when settings.xml can't be written (they stay for the next start).</summary>
        private static bool CarryOver()
        {
            string file = FilePath();
            if (file == null || !File.Exists(file)) { return true; }
            var values = Values(XDocument.Load(file), create: false);
            if (values == null) { return true; }
            var edits = new List<SettingEdit>();
            foreach (var (key, standard) in Declared())
            {
                var info = Schema.ByKey(key);
                string now = info == null ? null : values.Element(key)?.Attribute("Value")?.Value;
                if (now == null) { continue; }
                string was = values.Element(key).Attribute(Mark)?.Value ?? standard;
                now = Read(info, now);
                if (now != Read(info, was)) { edits.Add(new SettingEdit(key, now)); }
            }
            if (edits.Count == 0) { return true; }
            var verdict = SettingsService.Apply(edits, SettingsService.Revision, Who);
            return verdict.Ok || verdict.Code == "nothing";
        }

        /// <summary>Writes the copy from the settings in force: a marked value for each that differs from the declared default, nothing for the others.</summary>
        private static void Write()
        {
            try
            {
                string file = FilePath();
                if (file == null || !Config.IsAuthority || UserSettings.SwitchedOff) { return; }
                bool exists = File.Exists(file);
                var doc = exists ? XDocument.Load(file) : new XDocument(new XElement("Configuration"));
                var before = new XDocument(doc);
                var values = Values(doc, create: true);
                foreach (var (key, standard) in Declared())
                {
                    var info = Schema.ByKey(key);
                    string now = info == null ? null : SettingsService.ValueNow(info);
                    values.Elements(key).Remove();
                    if (now != null && now != Read(info, standard)) { values.Add(new XElement(key, new XAttribute("Value", now), new XAttribute(Mark, now))); }
                }
                if (exists ? XNode.DeepEquals(before, doc) : !values.HasElements) { return; }
                UserSettingsFile.WriteText(file, new XDeclaration("1.0", "utf-8", null) + Environment.NewLine + doc);
            }
            catch (Exception e) { ModLog.Error("主選單設定的副本", e); }
        }

        /// <summary>A value as the setting's reader reads it, a number without the main menu's slider noise (0.15000001).</summary>
        private static string Read(SettingInfo info, string raw)
        {
            if ((info.Type == SettingType.Float || info.Type == SettingType.Int) && float.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out float f))
            {
                raw = Math.Round((double)f, 4).ToString(CultureInfo.InvariantCulture);
            }
            return SettingsService.Effective(info, raw, Config.TopPriority);
        }

        /// <summary>CWP's element in LuaCs's file (null when there is none and <paramref name="create"/> is false).</summary>
        private static XElement Values(XDocument doc, bool create)
        {
            string name = XmlConvert.EncodeLocalName(Config.Package.Name.Trim());
            var root = doc.Root;
            var values = root.Elements().FirstOrDefault(e => e.Name.LocalName.Equals(name, StringComparison.OrdinalIgnoreCase));
            if (values == null && create)
            {
                values = new XElement(name);
                root.Add(values);
            }
            return values;
        }

        /// <summary>LuaCs's file for this package (null: the package isn't found).</summary>
        private static string FilePath()
        {
            string name = Config.Package?.Name;
            return string.IsNullOrWhiteSpace(name) ? null : Path.Combine(Path.GetFullPath("Data"), "Mods", XmlConvert.EncodeLocalName(name), "SettingsData.xml");
        }

        /// <summary>The declared settings, read once.</summary>
        private static List<(string Key, string Default)> Declared()
        {
            if (declared != null) { return declared; }
            declared = new List<(string, string)>();
            string file = Path.Combine(Config.ModDir, "Config", "MainMenu.xml");
            if (File.Exists(file))
            {
                foreach (var e in XDocument.Load(file).Descendants("Setting"))
                {
                    string key = e.Attribute("Name")?.Value;
                    if (!string.IsNullOrEmpty(key) && key != Note) { declared.Add((key, e.Attribute("Value")?.Value ?? "")); }
                }
            }
            return declared;
        }

        /// <summary>
        /// For the self-check: the declared settings the running schema doesn't know or ships with another value (Config/MainMenu.xml
        /// was made from an older source: the main menu would show a wrong default); empty when none.
        /// </summary>
        internal static List<string> Stale()
        {
            var bad = new List<string>();
            foreach (var (key, standard) in Declared())
            {
                var info = Schema.ByKey(key);
                if (info == null) { bad.Add(key + " 不認得"); }
                else if (Read(info, standard) != Read(info, SettingsService.ShippedOf(info))) { bad.Add($"{key} 寫 {standard}，出廠值是 {SettingsService.ShippedOf(info)}"); }
            }
            return bad;
        }

        /// <summary>How many settings the main menu shows.</summary>
        internal static int Count => Declared().Count;
    }
}
