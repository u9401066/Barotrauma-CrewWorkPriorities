// contract 2.22.1 (base commit). Owner after fan-out: P3 stock targets. Its switches and numbers on <HomeFixes> in priorities.xml
// (written by the base with its note; the owner keeps its attributes' lines of the note). cwp_board legacy turns every
// switch off for the round (Fixes.LegacyRound).
namespace CrewWorkPriorities
{
    /// <summary>&lt;HomeFixes&gt; (2.22.1 母港自主, SPEC §9): the stock targets, the crafting and the deconstruct bin. On by default; "false" is 2.22.0.</summary>
    internal static partial class Fixes
    {
        /// <summary>stock (P3): docked at home, stocks below their target (suits, oxygen, welding fuel, extinguishers, rods, cells) are refilled.</summary>
        public static readonly Switch HomeStock = Add("HomeFixes", "stock", true, "在家補到目標量");
        /// <summary>craft (P3, D5): a stock still short is crafted, when the materials are there and no life-critical target needs them.</summary>
        public static readonly Switch HomeCraft = Add("HomeFixes", "craft", true, "在家自動製作");
        /// <summary>deconbin (P3, D6): what players put in the designated deconstruct bin (cwp_storage decon) is taken to the deconstructor.</summary>
        public static readonly Switch DeconBin = Add("HomeFixes", "deconbin", true, "指定拆解箱");
    }
}
