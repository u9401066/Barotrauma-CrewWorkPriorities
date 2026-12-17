// contract 2.21.1 (base commit). Owner after fan-out: Q1 (this file: the registry, the round-start description, the legacy
// round). Each package owns its own part (Fixes.Handover.cs Q2, Fixes.Damage.cs and Fixes.Knowing.cs Q3, Fixes.Care.cs and
// Fixes.Minds.cs Q4, Fixes.Stations.cs Q5) and reads its switches as Fixes.X.On. priorities.xml already has every element.
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The switches of the 2.21.3 behaviour fixes: one settings element per area (&lt;HandoverFixes&gt;, &lt;DamageFixes&gt;,
    /// &lt;KnowingFixes&gt;, &lt;CareFixes&gt;, &lt;MindFixes&gt;, &lt;StationFixes&gt;, &lt;CombatFixes&gt;, &lt;GearFixes&gt;; 2.22.0: &lt;ShipFixes&gt;), each attribute a switch whose safe default is
    /// the fix on and whose "false" is 2.21.0. cwp_board legacy turns every one off for the round (<see cref="LegacyRound"/>),
    /// together with the board, which with the rest of cwp_board legacy is 2.20.7. The round-start line lists them all.
    /// </summary>
    internal static partial class Fixes
    {
        /// <summary>One switch: an attribute of an area's element, on by default; <see cref="On"/> is what the code asks.</summary>
        internal sealed class Switch
        {
            /// <summary>The settings element ("HandoverFixes").</summary>
            public readonly string Section;
            /// <summary>The attribute ("endcause").</summary>
            public readonly string Attr;
            /// <summary>What it does, in a few Traditional Chinese words, for the round-start line ("結束原因").</summary>
            public readonly string Words;
            /// <summary>The value when the attribute is missing (true: the fix is on).</summary>
            public readonly bool Default;
            /// <summary>The value read from priorities.xml.</summary>
            public bool Value;

            /// <summary>Builds a switch at its default.</summary>
            public Switch(string section, string attr, bool defaultValue, string words)
            {
                Section = section;
                Attr = attr;
                Default = defaultValue;
                Value = defaultValue;
                Words = words ?? "";
            }

            /// <summary>The fix is in force: switched on in priorities.xml and not a cwp_board legacy round.</summary>
            public bool On => Value && !LegacyRound;
        }

        /// <summary>A number of an area's element (a fix's parameter; the fix's own switch decides whether it is used).</summary>
        internal sealed class Number
        {
            /// <summary>The settings element.</summary>
            public readonly string Section;
            /// <summary>The attribute.</summary>
            public readonly string Attr;
            /// <summary>The value when the attribute is missing.</summary>
            public readonly float Default;
            /// <summary>The smallest value accepted.</summary>
            public readonly float Min;
            /// <summary>The largest value accepted.</summary>
            public readonly float Max;
            /// <summary>The value read from priorities.xml (clamped to Min..Max).</summary>
            public float Value;

            /// <summary>Builds a number at its default.</summary>
            public Number(string section, string attr, float defaultValue, float min, float max)
            {
                Section = section;
                Attr = attr;
                Default = defaultValue;
                Min = min;
                Max = max;
                Value = defaultValue;
            }
        }

        /// <summary>The settings elements of the fixes, one per area, in the order the round-start line lists them.</summary>
        public static readonly string[] Sections = { "HandoverFixes", "DamageFixes", "KnowingFixes", "CareFixes", "MindFixes", "StationFixes", "CombatFixes", "GearFixes", "ShipFixes", "HomeFixes" };

        /// <summary>Every switch, in declaration order (filled by the parts' static fields; no initializer: see <see cref="Add"/>).</summary>
        private static List<Switch> switches;
        /// <summary>Every number (filled like <see cref="switches"/>).</summary>
        private static List<Number> numbers;

        /// <summary>cwp_board legacy is in force this round: every switch reads off (set by BoardKinds.Legacy, cleared at the next round).</summary>
        public static bool LegacyRound;

        /// <summary>Every switch.</summary>
        public static IReadOnlyList<Switch> All => (IReadOnlyList<Switch>)switches ?? System.Array.Empty<Switch>();

        /// <summary>Every number (a fix's parameter).</summary>
        public static IReadOnlyList<Number> Numbers => (IReadOnlyList<Number>)numbers ?? System.Array.Empty<Number>();

        /// <summary>The module: the nine elements, read by <see cref="Config.Load"/> (literal tags: inspect's module index reads them).</summary>
        internal static Module Register() => new Module("2.21.3 修正")
        {
            Sections = new[]
            {
                new SettingsSection("HandoverFixes", r => Read(r, "HandoverFixes")),
                new SettingsSection("DamageFixes", r => Read(r, "DamageFixes")),
                new SettingsSection("KnowingFixes", r => Read(r, "KnowingFixes")),
                new SettingsSection("CareFixes", r => Read(r, "CareFixes")),
                new SettingsSection("MindFixes", r => Read(r, "MindFixes")),
                new SettingsSection("StationFixes", r => Read(r, "StationFixes")),
                new SettingsSection("CombatFixes", r => Read(r, "CombatFixes")),
                new SettingsSection("GearFixes", r => Read(r, "GearFixes")),
                new SettingsSection("ShipFixes", r => Read(r, "ShipFixes")),
                new SettingsSection("HomeFixes", r => Read(r, "HomeFixes")),
            },
        };

        /// <summary>
        /// Registers a switch (from a part's static field). The list has no field initializer on purpose: partial parts'
        /// initializers run in no defined order, so the list is created by the first switch that needs it.
        /// </summary>
        private static Switch Add(string section, string attr, bool defaultValue, string words)
        {
            var s = new Switch(section, attr, defaultValue, words);
            (switches ??= new List<Switch>()).Add(s);
            return s;
        }

        /// <summary>Registers a number (from a part's static field), like <see cref="Add"/>.</summary>
        private static Number AddNumber(string section, string attr, float defaultValue, float min, float max)
        {
            var n = new Number(section, attr, defaultValue, min, max);
            (numbers ??= new List<Number>()).Add(n);
            return n;
        }

        /// <summary>Reads one element: every switch and number registered for it (missing attribute: its default).</summary>
        private static void Read(SectionReader r, string section)
        {
            foreach (var s in All.Where(s => s.Section == section)) { s.Value = r.Bool(s.Attr, s.Default); }
            if (numbers == null) { return; }
            foreach (var n in numbers.Where(n => n.Section == section)) { n.Value = r.Float(n.Attr, n.Default, n.Min, n.Max); }
        }

        /// <summary>
        /// Every switch's state for the round-start line: "交班 結束原因 開、缺席預算 開…｜損管 …", and "legacy：全關" in a
        /// cwp_board legacy round. Off switches are listed first in each area so a changed default stands out.
        /// </summary>
        public static string Describe()
        {
            if (LegacyRound) { return "2.21.3 修正：本回合 legacy，全關"; }
            var sb = new StringBuilder("2.21.3 修正：");
            bool firstArea = true;
            foreach (string section in Sections)
            {
                var list = All.Where(s => s.Section == section).OrderBy(s => s.Value).ToList();
                if (list.Count == 0) { continue; }
                if (!firstArea) { sb.Append("｜"); }
                firstArea = false;
                sb.Append(AreaWords(section)).Append(' ');
                sb.Append(string.Join("、", list.Select(s => $"{s.Words} {(s.Value ? "開" : "關")}")));
            }
            if (firstArea) { sb.Append("沒有開關"); }
            return sb.ToString();
        }

        /// <summary>An area's element in the round-start line's words ("HandoverFixes" → 交班).</summary>
        private static string AreaWords(string section) => section switch
        {
            "HandoverFixes" => "交班",
            "DamageFixes" => "損管",
            "KnowingFixes" => "知情",
            "CareFixes" => "救治",
            "MindFixes" => "心智",
            "StationFixes" => "崗位",
            "CombatFixes" => "近身協同",
            "GearFixes" => "戰備換裝",
            "ShipFixes" => "船況（2.22）",
            "HomeFixes" => "母港（2.22.1）",
            _ => section,
        };
    }
}
