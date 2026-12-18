// 2.22.8 (K3, SPEC-2.22.8 §10.2, §10.3): PowerFeed's counts, its round line, the RESULT fields and self-check 電力. The
// counts come from the dispatch's answers (Dispatch.PublishPowerFeed), the repair jobs and the charge jobs. The self-check
// prints only failures: (a) a BrokenLink load with a broken blocker for > 30 s whose blocker has neither a damage-control
// Device job nor a repair job on the board; (b) a repair job on a blocker that isn't broken (a wrong cause); (c) a charge job
// while an overload is live or the reactors have no headroom; (d) no write to a relay: PowerFeed has no write path at all
// (RelayOpen only asks), so it has no runtime test: the static rule CWP120 (flag Relays, no allowed file) fails any CWP
// assignment to a relay's IsOn (2.22.8 review spec-3). Plus (governance-5): powerfeed on with starvedwhy off is a problem,
// because every answer but the batteries reads the starved diagnosis.
using Barotrauma;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>2.22.8 (K3): PowerFeed's report.</summary>
    internal static partial class PowerFeed
    {
        /// <summary>What the dispatch answered a starved load with (one count per load and episode).</summary>
        internal enum Answer
        {
            /// <summary>A repair job asked (BrokenLink, broken blocker).</summary>
            Repair,
            /// <summary>The player asked about an open relay.</summary>
            Relay,
            /// <summary>Handed to the reactor's owner (SourceDown on a reactor, Overload).</summary>
            Reactor,
            /// <summary>A fuel generator handed to refuelling (power-2).</summary>
            Generator,
            /// <summary>Damage control already has a Device job on the blocker.</summary>
            Device,
            /// <summary>No source reachable (report only).</summary>
            NoSource,
            /// <summary>Not known, or nothing to act on (a tripped link, empty batteries: report only).</summary>
            Other,
        }

        /// <summary>Starved episodes answered this round, by answer.</summary>
        private static readonly int[] answers = new int[(int)Answer.Other + 1];
        /// <summary>Flood lines with no pumping this round (PumpWhy).</summary>
        private static int pumpLines;
        /// <summary>Facts read for the self-check (reused; the self-check isn't a hot path).</summary>
        private static readonly List<StarvedFact> checkFacts = new List<StarvedFact>();

        /// <summary>A starved episode answered (the dispatch: once per load and episode).</summary>
        internal static void Count(Answer answer) => answers[(int)answer]++;

        /// <summary>A flood line with no pumping (DamageControl.PumpLines).</summary>
        internal static void CountPumpLine() => pumpLines++;

        /// <summary>RESULT power_feed: starved episodes answered this round.</summary>
        internal static int Answered
        {
            get
            {
                int n = 0;
                foreach (int a in answers) { n += a; }
                return n;
            }
        }

        /// <summary>RESULT power_fixed: blockers repaired by PowerFeed's jobs this round.</summary>
        internal static int Fixed => repairsFixed;

        /// <summary>RESULT battery_jobs: charge jobs granted this round.</summary>
        internal static int BatteryJobs => chargeGrants;

        /// <summary>The round line (§10.2): "電力：缺電 n（斷線修 a、繼電器問 b、反應爐 c、沒電源 d、不明 e）；修好 f；電池充 g；抽水 0/秒 原因 h" ("" when off and nothing happened).</summary>
        internal static string RoundLine()
        {
            int n = Answered;
            if (!On && n == 0 && chargeGrants == 0) { return ""; }
            return $"電力：缺電 {n}（斷線修 {answers[(int)Answer.Repair]}、繼電器問 {answers[(int)Answer.Relay]}、反應爐 {answers[(int)Answer.Reactor]}、" +
                $"燃料發電機 {answers[(int)Answer.Generator]}、損管已修 {answers[(int)Answer.Device]}、沒電源 {answers[(int)Answer.NoSource]}、不明 {answers[(int)Answer.Other]}）；" +
                $"修理派出 {repairGrants}、修好 {repairsFixed}；電池充 {chargeGrants}（完成 {chargeDone}）；抽水 0/秒 原因 {pumpLines}";
        }

        /// <summary>Self-check 電力 (§10.3); the failures are added to <paramref name="problems"/>.</summary>
        internal static void SelfCheck(List<string> problems)
        {
            if (problems == null || !On) { return; }
            if (!Fixes.StarvedWhy.On) { problems.Add("電力：缺電有人處理（powerfeed）開著，但缺電原因診斷（starvedwhy）關著 → 斷線、繼電器、電源停都不會處理"); }
            double now = Timing.TotalTime;
            // (a)
            DamageControl.StarvedFacts(checkFacts);
            foreach (var f in checkFacts)
            {
                if (f.Cause != StarvedCause.BrokenLink || now - f.CauseSince <= 30.0 || f.Blocker == null || !DamageControl.Broken(f.Blocker)) { continue; }
                if (Dispatch.HasDeviceJob(f.Blocker)) { continue; }
                if (fixes.TryGetValue(f.Blocker, out var fix) && (fix.Offered || fix.Bot != null)) { continue; }
                string why = fix?.Blocked;
                problems.Add($"電力 (a)：{f.Load.Name} 斷線 {now - f.CauseSince:0} 秒（{f.Blocker.Name} 壞了），沒有修理工作" + (why != null ? $"（最後的原因：{why}）" : "（也沒有原因）"));
            }
            // (b)
            foreach (var fix in fixes.Values)
            {
                if (fix.Offered && !fix.Blocker.Removed && !DamageControl.Broken(fix.Blocker)) { problems.Add($"電力 (b)：{fix.Blocker.Name} 沒壞（{fix.Blocker.ConditionPercentage:0}%）卻有修理工作（原因判斷錯）"); }
            }
            // (c)
            bool overload = DamageControl.AnyOverload;
            foreach (var charge in charges.Values)
            {
                if (!charge.Offered) { continue; }
                if (overload) { problems.Add($"電力 (c)：過載中還有 {charge.Item.Name} 的充電工作"); }
                else if (charge.Headroom < 0f) { problems.Add($"電力 (c)：反應爐沒有餘量（{charge.Headroom:0} kW）還有 {charge.Item.Name} 的充電工作"); }
            }
        }

        /// <summary>Round start: the counts forgotten.</summary>
        private static void ResetReport()
        {
            System.Array.Clear(answers, 0, answers.Length);
            pumpLines = 0;
            checkFacts.Clear();
        }
    }
}
