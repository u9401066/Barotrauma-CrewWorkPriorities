// contract 2.21.1 (base commit). Owner after fan-out: Q3 (what the crew knows). <KnowingFixes> in priorities.xml.
namespace CrewWorkPriorities
{
    /// <summary>&lt;KnowingFixes&gt;: the 2.21.3 fixes of what the crew knows (radio catch-up, the sub alert as telling, stale rooms).</summary>
    internal static partial class Fixes
    {
        /// <summary>stalehold: seconds a stale room keeps its last seen values.</summary>
        public static readonly Number StaleHold = AddNumber("KnowingFixes", "stalehold", 300f, 60f, 1800f);
    }
}
