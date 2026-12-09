// 2.21.1 (3e): the round's personality cost, one line at the round's end (Audit.Report) and in cwp_board minds. Read-only.
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// What personality cost this round (2.21.1, 3e; read-only, no switch): the declines by reason, how long a declined task
    /// waited until someone held it (the mean and the slowest), the drafts, volunteers and grumbling acceptances, and the
    /// strength with the crew's size: "[CWP 心智] 本回合：拒絕 N（危險 a、嚇壞 b、累壞 c、不信任 d、非本行 e）｜被拒的事平均 X
    /// 秒後有人接（最慢 Y：工作）｜被指派 d、自願 v、勉強 r｜強度 s（n 人）". It is the evidence for the strength and for 3a.
    /// </summary>
    internal static partial class Minds
    {
        private static readonly Dictionary<DeclineReason, int> declineCount = new Dictionary<DeclineReason, int>();
        /// <summary>Declined tasks nobody holds yet: since the first decline, and their label.</summary>
        private static readonly Dictionary<WorkKey, (double Since, string Label)> declinedOpen = new Dictionary<WorkKey, (double, string)>();
        private static readonly List<WorkKey> declinedDone = new List<WorkKey>();
        private static int draftedCount, volunteerCount, reluctantCount, takenCount, endedUntaken;
        private static double takenSeconds;
        private static (double Seconds, string Label) slowestTaken;
        /// <summary>The round-end line, registered with the audit once, when the minds are first used (a static setup: Audit.Report's contract).</summary>
        private static readonly bool costRegistered = RegisterCost();

        /// <summary>Registers the round-end line (from the static setup above: once per load; a failure there must never break the type's setup).</summary>
        private static bool RegisterCost()
        {
            try { Audit.Report(Audit.Mechanism.Mind, RoundCost); }
            catch (System.Exception e) { ModLog.Error("Minds.RegisterCost", e); }
            return true;
        }

        /// <summary>The round-end line: null (nothing to say) when the minds did nothing this round and were off (strength 0, legacy round).</summary>
        private static string RoundCost() =>
            declineCount.Count == 0 && draftedCount + volunteerCount + reluctantCount == 0 && (Strength <= 0f || LegacyRound) ? null : CostLine();

        /// <summary>Round start: the counts start over.</summary>
        private static void ResetCost()
        {
            declineCount.Clear();
            declinedOpen.Clear();
            draftedCount = volunteerCount = reluctantCount = takenCount = endedUntaken = 0;
            takenSeconds = 0.0;
            slowestTaken = (0.0, null);
        }

        /// <summary>An act said (VoiceNow, once per hold): counted, a decline also starts its task's wait for a taker.</summary>
        private static void CountAct(in MindVerdict verdict, in WorkOffer offer, double now)
        {
            switch (verdict.Act)
            {
                case MindAct.Decline:
                    declineCount[verdict.Reason] = declineCount.TryGetValue(verdict.Reason, out int n) ? n + 1 : 1;
                    Audit.Count(Audit.Mechanism.Mind, $"拒絕：{MindRules.Words(verdict.Reason)}");
                    if (!declinedOpen.ContainsKey(offer.Key) && declinedOpen.Count < 256) { declinedOpen[offer.Key] = (now, offer.Label); }
                    break;
                case MindAct.Drafted:
                    draftedCount++;
                    Audit.Count(Audit.Mechanism.Mind, "被指派");
                    break;
                case MindAct.Volunteer:
                    volunteerCount++;
                    Audit.Count(Audit.Mechanism.Mind, "自願");
                    break;
                case MindAct.Reluctant:
                    reluctantCount++;
                    Audit.Count(Audit.Mechanism.Mind, "勉強接下");
                    break;
            }
        }

        /// <summary>Once a second: a declined task someone now holds gives its delay; one over without a taker is counted as such.</summary>
        private static void TickCost(double now)
        {
            if (declinedOpen.Count == 0) { return; }
            declinedDone.Clear();
            foreach (var (key, wait) in declinedOpen)
            {
                if (Leases.Holder(key) != null)
                {
                    double seconds = now - wait.Since;
                    takenCount++;
                    takenSeconds += seconds;
                    if (seconds > slowestTaken.Seconds || slowestTaken.Label == null) { slowestTaken = (seconds, wait.Label); }
                    Audit.Sample(Audit.Mechanism.Mind, "被拒到有人接（秒）", seconds);
                    declinedDone.Add(key);
                }
                else if (!WorkFeed.TryGet(key, out var entry) || entry == null || (entry.State != FeedState.Open && entry.State != FeedState.Blocked))
                {
                    endedUntaken++;
                    declinedDone.Add(key);
                }
            }
            foreach (var key in declinedDone) { declinedOpen.Remove(key); }
        }

        /// <summary>The round's personality cost in one line (also printed by cwp_board minds).</summary>
        internal static string CostLine()
        {
            int Of(DeclineReason r) => declineCount.TryGetValue(r, out int n) ? n : 0;
            int all = declineCount.Values.Sum();
            string taken = takenCount == 0 ? "被拒的事還沒有人接過" : $"被拒的事平均 {takenSeconds / takenCount:0} 秒後有人接（最慢 {slowestTaken.Seconds:0}：{slowestTaken.Label}）";
            string rest = (declinedOpen.Count > 0 ? $"，還在等 {declinedOpen.Count}" : "") + (endedUntaken > 0 ? $"，沒人接就結束 {endedUntaken}" : "");
            return $"[CWP 心智] 本回合：拒絕 {all}（危險 {Of(DeclineReason.Danger)}、嚇壞 {Of(DeclineReason.Shaken)}、累壞 {Of(DeclineReason.Exhausted)}、" +
                $"不信任 {Of(DeclineReason.Distrust)}、非本行 {Of(DeclineReason.NotMyTrade)}）｜{taken}{rest}｜被指派 {draftedCount}、自願 {volunteerCount}、" +
                $"勉強 {reluctantCount}｜強度 {Strength:0.##}（{Roster.Hands} 人）";
        }
    }
}
