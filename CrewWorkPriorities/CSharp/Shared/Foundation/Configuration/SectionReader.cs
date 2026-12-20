using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Reads one section: a missing element or attribute gives the default, numbers are clamped to their range, and
    /// every attribute asked for is remembered so the rest can be reported as unknown.
    /// </summary>
    internal sealed class SectionReader
    {
        public readonly string Tag;
        /// <summary>The section's element (the last one if repeated); null when the file doesn't have it.</summary>
        public readonly XElement Element;
        public readonly XElement Root;
        public readonly List<string> Warnings;
        /// <summary>Exact names: XElement.Attribute is case-sensitive, so "Watch" isn't "watch" (and is reported).</summary>
        private readonly HashSet<string> read = new HashSet<string>(StringComparer.Ordinal);

        public SectionReader(string tag, XElement element, XElement root, List<string> warnings)
        {
            Tag = tag;
            Element = element;
            Root = root;
            Warnings = warnings;
        }

        public bool Present => Element != null;

        /// <summary>Every element with the section's name (for merged sections like &lt;Precious&gt;).</summary>
        public IEnumerable<XElement> All => Config.Children(Root, Tag);

        public IEnumerable<XElement> Children(string name) => Element == null ? Enumerable.Empty<XElement>() : Config.Children(Element, name);

        /// <summary>Free text. 2.22.2 review (consistency-5): recorded in the schema as Text (a typed read before it wins).</summary>
        public string Text(string name)
        {
            read.Add(name);
            Schema.Observe(Tag, name, SettingType.Text, "");
            return Element?.Attribute(name)?.Value?.Trim();
        }

        /// <summary>true/false (missing or unreadable: the default). 2.22.2: recorded in the schema as Bool.</summary>
        public bool Bool(string name, bool defaultValue)
        {
            read.Add(name);
            Schema.Observe(Tag, name, SettingType.Bool, defaultValue ? "true" : "false");
            return Element == null ? defaultValue : Config.GetBool(Element, name, defaultValue);
        }

        /// <summary>A number (missing or unreadable: the default). 2.22.2: recorded in the schema as Float without a range.</summary>
        public float Float(string name, float defaultValue)
        {
            Schema.Observe(Tag, name, SettingType.Float, Invariant(defaultValue));
            return RawFloat(name, defaultValue);
        }

        /// <summary>A number clamped to min..max. 2.22.2: recorded in the schema with its range.</summary>
        public float Float(string name, float defaultValue, float min, float max)
        {
            Schema.Observe(Tag, name, SettingType.Float, Invariant(defaultValue), min, max);
            return Element == null ? RawFloat(name, defaultValue) : MathHelper.Clamp(RawFloat(name, defaultValue), min, max);
        }

        /// <summary>A whole number clamped to min..max. 2.22.2: recorded in the schema as Int with its range.</summary>
        public int Int(string name, int defaultValue, int min, int max)
        {
            Schema.Observe(Tag, name, SettingType.Int, defaultValue.ToString(System.Globalization.CultureInfo.InvariantCulture), min, max);
            float value = RawFloat(name, defaultValue);
            return Element == null ? defaultValue : (int)MathHelper.Clamp(value, min, max);
        }

        /// <summary>The attribute as a number, marked read, not recorded (the typed readers record).</summary>
        private float RawFloat(string name, float defaultValue)
        {
            read.Add(name);
            return Element == null ? defaultValue : Config.GetFloat(Element, name, defaultValue);
        }

        private static string Invariant(float f) => f.ToString(System.Globalization.CultureInfo.InvariantCulture);

        /// <summary>A work priority: 1 up to the top work priority.</summary>
        public float Priority(string name, float defaultValue) => Float(name, defaultValue, 1f, Config.TopPriority);

        /// <summary>Comma/space separated ids or tags (<paramref name="defaultValue"/> when the attribute is missing). 2.22.2: recorded as Ids.</summary>
        public Identifier[] Ids(string name, string defaultValue = null)
        {
            Schema.Observe(Tag, name, SettingType.Ids, defaultValue ?? "");
            return Config.SplitIds(Text(name) ?? defaultValue).ToArray();
        }

        /// <summary>One of a few words; anything else is a warning and the default. 2.22.2: recorded as Choice with its words.</summary>
        public string Choice(string name, string defaultValue, params string[] allowed)
        {
            Schema.Observe(Tag, name, SettingType.Choice, defaultValue, choices: allowed);
            string value = (Text(name) ?? defaultValue).Trim().ToLowerInvariant();
            if (allowed.Contains(value)) { return value; }
            Warnings.Add($"{Tag}：{name}=\"{value}\" 無效（可用 {string.Join(", ", allowed)}），改用 {defaultValue}");
            return defaultValue;
        }

        /// <summary>Attributes the section reads by itself (not through this reader).</summary>
        public void Known(params string[] names)
        {
            foreach (var name in names) { read.Add(name); }
        }

        /// <summary>
        /// 2.22.2 (C0, ADDENDUM §10): attributes a version removed (M1/M2's combat keys): never read, never warned as a typo;
        /// one note per server start when the file still has one ("已移除，不再讀取"; 2.22.2 review, foundation-12: not again at
        /// every reload, and marked （使用者設定） when the host's settings.xml holds it).
        /// </summary>
        public void Retire(params string[] names)
        {
            foreach (var name in names) { RetireOne(name, null); }
        }

        /// <summary>
        /// 2.22.4 review (spec-10): retires one attribute with its own warning text (SPEC-2.22.4 §8: "設定 Dispatch.enabled
        /// 已退休（2.17.1 據點路徑已刪除）"); otherwise as <see cref="Retire(string[])"/>.
        /// </summary>
        public void RetireWith(string name, string message) => RetireOne(name, message);

        /// <summary>Marks one attribute retired; one warning per server start when the file still sets it.</summary>
        private void RetireOne(string name, string message)
        {
            retiredKeys.Add(Tag.ToLowerInvariant() + "." + name.ToLowerInvariant());
            if (!read.Add(name)) { return; }
            if (Element?.Attribute(name) == null || !retiredSaid.Add(Tag + "." + name)) { return; }
            Warnings.Add((message ?? $"<{Tag} {name}> 已移除，不再讀取（可以從設定檔刪掉）") + (UserSettings.FromUser(Tag, name) ? Config.UserTag : ""));
        }

        /// <summary>
        /// 2.22.9 (C0, SPEC-2.22.9 §3.2, D1): retires attributes without a warning each (the Fixes rows of Fixes.Retired.cs and
        /// &lt;Board claims&gt;): never read, skipped by cwp_config import (<see cref="IsRetired"/>), and a key the file still sets
        /// joins the per-start list that <see cref="RetiredNote"/> turns into one line.
        /// </summary>
        public void RetireQuiet(params string[] names)
        {
            foreach (var name in names)
            {
                retiredKeys.Add(Tag.ToLowerInvariant() + "." + name.ToLowerInvariant());
                if (!read.Add(name)) { continue; }
                var attribute = Element?.Attribute(name);
                if (attribute == null) { continue; }
                string key = Tag + "." + name;
                if (!retiredFound.ContainsKey(key)) { retiredFound[key] = string.Equals(attribute.Value.Trim(), "false", StringComparison.OrdinalIgnoreCase); }
            }
        }

        /// <summary>Retired keys the settings files still set this server start ("Tag.name" → it read false).</summary>
        private static readonly Dictionary<string, bool> retiredFound = new Dictionary<string, bool>(StringComparer.Ordinal);

        /// <summary>The retired-key note was already written this server start.</summary>
        private static bool retiredNoted;

        /// <summary>2.22.9 (§10.2 RESULT retired_keys, §10.3 設定 (a)): retired keys the settings files still set this server start.</summary>
        internal static int RetiredFoundCount => retiredFound.Count;

        /// <summary>2.22.9 (§10.3 設定 (a)): the retired-key note was written this server start.</summary>
        internal static bool RetiredNoteSaid => retiredNoted;

        /// <summary>
        /// 2.22.9: the line text of an id with its values (Wiring sets it to Lines.Get; Foundation cannot see Crew). Null: the
        /// Traditional Chinese default below.
        /// </summary>
        internal static Func<string, string, (string Key, string Value)[], string> Say;

        /// <summary>
        /// 2.22.9 review (removal-8, settings-6): the speech language ("Traditional Chinese", "English"…; Wiring sets it to
        /// Lines.Language). Only a Traditional Chinese note names the keys by their zh-TW words; any other names "Section.attr".
        /// </summary>
        internal static Func<string> Language;

        /// <summary>
        /// 2.22.9 (§3.2, §9 settings.retired / settings.retired.off): the one note per server start about retired keys the
        /// settings files still set, or null (none, or already said). 2.22.9 review (settings-5, settings-6, removal-8): the keys
        /// the host had switched off that are now always on (<paramref name="forcedOn"/>: a 2.22.9 row; a 2.22.2 row's behaviour
        /// was deleted, not forced on) are named first, every one of them; then others up to 8 in all, then "等 n 項"
        /// (settings.retired.more). A Traditional Chinese note names a key by <paramref name="words"/>, any other language by
        /// its "Section.attr".
        /// </summary>
        internal static string RetiredNote(Func<string, string> words, Func<string, bool> forcedOn)
        {
            if (retiredNoted || retiredFound.Count == 0) { return null; }
            retiredNoted = true;
            string language = Language?.Invoke() ?? "Traditional Chinese";
            bool traditional = language.Equals("Traditional Chinese", StringComparison.OrdinalIgnoreCase);
            bool chinese = language.IndexOf("Chinese", StringComparison.OrdinalIgnoreCase) >= 0;
            var names = new List<string>();
            int off = 0, rest = 0;
            foreach (var pair in retiredFound)
            {
                if (!pair.Value || (forcedOn != null && !forcedOn(pair.Key))) { continue; }
                off++;
                names.Add(traditional ? words?.Invoke(pair.Key) ?? pair.Key : pair.Key);
            }
            foreach (var pair in retiredFound)
            {
                if (pair.Value && (forcedOn == null || forcedOn(pair.Key))) { continue; }
                if (names.Count < 8) { names.Add(traditional ? words?.Invoke(pair.Key) ?? pair.Key : pair.Key); }
                else { rest++; }
            }
            var culture = System.Globalization.CultureInfo.InvariantCulture;
            string list = string.Join(chinese ? "、" : ", ", names) + (rest > 0 ? Text("settings.retired.more", "…等 [n] 項", ("n", rest.ToString(culture))) : "");
            string line = Text("settings.retired", "已退役的設定 [n] 項（已忽略）：[keys]。", ("n", retiredFound.Count.ToString(culture)), ("keys", list));
            if (off > 0) { line += (line.EndsWith(".", StringComparison.Ordinal) ? " " : "") + Text("settings.retired.off", "其中前 [k] 項你曾關掉，現在一律開。", ("k", off.ToString(culture))); }
            return line;
        }

        /// <summary>A line through <see cref="Say"/>, or <paramref name="zhTw"/> with its placeholders filled when nothing is wired.</summary>
        private static string Text(string id, string zhTw, params (string Key, string Value)[] vars)
        {
            if (Say != null) { return Say(id, zhTw, vars); }
            string text = zhTw;
            foreach (var (key, value) in vars) { text = text.Replace("[" + key + "]", value); }
            return text;
        }

        /// <summary>Every retired attribute the sections declared at their last read ("tag.name", lower case).</summary>
        private static readonly HashSet<string> retiredKeys = new HashSet<string>(StringComparer.Ordinal);

        /// <summary>2.22.2 review (consistency-1): <paramref name="tag"/>.<paramref name="name"/> is a removed key (cwp_config import skips it).</summary>
        internal static bool IsRetired(string tag, string name) => retiredKeys.Contains((tag ?? "").ToLowerInvariant() + "." + (name ?? "").ToLowerInvariant());

        /// <summary>Retired attributes already noted this server start ("Tag.name").</summary>
        private static readonly HashSet<string> retiredSaid = new HashSet<string>(StringComparer.Ordinal);

        public void Warn(string text) => Warnings.Add(text);

        public void WarnUnknownItems(IEnumerable<Identifier> ids, string tag) => Config.WarnUnknownItems(ids, Tag, tag, Warnings);

        /// <summary>Attributes of the element that no code asked for: most likely typos.</summary>
        public IEnumerable<string> Unread() =>
            Element == null ? Enumerable.Empty<string>() : Element.Attributes().Select(a => a.Name.LocalName).Where(n => !read.Contains(n));

        /// <summary>The attribute name meant, when only the case is wrong (null otherwise).</summary>
        public string CaseOf(string name) => read.FirstOrDefault(r => r.Equals(name, StringComparison.OrdinalIgnoreCase));
    }
}
