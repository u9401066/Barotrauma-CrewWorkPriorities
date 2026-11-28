using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// One settings element of priorities.xml (&lt;Gunnery&gt;, &lt;Husks&gt;…) and the module code that reads it. Each module
    /// lists its sections in <see cref="Modules"/>; <see cref="Config.Load"/> reads them all, every one isolated from the
    /// others' errors, and warns about attributes nobody read (typos) and elements nobody knows.
    /// </summary>
    internal sealed class SettingsSection
    {
        /// <summary>The element name as the docs write it (matched ignoring case).</summary>
        public readonly string Tag;
        public readonly Action<SectionReader> Load;
        /// <summary>Read before the item catalog is rebuilt (the catalog depends on it: the armory's weapon rules).</summary>
        public bool BeforeCatalog;
        /// <summary>Every element with this name counts (merged), not just the last one.</summary>
        public bool Merged;

        public SettingsSection(string tag, Action<SectionReader> load)
        {
            Tag = tag;
            Load = load;
        }
    }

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

        public string Text(string name)
        {
            read.Add(name);
            return Element?.Attribute(name)?.Value?.Trim();
        }

        public bool Bool(string name, bool defaultValue)
        {
            read.Add(name);
            return Element == null ? defaultValue : Config.GetBool(Element, name, defaultValue);
        }

        public float Float(string name, float defaultValue)
        {
            read.Add(name);
            return Element == null ? defaultValue : Config.GetFloat(Element, name, defaultValue);
        }

        public float Float(string name, float defaultValue, float min, float max) =>
            Element == null ? Float(name, defaultValue) : MathHelper.Clamp(Float(name, defaultValue), min, max);

        public int Int(string name, int defaultValue, int min, int max)
        {
            float value = Float(name, defaultValue);
            return Element == null ? defaultValue : (int)MathHelper.Clamp(value, min, max);
        }

        /// <summary>A work priority: 1 up to the top work priority.</summary>
        public float Priority(string name, float defaultValue) => Float(name, defaultValue, 1f, Config.TopPriority);

        /// <summary>Comma/space separated ids or tags (<paramref name="defaultValue"/> when the attribute is missing).</summary>
        public Identifier[] Ids(string name, string defaultValue = null) => Config.SplitIds(Text(name) ?? defaultValue).ToArray();

        /// <summary>One of a few words; anything else is a warning and the default.</summary>
        public string Choice(string name, string defaultValue, params string[] allowed)
        {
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

        public void Warn(string text) => Warnings.Add(text);

        public void WarnUnknownItems(IEnumerable<Identifier> ids, string tag) => Config.WarnUnknownItems(ids, Tag, tag, Warnings);

        /// <summary>Attributes of the element that no code asked for: most likely typos.</summary>
        public IEnumerable<string> Unread() =>
            Element == null ? Enumerable.Empty<string>() : Element.Attributes().Select(a => a.Name.LocalName).Where(n => !read.Contains(n));

        /// <summary>The attribute name meant, when only the case is wrong (null otherwise).</summary>
        public string CaseOf(string name) => read.FirstOrDefault(r => r.Equals(name, StringComparison.OrdinalIgnoreCase));
    }
}
