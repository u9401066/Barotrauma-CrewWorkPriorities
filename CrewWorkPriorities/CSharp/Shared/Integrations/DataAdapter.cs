// contract 2.22.2 C0 (SPEC-2.22.2-ADDENDUM §24.2, §24.3). Owner after fan-out: K1.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// An adapter read from its integration.xml (&lt;Integration key name packages workshop dlc owns /&gt;): it detects the mod
    /// and declares nothing. Every mod has one; a code adapter (K1) wraps it to declare facts and fixes.
    /// </summary>
    internal sealed class DataAdapter : IIntegration
    {
        /// <summary>The switch name and folder key.</summary>
        public string Key { get; }
        /// <summary>The name for lines ("HaloWeapons").</summary>
        public readonly string DisplayName;
        /// <summary>The package names it is detected by.</summary>
        public readonly string[] Packages;
        /// <summary>The Steam workshop ids it is detected by.</summary>
        public readonly string[] Workshop;
        /// <summary>The DLC's Steam app id ("" when it isn't a DLC).</summary>
        public readonly string Dlc;
        /// <summary>The item and affliction ids it owns (lint R26 reads them from the file).</summary>
        public readonly string[] Owns;

        /// <summary>Reads one &lt;Integration&gt; element.</summary>
        public DataAdapter(XElement e)
        {
            Key = ((string)e?.Attribute("key") ?? "").Trim().ToLowerInvariant();
            DisplayName = ((string)e?.Attribute("name") ?? Key).Trim();
            Packages = Split((string)e?.Attribute("packages"));
            Workshop = Split((string)e?.Attribute("workshop"));
            Dlc = ((string)e?.Attribute("dlc") ?? "").Trim();
            Owns = Split((string)e?.Attribute("owns"));
        }

        /// <summary>By package name, workshop id or DLC app id.</summary>
        public Detection Detect() => Detection.Of(Packages, Workshop, Dlc);

        /// <summary>A data-only adapter declares nothing.</summary>
        public void Declare(Facts facts) { }

        /// <summary>A data-only adapter fixes nothing.</summary>
        public IEnumerable<ContentFix> Fixes() => Enumerable.Empty<ContentFix>();

        /// <summary>A comma list, trimmed, empties dropped.</summary>
        private static string[] Split(string list) =>
            (list ?? "").Split(',').Select(s => s.Trim()).Where(s => s.Length > 0).ToArray();
    }
}
