using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The CPR runner in the round (2.21.0 g2, &lt;Resuscitation runner&gt;): at the moment a managed rescuer of a patient
    /// who needs CPR would fetch something (GiveTreatmentPrefix, nothing that beats CPR at hand), <see cref="FetchPlan"/>
    /// decides. A runner: the rescuer keeps doing CPR and a crewmate brings the life-saver (a Help task the board gives to the
    /// best runner; 2.22.9 review (spec-14, D1): with the Help kind not on, or no grant within a few seconds, CWP picks no
    /// runner itself: the rescuer calls instead, and the task stays on the board while it is on). A call: CPR and one radio line saying what and where, until someone
    /// can run or &lt;callwait&gt; is over. Its own fetch: logged with the reason (the smoke check holds every fetch while the
    /// heart is stopped to a logged one). Nothing life-saving to be had: CPR only, never a walk for a bandage.
    /// </summary>
    internal static partial class Resuscitation
    {
        /// <summary>One patient's life-saver: who waits at CPR for what, from where, and who brings it.</summary>
        private sealed class Fetch
        {
            public Character Rescuer, Patient, Runner;
            public Identifier[] Ids = Array.Empty<Identifier>();
            public Item Item;
            public CprFetch Plan;
            public double Since = double.NaN, Decided, Published = double.NaN;
            public float OwnTrip = float.PositiveInfinity, RunnerTrip = float.PositiveInfinity;
            /// <summary>Off the board (the Help kind not on, or its grant failed): no task, no CWP pick; the rescuer calls (2.22.9 review, spec-14).</summary>
            public bool Direct, Called, Told;
            /// <summary>2.22.10.1 (bringacross): the remedy of a patient who needs no CPR is brought over the dock (<see cref="AskAcross"/>): no call, no CPR words.</summary>
            public bool Across;
            /// <summary>2.22.10.1 review round 4 (correct-r4-1, medical-r4-1): a CPR record whose life-saver lies only on the other side of the dock.</summary>
            public bool Far;
            /// <summary>2.22.10.1 review round 2 (medical-r2-1): an across remedy no runner took: the rescuer's own fetch of that item, and when its last one failed.</summary>
            public AIObjective OwnRun;
            public double OwnFailed = double.NaN;
            /// <summary>Review round 4: the rescue whose get-item <see cref="OwnRun"/> is (a CPR record's own fetch over the dock; null: a trip of its own).</summary>
            public AIObjectiveRescue OwnRescue;
        }

        /// <summary>Seconds the board has to give a Help task before the runner is asked for directly.</summary>
        private const double BoardGrace = 3.0;
        /// <summary>A rescuer that hasn't decided for this long left the patient: the record goes.</summary>
        private const double DecideStale = 5.0;
        /// <summary>The same for a remedy brought over the dock (asked from the rescue gate's look, every few seconds).</summary>
        private const double AcrossStale = 15.0;

        private static readonly Dictionary<Character, Fetch> fetches = new Dictionary<Character, Fetch>();
        /// <summary>When each rescuer last went for a life-saver itself for a patient (the smoke check: every such fetch is logged).</summary>
        private static readonly Dictionary<(Character, Character), double> selfFetched = new Dictionary<(Character, Character), double>();
        private static int runnersSent, selfFetches, callsMade;
        /// <summary>Each fetch a rescue started (its get-item), and whether its patient needed CPR then (the smoke check reads it).</summary>
        private static readonly Dictionary<AIObjective, bool> fetchStarts = new Dictionary<AIObjective, bool>();

        private static void ResetRunner()
        {
            fetches.Clear();
            selfFetched.Clear();
            fetchStarts.Clear();
            runnersSent = selfFetches = callsMade = 0;
        }

        /// <summary>The Help task's key for a patient.</summary>
        internal static WorkKey HelpKey(Character patient) => new WorkKey(WorkKind.Help, patient?.ID ?? 0);

        /// <summary>This rescuer went for a life-saver itself for this patient within the last <paramref name="seconds"/> (logged).</summary>
        internal static bool SelfFetchLogged(Character rescuer, Character patient, double seconds) =>
            selfFetched.TryGetValue((rescuer, patient), out double at) && Timing.TotalTime - at <= seconds;

        /// <summary>
        /// The runner rule at a decision of the rescue (null: not its case, 2.20.7 decides): what to do about a life-saver
        /// this rescuer doesn't carry, for a patient who needs CPR now. <see cref="CprFetch.AtHand"/> and
        /// <see cref="CprFetch.SelfFetch"/> let vanilla decide (give, or fetch); <see cref="CprFetch.OwnAcross"/> (review round 4):
        /// the rescue's own get-item over the dock runs, vanilla's treatment is skipped; the others mean CPR now.
        /// </summary>
        private static CprFetch? DecideFetch(AIObjectiveRescue rescue, Character rescuer, Character patient, double now)
        {
            if (!Settings.Runner || !NeedsCpr(patient) || !CprHere(rescuer, patient)) { return null; }
            float cpr = patient.Oxygen < 0f ? -patient.Oxygen * 100f : 0f;
            var list = new Dictionary<Identifier, float>();
            MedicalKnowledge.Lookup(patient.CharacterHealth, list, rescuer, null, 10f);
            // Best first: an item over the dock is the first id that has one (SupplySource.PickAcross). 2.22.10.1 review round 2
            // (correct-r2-1, D1): sorted only with <CareFixes bringacross> on; off, the look-up's order as in 2.22.10.
            var scored = list.Where(p => p.Value > 0f && p.Value > cpr);
            var useful = (Fixes.CareBringAcross.On ? scored.OrderByDescending(p => p.Value) : scored).Select(p => p.Key).ToList();
            fetches.TryGetValue(patient, out var f);
            if (useful.Any(id => AtHand(id, rescuer, patient)))
            {
                if (f != null) { EndFetch(f, "拿到了"); }
                return CprFetch.AtHand;
            }
            // Its fetch just failed (RescueAbandonPostfix): only what is at hand, CPR meanwhile.
            if (FetchFailed(rescuer, patient)) { return CprFetch.CprOnly; }
            var savers = new HashSet<Identifier>();
            foreach (var aff in LifeAfflictions(patient)) { savers.UnionWith(SaversFor(aff)); }
            var ids = useful.Where(savers.Contains).ToArray();
            var item = ids.Length == 0 ? null : SupplySource.PickOnSide(ids, RescueGate.GateAsk(rescuer, patient), out _); // 2.22.10.2: the copy judged is fetched
            // 2.22.10.1 (bringacross): none on the patient's side of the dock, one on the other: a runner fetching that very item
            // gets it there (vanilla's own fetch searches by identifier, this side only). Review round 4 (correct-r4-1,
            // medical-r4-1): with nobody to run or the call unanswered, the rescuer fetches that very item itself (the rescue's
            // get-item, CprOwnFetch), as on the same side; it priced no trip of its own before, so CPR went on with nothing coming.
            bool across = false;
            if (item == null && ids.Length > 0 && SupplySource.PickAcross(ids, RescueGate.AcrossAsk(rescuer, patient), out _) is Item far) { item = far; across = true; }
            bool carried = ids.Length > 0 && Lending.LifeSaverLender(rescuer, SupplySource.AnyOf(ids), out _) is Character;
            if (item == null && !carried)
            {
                if (f != null) { EndFetch(f, "沒有拿得到的救命品"); }
                return CprFetch.CprOnly;
            }
            if (f != null && f.Rescuer != rescuer) { EndFetch(f, $"換 {rescuer.Name} 救"); f = null; }
            if (f == null) { fetches[patient] = f = new Fetch { Rescuer = rescuer, Patient = patient }; }
            // Review rounds 6/8 (correct-r6-1, r8-1): an errand over the dock whose patient now needs CPR starts the CPR clock fresh
            // and prices the run under way (none: the best runner's), as neither RunnerKnown nor Act(Runner) does later: unpriced,
            // overdue was CallWait alone and the rescuer left CPR after 20 s for a second copy while the runner brought the first.
            if (f.Across)
            {
                f.Since = now;
                f.RunnerTrip = Teamwork.LifeSaverRuns().FirstOrDefault(r => r.Patient == patient) is var run && run.Runner != null ? Teamwork.RunSeconds(run.Runner, run.Item, rescuer) : float.PositiveInfinity;
                if (float.IsInfinity(f.RunnerTrip)) { Teamwork.RunnerFor(rescuer, patient, ids, item, out f.RunnerTrip); }
                f.OwnFailed = double.NaN;
                f.Told = false;
            }
            f.Across = false;
            f.Far = across;
            f.Ids = ids;
            f.Item = item;
            f.Decided = now;
            f.OwnTrip = item == null || (across && !Fixes.CareBringAcross.On) ? float.PositiveInfinity : HullChart.Seconds(rescuer, item.CurrentHull) + HullChart.Seconds(item.CurrentHull, patient.CurrentHull) + 2f;
            bool known = RunnerKnown(f, now);
            float runnerTrip = f.RunnerTrip;
            if (!known) { Teamwork.RunnerFor(rescuer, patient, ids, item, out runnerTrip); }
            float held = double.IsNaN(f.Since) ? 0f : (float)(now - f.Since);
            var plan = FetchPlan(f.OwnTrip, runnerTrip, known, Alone(rescuer, patient), held, Settings.FetchWithin, Settings.CallWait);
            // Review round 4: vanilla's fetch by identifier would not cross the dock: the rescue's own get-item of that item, or
            // CPR while it may not try again yet (a failed one counts the copy stuck for the crisis craft, CprAcrossStuck).
            if (across && plan == CprFetch.SelfFetch)
            {
                if (!CprOwnFetch(rescue, f, now)) { plan = CprFetch.CprOnly; f.Plan = plan; return plan; }
                Act(f, plan, runnerTrip, now);
                return CprFetch.OwnAcross;
            }
            Act(f, plan, runnerTrip, now);
            return plan;
        }

        /// <summary>A runner is on its way, or being asked for right now (the board's grace, a direct request not yet made).</summary>
        private static bool RunnerKnown(Fetch f, double now)
        {
            if (f.Plan != CprFetch.Runner) { return false; }
            if (Teamwork.LifeSaverComing(f.Patient)) { return true; }
            if (!f.Direct && !double.IsNaN(f.Published) && (now - f.Published < BoardGrace || Leases.Holder(HelpKey(f.Patient)) != null)) { return true; }
            return false;
        }

        /// <summary>Nobody else at home could answer a call: no crewmate able to move besides the rescuer and the patient (players count).</summary>
        private static bool Alone(Character rescuer, Character patient) =>
            !Character.CharacterList.Any(c => c != rescuer && c != patient && Patients.IsCrew(c) && !c.IsDead && !c.Removed && !c.IsIncapacitated && HomeScope.IsAtHome(c));

        /// <summary>Carries out the plan's bookkeeping, log and radio lines.</summary>
        private static void Act(Fetch f, CprFetch plan, float runnerTrip, double now)
        {
            var was = f.Plan;
            f.Plan = plan;
            string name = f.Item?.Name ?? (f.Ids.Length > 0 ? ItemName(f.Ids[0]) : "救命品");
            switch (plan)
            {
                case CprFetch.Runner:
                    if (was == CprFetch.Runner && (!double.IsNaN(f.Published) || Teamwork.LifeSaverComing(f.Patient))) { return; }
                    if (double.IsNaN(f.Since)) { f.Since = now; }
                    f.RunnerTrip = runnerTrip;
                    f.Runner = null;
                    if (WorkBoard.IsOn(WorkKind.Help) && !f.Direct)
                    {
                        PublishHelp(f, now);
                        return;
                    }
                    // 2.22.9 review (spec-14, D1): no CWP runner pick off the board (the 2.20.7 direct run is gone): CPR and the call;
                    // the rescuer goes itself when the wait is over (FetchPlan).
                    f.Direct = true;
                    f.Plan = CprFetch.CallAndCpr;
                    Call(f);
                    return;
                case CprFetch.CallAndCpr:
                    if (double.IsNaN(f.Since)) { f.Since = now; }
                    Call(f);
                    return;
                case CprFetch.SelfFetch:
                    selfFetched[(f.Rescuer, f.Patient)] = now;
                    if (selfFetched.Count > 64) { foreach (var k in selfFetched.Where(p => now - p.Value > 120.0).Select(p => p.Key).ToList()) { selfFetched.Remove(k); } }
                    if (!f.Told)
                    {
                        f.Told = true;
                        selfFetches++;
                        string why = (f.Far ? "，在碼頭另一側" : "") + (Alone(f.Rescuer, f.Patient) ? "，船上沒有別人" : f.Called ? $"，叫了 {Settings.CallWait:0} 秒沒人來" : f.OwnTrip <= Settings.FetchWithin ? "，很近" : "");
                        CrewWorkPriorities.Log.Problem(LogArea.Medical, $"[CWP 急救] {f.Rescuer.Name}：沒人能幫忙拿 {name}，自己去拿（來回約 {f.OwnTrip:0} 秒{why}）", Color.Orange);
                        Speech.Say(f.Rescuer, Talk.Help, Topic.Medic, Lines.Get("care.runner.self", "沒人能幫忙拿[item]，我自己去，CPR 先停一下。", ("item", name)),
                            $"cwprunnerself{f.Patient.ID}", 60f);
                    }
                    ResolveHelp(f, "自己去拿");
                    return;
            }
        }

        /// <summary>The rescuer's call for the life-saver (once per patient's record): CPR goes on, one radio line says what and where.</summary>
        private static void Call(Fetch f)
        {
            // A remedy brought over the dock for a patient who needs no CPR: no call (its words are CPR's), the board keeps looking.
            if (f.Called || f.Across) { return; }
            f.Called = true;
            callsMade++;
            string name = f.Item?.Name ?? (f.Ids.Length > 0 ? ItemName(f.Ids[0]) : "救命品");
            string where = f.Item != null ? Place(f.Item) : "隊友身上";
            CrewWorkPriorities.Log.Detail(LogArea.Medical, $"[CWP 急救] {f.Rescuer.Name}：{name} 在 {where}，請人送來，先 CPR（自己去來回約 {f.OwnTrip:0} 秒，最多等 {Settings.CallWait:0} 秒）", Color.LightBlue);
            Speech.Say(f.Rescuer, Talk.Help, Topic.Medic, Lines.Get("care.runner.call", "[p][state]，誰能從[where]拿[item]過來？我先 CPR。",
                ("p", f.Patient.DisplayName), ("state", ArrestOf(f.Patient) ?? "倒地"), ("where", where), ("item", name)), $"cwprunnercall{f.Patient.ID}", 60f, crew: true);
        }

        /// <summary>Publishes (or keeps up) the patient's Help task for the board.</summary>
        private static void PublishHelp(Fetch f, double now)
        {
            if (double.IsNaN(f.Published)) { f.Published = now; }
            try { WorkFeed.Publish(HelpOffer(f)); }
            catch (Exception e) { WorkBoard.Strike(WorkKind.Help, e); }
        }

        /// <summary>The Help task: Life, the patient's clock, where the life-saver lies, for anyone but the rescuer.</summary>
        private static WorkOffer HelpOffer(Fetch f)
        {
            double deadline = Triage.Deadline(f.Patient);
            float clock = double.IsInfinity(deadline) ? float.PositiveInfinity : (float)deadline;
            var site = f.Item?.CurrentHull ?? f.Rescuer.CurrentHull;
            var needs = Patients.KindOf(f.Patient) == PatientKind.Player ? WorkNeeds.ForPlayer : WorkNeeds.None;
            string name = f.Item?.Name ?? (f.Ids.Length > 0 ? ItemName(f.Ids[0]) : "救命品");
            string why = f.Across ? $"{f.Patient.Name} 要的在碼頭另一側" : $"{f.Patient.Name} CPR 中";
            return new WorkOffer(HelpKey(f.Patient), $"幫忙拿 {name} 給 {f.Rescuer.Name}（{why}）", "急救規則", 400f, clock,
                site?.ID ?? 0, WorkClass.Life, needs, Continuity.Discrete, ttl: 3f);
        }

        /// <summary>The Help task is over (resolved on the board; a run still going is left to finish only when it was asked for directly).</summary>
        private static void ResolveHelp(Fetch f, string why)
        {
            if (double.IsNaN(f.Published)) { return; }
            f.Published = double.NaN;
            try { WorkFeed.Resolve(HelpKey(f.Patient), WorkOutcome.Gone, why); }
            catch (Exception e) { WorkBoard.Strike(WorkKind.Help, e); }
        }

        /// <summary>Forgets a patient's record: the Help task resolved, a board run stopped.</summary>
        private static void EndFetch(Fetch f, string why)
        {
            fetches.Remove(f.Patient);
            ResolveHelp(f, why);
            if (why != "拿到了")
            {
                Teamwork.CancelLifeSaver(f.Patient, why);
                if (OwnFetching(f)) { f.OwnRun.Abandon = true; }
            }
        }

        /// <summary>
        /// Once a second (Resuscitation.Update): drops the records of patients no longer in need or left by their rescuer,
        /// keeps the Help tasks up, calls when the board is off or didn't take it in time (2.22.9 review, spec-14: no direct
        /// pick), and stops a board run whose Help lease is gone (a run never outlives its lease).
        /// </summary>
        private static void RunnerTick(double now)
        {
            if (fetches.Count == 0) { return; }
            foreach (var f in fetches.Values.ToList())
            {
                if (f.Across)
                {
                    // Brought over the dock: done once the rescuer holds one; gone when the gate stopped asking (healed, taken on by CPR).
                    bool held = f.Rescuer.Inventory?.FindItem(SupplySource.AnyOf(f.Ids), recursive: true) != null;
                    if (held || f.Patient.Removed || f.Patient.IsDead || f.Rescuer.Removed || f.Rescuer.IsDead)
                    {
                        EndFetch(f, held ? "拿到了" : f.Patient.IsDead ? "過世了" : "不用再送了");
                        continue;
                    }
                    // Review round 2 (correct-r2-5): Help switched off: no new runner, but a run already carrying it (or the
                    // rescuer's own fetch) is left to finish, as HelpEnded does; the record goes without stopping it.
                    // Review round 3 (correct-r3-3): the same when <CareFixes bringacross> is switched off: no Help task, no own
                    // fetch over the dock from then on (2.22.10); a run under way finishes.
                    if (!WorkBoard.IsOn(WorkKind.Help) || !Fixes.CareBringAcross.On)
                    {
                        fetches.Remove(f.Patient);
                        ResolveHelp(f, Fixes.CareBringAcross.On ? "工作板的幫忙交給原版" : "bringacross 關了");
                        continue;
                    }
                    // Review round 4 (correct-r4-2): the dock is gone (the station undocked or not joined) or <Resuscitation runner>
                    // is off: AskAcross would ask no more, so nothing goes over; the rescuer's own fetch toward it stops too.
                    if (HomeScope.Station == null || !HomeScope.Joined || !Settings.Runner)
                    {
                        fetches.Remove(f.Patient);
                        ResolveHelp(f, !Settings.Runner ? "CPR 跑腿關了" : "碼頭分開了");
                        if (OwnFetching(f)) { f.OwnRun.Abandon = true; }
                        continue;
                    }
                    SettleOwn(f, now);
                    // Review round 2 (medical-r2-2): the gate may stop asking for a while (a pause, a rescue under way); a run
                    // under way for a hold that wears off or a life at stake is kept until it arrives. Review round 3
                    // (correct-r3-2): not while another bot holds the patient's Treat lease: the item would reach hands that
                    // may not treat; the record then ends when it goes stale, and the holder asks for its own.
                    bool going = Teamwork.LifeSaverComing(f.Patient) || OwnFetching(f);
                    var treats = Leases.Holder(Patients.TreatKey(f.Patient))?.Bot;
                    bool otherTreats = treats != null && treats != f.Rescuer && !treats.Removed && !treats.IsDead;
                    if (now - f.Decided > AcrossStale && (otherTreats || !(going && (Triage.WearingOff(f.Patient) || FirstAidRules.LifeCritical(f.Patient)))))
                    {
                        EndFetch(f, "不用再送了");
                        continue;
                    }
                }
                else
                {
                    // Review round 4 (correct-r4-1): the rescuer's own fetch over the dock runs as its rescue's get-item, and the
                    // rescue decides nothing meanwhile: the record waits for it (twice its trip and the retry time at most), and
                    // after a failed one for the walk back (the retry time: its failure counts for the crisis craft meanwhile).
                    if (f.Far) { SettleOwn(f, now); }
                    double since = now - f.Decided, stale = DecideStale;
                    if (f.OwnRescue != null && OwnFetching(f)) { stale = Math.Max(DecideStale, 2.0 * (float.IsInfinity(f.OwnTrip) ? 60f : f.OwnTrip) + OwnRetry); }
                    else if (f.Far && !double.IsNaN(f.OwnFailed) && now - f.OwnFailed < OwnRetry) { since = now - Math.Max(f.Decided, f.OwnFailed); stale = OwnRetry; }
                    if (f.Patient.Removed || f.Patient.IsDead || !NeedsCpr(f.Patient) || f.Rescuer.Removed || f.Rescuer.IsDead || since > stale)
                    {
                        EndFetch(f, f.Patient.IsDead ? "過世了" : !NeedsCpr(f.Patient) ? "不用 CPR 了" : "救的人離開了");
                        continue;
                    }
                }
                if (f.Plan != CprFetch.Runner) { continue; }
                bool coming = Teamwork.LifeSaverComing(f.Patient);
                if (!f.Direct && !double.IsNaN(f.Published))
                {
                    if (!WorkBoard.IsOn(WorkKind.Help))
                    {
                        f.Direct = true;
                        ResolveHelp(f, "工作板的幫忙交給原版");
                        Call(f);
                    }
                    else
                    {
                        PublishHelp(f, now);
                        var lease = Leases.Holder(HelpKey(f.Patient));
                        if (coming && (lease == null || lease.Bot != RunnerOf(f.Patient))) { Teamwork.CancelLifeSaver(f.Patient, "幫忙拿的租約沒了"); coming = false; }
                        if (lease == null && !coming && now - f.Published >= BoardGrace && !f.Called && !f.Across)
                        {
                            // 2.22.9 review (spec-14): a dead letter, not a direct pick: the task stays up, the rescuer calls.
                            Journal.Note(Journal.Handover, $"幫忙拿救命品（{f.Patient.Name}）：工作板 {BoardGrace:0} 秒內沒派人 → 先呼叫隊友（工作板繼續找；CWP 不另外挑人）");
                            Call(f);
                        }
                        // Review round 2 (medical-r2-1): over the dock nobody else gets it there: the rescuer goes for that item itself.
                        else if (f.Across && lease == null && !coming && now - f.Published >= BoardGrace) { OwnFetch(f, now); }
                    }
                }
            }
        }

        /// <summary>Who is running the patient's life-saver now (null: nobody).</summary>
        private static Character RunnerOf(Character patient) => Teamwork.LifeSaverRuns().FirstOrDefault(r => r.Patient == patient).Runner;

        /// <summary>A runner was sent: the log line and the two radio lines.</summary>
        private static void SentRunner(Fetch f, Character runner)
        {
            f.Runner = runner;
            runnersSent++;
            string name = Teamwork.LifeSaverRuns().FirstOrDefault(r => r.Patient == f.Patient).Item?.Name ?? f.Item?.Name ?? "救命品";
            float trip = Teamwork.RunSeconds(runner, f.Item, f.Rescuer);
            if (f.Across)
            {
                CrewWorkPriorities.Log.Key(LogArea.Medical, $"[CWP 急救] {runner.Name} 從碼頭另一側拿 {name} 給 {f.Rescuer.Name}（{f.Patient.Name} 要用，約 {(float.IsInfinity(trip) ? f.RunnerTrip : trip):0} 秒）", Color.LightGreen);
                Speech.Say(f.Rescuer, Talk.Help, Topic.Medic, Lines.Get("care.runner.across", "[runner]，[p]要的[item]在碼頭另一側，幫我拿過來！",
                    ("p", f.Patient.DisplayName), ("runner", runner.DisplayName), ("item", name)), $"cwprunner{f.Patient.ID}", 30f, fresh: true);
                Speech.Say(runner, Talk.Report, Topic.Medic, Lines.Get("care.runner.ok", "好，我去拿[item]。", ("item", name)), $"cwprunnerok{runner.ID}", 30f, delay: 1.5f, fresh: true);
                return;
            }
            CrewWorkPriorities.Log.Detail(LogArea.Medical, $"[CWP 急救] {f.Rescuer.Name} 留在 {f.Patient.Name} 旁邊 CPR，{runner.Name} 去拿 {name}（約 {(float.IsInfinity(trip) ? f.RunnerTrip : trip):0} 秒，自己去要 {f.OwnTrip:0} 秒）", Color.LightGreen);
            Speech.Say(f.Rescuer, Talk.Help, Topic.Medic, Lines.Get("care.runner.ask", "[p][state]，我在 CPR 走不開，[runner]幫我拿[item]過來！",
                ("p", f.Patient.DisplayName), ("state", ArrestOf(f.Patient) ?? "倒地"), ("runner", runner.DisplayName), ("item", name)), $"cwprunner{f.Patient.ID}", 30f, fresh: true);
            Speech.Say(runner, Talk.Report, Topic.Medic, Lines.Get("care.runner.ok", "好，我去拿[item]。", ("item", name)), $"cwprunnerok{runner.ID}", 30f, delay: 1.5f, fresh: true);
        }

        /// <summary>"醫療艙的藥櫃": the room and the container an item lies in.</summary>
        private static string Place(Item item) => $"{Storage.HullName(item.CurrentHull)}{(item.RootContainer is Item box ? $"的{box.Name}" : "")}";

        /// <summary>From GiveTreatmentPostfix: a fetch this rescue just started is noted with whether its patient needed CPR at that moment.</summary>
        private static void NoteFetch(AIObjectiveRescue rescue)
        {
            var get = rescue?.getItemObjective;
            if (get == null || fetchStarts.ContainsKey(get)) { return; }
            if (fetchStarts.Count > 64) { foreach (var done in fetchStarts.Keys.Where(o => o.IsCompleted || o.Abandon).ToList()) { fetchStarts.Remove(done); } }
            fetchStarts[get] = NeedsCpr(rescue.Target);
        }

        /// <summary>This fetch was started while its patient needed CPR (false: before the arrest, or not seen).</summary>
        internal static bool FetchStartedInArrest(AIObjective get) => get != null && fetchStarts.TryGetValue(get, out bool arrest) && arrest;

        /// <summary>For cwp_status: the runner's counts this round.</summary>
        internal static string RunnerSummary() =>
            !Settings.Runner ? "CPR 跑腿：關閉" : $"CPR 跑腿：請人送 {runnersSent} 次、呼叫 {callsMade} 次、自己去拿 {selfFetches} 次";
    }
}
