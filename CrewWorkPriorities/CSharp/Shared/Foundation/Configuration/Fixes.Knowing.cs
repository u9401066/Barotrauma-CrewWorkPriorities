// contract 2.21.1 (base commit). Owner after fan-out: Q3 (what the crew knows). <KnowingFixes> in priorities.xml.
namespace CrewWorkPriorities
{
    /// <summary>&lt;KnowingFixes&gt;: the 2.21.1 fixes of what the crew knows (radio catch-up, the sub alert as telling, stale rooms).</summary>
    internal static partial class Fixes
    {
        /// <summary>catchup (6a): a crewmate who comes to (or puts the headset back on, or comes in range) learns what was broadcast meanwhile.</summary>
        public static readonly Switch Catchup = Add("KnowingFixes", "catchup", true, "醒來補聽無線電");
        /// <summary>alerttell (option A): the sub alert said on the radio counts as telling: the speaker and every crewmate who receives it learn the news, the breaches also in a crisis (the player still hears the truth).</summary>
        public static readonly Switch AlertTell = Add("KnowingFixes", "alerttell", true, "船況通報算告知");
        /// <summary>parasite (6d'): the sub alert names the infected only above the parasite's ShowIconToOthersThreshold (no longer from 5 %).</summary>
        public static readonly Switch Parasite = Add("KnowingFixes", "parasite", true, "寄生蟲照原版門檻");
        /// <summary>stale (WP10): a room nobody has seen for 60 s keeps its last water and air for stalehold seconds, then is unknown (not dry).</summary>
        public static readonly Switch Stale = Add("KnowingFixes", "stale", true, "沒人看的房間保留水位");
        /// <summary>stalehold: seconds a stale room keeps its last seen values.</summary>
        public static readonly Number StaleHold = AddNumber("KnowingFixes", "stalehold", 300f, 60f, 1800f);
    }
}
