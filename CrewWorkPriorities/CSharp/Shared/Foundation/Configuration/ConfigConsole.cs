// 2.22.2 (K1, SPEC-2.22.2-ADDENDUM §10): cwp_config. No words: both paths and how much the host's file changes; get/set/
// reset <Section>.<attr> [value] (set validates against the schema and writes settings.xml atomically: a temp file, then
// replace, other content and comments kept; the settings reload after); schema writes schema.json next to settings.xml;
// import <edited priorities.xml> writes its differences from the shipped file into settings.xml (one-time help, never
// automatic). The shipped priorities.xml is never written.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Xml.Linq;

namespace CrewWorkPriorities
{
    /// <summary>The console's cwp_config (2.22.2 §10): the host's settings.xml.</summary>
    internal static class ConfigConsole
    {
        /// <summary>Elements copied whole by import (the profiles and their lists).</summary>
        private static readonly string[] wholes = { "Profile", "Job", "Character", "Default", "Fallback", "ManualOnly", "Weapon" };

        /// <summary>The shipped file.</summary>
        private static string ShippedPath => Path.Combine(Config.ModDir, "priorities.xml");

        /// <summary>cwp_config with its words.</summary>
        internal static string Command(string arg)
        {
            var words = (arg ?? "").Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            try
            {
                if (words.Length == 0) { return Overview(); }
                switch (words[0].ToLowerInvariant())
                {
                    case "get": return words.Length >= 2 ? Get(words[1]) : Usage();
                    case "set": return words.Length >= 3 ? Set(words[1], string.Join(" ", words.Skip(2))) : Usage();
                    case "reset": return words.Length >= 2 ? Reset(words[1]) : Usage();
                    case "schema": return WriteSchema();
                    case "import": return words.Length >= 2 ? Import(string.Join(" ", words.Skip(1)).Trim('"')) : Usage();
                    default: return Usage();
                }
            }
            catch (Exception e) { return $"[CWP 設定] cwp_config 失敗：{e.Message}"; }
        }

        private static string Usage() =>
            "[CWP 設定] 用法：cwp_config｜get <段>.<屬性>｜set <段>.<屬性> <值>｜reset <段>.<屬性>｜schema｜import <改過的 priorities.xml 路徑>（段可省略：根元素的屬性）";

        /// <summary>Both paths, the switch and the entries the host's file changes.</summary>
        private static string Overview()
        {
            string user = File.Exists(UserSettings.FilePath) ? (UserSettings.Error != null ? $"讀不懂（{UserSettings.Error}）" : $"覆蓋 {UserSettings.Overrides} 項") : "還沒有這個檔";
            string off = UserSettings.SwitchedOff ? "（<RuntimeFixes usersettings=\"false\">：不讀）" : "";
            return $"[CWP 設定] 模組附的設定：{ShippedPath}（CWP 不會改它）｜使用者設定：{UserSettings.FilePath}：{user}{off}｜結構：宣告 {Fixes.All.Count + Fixes.Numbers.Count} 項、讀到 {Schema.ObservedCount} 項";
        }

        /// <summary>Splits "Section.attr" (no dot: a root attribute).</summary>
        private static (string Section, string Attr) Split(string path)
        {
            int dot = path.LastIndexOf('.');
            return dot < 0 ? ("", path) : (path.Substring(0, dot), path.Substring(dot + 1));
        }

        /// <summary>The value in force (the host's value while the file is read, else the shipped one), its source and its schema.</summary>
        private static string Get(string path)
        {
            var (section, attr) = Split(path);
            var shipped = XDocument.Load(ShippedPath).Root;
            string shippedValue = Value(shipped, section, attr);
            string userValue = UserSettings.Used && File.Exists(UserSettings.FilePath) ? Value(LoadUser().Root, section, attr) : null;
            var info = Schema.Find(section, attr);
            string from = userValue != null ? "使用者設定" : shippedValue != null ? "模組附的設定" : "預設值";
            string shown = userValue ?? shippedValue ?? info?.Default ?? "（沒有）";
            string schema = info == null ? "（結構裡沒有這一項）" : $"（{info.Type.ToString().ToLowerInvariant()}，預設 {info.Default}{Range(info)}{(string.IsNullOrEmpty(info.Words) ? "" : "，" + info.Words)}）";
            return $"[CWP 設定] {Name(section, attr)} = {shown}，來自{from}{schema}";
        }

        /// <summary>Writes one value into the host's file after checking it against the schema, then reloads.</summary>
        private static string Set(string path, string value)
        {
            var (section, attr) = Split(path);
            var info = Schema.Find(section, attr);
            if (info == null) { return $"[CWP 設定] 不認得 {Name(section, attr)}（cwp_config schema 列出全部）；沒有寫入"; }
            string why = Schema.Validate(info, value, out string normal);
            if (why != null) { return $"[CWP 設定] {Name(info.Section, info.Attr)} 不能設成「{value}」：{why}；沒有寫入"; }
            var doc = LoadUser();
            var element = ElementOf(doc.Root, info.Section, create: true);
            element.SetAttributeValue(info.Attr, normal);
            Save(doc);
            return $"[CWP 設定] 已寫入 {UserSettings.Shown}：{Name(info.Section, info.Attr)}=\"{normal}\"\n{Config.Load()}";
        }

        /// <summary>Removes one value from the host's file (the shipped value applies again), then reloads.</summary>
        private static string Reset(string path)
        {
            var (section, attr) = Split(path);
            if (!File.Exists(UserSettings.FilePath)) { return "[CWP 設定] 還沒有使用者設定檔，沒有東西要還原"; }
            var doc = LoadUser();
            var element = ElementOf(doc.Root, section, create: false);
            var a = element?.Attributes().FirstOrDefault(x => x.Name.LocalName.Equals(attr, StringComparison.OrdinalIgnoreCase));
            if (a == null) { return $"[CWP 設定] 使用者設定裡沒有 {Name(section, attr)}"; }
            a.Remove();
            if (element != doc.Root && !element.HasAttributes && !element.HasElements) { element.Remove(); }
            Save(doc);
            return $"[CWP 設定] 已從 {UserSettings.Shown} 拿掉 {Name(section, attr)}（改回模組附的值）\n{Config.Load()}";
        }

        /// <summary>schema.json next to settings.xml.</summary>
        private static string WriteSchema()
        {
            Directory.CreateDirectory(UserSettings.Folder);
            string file = Path.Combine(UserSettings.Folder, "schema.json");
            WriteAtomic(file, Schema.Json());
            return $"[CWP 設定] 已寫出 {file}（{Schema.All.Count} 項）";
        }

        /// <summary>
        /// The differences of an edited priorities.xml from the shipped one into the host's file: root and section attributes
        /// that differ, and profile elements that differ (copied whole). Never automatic.
        /// </summary>
        private static string Import(string path)
        {
            if (!File.Exists(path)) { return $"[CWP 設定] 找不到 {path}"; }
            var edited = XDocument.Load(path).Root;
            var shipped = XDocument.Load(ShippedPath).Root;
            if (edited == null || shipped == null) { return "[CWP 設定] 檔案是空的"; }
            var doc = LoadUser();
            int n = 0;
            foreach (var a in edited.Attributes().Where(a => !a.IsNamespaceDeclaration && a.Name.LocalName != "version"))
            {
                if (shipped.Attribute(a.Name)?.Value != a.Value) { doc.Root.SetAttributeValue(a.Name, a.Value); n++; }
            }
            foreach (var e in edited.Elements())
            {
                string tag = e.Name.LocalName;
                if (wholes.Contains(tag, StringComparer.OrdinalIgnoreCase))
                {
                    if (Config.Children(shipped, tag).Any(s => XNode.DeepEquals(s, e))) { continue; }
                    doc.Root.Add(new XElement(e));
                    n++;
                    continue;
                }
                var original = Config.Children(shipped, tag).LastOrDefault();
                foreach (var a in e.Attributes().Where(a => !a.IsNamespaceDeclaration))
                {
                    if (original?.Attribute(a.Name)?.Value == a.Value) { continue; }
                    ElementOf(doc.Root, tag, create: true).SetAttributeValue(a.Name, a.Value);
                    n++;
                }
            }
            if (n == 0) { return "[CWP 設定] 這個檔和模組附的設定一樣，沒有要匯入的"; }
            Save(doc);
            return $"[CWP 設定] 已匯入 {n} 項差異到 {UserSettings.Shown}（之後改設定請改這個檔，模組更新不會蓋掉它）\n{Config.Load()}";
        }

        /// <summary>The host's file (comments and spacing kept), or a new &lt;CrewWorkPriorities version="2.22.2"&gt;.</summary>
        private static XDocument LoadUser()
        {
            if (File.Exists(UserSettings.FilePath))
            {
                var doc = XDocument.Load(UserSettings.FilePath, LoadOptions.PreserveWhitespace);
                if (doc.Root != null) { return doc; }
            }
            return new XDocument(new XElement("CrewWorkPriorities", new XAttribute("version", "2.22.2")));
        }

        /// <summary>The section's element in the host's file (the root for ""), created at the end when asked.</summary>
        private static XElement ElementOf(XElement root, string section, bool create)
        {
            if (string.IsNullOrEmpty(section)) { return root; }
            var e = Config.Children(root, section).LastOrDefault();
            if (e == null && create)
            {
                e = new XElement(section);
                root.Add(e);
            }
            return e;
        }

        /// <summary>Writes the host's file: a temp file next to it, then replaced in one step.</summary>
        private static void Save(XDocument doc)
        {
            Directory.CreateDirectory(UserSettings.Folder);
            var sb = new StringBuilder();
            using (var w = new StringWriter(sb)) { doc.Save(w, SaveOptions.DisableFormatting); }
            WriteAtomic(UserSettings.FilePath, sb.ToString().Replace("encoding=\"utf-16\"", "encoding=\"utf-8\""));
        }

        /// <summary>Writes a file through a temp file and a replace, so a crash never leaves half a file.</summary>
        private static void WriteAtomic(string file, string text)
        {
            string temp = file + ".tmp";
            File.WriteAllText(temp, text, new UTF8Encoding(false));
            if (File.Exists(file)) { File.Replace(temp, file, null); }
            else { File.Move(temp, file); }
        }

        /// <summary>An attribute's value in a root (null: not there).</summary>
        private static string Value(XElement root, string section, string attr)
        {
            var e = string.IsNullOrEmpty(section) ? root : Config.Children(root, section).LastOrDefault();
            return e?.Attributes().FirstOrDefault(a => a.Name.LocalName.Equals(attr, StringComparison.OrdinalIgnoreCase))?.Value;
        }

        /// <summary>"&lt;Section attr&gt;" (or the root's attribute).</summary>
        private static string Name(string section, string attr) => string.IsNullOrEmpty(section) ? $"<CrewWorkPriorities {attr}>" : $"<{section} {attr}>";

        /// <summary>"，0 到 300" for a number with a range.</summary>
        private static string Range(SettingInfo s) =>
            float.IsNaN(s.Min) && float.IsNaN(s.Max) ? "" : $"，{(float.IsNaN(s.Min) ? "…" : s.Min.ToString(System.Globalization.CultureInfo.InvariantCulture))} 到 {(float.IsNaN(s.Max) ? "…" : s.Max.ToString(System.Globalization.CultureInfo.InvariantCulture))}";
    }
}
