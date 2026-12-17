// contract 2.22.3 C0 (SPEC-2.22.3 §3.4, §4.4), frozen; owner after C0: K2. The presets are files of the mod,
// CrewWorkPriorities/Presets/<name>.xml, read by path (like medical.xml), each shaped like settings.xml. The word "profile" is
// never used for them (it means Profile elements).
// 2.22.3 K2: loading, applying (Strip then Overlay, used by SettingsService.ApplyPreset), the "（已修改）" comparison and the
// self-check's unknown keys. A preset's attribute counts only when the schema knows it under its exact name (the readers ask
// exact names); a value equal to the shipped one counts as absent on both sides.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Linq;

namespace CrewWorkPriorities
{
    /// <summary>The three presets of the settings window and cwp_config preset (2.22.3 §3.4): 原版, 平衡, 全自動.</summary>
    internal static class SettingsPresets
    {
        /// <summary>The presets by file name, in the window's order.</summary>
        public static readonly string[] Names = { "vanilla", "balanced", "autonomy" };

        /// <summary>Preset files already said to be unreadable (once each per session).</summary>
        private static readonly HashSet<string> brokenSaid = new HashSet<string>(StringComparer.Ordinal);

        /// <summary>The preset's root (CrewWorkPriorities/Presets/&lt;name&gt;.xml); null when the name is not a preset or the file is missing or unreadable.</summary>
        public static XElement Load(string name)
        {
            name = (name ?? "").Trim().ToLowerInvariant();
            if (Array.IndexOf(Names, name) < 0) { return null; }
            string path = Path.Combine(Config.ModDir, "Presets", name + ".xml");
            if (!File.Exists(path)) { return null; }
            try { return XDocument.Load(path).Root; }
            catch (Exception e)
            {
                if (brokenSaid.Add(name)) { Log.Problem(LogArea.Safety, $"[CWP 設定] 預設組合檔 Presets/{name}.xml 讀不懂：{e.Message}"); }
                return null;
            }
        }

        /// <summary>
        /// The "（已修改）" test (§3.4): the host's schema-listed values (each as its reader reads it, a shipped-equal one left out)
        /// are exactly the preset's.
        /// </summary>
        public static bool Matches(XElement user, XElement preset)
        {
            if (preset == null) { return false; }
            var mine = Listed(user);
            var theirs = Listed(preset);
            return mine.Count == theirs.Count && mine.All(p => theirs.TryGetValue(p.Key, out string v) && v == p.Value);
        }

        /// <summary>
        /// What a preset holds that is not a setting (the self-check): attributes the schema doesn't know (or only in another
        /// case), values the schema refuses, child elements; a missing or unreadable file is one entry.
        /// </summary>
        public static IReadOnlyList<string> UnknownKeys(string name)
        {
            var root = Load(name);
            if (root == null) { return new[] { $"Presets/{name}.xml 讀不到" }; }
            var bad = new List<string>();
            foreach (var (section, a) in Attributes(root))
            {
                string shown = section.Length == 0 ? a.Name.LocalName : $"{section}.{a.Name.LocalName}";
                var info = Info(section, a.Name.LocalName);
                if (info == null) { bad.Add($"{name}：不認得 {shown}"); continue; }
                if (a.Name.LocalName != info.Attr) { bad.Add($"{name}：{shown} 大小寫不對（要寫 {info.Attr}）"); continue; }
                string why = Schema.Validate(info, a.Value, out _);
                if (why != null) { bad.Add($"{name}：{shown}={a.Value} {why}"); }
            }
            foreach (var e in root.Elements().Where(e => e.HasElements)) { bad.Add($"{name}：<{e.Name.LocalName}> 裡有子元素（預設組合只放設定）"); }
            return bad;
        }

        /// <summary>
        /// §3.4 step 2: removes every schema-listed attribute (any case) and the root's preset from the host's file; elements that
        /// are not settings (Profile, Job, Character, Default, Fallback, ManualOnly, Weapon, unknown ones) and child lists stay.
        /// An element left with nothing (no attribute, child or comment) goes.
        /// </summary>
        internal static void Strip(XElement user)
        {
            foreach (var a in user.Attributes().Where(a => !a.IsNamespaceDeclaration && (a.Name.LocalName == "preset" || Info("", a.Name.LocalName) != null)).ToList())
            {
                a.Remove();
            }
            foreach (var e in user.Elements().ToList())
            {
                var listed = e.Attributes().Where(a => !a.IsNamespaceDeclaration && Info(e.Name.LocalName, a.Name.LocalName) != null).ToList();
                if (listed.Count == 0) { continue; }
                foreach (var a in listed) { a.Remove(); }
                if (!e.HasAttributes && !e.HasElements && !e.Nodes().OfType<XComment>().Any()) { e.Remove(); }
            }
        }

        /// <summary>
        /// §3.4 step 3: lays the preset's settings over the host's file (validated and normalised; a value equal to the shipped
        /// one is not written; an unknown key or bad value is skipped, the self-check names it); returns how many were written.
        /// </summary>
        internal static int Overlay(XElement user, XElement preset)
        {
            int n = 0;
            foreach (var (section, a) in Attributes(preset))
            {
                var info = Info(section, a.Name.LocalName);
                if (info == null || a.Name.LocalName != info.Attr || info.Key == "runtimefixes.usersettings") { continue; }
                if (Schema.Validate(info, a.Value, out string normal) != null) { continue; }
                if (SettingsService.Effective(info, normal, Config.TopPriority) == SettingsService.ShippedOf(info)) { continue; }
                var target = section.Length == 0 ? user : UserSettingsFile.ElementOf(user, info.Section, create: true);
                target.SetAttributeValue(info.Attr, normal);
                n++;
            }
            return n;
        }

        /// <summary>A root's settings by key, each as its reader reads it, without those equal to the shipped value (later wins, as the merge).</summary>
        private static Dictionary<string, string> Listed(XElement root)
        {
            var listed = new Dictionary<string, string>(StringComparer.Ordinal);
            if (root == null) { return listed; }
            foreach (var (section, a) in Attributes(root))
            {
                var info = Info(section, a.Name.LocalName);
                if (info == null || a.Name.LocalName != info.Attr) { continue; }
                string value = SettingsService.Effective(info, a.Value, Config.TopPriority);
                if (value == SettingsService.ShippedOf(info)) { listed.Remove(info.Key); }
                else { listed[info.Key] = value; }
            }
            return listed;
        }

        /// <summary>Every attribute of a settings-shaped root with its section ("" for the root's own; version and preset are not settings).</summary>
        private static IEnumerable<(string Section, XAttribute Attribute)> Attributes(XElement root)
        {
            foreach (var a in root.Attributes().Where(a => !a.IsNamespaceDeclaration && a.Name.LocalName != "version" && a.Name.LocalName != "preset"))
            {
                yield return ("", a);
            }
            foreach (var e in root.Elements())
            {
                foreach (var a in e.Attributes().Where(a => !a.IsNamespaceDeclaration)) { yield return (e.Name.LocalName, a); }
            }
        }

        /// <summary>The schema's setting of a section's attribute (case ignored; "" for the root's); null when it is not one.</summary>
        private static SettingInfo Info(string section, string attr)
        {
            if (string.IsNullOrEmpty(attr)) { return null; }
            var info = Schema.ByKey(string.IsNullOrEmpty(section) ? attr : section + "." + attr);
            return info != null && string.Equals(info.Section ?? "", section ?? "", StringComparison.OrdinalIgnoreCase) ? info : null;
        }
    }
}
