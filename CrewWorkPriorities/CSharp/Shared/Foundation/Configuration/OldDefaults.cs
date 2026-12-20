// 2.22.10 C0 (SPEC-2.22.10 §3.12, D-10.25): the shipped defaults that changed in 2.22.x for keys still in the schema, read by
// cwp_config import (ConfigConsole). Rows from the priorities.xml history between the 2.22.0 release and v2.22.9 (C0 read
// every tag's file): <Board kinds> twice (2.22.1 added keep/deliver/restock, 2.22.2 job/boarding/extract) and
// <CareFixes outsideretry> (false until 2.22.7). Integrator-owned; off the tick path (console only), LINQ allowed.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;

namespace CrewWorkPriorities
{
    /// <summary>One shipped default that a later version changed.</summary>
    internal readonly struct OldDefault
    {
        /// <summary>The settings element ("CareFixes").</summary>
        public readonly string Section;
        /// <summary>The attribute ("outsideretry").</summary>
        public readonly string Attr;
        /// <summary>The value the older versions shipped (a list in its normal form: no spaces, lower case).</summary>
        public readonly string Value;
        /// <summary>The first version that shipped another default ("2.22.7").</summary>
        public readonly string ChangedIn;
        /// <summary>Builds a row.</summary>
        public OldDefault(string section, string attr, string value, string changedIn)
        {
            Section = section;
            Attr = attr;
            Value = value;
            ChangedIn = changedIn;
        }
    }

    /// <summary>
    /// The old shipped defaults (2.22.10 §3.12). Import treats a value equal to the default of the file's version as "not the
    /// host's choice" (the current default applies) and says which version changed it. priorities.xml has no version attribute,
    /// so <see cref="VersionOf"/> reads one from the content: a copy with a key 2.22.7 added is "2.22.7" (an old value there,
    /// such as outsideretry="false", is the host's choice and is imported); any other copy has no version and matches every
    /// old default, as 2.22.2's list did (2.22.10 recheck 2, r2a-1: the outsideretry row stays live for 2.22.6.x copies).
    /// </summary>
    internal static class OldDefaults
    {
        /// <summary>The rows, oldest first per key.</summary>
        public static readonly OldDefault[] Rows =
        {
            new OldDefault("Board", "kinds", "treat,carry,seekcare,selfcare,gun,watch,helm,standby,suit,fuel", "2.22.1"),
            new OldDefault("Board", "kinds", "treat,carry,seekcare,selfcare,gun,watch,helm,standby,suit,fuel,keep,deliver,restock", "2.22.2"),
            new OldDefault("CareFixes", "outsideretry", "false", "2.22.7"),
        };

        /// <summary>
        /// Keys 2.22.7's priorities.xml added and every later one still ships (checked against the v2.22.6.1 and v2.22.7 tags):
        /// a copy with any of them is at least 2.22.7.
        /// </summary>
        private static readonly (string Section, string Attr)[] Since2227 =
        {
            ("StockFixes", "storage"), ("StockFixes", "persist"), ("StockFixes", "shelfswap"), ("HomeFixes", "stationcap"),
            ("HomeFixes", "stationfuel"), ("HomeFixes", "widthfold"), ("IncidentFixes", "salvagewrecks"),
        };

        /// <summary>
        /// The version of an edited priorities.xml: its version attribute, else "2.22.7" when it has a key that version added
        /// (<see cref="Since2227"/>), else null (an older copy: every old default counts).
        /// </summary>
        public static string VersionOf(XElement root)
        {
            if (root == null) { return null; }
            string stated = (string)root.Attribute("version");
            if (!string.IsNullOrEmpty(stated)) { return stated; }
            foreach (var (section, attr) in Since2227)
            {
                if (root.Elements().Any(e => Same(e.Name.LocalName, section) && e.Attributes().Any(a => Same(a.Name.LocalName, attr)))) { return "2.22.7"; }
            }
            return null;
        }

        /// <summary>
        /// The version that changed the default <paramref name="value"/> of section.attr had (null: not an old default for a
        /// file of <paramref name="fileVersion"/>). A row counts for files older than its ChangedIn and not older than the
        /// key's previous row's ChangedIn; with no file version every row counts.
        /// </summary>
        public static string Match(string section, string attr, string value, string fileVersion)
        {
            string normal = Normal(value);
            string since = null;
            foreach (var row in Rows.Where(r => Same(r.Section, section) && Same(r.Attr, attr)))
            {
                bool inRange = string.IsNullOrEmpty(fileVersion) ||
                    (Compare(fileVersion, row.ChangedIn) < 0 && (since == null || Compare(fileVersion, since) >= 0));
                if (inRange && row.Value == normal) { return row.ChangedIn; }
                since = row.ChangedIn;
            }
            return null;
        }

        /// <summary>A value compared without spaces and case (lists as "a,b,c").</summary>
        public static string Normal(string value) =>
            string.Join(",", (value ?? "").Split(new[] { ',', ' ' }, StringSplitOptions.RemoveEmptyEntries)).ToLowerInvariant();

        /// <summary>Case-insensitive name equality.</summary>
        private static bool Same(string a, string b) => string.Equals(a ?? "", b ?? "", StringComparison.OrdinalIgnoreCase);

        /// <summary>Compares two dotted versions part by part ("2.22.6.1" &gt; "2.22.6"); a non-number part counts as 0.</summary>
        internal static int Compare(string a, string b)
        {
            var x = (a ?? "").TrimStart('v', 'V').Split('.');
            var y = (b ?? "").TrimStart('v', 'V').Split('.');
            for (int i = 0; i < Math.Max(x.Length, y.Length); i++)
            {
                int p = i < x.Length && int.TryParse(x[i], out int px) ? px : 0;
                int q = i < y.Length && int.TryParse(y[i], out int qy) ? qy : 0;
                if (p != q) { return p.CompareTo(q); }
            }
            return 0;
        }
    }
}
