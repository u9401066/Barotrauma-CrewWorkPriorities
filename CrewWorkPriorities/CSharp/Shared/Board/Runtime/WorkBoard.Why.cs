// 2.22.10 K1 (SPEC-2.22.10 §3.7, D-10.10): the dead letters' typed reasons. Split from WorkBoard.DeadLetters.cs (400 lines):
// the board's own words read back as a WhyId, and the "more important work" reason with its id. Spoken through WhyWords.
using System;

namespace CrewWorkPriorities
{
    /// <summary>The board's dead-letter reasons as typed ids (2.22.10 §3.7).</summary>
    internal static partial class WorkBoard
    {
        /// <summary>The board's "nobody passes the free test" words (also read back by <see cref="WhyOfWords"/>).</summary>
        private const string NobodyFree = "沒有人有空";

        /// <summary>
        /// 2.22.10 (§3.7): a reason given only as words (a feed block, a cell's block, a quiet post) as a typed id, by the board's
        /// own words (HazardMap's, the actuator's risk words, the free test's, the caps'); anything else is Other. O(1) string
        /// compares, no allocation. A publisher that knows its reason passes it (WorkFeed.Block's reason) instead.
        /// 2.22.10 review (experience-3): the appraisals' most common block words are read too (走不到/過不去 → Unreachable,
        /// 走不開 → Busy, 自己受傷 → Hurt, 沒有有子彈的槍 → NoTool, 沒有能穿的潛水衣 → NoGear), so a life warning names them
        /// instead of "unknown reason" (APPROX A-10.9: read from the words, the journal keeps the full sentence).
        /// </summary>
        internal static WhyId WhyOfWords(string words)
        {
            if (string.IsNullOrEmpty(words)) { return WhyId.Other; }
            if (words == HazardMap.BarredOutside) { return WhyId.StayInside; }
            if (words == HazardMap.Crushing) { return WhyId.NoGear; }
            if (words.StartsWith(Actuator.RiskWhy, StringComparison.Ordinal) || words.StartsWith("太危險", StringComparison.Ordinal)) { return WhyId.Danger; }
            if (words == NobodyFree || words.StartsWith("人手都在", StringComparison.Ordinal)) { return WhyId.Busy; }
            if (words == Value.TooLate || words == Value.NoWay || words.StartsWith("來不及", StringComparison.Ordinal) || words.StartsWith("到不了", StringComparison.Ordinal))
            {
                return WhyId.Unreachable;
            }
            if (words.StartsWith("走不到", StringComparison.Ordinal) || words.StartsWith("過不去", StringComparison.Ordinal)) { return WhyId.Unreachable; }
            if (words.StartsWith("走不開", StringComparison.Ordinal)) { return WhyId.Busy; }
            if (words.StartsWith("自己受傷", StringComparison.Ordinal)) { return WhyId.Hurt; }
            if (words.StartsWith("沒有有子彈的槍", StringComparison.Ordinal)) { return WhyId.NoTool; }
            if (words.Contains("沒有能穿的潛水衣")) { return WhyId.NoGear; }
            return WhyId.Other;
        }

        /// <summary>
        /// "Every feasible bot went to more important work", with the bots now on Life and Ship work (this solve's grants and
        /// the live leases in those layers; 2.22.2 review fix: the grants alone gave "人命 0、船 0" when the holders kept
        /// theirs). None: the feasible cells weren't worth more than staying idle (gain below the costs). 2.22.10:
        /// <paramref name="why"/> Saving when a life holds a hand, Busy for the ship's work. When nothing was worth it: Danger only
        /// when <paramref name="riskLost"/> (the bot's own risk weighed at least as much as the other costs together; review
        /// experience-3), else Busy (2.22.10 recheck 2, r2a-2: on a calm ship the walk or the post away is what loses, and
        /// "too dangerous" would be false; APPROX A-10.9: "busy" names the absence and time costs loosely, the journal keeps
        /// the sentence).
        /// </summary>
        private static string Committed(bool riskLost, out WhyId why)
        {
            int life = 0, ship = 0;
            foreach (var l in grantLayers.Values)
            {
                if (l == Layer.Life) { life++; }
                else if (l == Layer.Ship) { ship++; }
            }
            foreach (var lease in Leases.Table)
            {
                if (lease == null || !lease.Live || lease.Bot == null || grantLayers.ContainsKey(lease.Key) || !layers.TryGetValue(lease.Key, out var l)) { continue; }
                if (l == Layer.Life) { life++; }
                else if (l == Layer.Ship) { ship++; }
            }
            if (life + ship == 0)
            {
                why = riskLost ? WhyId.Danger : WhyId.Busy;
                return riskLost ? "有人能去，但算起來不值得（自身風險比得的多）" : "有人能去，但算起來不值得（得的比走過去和離崗的代價少）";
            }
            // 2.22.10 (§3.7): the hands are saving lives (Saving) or on the ship's work (Busy).
            why = life > 0 ? WhyId.Saving : WhyId.Busy;
            return $"人手都在更要緊的事：人命 {life}、船 {ship}";
        }
    }
}
