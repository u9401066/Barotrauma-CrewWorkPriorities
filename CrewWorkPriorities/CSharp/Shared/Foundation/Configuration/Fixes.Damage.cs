// contract 2.21.1 (base commit). Owner after fan-out: Q3 damage control. <DamageFixes> in priorities.xml (written by the base).
namespace CrewWorkPriorities
{
    /// <summary>&lt;DamageFixes&gt;: the 2.21.3 fixes of the damage-control claims (real clocks, the fire's clock, team counts, open offers).</summary>
    internal static partial class Fixes
    {
        /// <summary>realclocks (5a): repairs and doors publish their real clock (infinite when none) instead of a fake 60 s, and stay undeclinable through WorkOffer.Floor.</summary>
        public static readonly Switch RealClocks = Add("DamageFixes", "realclocks", true, "修理／關門用真時鐘");
        /// <summary>fireclock (5a): a fire team's offer carries an explicit proxy clock (from the fire's size and growth; anyone fighting it isn't a person it threatens) instead of the fake 60 s; still Ship with a clock, so still an emergency.</summary>
        public static readonly Switch FireClock = Add("DamageFixes", "fireclock", true, "火的代理時鐘");
        /// <summary>fireclockmax: the longest proxy clock of a fire, seconds (a small fire far from anything).</summary>
        public static readonly Number FireClockMax = AddNumber("DamageFixes", "fireclockmax", 120f, 20f, 600f);
        /// <summary>teamleased (4b): a fire team and the dispatch count only members whose claim was granted; a refused claim is replaced (one refused for a duty the fire outweighs waits, counted, while the dispatch lets it go; a duty worth more keeps it).</summary>
        public static readonly Switch TeamLeased = Add("DamageFixes", "teamleased", true, "只算拿到租約的隊員");
        /// <summary>openoffers (S1): damage-control threats nobody was sent to are on the feed as open, read-only offers (WorkOffer.Advisory), so the backlog and the clock watch see them; the dispatch still decides.</summary>
        public static readonly Switch OpenOffers = Add("DamageFixes", "openoffers", true, "沒人去的損管上待辦");
        /// <summary>
        /// leakmemory (2.22.4 review, paths-5 / spec-14): a leak a bot gave up on twice is held in the failure memory (per bot
        /// and gap, 180 s; the damage board's seal cells read the same entry, and a later end of that duty without a cool-down
        /// forgets it); off: TaskSpawner's own 2.22.3 table (180 s from the last give-up, only vanilla's leak filter reads it).
        /// </summary>
        public static readonly Switch LeakMemory = Add("DamageFixes", "leakmemory", true, "破洞放棄記在失敗記憶");
    }
}
