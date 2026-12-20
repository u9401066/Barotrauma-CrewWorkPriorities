// 2.22.3 review: split from SettingsService.cs (the 400-line rule). The [CWP 設定] line builders and the edits of the
// host's settings.xml tree (set or remove one attribute, the section's elements).
using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;

namespace CrewWorkPriorities
{
    /// <summary>The settings service's line builders and its edits of the host's settings.xml tree.</summary>
    internal static partial class SettingsService
    {
        /// <summary>The codes of <see cref="Tail"/> (",reloadfail", ",fileoff"; 2.22.3 review, client-1).</summary>
        private static string TailCode() =>
            (LastLoadLine.Length > 0 && !Config.LastLoadOk ? ",reloadfail" : "") + (UserSettings.SwitchedOff ? ",fileoff" : "");

        /// <summary>"[CWP 設定] 房主 Player1 改了 3 項：shipfixes.evacmargin 15→20、…（預設組合：平衡（已修改））" (§8.1).</summary>
        private static string ChangeLine(string who, string did, List<string> changes) => changes.Count == 0
            ? $"[CWP 設定] {who} 套用：沒有改變（和現在一樣）{Tail()}"
            : $"[CWP 設定] {who} {did} {changes.Count} 項：{List(changes)}{PresetTail()}{Tail()}";

        /// <summary>"｜改了 N 項：…" after a preset's line ("｜設定沒有改變" when none).</summary>
        private static string Summary(List<string> changes) => changes.Count == 0 ? "｜設定沒有改變" : $"｜改了 {changes.Count} 項：{List(changes)}";

        /// <summary>The first eight changes, then how many in all.</summary>
        private static string List(List<string> changes) =>
            string.Join("、", changes.Take(8)) + (changes.Count > 8 ? $"…等 {changes.Count} 項" : "");

        /// <summary>"（預設組合：平衡（已修改））" while the host's file names a preset, else "".</summary>
        private static string PresetTail()
        {
            var (preset, modified) = PresetNow();
            return preset.Length == 0 ? "" : $"（預設組合：{Display(preset)}{(modified ? "（已修改）" : "")}）";
        }

        /// <summary>What the line must also say: the reload failed (the old settings stay), or the file isn't read at all.</summary>
        private static string Tail() =>
            (LastLoadLine.Length > 0 && !Config.LastLoadOk ? "（重新載入失敗：舊設定照用，原因見上面）" : "") +
            (UserSettings.SwitchedOff ? $"（priorities.xml 設了 usersettings=\"false\"：{UserSettings.Shown} 現在不會被讀）" : "");

        /// <summary>A name for the lines ("有人" when none was given).</summary>
        private static string Who(string who) => string.IsNullOrWhiteSpace(who) ? "有人" : who.Trim();

        /// <summary>
        /// Sets a setting's attribute in the host's file on the section's last element (made when missing), the same name in
        /// any other case removed first from every element of the section (the readers read the exact name only).
        /// </summary>
        private static void SetAttribute(XElement root, SettingInfo info, string normal)
        {
            foreach (var e in Elements(root, info.Section))
            {
                foreach (var a in e.Attributes().Where(a => a.Name.LocalName.Equals(info.Attr, StringComparison.OrdinalIgnoreCase)).ToList()) { a.Remove(); }
            }
            UserSettingsFile.ElementOf(root, info.Section, create: true).SetAttributeValue(info.Attr, normal);
        }

        /// <summary>
        /// Removes one attribute (any case) from every element of its section in the host's file, and an element left with
        /// nothing (no attribute, child or comment); false when it isn't there.
        /// </summary>
        private static bool RemoveAttribute(XElement root, string section, string attr)
        {
            bool removed = false;
            foreach (var e in Elements(root, section))
            {
                var found = e.Attributes().Where(a => !a.IsNamespaceDeclaration && a.Name.LocalName.Equals(attr, StringComparison.OrdinalIgnoreCase)).ToList();
                if (found.Count == 0) { continue; }
                foreach (var a in found) { a.Remove(); }
                removed = true;
                if (e != root && !e.HasAttributes && !e.HasElements && !e.Nodes().OfType<XComment>().Any()) { e.Remove(); }
            }
            return removed;
        }

        /// <summary>The section's elements in the host's file (the root itself for "").</summary>
        private static List<XElement> Elements(XElement root, string section) =>
            string.IsNullOrEmpty(section) ? new List<XElement> { root } : Config.Children(root, section).ToList();
    }
}
