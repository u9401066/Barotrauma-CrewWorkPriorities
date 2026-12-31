// contract 2.22.6 C0 (SPEC-2.22.6 §10.3). Owner: the integrator (Dev); the checks are filled at the merges from the packages'
// accessors and NOTES-K#.md: 醫藥 (a)(b)(e) from K1, (c)(f)(g)(h)(i) from K2, (d) from K4, (j) from recheck 4; 出艙救援 from K3; 撤離 (a) from
// K4. Read-only, only failures print. At C0 each group checks only the counters the stubs already expose (all 0), so with
// its switch on it passes and with it off it has nothing to check (沒對象).
using Barotrauma;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>The 2.22.6 additions to the live check: 醫藥 (care on the board), 出艙救援 and 撤離 (the kept carry).</summary>
    internal static partial class DevTest
    {
        /// <summary>
        /// The 2.22.6 part of the group "醫藥" (§10.3): (a) one Treat task per patient, (b) every "nobody treats" has one stated
        /// reason, (e) every Life plan has its casualty run (NOTES-K1 §3); (d) crisis crafting made only what blocked a Life step.
        /// </summary>
        private static void CareBoardSmoke()
        {
            double now = GameClock.Now;
            string a = CarePlan.CheckOneTask();
            Check("醫藥 (a)：每個病人只有一個 Treat 工作", a == null, a ?? "");
            string b = CarePlan.CheckReasons(now);
            Check("醫藥 (b)：每個「沒人治」都有一個原因（來源：計畫）", b == null, b ?? "");
            if (Fixes.CareMissingNow.On) { MissingCareWords(); }
            string e = CarePlan.CheckRuns(now);
            Check("醫藥 (e)：每個有生命危險的計畫都有傷患事故，沒有治療工作的事故不會一直開著", e == null, e ?? "");
            if (Fixes.CareCraftInCrisis.On)
            {
                Check("醫藥 (d)：急救中做藥：只做擋住救命治療的那一樣", MedicalCrafting.CrisisWrong == 0,
                    $"做了 {MedicalCrafting.CrisisCrafts} 次，其中不該做 {MedicalCrafting.CrisisWrong} 次");
            }
            string j = StaleCareBlocks();
            Check("醫藥 (j)：工作板派救治／抬人時，這兩種工作沒有被舊路徑的原因擋著", j == null, j ?? "");
            // 2.22.9 recheck 2 (r2b-1): with Carry on or in shadow the stretcher scan publishes (the shadow journal and the plan read it).
            string k = Teamwork.CarryScanGap();
            Check("醫藥 (k)：工作板算抬人（開或影子）時，抬人掃描有發出抬人工作", k == null, k ?? "");
            PatchDietSmoke();
        }

        /// <summary>Replay the 2.27 report in which the first three findings hid the actual supply problem.</summary>
        private static void MissingCareWords()
        {
            var rows = new List<(RescueGate.Miss Why, string Text)>
            {
                (RescueGate.Miss.NotNow, "禁忌"), (RescueGate.Miss.NotNow, "等藥效"), (RescueGate.Miss.Watched, "觀察中")
            };
            string waiting = RescueGate.ReasonLine(rows, out var first);
            rows.Add((RescueGate.Miss.NoneAboard, "船上沒有"));
            string stock = RescueGate.ReasonLine(rows, out var missing);
            rows.Insert(0, (RescueGate.Miss.Locked, "拿不到"));
            string both = RescueGate.ReasonLine(rows, out var blocked);
            rows.Add((RescueGate.Miss.NoneAboard, "缺第二種"));
            rows.Add((RescueGate.Miss.InPocket, "別人身上"));
            string capped = RescueGate.ReasonLine(rows, out _);
            Check("醫藥：第四項缺貨不被禁忌與等待遮住，只有等待時不報缺藥",
                !RescueGate.NeedsSupply(first) && waiting == "禁忌；等藥效；觀察中" &&
                missing == RescueGate.Miss.NoneAboard && stock == "船上沒有" && blocked == missing && both == "船上沒有；拿不到" &&
                capped == "船上沒有；缺第二種；拿不到", $"等待 {waiting}、缺貨 {stock}、缺貨與受阻 {both}、前三項 {capped}");
        }

        /// <summary>
        /// 醫藥 (j) (2.22.6 recheck 4, r4b-1): with rescueboard on the board never blocks a Treat task, nor a Carry task while
        /// Carry is on the board; a Blocked one is the owner path's block left from before the switch (null: none). 2.26.0: an
        /// advisory one is nobody's to take anyway; its block is the stated reason (Patients.PublishTreat).
        /// </summary>
        private static string StaleCareBlocks()
        {
            var stale = new List<string>();
            foreach (var e in WorkFeed.OfKind(WorkKind.Treat))
            {
                if (e.State == FeedState.Blocked && !e.Offer.Advisory) { stale.Add($"{e.Offer.Label}：{e.Why}"); }
            }
            if (Teamwork.CarryOnBoard)
            {
                foreach (var e in WorkFeed.OfKind(WorkKind.Carry))
                {
                    if (e.State == FeedState.Blocked) { stale.Add($"{e.Offer.Label}：{e.Why}"); }
                }
            }
            return stale.Count == 0 ? null : $"還被擋著：{string.Join("；", stale)}";
        }

        /// <summary>The K2 part of "醫藥" (NOTES-K2 §3.4): (c) merged spans, (f) memo, (g) brief steps, (h) back-offs, (i) emitters.</summary>
        private static void PatchDietSmoke()
        {
            string spans = RescuePatches.SpanProblems();
            Check("醫藥 (c)：補丁：醫療同一方法只剩允許清單，合併的優先範圍內沒有別人的補丁", spans == null, spans ?? "");
            if (MemoSuitable.Lookups > 0)
            {
                Check("醫藥 (f)：選藥快取：抽查一致，每次命中都照樣記下在問誰",
                    MemoSuitable.Mismatches == 0 && MemoSuitable.AskedReplays == MemoSuitable.AskedHits,
                    MemoSuitable.FirstMismatch ?? $"命中 {MemoSuitable.Hits}/{MemoSuitable.Lookups}、抽查 {MemoSuitable.Samples}、Asked {MemoSuitable.AskedReplays}/{MemoSuitable.AskedHits}");
            }
            if (Spread.Done("醫療回報") > 0)
            {
                Check("醫藥 (g)：醫療回報每一步都在畫格上限內", MedBrief.StepsOverCap == 0,
                    $"最長一步 {MedBrief.LongestStepMs:0.0} ms（{MedBrief.SlowestStep ?? "—"}；上限 {Fixes.FrameCap.Value:0} ms），超過 {MedBrief.StepsOverCap} 次，有回收的 {MedBrief.StepsWithGc} 步不算");
            }
            double now = GameClock.Now;
            double pause = FailMemory.LongestLeft(EndCause.RescuePause, now);
            double fetch = FailMemory.LongestLeft(EndCause.FetchFailed, now);
            double back = FailMemory.LongestLeft(EndCause.TreatBackOff, now);
            Check("醫藥 (h)：失敗記憶：醫療的暫停都不比原因的秒數長",
                pause <= RescueGate.PauseSeconds + 0.01 && fetch <= Cooldowns.FetchFailed + 0.01 && back <= Cooldowns.TreatBackOff + 0.01,
                $"放棄後暫停 {pause:0}/{RescueGate.PauseSeconds:0}、拿東西失敗 {fetch:0}/{Cooldowns.FetchFailed:0}、救治退讓 {back:0}/{Cooldowns.TreatBackOff:0} 秒");
            if (HazardEmitters.Count > 0)
            {
                int missing = Hazards.DeclaredEmittersMissing();
                Check("醫藥 (i)：宣告的危險源都找得到", missing == 0, $"宣告 {HazardEmitters.Count} 個，找不到 {missing} 個（改名或移除了？）");
            }
        }

        /// <summary>
        /// The group "出艙救援" (§10.3; NOTES-K3 §2.4): (a) every run that ended said so with a line and a reason, (b) no run
        /// waits for cover with neither a water party nor a stated reason, (c) a retry never takes an exit that failed.
        /// </summary>
        private static void OutsideRescueSmoke()
        {
            if (!Fixes.CareOutsideRetry.On) { return; }
            Check("出艙救援 (a)：每次結束都有一句話和原因", OutsideRescue.Silent == 0,
                $"換路 {OutsideRescue.Retries}、放棄 {OutsideRescue.GaveUp}、沉默放棄 {OutsideRescue.Silent}");
            var list = new List<string>();
            OutsideRescue.Uncovered(GameClock.Now, 5.0, list);
            Check("出艙救援 (b)：等掩護時有水中小隊或寫明的原因", list.Count == 0, $"等掩護卻沒有水中小隊也沒有死信：{string.Join("、", list)}");
            Check("出艙救援 (c)：換路不走失敗過的出口", OutsideRescue.ExitReused == 0, $"換路後又走了失敗過的出口 {OutsideRescue.ExitReused} 次");
        }

        /// <summary>The 2.22.6 part of the group "撤離" (§10.3): (a) no carry dropped while the way out was in time at dragging speed.</summary>
        private static void EvacCarrySmoke()
        {
            Check("撤離 (a)：來得及拖出去的傷患沒有被放下", SuitRun.DroppedInTime == 0,
                $"帶著 {SuitRun.CarriesKept}、放下 {SuitRun.CarriesDropped}、來得及卻放下 {SuitRun.DroppedInTime}");
        }
    }
}
