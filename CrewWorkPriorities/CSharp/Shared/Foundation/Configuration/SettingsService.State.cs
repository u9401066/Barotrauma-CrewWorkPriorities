// 2.22.3 K2 (SPEC-2.22.3 §3.3, §4.3, §8.2): the settings service's reading half. The snapshot's rows (the shipped value, the
// value in force and whether the host's file set it), each value as the typed readers read it (so "back to the shipped value"
// can be told apart from an override and the self-check can hold the rows against Config), the preset now and the round line.
// The values mirror SectionReader and Config.Load: a missing or unreadable value is the default, a number with a range is
// clamped, minpriority is clamped to the top priority, a word must be one of its choices, a list is compared without spaces or
// case. A section written more than once counts by its last element (as SectionReader reads it; a merged section is read whole
// by its feature: the window shows its last element's value).
using Barotrauma;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Xml.Linq;

namespace CrewWorkPriorities
{
    /// <summary>The settings service's reading half (2.22.3 §4.3): the snapshot, each setting's values and the round line.</summary>
    internal static partial class SettingsService
    {
        /// <summary>This round's writes that changed something, the settings they changed, presets applied and refusals (§8.2).</summary>
        private static int edits, keysChanged, presets, refusals;

        /// <summary>
        /// The settings now, as a reader with <paramref name="mayEdit"/> sees them: versions, revision, the preset and every
        /// setting in the window's order (no rows when <paramref name="reason"/> is "disabled").
        /// </summary>
        public static SettingsSnapshot State(bool mayEdit, string reason = "ok")
        {
            reason = string.IsNullOrEmpty(reason) ? "ok" : reason;
            var (preset, modified) = PresetNow();
            var mods = reason == "disabled" ? null : ModsNow?.Invoke();
            var rows = reason == "disabled" ? new List<SettingRow>() : Schema.All.OrderBy(s => s.Order).Select(RowOf).ToList();
            return new SettingsSnapshot
            {
                SchemaVersion = Schema.Version, ModVersion = Config.ModVersion, Preset = preset, PresetModified = modified,
                Revision = Revision, MayEdit = mayEdit, Reason = reason, Rows = rows, Mods = mods,
            };
        }

        /// <summary>One setting as a row: the schema's description, the shipped value, the value in force and its source.</summary>
        internal static SettingRow RowOf(SettingInfo s) => new SettingRow
        {
            Key = s.Key, Section = s.Section ?? "", Attr = s.Attr, Shipped = ShippedOf(s), Value = ValueNow(s), Words = s.Words ?? "",
            Choices = s.Choices, Type = s.Type, Kind = s.Kind, Tab = s.Tab, Order = s.Order, Min = s.Min, Max = s.Max,
            Applies = s.Applies, FromUser = UserSettings.FromUser(s.Section ?? "", s.Attr),
        };

        /// <summary>The shipped value (§3.3): the shipped priorities.xml's, else the code default, as the reader reads it.</summary>
        internal static string ShippedOf(SettingInfo s) => s == null ? "" : Effective(s, Raw(Config.Shipped, s), TopOf(Config.Shipped));

        /// <summary>The value in force: the last load's merged root (the host's file over the shipped one), as the reader reads it.</summary>
        internal static string ValueNow(SettingInfo s) => s == null ? "" : Effective(s, Raw(Config.Merged, s), TopOf(Config.Merged));

        /// <summary>
        /// A value as the setting's reader reads it (<paramref name="raw"/> null: missing): Bool "true"/"false"; a number in the
        /// invariant culture, clamped to its range (minpriority to <paramref name="top"/>), Int truncated; a word lower case,
        /// one of its choices; a list lower case, comma-joined; text trimmed. Unreadable: the default.
        /// </summary>
        internal static string Effective(SettingInfo s, string raw, float top)
        {
            switch (s.Type)
            {
                case SettingType.Bool:
                    bool fallback = bool.TryParse(s.Default, out bool d) && d;
                    return (bool.TryParse(raw?.Trim(), out bool b) ? b : fallback) ? "true" : "false";
                case SettingType.Float:
                case SettingType.Int:
                    float def = float.TryParse(s.Default, NumberStyles.Float, CultureInfo.InvariantCulture, out float f0) ? f0 : 0f;
                    if (raw == null) { return Number(s, def); }
                    float v = float.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out float f) ? f : def;
                    float max = string.IsNullOrEmpty(s.Section) && s.Key == "minpriority" ? top : s.Max;
                    // MathHelper.Clamp's order (the readers use it): the top first, then the bottom.
                    if (!float.IsNaN(max) && v > max) { v = max; }
                    if (!float.IsNaN(s.Min) && v < s.Min) { v = s.Min; }
                    return Number(s, v);
                case SettingType.Choice:
                    string word = Schema.Word(s.Choices, raw ?? s.Default);
                    return s.Choices == null || s.Choices.Contains(word) ? word : s.Default ?? "";
                case SettingType.Ids:
                    return string.Join(",", (raw ?? s.Default ?? "").Split(new[] { ',', ' ' }, StringSplitOptions.RemoveEmptyEntries).Select(w => w.Trim().ToLowerInvariant()));
                default:
                    return raw?.Trim() ?? s.Default ?? "";
            }
        }

        /// <summary>A number as the snapshot writes it (Int: truncated, as SectionReader.Int casts).</summary>
        private static string Number(SettingInfo s, float v) =>
            s.Type == SettingType.Int ? ((int)v).ToString(CultureInfo.InvariantCulture) : v.ToString(CultureInfo.InvariantCulture);

        /// <summary>The setting's attribute in a root (its section's last element; exact name, as the readers ask); null when missing.</summary>
        private static string Raw(XElement root, SettingInfo s)
        {
            if (root == null || string.IsNullOrEmpty(s.Attr)) { return null; }
            var e = string.IsNullOrEmpty(s.Section) ? root : Config.Children(root, s.Section).LastOrDefault();
            return e?.Attribute(s.Attr)?.Value;
        }

        /// <summary>The top priority a root gives (Config.Load: toppriority clamped to 10..LowestOrderPriority-1).</summary>
        private static float TopOf(XElement root)
        {
            float top = AIObjectiveManager.LowestOrderPriority - 1;
            float v = float.TryParse(root?.Attribute("toppriority")?.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out float f) ? f : top;
            if (v > top) { v = top; }
            return v < 10f ? 10f : v;
        }

        /// <summary>Every setting's value in force by key (before and after a write: what changed).</summary>
        private static Dictionary<string, string> Values()
        {
            var values = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var s in Schema.All)
            {
                if (s.Key != null && !values.ContainsKey(s.Key)) { values[s.Key] = ValueNow(s); }
            }
            return values;
        }

        /// <summary>"key a→b" for each setting whose value in force differs from <paramref name="before"/>, in the window's order.</summary>
        private static List<string> Changes(Dictionary<string, string> before)
        {
            var list = new List<string>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var s in Schema.All.OrderBy(s => s.Order))
            {
                if (s.Key == null || !seen.Add(s.Key) || !before.TryGetValue(s.Key, out string was)) { continue; }
                string now = ValueNow(s);
                if (now != was) { list.Add($"{s.Key} {Short(was)}→{Short(now)}"); }
            }
            return list;
        }

        /// <summary>A value for a line: "（空）" for none, a long list cut at 24 characters.</summary>
        private static string Short(string v) => string.IsNullOrEmpty(v) ? "（空）" : v.Length <= 24 ? v : v.Substring(0, 23) + "…";

        /// <summary>
        /// The preset the host's file names (root preset; "" when none or no file) and whether its settings were changed since
        /// (§3.4 "（已修改）": the schema-listed values differ from the preset's; a missing preset file counts as changed).
        /// </summary>
        internal static (string Name, bool Modified) PresetNow()
        {
            if (!File.Exists(UserSettings.FilePath)) { return ("", false); }
            var user = UserSettingsFile.TryLoadUser(out _);
            string name = user?.Attribute("preset")?.Value?.Trim().ToLowerInvariant() ?? "";
            if (name.Length == 0) { return ("", false); }
            var preset = SettingsPresets.Load(name);
            return (name, preset == null || !SettingsPresets.Matches(user, preset));
        }

        /// <summary>A preset's name in the lines (原版, 平衡, 全自動; another word as written).</summary>
        internal static string Display(string name) => name switch
        {
            "vanilla" => "原版",
            "balanced" => "平衡",
            "autonomy" => "全自動",
            _ => name ?? "",
        };

        /// <summary>
        /// The round's line (§8.2): "[CWP 回合] 設定：改了 N 次（M 項）、預設組合 x 次、拒絕 r 次｜目前：平衡（已修改）"; null when
        /// nothing was written or refused since the last one (the counts start over once it is read: lobby writes go to the next
        /// round's line).
        /// </summary>
        public static string RoundLine()
        {
            if (edits + presets + refusals == 0) { return null; }
            var (preset, modified) = PresetNow();
            string now = preset.Length == 0 ? "沒有套用預設組合" : Display(preset) + (modified ? "（已修改）" : "");
            string line = $"[CWP 回合] 設定：改了 {edits} 次（{keysChanged} 項）、預設組合 {presets} 次、拒絕 {refusals} 次｜目前：{now}";
            edits = keysChanged = presets = refusals = 0;
            return line;
        }
    }
}
