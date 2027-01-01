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
            /// <summary>The actual handover retains its receipt even when the dose is used before the next board tick.</summary>
            public AIObjectiveHandOver Delivery;
            public RecipientChange Change;
            public Identifier[] Ids = Array.Empty<Identifier>();
            public Item Item;
            public CprFetch Plan;
            public double Since = double.NaN, Decided, Published = double.NaN;
            public float OwnTrip = float.PositiveInfinity, RunnerTrip = float.PositiveInfinity;
            /// <summary>Off the board (the Help kind not on, or its grant failed): no task, no CWP pick; the rescuer calls (2.22.9 review, spec-14).</summary>
            public bool Direct, Called, Told, Airway;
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

        private static Dictionary<Character, Fetch> fetches => Mine.fetches;
        /// <summary>When each rescuer last went for a life-saver itself for a patient (the smoke check: every such fetch is logged).</summary>
        private static Dictionary<(Character, Character), double> selfFetched => Mine.selfFetched;
        private static ref int runnersSent => ref Mine.runnersSent;
        private static ref int selfFetches => ref Mine.selfFetches;
        private static ref int callsMade => ref Mine.callsMade;
        /// <summary>Each fetch a rescue started (its get-item), and whether its patient needed CPR then (the smoke check reads it).</summary>
        private static Dictionary<AIObjective, bool> fetchStarts => Mine.fetchStarts;

        /// <summary>The Help task's key for a patient.</summary>
        internal static WorkKey HelpKey(Character patient) => new WorkKey(WorkKind.Help, patient?.ID ?? 0);

        /// <summary>This rescuer went for a life-saver itself for this patient within the last <paramref name="seconds"/> (logged).</summary>
        internal static bool SelfFetchLogged(Character rescuer, Character patient, double seconds) =>
            selfFetched.TryGetValue((rescuer, patient), out double at) && GameClock.Now - at <= seconds;

        /// <summary>Someone giving immediate aid while the primary walks in does not own the patient's supply run.</summary>
        internal static CprFetch BedsideAid(bool atHand, bool runner) =>
            atHand ? CprFetch.AtHand : runner ? CprFetch.Runner : CprFetch.CprOnly;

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
            if (f != null && (f.Delivery?.HandedOver == true || f.Change != null || !HelpRecipient(patient, f.Rescuer)))
            {
                if (PassingToPrimary(f, now)) { return BedsideAid(useful.Any(id => AtHand(id, rescuer, patient)), true); }
                EndFetch(f, "救護人員換手");
                f = null;
            }
            if (!HelpRecipient(patient, rescuer))
            {
                // The Help bid would reject this recipient. Leave the slot free for PrepareAirway even before its first bid.
                return BedsideAid(useful.Any(id => AtHand(id, rescuer, patient)), f?.Runner != null);
            }
            // An assistant using a different remedy cannot acknowledge receipt on the recipient's behalf.
            if (f != null && f.Rescuer != rescuer && (Patients.LeasedTo(f.Rescuer, patient) || (BagComing(f, now) && f.Rescuer.CanInteractWith(patient))))
            {
                return BedsideAid(useful.Any(id => AtHand(id, rescuer, patient)), true);
            }
            if (f?.Airway == true && f.Rescuer == rescuer && f.Runner == null && f.Plan == CprFetch.Runner &&
                now - f.Published < BoardGrace && !CardiacArrest(patient) && !f.Ids.Any(id => AtHand(id, rescuer, patient)))
            {
                f.Decided = now;
                return BedsideAid(useful.Any(id => AtHand(id, rescuer, patient)), true);
            }
            // Once the only copy leaves the locker, neither a new stock search nor a new loan sees it.
            // Revalidate the existing runner before asking for another copy. A genuinely new, available treatment
            // may still be given at the bedside without cancelling that delivery.
            if (ActiveDelivery(f, rescuer, now, out var delivery) && !AtHand(delivery.Prefab.Identifier, rescuer, patient))
            {
                f.Decided = now;
                return BedsideAid(useful.Any(id => AtHand(id, rescuer, patient)), true);
            }
            if (useful.Any(id => AtHand(id, rescuer, patient)))
            {
                if (f != null && (f.Rescuer == rescuer || !BagComing(f, now))) { EndFetch(f, "現場已有可用物品"); }
                return CprFetch.AtHand;
            }
            // Its fetch just failed (RescueAbandonPostfix): only what is at hand, CPR meanwhile.
            if (FetchFailed(rescuer, patient)) { return CprFetch.CprOnly; }
            var savers = new HashSet<Identifier>();
            foreach (var aff in LifeAfflictions(patient)) { savers.UnionWith(SaversFor(aff)); }
            var ids = useful.Where(savers.Contains).ToArray();
            var item = ids.Length == 0 ? null : SupplySource.PickOnSide(ids, RescueGate.GateAsk(rescuer, patient), out _, NeurotraumaCare.BagReady); // 2.22.10.2: the copy judged is fetched
            // 2.22.10.1 (bringacross): none on the patient's side of the dock, one on the other: a runner fetching that very item
            // gets it there (vanilla's own fetch searches by identifier, this side only). Review round 4 (correct-r4-1,
            // medical-r4-1): with nobody to run or the call unanswered, the rescuer fetches that very item itself (the rescue's
            // get-item, CprOwnFetch), as on the same side; it priced no trip of its own before, so CPR went on with nothing coming.
            bool across = false;
            if (item == null && ids.Length > 0 && SupplySource.PickAcross(ids, RescueGate.AcrossAsk(rescuer, patient), out _, NeurotraumaCare.BagReady) is Item far) { item = far; across = true; }
            bool carried = ids.Length > 0 && Lending.LifeSaverLender(rescuer, DeliveryMatch(ids), out _) is Character;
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
            f.Airway = false;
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
            var plan = FetchPlan(f.OwnTrip, runnerTrip, known, Alone(rescuer, patient), held, Settings.FetchWithin, Settings.CallWait, PlayerCpr(patient) != null);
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

        /// <summary>Use the same item predicate in a pocket, a loan and the handover.</summary>
        internal static Func<Item, bool> DeliveryMatch(IReadOnlyCollection<Identifier> ids)
        {
            var match = SupplySource.AnyOf(ids);
            return item => match(item) && NeurotraumaCare.BagReady(item);
        }

        /// <summary>One breath or a dose can briefly raise oxygen. The bag is still needed until the arrest clears,
        /// the bed ventilates, the recipient leaves or the current delivery fails its live checks.</summary>
        private static bool BagComing(Fetch f, double now) =>
            f.Item?.Prefab != null && NeurotraumaCare.IsBreathingBag(f.Item.Prefab.Identifier) &&
            !f.Rescuer.Removed && !f.Rescuer.IsDead && !f.Rescuer.IsIncapacitated && RespiratoryArrest(f.Patient) &&
            !CardiacArrest(f.Patient) && !Ventilated(f.Patient) && f.Patient.IsIncapacitated &&
            (Patients.LeasedTo(f.Rescuer, f.Patient) || f.Rescuer.CanInteractWith(f.Patient)) &&
            ActiveDelivery(f, f.Rescuer, now, out var item) && item == f.Item && !AtHand(item.Prefab.Identifier, f.Rescuer, f.Patient);

        /// <summary>A matching, live handover still has its original item, recipient and runner.
        /// Let the normal fallback replan after the trip budget, a lost lease, a bad item or a changed emergency.</summary>
        private static bool ActiveDelivery(Fetch f, Character rescuer, double now, out Item delivery)
        {
            delivery = null;
            if (f == null || f.Across || f.Rescuer != rescuer || f.Plan != CprFetch.Runner || f.Runner == null ||
                f.Runner.Removed || f.Runner.IsDead || f.Runner.IsIncapacitated || !WorkBoard.IsOn(WorkKind.Help)) { return false; }
            var lease = Leases.Holder(HelpKey(f.Patient));
            if (lease?.Bot != f.Runner || lease.State == LeaseState.Parked || lease.Objective == null ||
                f.Runner.AIController is not HumanAIController ai || !Executor.Alive(ai.ObjectiveManager, lease.Objective)) { return false; }
            double limit = Settings.CallWait + (float.IsFinite(f.RunnerTrip) ? 2.0 * f.RunnerTrip : 0.0);
            if (now - lease.GrantedAt > limit) { return false; }
            foreach (var run in Teamwork.LifeSaverRuns())
            {
                if (run.Patient != f.Patient || run.Recipient != rescuer || run.Runner != f.Runner || run.Objective != lease.Objective) { continue; }
                var item = run.Item;
                if (!NeurotraumaCare.BagReady(item) || ItemBans.Banned(item.Prefab) ||
                    !f.Ids.Contains(item.Prefab.Identifier) || !IsLifeSaver(item.Prefab.Identifier, f.Patient) ||
                    (item.GetRootInventoryOwner() is Character holder && holder != run.Runner)) { return false; }
                delivery = item;
                return true;
            }
            return false;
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
                        SaySelfFetch(f, name);
                    }
                    ResolveHelp(f, "自己去拿");
                    return;
            }
        }

        /// <summary>The rescuer's call for the life-saver (once per patient's record): CPR goes on, one radio line says what and where.</summary>
        private static void Call(Fetch f)
        {
            // A remedy brought over the dock for a patient who needs no CPR: no call (its words are CPR's), the board keeps looking.
            if (f.Called || f.Across || f.Airway) { return; }
            f.Called = true;
            callsMade++;
            string name = f.Item?.Name ?? (f.Ids.Length > 0 ? ItemName(f.Ids[0]) : "救命品");
            string where = f.Item != null ? Place(f.Item) : "隊友身上";
            CrewWorkPriorities.Log.Detail(LogArea.Medical, $"[CWP 急救] {f.Rescuer.Name}：{name} 在 {where}，請人送來，先 CPR（自己去來回約 {f.OwnTrip:0} 秒，最多等 {Settings.CallWait:0} 秒）", Color.LightBlue);
            Speech.Say(f.Rescuer, Talk.Help, Topic.Medic, Lines.Get("care.runner.call", "[p][state]，誰能從[where]拿[item]過來？我先 CPR。",
                ("p", f.Patient.DisplayName), ("state", ArrestOf(f.Patient) ?? "倒地"), ("where", where), ("item", name)), $"cwprunnercall{f.Patient.ID}", 60f, crew: true);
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
