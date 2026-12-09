// contract 2.21.1 (base commit). Owner after fan-out: Q4 minds. <MindFixes> in priorities.xml (written by the base).
namespace CrewWorkPriorities
{
    /// <summary>&lt;MindFixes&gt;: the 2.21.1 fixes of the minds and the lines (scaled thresholds, cover's class, no guessed name, CJK spaces).</summary>
    internal static partial class Fixes
    {
        /// <summary>statescale (3a): the shaken and exhausted thresholds and the stress aversion scale with the minds' strength (a 3-bot crew almost never refuses).</summary>
        public static readonly Switch StateScale = Add("MindFixes", "statescale", true, "狀態門檻隨強度");
        /// <summary>coverclass (WP8): a cover request takes the class and the clock of the work it protects (cover for a rescue is Life: never refused), but takes only bots on nothing more important than Support and not on standby.</summary>
        public static readonly Switch CoverClass = Add("MindFixes", "coverclass", true, "掩護跟著被保護的工作");
        /// <summary>noguess (2b'): a refusal no longer names a guessed crewmate ("[who] 可以去").</summary>
        public static readonly Switch NoGuess = Add("MindFixes", "noguess", true, "拒絕不猜名字");
        /// <summary>cjkspace (2e): Lines.Fill removes the space between two CJK characters around a filled-in name or room.</summary>
        public static readonly Switch CjkSpace = Add("MindFixes", "cjkspace", true, "中文名字不留空格");
    }
}
