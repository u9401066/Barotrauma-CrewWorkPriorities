// 2.22.6 K1 (SPEC-2.22.6 §10.2 the round line 醫療 and its RESULT fields, §10.3 the self-check group 醫藥 (a)(b)(e)): what the
// integrator's Outcomes.CareReport / CareResultFields and DevTest.CareBoardSmoke read (NOTES-K1.md). Read-only: nothing here
// changes a plan, a lease or an incident. The checks print only on failure (each returns null when it holds).
using Barotrauma;
using System.Collections.Generic;
using System.Text;

namespace CrewWorkPriorities
{
    /// <summary>The plans' round line, RESULT fields and self-checks (2.22.6 §10.2, §10.3).</summary>
    internal static partial class CarePlan
    {
        /// <summary>A Life plan without a hand on its next step longer than this must carry a reason with a source word (醫藥 b).</summary>
        private const double ReasonCheckAfter = 5.0;
        /// <summary>A Life plan may have no casualty run for this long (the incident feed and the plan tick on their own seconds; 醫藥 e).</summary>
        private const double RunGrace = 2.0;
        /// <summary>A casualty run may outlive its patient's Treat task this long (its own recovery chain; 醫藥 e).</summary>
        private const double RunOrphanAfter = 15.0;

        /// <summary>The (Carry, patient) keys' publisher (the offer's Source) last seen by the plan (醫藥 a: one publisher per key).</summary>
        private static readonly Dictionary<int, string> carrySources = new Dictionary<int, string>();
        /// <summary>When each patient's Treat task last ended (醫藥 e).</summary>
        private static readonly Dictionary<int, double> taskEnded = new Dictionary<int, double>();
        /// <summary>Scratch for the checks (not the hot path).</summary>
        private static readonly List<(int Key, IncidentState State)> checkRuns = new List<(int, IncidentState)>();
        /// <summary>Scratch: Treat leases per patient.</summary>
        private static readonly Dictionary<int, int> treatLeases = new Dictionary<int, int>();

        /// <summary>A (Carry, patient) key was seen with a second publisher this round (醫藥 a).</summary>
        internal static int CarrySourceFlips { get; private set; }

        /// <summary>The first such key's words ("" none).</summary>
        internal static string CarrySourceSample { get; private set; } = "";

        /// <summary>Round start: the checks' memory and counts.</summary>
        private static void ResetChecks()
        {
            carrySources.Clear();
            taskEnded.Clear();
            checkRuns.Clear();
            treatLeases.Clear();
            CarrySourceFlips = 0;
            CarrySourceSample = "";
        }

        /// <summary>The plan of a patient id (null: none), for the casualty feed.</summary>
        internal static Plan OfId(int id) => plans.TryGetValue(id, out var plan) && plan.Patient != null ? plan : null;

        /// <summary>The outside rescuer on the patient (the board job's holder, else the 2.22.5 claim's; null: none).</summary>
        internal static Character OutsideHand(Character p)
        {
            if (p == null) { return null; }
            if (Leases.Holder(new WorkKey(WorkKind.Job, p.ID, (int)ErrandSource.OutsideRescue))?.Bot is Character job && !job.Removed) { return job; }
            return Leases.Holder(new WorkKey(WorkKind.Errand, p.ID, (int)ErrandSource.OutsideRescue))?.Bot is Character claim && !claim.Removed ? claim : null;
        }

        /// <summary>
        /// The plan read the (Carry, patient) offer: a publisher that differs from the one seen before is a flip (醫藥 a). Only
        /// with &lt;CareFixes rescueboard&gt; on, where one publisher is guaranteed (2.22.6 review care-4: off, the 2.22.5 drag to
        /// air and the stretcher share the key by design).
        /// </summary>
        private static void NoteCarrySource(int id, string source)
        {
            if (source == null || !Fixes.CareRescueBoard.On) { return; }
            if (carrySources.TryGetValue(id, out string before) && before != source)
            {
                CarrySourceFlips++;
                if (CarrySourceSample.Length == 0) { CarrySourceSample = $"#{id}：{before} → {source}"; }
            }
            carrySources[id] = source;
        }

        /// <summary>
        /// The round line's 醫療 parts this package owns ("" when no patient had a plan this round): "醫療：病人 N、計畫 M、死信 d
        /// （最常見原因：…）｜延後治療 x（完成 y）". The integrator puts K4's 做藥 and K2's 選藥快取 parts in their places.
        /// </summary>
        internal static string ReportHead()
        {
            if (PatientCount == 0 && Plans == 0) { return ""; }
            string top = TopReason.Length > 0 ? $"（最常見原因：{TopReason}）" : "";
            return $"醫療：病人 {PatientCount}、計畫 {Plans}、死信 {DeadLetters}{top}";
        }

        /// <summary>The round line's 延後治療 part ("延後治療 x（完成 y）").</summary>
        internal static string ReportDeferred() => $"延後治療 {FollowUps}（完成 {FollowUpsDone}）";

        /// <summary>The RESULT fields this package owns (" care_patients=N care_plans=M care_dead=d care_deferred=x").</summary>
        internal static string ResultFields() => $" care_patients={PatientCount} care_plans={Plans} care_dead={DeadLetters} care_deferred={FollowUps}";

        /// <summary>
        /// 醫藥 (a) 每個病人只有一個 Treat 工作: no patient has two live Treat leases, and no (Carry, patient) key had two
        /// publishers this round. Null: it holds; else the failure's words.
        /// </summary>
        internal static string CheckOneTask()
        {
            treatLeases.Clear();
            string twice = null;
            var table = Leases.Table;
            for (int i = 0; i < table.Count; i++)
            {
                var lease = table[i];
                if (lease == null || lease.Kind != WorkKind.Treat || lease.Bot == null) { continue; }
                int id = lease.Key.Target;
                treatLeases.TryGetValue(id, out int n);
                treatLeases[id] = ++n;
                if (n == 2 && twice == null) { twice = $"#{id} 有 {n} 個治療租約"; }
            }
            treatLeases.Clear();
            if (twice != null) { return twice; }
            return CarrySourceFlips > 0 && Fixes.CareRescueBoard.On ? $"抬人工作換了發布者 {CarrySourceFlips} 次（{CarrySourceSample}）" : null;
        }

        /// <summary>
        /// 醫藥 (b) 每個「沒人治」都有一個原因（來源：計畫）: every Life plan whose next step has had no hand for more than
        /// ReasonCheckAfter seconds has a reason that starts with a source word. Null: it holds.
        /// </summary>
        internal static string CheckReasons(double now)
        {
            StringBuilder bad = null;
            foreach (var plan in plans.Values)
            {
                if (!plan.Life || plan.FollowUp || plan.Patient == null || double.IsNaN(plan.NoHolderSince)) { continue; }
                if (now - plan.NoHolderSince <= ReasonCheckAfter) { continue; }
                if (plan.Block != CareBlock.None && plan.Why != null && plan.Why.StartsWith(SourceWord(plan.Block), System.StringComparison.Ordinal)) { continue; }
                bad ??= new StringBuilder();
                if (bad.Length > 0) { bad.Append('；'); }
                bad.Append($"{plan.Patient.Name} 沒人治 {now - plan.NoHolderSince:0} 秒，原因「{plan.Why ?? "（無）"}」");
            }
            return bad?.ToString();
        }

        /// <summary>
        /// 醫藥 (e): every Life plan has a casualty run (or became Life within RunGrace seconds), and no casualty run stays open
        /// for a patient whose Treat task ended more than RunOrphanAfter seconds ago. Null: it holds (and with careplan or the
        /// incident off there is nothing to check).
        /// </summary>
        internal static string CheckRuns(double now)
        {
            if (!Fixes.CareCarePlan.On || !IncidentBook.Enabled(IncidentKind.Casualty)) { return null; }
            StringBuilder bad = null;
            foreach (var plan in plans.Values)
            {
                if (!plan.Life || plan.FollowUp || plan.Patient == null || plan.Patient.IsDead || double.IsNaN(plan.LifeSince)) { continue; }
                if (now - plan.LifeSince <= RunGrace || IncidentBook.State(IncidentKind.Casualty, plan.Patient.ID) != null) { continue; }
                bad ??= new StringBuilder();
                if (bad.Length > 0) { bad.Append('；'); }
                bad.Append($"{plan.Patient.Name} 有生命危險 {now - plan.LifeSince:0} 秒卻沒有傷患事故");
            }
            checkRuns.Clear();
            IncidentBook.Of(IncidentKind.Casualty, checkRuns);
            for (int i = 0; i < checkRuns.Count; i++)
            {
                var (key, state) = checkRuns[i];
                bool open = state == IncidentState.Detected || state == IncidentState.Unstaffed || state == IncidentState.Assigned || state == IncidentState.Working;
                if (!open || (OfId(key) is Plan live && !live.FollowUp)) { continue; }
                double ended = taskEnded.TryGetValue(key, out double at) ? at : double.NegativeInfinity;
                if (now - ended <= RunOrphanAfter) { continue; }
                bad ??= new StringBuilder();
                if (bad.Length > 0) { bad.Append('；'); }
                bad.Append(double.IsInfinity(ended) ? $"#{key} 從沒有治療工作，傷患事故卻開著（{state}）" : $"#{key} 沒有治療工作 {now - ended:0} 秒，傷患事故還開著（{state}）");
            }
            checkRuns.Clear();
            return bad?.ToString();
        }

        /// <summary>A patient's Treat task ended now (the plan closed or became a follow-up), for 醫藥 (e).</summary>
        private static void TaskEnded(int id)
        {
            if (taskEnded.Count > 256) { taskEnded.Clear(); }
            taskEnded[id] = Timing.TotalTime;
        }
    }
}
