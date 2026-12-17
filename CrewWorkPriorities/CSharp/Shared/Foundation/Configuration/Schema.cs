// contract 2.22.2 C0 (SPEC-2.22.2-ADDENDUM §10). Owner after fan-out: K1 (fills Declared and Observed; cwp_config schema).
using System.Collections.Generic;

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
    /// cwp_config and 2.22.3's in-game menu. C0 stub: empty.
    /// </summary>
    internal static class Schema
    {
        /// <summary>Every known setting (C0 stub: none).</summary>
        public static IReadOnlyList<SettingInfo> All => System.Array.Empty<SettingInfo>();

        /// <summary>The setting of <paramref name="section"/>.<paramref name="attr"/> (null: unknown).</summary>
        public static SettingInfo Find(string section, string attr) => null;
    }
}
