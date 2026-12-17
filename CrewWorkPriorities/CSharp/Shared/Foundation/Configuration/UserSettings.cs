// 2.22.2 (K1, SPEC-2.22.2-ADDENDUM §10): the host's settings.xml over the shipped priorities.xml, merged in memory. The
// shipped file is never written by CWP; a mod update replaces it and the host's settings.xml survives. Switch
// <RuntimeFixes usersettings> (read from the shipped file itself: the merge runs before any section is read).
using Barotrauma;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The host's own settings (2.22.2 §10): ModConfigs/CrewWorkPriorities/settings.xml, holding only what the host changed,
    /// merged over the shipped priorities.xml in memory. Root attributes: the host's win. A section element: attribute
    /// overlay (created when missing); its child elements replace the shipped children of the same name. Profile (id), Job
    /// (identifier), Character (name), a root-level Weapon (items): replaced whole, new ones added; Default, Fallback,
    /// ManualOnly: replaced whole.
    /// </summary>
    internal static class UserSettings
    {
        /// <summary>The file name.</summary>
        internal const string FileName = "settings.xml";

        /// <summary>The path as the lines write it.</summary>
        internal const string Shown = "ModConfigs/CrewWorkPriorities/settings.xml";

        /// <summary>Elements replaced whole, matched by this attribute ("" = there is only one of them).</summary>
        private static readonly Dictionary<string, string> wholes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["profile"] = "id", ["job"] = "identifier", ["character"] = "name",
            ["default"] = "", ["fallback"] = "", ["manualonly"] = "",
            // A root-level <Weapon> rule (Armory reads them by their items) is one rule, not a section to overlay.
            ["weapon"] = "items",
        };

        /// <summary>(element, attribute) the host's file set at the last merge ("" attribute: the element itself).</summary>
        private static readonly HashSet<(string, string)> fromUser = new HashSet<(string, string)>();

        /// <summary>The folder of the host's file (shared with the blood types, the board dump and the logs).</summary>
        internal static string Folder => Path.Combine(SaveUtil.DefaultSaveFolder, "ModConfigs", "CrewWorkPriorities");

        /// <summary>The host's file.</summary>
        internal static string FilePath => Path.Combine(Folder, FileName);

        /// <summary>Entries the last merge took from the host's file.</summary>
        internal static int Overrides { get; private set; }

        /// <summary>The last merge read the host's file (on, present and parsed).</summary>
        internal static bool Used { get; private set; }

        /// <summary>The switch in the shipped file was off at the last merge.</summary>
        internal static bool SwitchedOff { get; private set; }

        /// <summary>The host's file failed to parse at the last merge (the message), or null.</summary>
        internal static string Error { get; private set; }

        /// <summary>The host's file's write time at the last merge (polling; MinValue: no file).</summary>
        internal static DateTime WriteTime { get; private set; }

        /// <summary>
        /// The shipped root with the host's settings over it (a new element; the shipped one is not changed). The shipped root
        /// itself when the switch is off in it, the file is missing, or the file doesn't parse (a red line; never rewritten).
        /// </summary>
        public static XElement Merge(XElement shipped)
        {
            fromUser.Clear();
            Overrides = 0;
            Used = false;
            Error = null;
            SwitchedOff = shipped != null && !SwitchOn(shipped);
            WriteTime = File.Exists(FilePath) ? File.GetLastWriteTimeUtc(FilePath) : DateTime.MinValue;
            if (shipped == null || SwitchedOff || !File.Exists(FilePath)) { return shipped; }
            XElement user;
            try { user = XDocument.Load(FilePath).Root; }
            catch (Exception e)
            {
                Error = e.Message;
                Log.Problem(LogArea.Safety, $"[CWP 設定] 使用者設定 {Shown} 讀不懂，這次全部用模組附的設定（檔案沒有改動）：{e.Message}");
                return shipped;
            }
            if (user == null) { return shipped; }
            var merged = Combine(shipped, user);
            Used = true;
            return merged;
        }

        /// <summary>Whether <see cref="Note"/> counts (off for the self-check's round trip, which mustn't touch the load's counts).</summary>
        private static bool counting = true;

        /// <summary>The shipped root with <paramref name="user"/>'s attributes and elements over it (a new element).</summary>
        private static XElement Combine(XElement shipped, XElement user)
        {
            var merged = new XElement(shipped);
            // 2.22.3 C0 (§3.4): the root's preset (written by a preset's application) is not a setting, like version.
            foreach (var a in user.Attributes().Where(a => !a.IsNamespaceDeclaration && a.Name.LocalName != "version" && a.Name.LocalName != "preset"))
            {
                merged.SetAttributeValue(a.Name, a.Value);
                Note("", a.Name.LocalName);
            }
            foreach (var e in user.Elements()) { Overlay(merged, e); }
            return merged;
        }

        /// <summary>
        /// For the self-check (settings round trip): <paramref name="user"/> over <paramref name="shipped"/> as a load would
        /// merge it, without counting or reading any file.
        /// </summary>
        internal static XElement CombineForCheck(XElement shipped, XElement user)
        {
            counting = false;
            try { return Combine(shipped, user); }
            finally { counting = true; }
        }

        /// <summary>One element of the host's file onto the merged root.</summary>
        private static void Overlay(XElement merged, XElement e)
        {
            string tag = e.Name.LocalName;
            if (wholes.TryGetValue(tag, out string key))
            {
                string id = key.Length == 0 ? null : e.Attribute(key)?.Value?.Trim();
                var same = Config.Children(merged, tag).Where(s => key.Length == 0 ||
                    string.Equals(s.Attribute(key)?.Value?.Trim(), id, StringComparison.OrdinalIgnoreCase)).ToList();
                foreach (var s in same) { s.Remove(); }
                merged.Add(new XElement(e));
                Note(tag, key.Length == 0 ? "" : "#" + id);
                return;
            }
            var target = Config.Children(merged, tag).LastOrDefault();
            if (target == null)
            {
                target = new XElement(e.Name);
                merged.Add(target);
            }
            foreach (var a in e.Attributes().Where(a => !a.IsNamespaceDeclaration))
            {
                target.SetAttributeValue(a.Name, a.Value);
                Note(tag, a.Name.LocalName);
            }
            foreach (var group in e.Elements().GroupBy(c => c.Name.LocalName, StringComparer.OrdinalIgnoreCase))
            {
                foreach (var old in Config.Children(target, group.Key).ToList()) { old.Remove(); }
                foreach (var child in group) { target.Add(new XElement(child)); }
                Note(tag, "<" + group.Key + ">");
            }
        }

        /// <summary>Counts and remembers one entry taken from the host's file.</summary>
        private static void Note(string tag, string attr)
        {
            if (!counting) { return; }
            if (fromUser.Add((tag.ToLowerInvariant(), attr))) { Overrides++; }
        }

        /// <summary>&lt;RuntimeFixes usersettings&gt; in the shipped file (missing or unreadable: on, its default).</summary>
        private static bool SwitchOn(XElement shipped)
        {
            var section = Config.Children(shipped, "RuntimeFixes").LastOrDefault();
            return section == null || Config.GetBool(section, "usersettings", true);
        }

        /// <summary>The element's attribute (attr null or "": the element) came from the host's file at the last merge.</summary>
        internal static bool FromUser(string tag, string attr)
        {
            string t = (tag ?? "").ToLowerInvariant();
            if (fromUser.Contains((t, attr ?? ""))) { return true; }
            // An element the host's file brought in whole, or an element it created (every attribute of it is the host's).
            return attr != null && fromUser.Any(f => f.Item1 == t && (f.Item2.Length == 0 || f.Item2[0] == '#'));
        }

        /// <summary>The host's file brought or changed something of this element at the last merge.</summary>
        internal static bool TouchedElement(string tag)
        {
            string t = (tag ?? "").ToLowerInvariant();
            return fromUser.Any(f => f.Item1 == t);
        }

        /// <summary>A failed reload: the host's file as it is now counts as seen (the next reload waits for its next change).</summary>
        internal static void MarkSeen() => WriteTime = File.Exists(FilePath) ? File.GetLastWriteTimeUtc(FilePath) : DateTime.MinValue;

        /// <summary>The host's file changed since the last merge (written, created or deleted).</summary>
        internal static bool Changed()
        {
            var now = File.Exists(FilePath) ? File.GetLastWriteTimeUtc(FilePath) : DateTime.MinValue;
            return now != WriteTime;
        }

        /// <summary>
        /// The load line "[CWP 設定] 使用者設定 ModConfigs/CrewWorkPriorities/settings.xml：覆蓋 N 項｜不認得 M 項：…" (null when
        /// the file was not used and nothing is wrong with it).
        /// </summary>
        internal static string LoadLine(IReadOnlyList<string> unknown)
        {
            if (SwitchedOff) { return File.Exists(FilePath) ? $"[CWP 設定] 使用者設定 {Shown}：沒有讀（<RuntimeFixes usersettings=\"false\">）" : null; }
            if (!Used) { return null; }
            string bad = unknown.Count == 0 ? "" : $"｜不認得 {unknown.Count} 項：{string.Join("；", unknown.Take(5))}{(unknown.Count > 5 ? "…" : "")}";
            return $"[CWP 設定] 使用者設定 {Shown}：覆蓋 {Overrides} 項{bad}";
        }
    }
}
