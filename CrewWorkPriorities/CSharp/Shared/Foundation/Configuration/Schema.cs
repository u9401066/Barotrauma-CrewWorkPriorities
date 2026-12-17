// 2.22.2 (K1, SPEC-2.22.2-ADDENDUM §10): the typed config schema. Declared = every Fixes.Switch and Fixes.Number (they carry
// their words, default and range); Observed = what SectionReader's typed reads saw at load (first read wins). Child-element
// lists and profiles are not in the schema in 2.22.2. cwp_config validates against it and writes schema.json from it.
// 2.22.2 review: also the root attributes, <Logging detail> and every free-text read (Text: Board kinds/shadow).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace CrewWorkPriorities
{
    /// <summary>The type of one setting (2.22.2 §10).</summary>
    internal enum SettingType
    {
        /// <summary>true or false.</summary>
        Bool = 0,
        /// <summary>A number.</summary>
        Float,
        /// <summary>A whole number.</summary>
        Int,
        /// <summary>One word of a list.</summary>
        Choice,
        /// <summary>A list of identifiers.</summary>
        Ids,
        /// <summary>Free text.</summary>
        Text,
    }

    /// <summary>Where a setting's description comes from: declared in code (a Fixes switch) or observed at a typed read.</summary>
    internal enum SettingSource
    {
        /// <summary>Declared (Fixes.Switch, Fixes.Number, a new 2.22.2 setting).</summary>
        Declared = 0,
        /// <summary>Recorded by SectionReader at its first typed read.</summary>
        Observed,
    }

    /// <summary>One setting as the schema knows it (2.22.2 §10).</summary>
    internal sealed class SettingInfo
    {
        /// <summary>The element ("BoardFixes").</summary>
        public string Section;
        /// <summary>The attribute ("lives").</summary>
        public string Attr;
        /// <summary>Its type.</summary>
        public SettingType Type;
        /// <summary>The default, as written in the file.</summary>
        public string Default;
        /// <summary>The least value (numbers; NaN: none).</summary>
        public float Min = float.NaN;
        /// <summary>The largest value (numbers; NaN: none).</summary>
        public float Max = float.NaN;
        /// <summary>The allowed words (choices; null: any).</summary>
        public string[] Choices;
        /// <summary>A few Traditional Chinese words for menus and lines.</summary>
        public string Words;
        /// <summary>The group (the area word).</summary>
        public string Group;
        /// <summary>Declared or observed.</summary>
        public SettingSource Source;
    }

    /// <summary>
    /// The typed config schema (2.22.2 §10): every declared switch and number, and every setting the readers observed, for
    /// cwp_config and 2.22.3's in-game menu.
    /// </summary>
    internal static class Schema
    {
        /// <summary>Observed settings by "section.attr" (lower case), first read wins.</summary>
        private static readonly Dictionary<string, SettingInfo> observed = new Dictionary<string, SettingInfo>(StringComparer.Ordinal);

        /// <summary>Every known setting: the declared ones (in declaration order), then the observed ones not declared.</summary>
        public static IReadOnlyList<SettingInfo> All
        {
            get
            {
                var list = Declared().ToList();
                var seen = new HashSet<string>(list.Select(KeyOf), StringComparer.Ordinal);
                list.AddRange(observed.Values.Where(o => !seen.Contains(KeyOf(o))).OrderBy(o => o.Section, StringComparer.Ordinal).ThenBy(o => o.Attr, StringComparer.Ordinal));
                return list;
            }
        }

        /// <summary>The setting of <paramref name="section"/>.<paramref name="attr"/> (null: unknown); declared first, then observed.</summary>
        public static SettingInfo Find(string section, string attr)
        {
            string key = Key(section, attr);
            foreach (var d in Declared())
            {
                if (KeyOf(d) == key) { return d; }
            }
            return observed.TryGetValue(key, out var o) ? o : null;
        }

        /// <summary>A typed read at load (SectionReader): recorded the first time this section and attribute are read.</summary>
        internal static void Observe(string section, string attr, SettingType type, string defaultValue, float min = float.NaN, float max = float.NaN, string[] choices = null)
        {
            if (string.IsNullOrEmpty(section) || string.IsNullOrEmpty(attr)) { return; }
            string key = Key(section, attr);
            if (observed.ContainsKey(key)) { return; }
            observed[key] = new SettingInfo
            {
                Section = section, Attr = attr, Type = type, Default = defaultValue, Min = min, Max = max, Choices = choices,
                Words = "", Group = section, Source = SettingSource.Observed,
            };
        }

        /// <summary>Settings observed so far (cwp_config's listing).</summary>
        internal static int ObservedCount => observed.Count;

        /// <summary>Every Fixes switch (Bool) and number (Float with its range), described from the registry.</summary>
        private static IEnumerable<SettingInfo> Declared()
        {
            foreach (var s in Fixes.All)
            {
                yield return new SettingInfo
                {
                    Section = s.Section, Attr = s.Attr, Type = SettingType.Bool, Default = s.Default ? "true" : "false",
                    Words = s.Words, Group = s.Section, Source = SettingSource.Declared,
                };
            }
            foreach (var n in Fixes.Numbers)
            {
                yield return new SettingInfo
                {
                    Section = n.Section, Attr = n.Attr, Type = SettingType.Float, Default = n.Default.ToString(CultureInfo.InvariantCulture),
                    Min = n.Min, Max = n.Max, Words = "", Group = n.Section, Source = SettingSource.Declared,
                };
            }
            foreach (var extra in Extras()) { yield return extra; }
        }

        /// <summary>
        /// 2.22.2 review (foundation-11, consistency-5): the settings read outside SectionReader's typed reads: the root
        /// element's attributes (section "", Config.Load) and &lt;Logging detail&gt; (its area words).
        /// </summary>
        private static IEnumerable<SettingInfo> Extras()
        {
            SettingInfo Root(string attr, SettingType type, string value, float min, float max, string words) => new SettingInfo
            {
                Section = "", Attr = attr, Type = type, Default = value, Min = min, Max = max, Words = words, Group = "", Source = SettingSource.Declared,
            };
            yield return Root("enabled", SettingType.Bool, "true", float.NaN, float.NaN, "CWP 整個開關");
            yield return Root("disableunlisted", SettingType.Bool, "true", float.NaN, float.NaN, "沒列出的工作關掉");
            yield return Root("toppriority", SettingType.Float, (Barotrauma.AIObjectiveManager.LowestOrderPriority - 1).ToString(CultureInfo.InvariantCulture), 10f, Barotrauma.AIObjectiveManager.LowestOrderPriority - 1, "最高工作優先度");
            yield return Root("step", SettingType.Float, "3", 0.5f, 20f, "工作之間的優先度間隔");
            yield return Root("minpriority", SettingType.Float, "5", 1f, float.NaN, "最低工作優先度");
            yield return Root("combatrange", SettingType.Float, "6000", 0f, float.NaN, "戰鬥距離");
            yield return Root("trace", SettingType.Bool, "false", float.NaN, float.NaN, "記錄每次換工作");
            var areas = LogAreas.Names.Select(n => n.English.ToLowerInvariant()).Concat(LogAreas.Names.Select(n => n.Chinese)).Append("all").ToArray();
            yield return new SettingInfo
            {
                Section = "Logging", Attr = "detail", Type = SettingType.Ids, Default = "", Choices = areas,
                Words = "打開細節行的區域（逗號分開）", Group = "Logging", Source = SettingSource.Declared,
            };
        }

        private static string Key(string section, string attr) => (section ?? "").ToLowerInvariant() + "." + (attr ?? "").ToLowerInvariant();

        private static string KeyOf(SettingInfo s) => Key(s.Section, s.Attr);

        /// <summary>
        /// Checks a value against the setting's type, range and words: null when it is fine (<paramref name="normal"/> is the
        /// value as it will be written: "true"/"false", an invariant number, a lower-case word), else why not.
        /// </summary>
        internal static string Validate(SettingInfo s, string value, out string normal)
        {
            normal = (value ?? "").Trim();
            switch (s.Type)
            {
                case SettingType.Bool:
                    if (!bool.TryParse(normal, out bool b)) { return "要寫 true 或 false"; }
                    normal = b ? "true" : "false";
                    return null;
                case SettingType.Float:
                case SettingType.Int:
                    if (!float.TryParse(normal, NumberStyles.Float, CultureInfo.InvariantCulture, out float f)) { return "要寫數字"; }
                    if (!float.IsNaN(s.Min) && f < s.Min) { return $"最小 {s.Min.ToString(CultureInfo.InvariantCulture)}"; }
                    if (!float.IsNaN(s.Max) && f > s.Max) { return $"最大 {s.Max.ToString(CultureInfo.InvariantCulture)}"; }
                    normal = s.Type == SettingType.Int ? ((int)f).ToString(CultureInfo.InvariantCulture) : f.ToString(CultureInfo.InvariantCulture);
                    return null;
                case SettingType.Choice:
                    normal = normal.ToLowerInvariant();
                    return s.Choices == null || s.Choices.Contains(normal) ? null : $"可用 {string.Join(", ", s.Choices)}";
                case SettingType.Ids when s.Choices != null:
                    // 2.22.2 review: a list of known words (<Logging detail>): every word must be one of them.
                    var words = normal.Split(new[] { ',', ' ', '，', '、' }, StringSplitOptions.RemoveEmptyEntries);
                    var bad = words.Where(w => !s.Choices.Contains(w.ToLowerInvariant())).ToList();
                    if (bad.Count > 0) { return $"不認得 {string.Join(", ", bad)}（可用 {string.Join(", ", s.Choices)}）"; }
                    normal = string.Join(",", words);
                    return null;
                default:
                    return null;
            }
        }

        /// <summary>The schema as JSON (cwp_config schema writes it to schema.json): one object per setting.</summary>
        internal static string Json()
        {
            var sb = new StringBuilder("{\n  \"version\": \"2.22.2\",\n  \"settings\": [\n");
            var all = All;
            for (int i = 0; i < all.Count; i++)
            {
                var s = all[i];
                sb.Append("    {");
                sb.Append($"\"section\": {Quote(s.Section)}, \"attr\": {Quote(s.Attr)}, \"type\": {Quote(s.Type.ToString().ToLowerInvariant())}, ");
                sb.Append($"\"default\": {Quote(s.Default)}, ");
                if (!float.IsNaN(s.Min)) { sb.Append($"\"min\": {s.Min.ToString(CultureInfo.InvariantCulture)}, "); }
                if (!float.IsNaN(s.Max)) { sb.Append($"\"max\": {s.Max.ToString(CultureInfo.InvariantCulture)}, "); }
                if (s.Choices != null) { sb.Append($"\"choices\": [{string.Join(", ", s.Choices.Select(Quote))}], "); }
                sb.Append($"\"words\": {Quote(s.Words)}, \"group\": {Quote(s.Group)}, \"source\": {Quote(s.Source.ToString().ToLowerInvariant())}}}");
                sb.Append(i + 1 < all.Count ? ",\n" : "\n");
            }
            sb.Append("  ]\n}\n");
            return sb.ToString();
        }

        /// <summary>A JSON string literal (null: null).</summary>
        private static string Quote(string s)
        {
            if (s == null) { return "null"; }
            var sb = new StringBuilder("\"");
            foreach (char c in s)
            {
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < ' ') { sb.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture)); }
                        else { sb.Append(c); }
                        break;
                }
            }
            return sb.Append('"').ToString();
        }
    }
}
