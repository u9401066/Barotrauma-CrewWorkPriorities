// contract 2.22.3 C0 (SPEC-2.22.3 §3.4, §4.4), frozen; owner after C0: K2 (stubs here). The presets are files of the mod,
// CrewWorkPriorities/Presets/<name>.xml, read by path (like medical.xml), each shaped like settings.xml. The word "profile" is
// never used for them (it means Profile elements).
using System;
using System.Collections.Generic;
using System.Xml.Linq;

namespace CrewWorkPriorities
{
    /// <summary>The three presets of the settings window and cwp_config preset (2.22.3 §3.4): 原版, 平衡, 全自動.</summary>
    internal static class SettingsPresets
    {
        /// <summary>The presets by file name, in the window's order.</summary>
        public static readonly string[] Names = { "vanilla", "balanced", "autonomy" };

        /// <summary>The preset's root (CrewWorkPriorities/Presets/&lt;name&gt;.xml); null when missing (C0 stub: always null).</summary>
        public static XElement Load(string name) => null;

        /// <summary>The "（已修改）" test: the host's schema-listed attributes equal the preset's (C0 stub: false).</summary>
        public static bool Matches(XElement user, XElement preset) => false;

        /// <summary>Keys a preset sets that the schema doesn't know (the self-check; C0 stub: none).</summary>
        public static IReadOnlyList<string> UnknownKeys(string name) => Array.Empty<string>();
    }
}
