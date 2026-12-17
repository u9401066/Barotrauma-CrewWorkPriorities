using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;

namespace CrewWorkPriorities
{
    /// <summary>2.20.5's &lt;HomePort&gt; settings, folded into &lt;Home&gt; and &lt;Refuel&gt;.</summary>
    internal static partial class Refuel
    {
        /// <summary>
        /// The one reader of 2.20.5's &lt;HomePort&gt; (2.20.6 folded the outpost's life support into the home scope and the
        /// machine upkeep). A player's priorities.xml from 2.20.5 still has it: each of its nine attributes is read every
        /// time (so none is reported as unknown), and carried over to &lt;Home&gt; or &lt;Refuel&gt; wherever those don't set
        /// the same thing themselves (the new elements win, attribute by attribute). Read after both, as this module's
        /// second section.
        /// </summary>
        internal static class LegacySettings
        {
            /// <summary>Every attribute &lt;HomePort&gt; had.</summary>
            internal static readonly string[] Attributes = { "enabled", "oxygen", "fuel", "critical", "lead", "priority", "air", "spareoxygen", "sparefuel" };

            /// <summary>Where each old attribute goes: the section and its attribute there (enabled goes to two places).</summary>
            internal static readonly (string From, string Section, string To)[] Map =
            {
                ("enabled", "Home", "enabled"), ("enabled", "Refuel", "station"),
                ("oxygen", "Refuel", "oxygen"), ("fuel", "Refuel", "fuel"), ("critical", "Refuel", "critical"),
                ("lead", "Refuel", "lead"), ("priority", "Refuel", "priority"), ("air", "Refuel", "airwarn"),
                ("spareoxygen", "Home", "reserveoxygen"), ("sparefuel", "Home", "reservefuel")
            };

            /// <summary>The merge was written to the console this session (once is enough).</summary>
            private static bool said;

            /// <summary>All nine attributes, read through the reader (so none is "unknown"); only those the element has are returned.</summary>
            internal static Dictionary<string, string> ReadAll(SectionReader r)
            {
                var values = new Dictionary<string, string>(StringComparer.Ordinal);
                foreach (var name in Attributes)
                {
                    if (r.Text(name) is string value) { values[name] = value; }
                }
                return values;
            }

            /// <summary>
            /// What the old values become (checked by cwp:selftest): for each old attribute the element has, its new place,
            /// unless the new element already sets that attribute (<paramref name="newHas"/>(section, attribute)).
            /// </summary>
            internal static List<(string Section, string Attribute, string Value)> Mapping(IReadOnlyDictionary<string, string> legacy, Func<string, string, bool> newHas) =>
                Map.Where(m => legacy.ContainsKey(m.From) && !newHas(m.Section, m.To)).Select(m => (m.Section, m.To, legacy[m.From])).ToList();

            /// <summary>Reads &lt;HomePort&gt; and re-reads &lt;Home&gt; and &lt;Refuel&gt; with the old values filled in where they set nothing.</summary>
            public static void Load(SectionReader r)
            {
                var legacy = ReadAll(r);
                if (!r.Present || legacy.Count == 0) { return; }
                var home = Config.Children(r.Root, "Home").LastOrDefault();
                var refuel = Config.Children(r.Root, "Refuel").LastOrDefault();
                XElement Of(string section) => section == "Home" ? home : refuel;
                var mapped = Mapping(legacy, (section, name) => Of(section)?.Attribute(name) != null);
                if (mapped.Count == 0) { return; }
                // Warnings about the new elements were given when they were read; these re-reads only fill in.
                var quiet = new List<string>();
                if (mapped.Any(m => m.Section == "Home")) { HomeScope.Settings.Load(new SectionReader("Home", Merged("Home", home, mapped), r.Root, quiet)); }
                if (mapped.Any(m => m.Section == "Refuel")) { Settings.Load(new SectionReader("Refuel", Merged("Refuel", refuel, mapped), r.Root, quiet)); }
                if (said) { return; }
                said = true;
                CrewWorkPriorities.Log.Line($"[CWP 設定] <HomePort> 已併入 <Home>/<Refuel>：{string.Join("、", mapped.Select(m => $"{m.Section} {m.Attribute}={m.Value}"))}" +
                    "（之後請改寫成新的設定，<HomePort> 可以刪掉）", Color.LightBlue);
            }

            /// <summary>The new element's own attributes with the mapped old ones added where it has none.</summary>
            private static XElement Merged(string section, XElement own, List<(string Section, string Attribute, string Value)> mapped)
            {
                var merged = own != null ? new XElement(own) : new XElement(section);
                foreach (var m in mapped.Where(m => m.Section == section && merged.Attribute(m.Attribute) == null)) { merged.SetAttributeValue(m.Attribute, m.Value); }
                return merged;
            }
        }
    }
}
