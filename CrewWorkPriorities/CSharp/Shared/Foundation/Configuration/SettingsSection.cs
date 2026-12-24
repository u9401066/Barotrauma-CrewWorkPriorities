using Barotrauma;
using System;

namespace CrewWorkPriorities
{
    /// <summary>
    /// One settings element of priorities.xml (&lt;Gunnery&gt;, &lt;Husks&gt;…) and the module code that reads it. Each feature
    /// names its own in <see cref="Module.Sections"/>; <see cref="Config.Load"/> reads them all, every one isolated from the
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
        /// <summary>
        /// 2.22.3: the settings window's tab, when the feature names it (an adapter's section; SchemaLayout's table holds the
        /// rest). Null: the table's.
        /// </summary>
        public SettingTab? Tab;
        /// <summary>2.27.0 (M20): nothing in the element has any effect without a mod that brings this (SchemaNeeds holds the rest).</summary>
        public Capability? Needs;

        public SettingsSection(string tag, Action<SectionReader> load)
        {
            Tag = tag;
            Load = load;
        }
    }
}
