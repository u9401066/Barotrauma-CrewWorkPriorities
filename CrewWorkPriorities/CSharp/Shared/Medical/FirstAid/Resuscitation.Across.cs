using Barotrauma;
using Microsoft.Xna.Framework;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 2.22.10.1 (&lt;CareFixes bringacross&gt;): a remedy brought over the dock for a patient who needs no CPR (the Help task,
    /// as the CPR runner's, Resuscitation.Runner.cs), and (review round 2) the rescuer's own fetch of that item when no runner
    /// takes it.
    /// </summary>
    internal static partial class Resuscitation
    {
        /// <summary>2.22.10.1 review round 2 (medical-r2-1): seconds after the rescuer's own fetch over the dock failed before it tries again (the board looks meanwhile).</summary>
        private const double OwnRetry = 30.0;

        /// <summary>
        /// 2.22.10.1 (&lt;CareFixes bringacross&gt;, from RescueGate.CanGive): a patient who needs no CPR waits for a remedy that lies
        /// only on the other side of the dock (<paramref name="item"/>, the nearest): a runner brings one of
        /// <paramref name="ids"/> to <paramref name="rescuer"/> through the Help task (the board picks; with Help not on, nobody:
        /// false, vanilla). A CPR record of the patient decides instead. The record lasts while the rescuer keeps asking.
        /// </summary>
        internal static bool AskAcross(Character rescuer, Character patient, Identifier[] ids, Item item, double now)
        {
            if (!Fixes.CareBringAcross.On || !Settings.Runner || !WorkBoard.IsOn(WorkKind.Help) || rescuer == null || patient == null || item == null || ids.Length == 0) { return false; }
            fetches.TryGetValue(patient, out var f);
            if (f != null && !f.Across) { return false; }
            if (f != null && f.Rescuer != rescuer)
            {
                // R20 instance: the patient's record, another caregiver asked first. Review round 3 (correct-r3-2): taken over
                // when the asker now holds the patient's Treat lease (BringAcross lets no one else ask then) or the first one may
                // no longer go there, so the item isn't brought to hands that may not treat.
                if (now - f.Decided < AcrossStale && !Patients.LeasedTo(rescuer, patient) && f.Rescuer != null && !f.Rescuer.Removed &&
                    !f.Rescuer.IsDead && FirstAidRules.MayGo(f.Rescuer, patient)) { return true; }
                EndFetch(f, $"換 {rescuer.Name} 救");
                f = null;
            }
            if (f == null)
            {
                fetches[patient] = f = new Fetch { Rescuer = rescuer, Patient = patient, Across = true, Plan = CprFetch.Runner, Since = now };
                CrewWorkPriorities.Log.Key(LogArea.Medical, $"[CWP 急救] {rescuer.Name}：{patient.Name} 要的 {SupplySource.Name(item)} 只在碼頭另一側（{Place(item)}）→ 請人送過來", Color.LightBlue);
            }
            f.Ids = ids;
            f.Item = item;
            f.Decided = now;
            f.Plan = CprFetch.Runner;
            // Review round 2 (medical-r2-1): while the rescuer fetches it itself, no Help task (one fetch of that item at a time).
            if (!Teamwork.LifeSaverComing(patient) && !OwnFetching(f)) { PublishHelp(f, now); }
            return true;
        }

        /// <summary>This remedy is being brought over the dock for this patient (<see cref="AskAcross"/>; 2.22.10.1 review medical-r1-9: only the item asked for).</summary>
        internal static bool AcrossAsked(Character patient, Identifier id) => patient != null && fetches.TryGetValue(patient, out var f) && f.Across && f.Ids.Contains(id);

        /// <summary>
        /// 2.22.10.1 review round 2 (medical-r2-2): an errand over the dock is asked for this patient on behalf of this rescuer
        /// (RescueGate.AbandonPostfix: vanilla's rescue giving up on the item it can't find there is no reason to pause the
        /// rescuer the errand brings it to).
        /// </summary>
        internal static bool AcrossErrand(Character rescuer, Character patient) =>
            rescuer != null && patient != null && fetches.TryGetValue(patient, out var f) && f.Across && f.Rescuer == rescuer;

        /// <summary>
        /// 2.22.10.1 review round 2 (medical-r2-1): this remedy is asked for over the dock but nobody gets it there: no runner
        /// is on the way, the rescuer isn't fetching it and its own fetch failed (RescueGate.HardGatedOnly: the crisis craft
        /// makes it then).
        /// </summary>
        internal static bool AcrossStuck(Character patient, Identifier id) =>
            patient != null && fetches.TryGetValue(patient, out var f) && f.Across && f.Ids.Contains(id) && !double.IsNaN(f.OwnFailed) &&
            !Teamwork.LifeSaverComing(patient) && !OwnFetching(f);

        /// <summary>
        /// 2.22.10.1 review round 4 (correct-r4-1): the same for a patient at CPR whose life-saver lies only over the dock: no
        /// runner is on the way, the rescuer isn't fetching it, and its own fetch of it failed or could not start
        /// (<see cref="CprOwnFetch"/>). RescueGate.HardGatedOnly then counts that copy stuck, so the crisis craft makes one.
        /// </summary>
        internal static bool CprAcrossStuck(Character patient, Identifier id) =>
            Fixes.CareBringAcross.On && patient != null && fetches.TryGetValue(patient, out var f) && !f.Across && f.Far && f.Ids.Contains(id) &&
            !double.IsNaN(f.OwnFailed) && !Teamwork.LifeSaverComing(patient) && !OwnFetching(f);

        /// <summary>
        /// The rescuer's own fetch over the dock is under way (review round 4: a CPR record's only while its rescue still runs it
        /// as its get-item; a rescue that ended takes its get-item with it).
        /// </summary>
        private static bool OwnFetching(Fetch f) => f.OwnRun != null && !f.OwnRun.IsCompleted && !f.OwnRun.Abandon &&
            (f.OwnRescue == null || (!f.OwnRescue.IsCompleted && !f.OwnRescue.Abandon && f.OwnRescue.getItemObjective == f.OwnRun));

        /// <summary>
        /// 2.22.10.1 review round 4 (correct-r4-1, medical-r4-1): a rescuer at CPR whose life-saver lies only on the other side
        /// of the dock, with nobody to run it or the call unanswered (<see cref="FetchPlan"/> said SelfFetch): the rescue's own
        /// get-item of that very item (vanilla's AIObjectiveGetItem for one item walks over the docking hatch; its search by
        /// identifier would not), as AIObjectiveOperate's suture fetch. Vanilla's rescue runs nothing else meanwhile, as for its
        /// own fetch; once it holds the item the rescue gives it (AtHand). A failed one is noted (Fetch.OwnFailed: CPR,
        /// the crisis craft may make one, <see cref="CprAcrossStuck"/>) the moment it is abandoned, and not tried again within
        /// <see cref="OwnRetry"/> s.
        /// False: not started (CPR then). 2.22.10.2 K1: only while the supply rule still passes that copy for the errand
        /// (RescueGate.AcrossAsk), fetched through SupplySource.Fetch (that very item, watched for a gate the rule missed).
        /// </summary>
        private static bool CprOwnFetch(AIObjectiveRescue rescue, Fetch f, double now)
        {
            if (!Fixes.CareBringAcross.On || rescue == null || !HomeScope.Joined || HomeScope.Station == null) { return false; }
            if (OwnFetching(f))
            {
                if (f.OwnRescue == rescue) { return true; }
                // An across errand's trip of its own (the patient needed no CPR then): it would never outrank the rescue.
                f.OwnRun.Abandon = true;
                f.OwnRun = null;
                f.OwnRescue = null;
            }
            // Review round 5 (correct-r5-1): a run that ended without the item is noted as failed here too, not cleared
            // silently, so OwnRetry holds even when RunnerTick's 1 Hz SettleOwn never saw it.
            else if (f.OwnRun != null) { SettleOwn(f, now); }
            if (!double.IsNaN(f.OwnFailed) && now - f.OwnFailed < OwnRetry) { return false; }
            var item = f.Item;
            var get = Takeable(f, item) ? SupplySource.Fetch(f.Rescuer, item, rescue.objectiveManager, equip: true) : null;
            if (get == null)
            {
                f.OwnFailed = now;
                return false;
            }
            rescue.RemoveSubObjective(ref rescue.getItemObjective);
            if (!rescue.TryAddSubObjective(ref rescue.getItemObjective, () => get,
                onCompleted: () => rescue.RemoveSubObjective(ref rescue.getItemObjective),
                onAbandon: () =>
                {
                    rescue.RemoveSubObjective(ref rescue.getItemObjective);
                    // Review round 5 (correct-r5-1): unlike vanilla's handler this one keeps the rescue, so the failure is
                    // recorded the moment it happens; else the next frame's GiveTreatment starts the same fetch again.
                    if (f.OwnRun == get) { f.OwnFailed = Timing.TotalTime; }
                }))
            {
                f.OwnFailed = now;
                return false;
            }
            f.OwnRun = get;
            f.OwnRescue = rescue;
            CrewWorkPriorities.Log.Key(LogArea.Medical, $"[CWP 急救] {f.Rescuer.Name}：{f.Patient.Name} CPR 中，{SupplySource.Name(item)} 只在碼頭另一側，沒人能送 → 自己去拿（{Place(item)}）", Color.Orange);
            return true;
        }

        /// <summary>
        /// 2.22.10.1 review round 2 (medical-r2-1): the board gave the across errand to nobody within its grace (no runner
        /// free, or none at all): the rescuer fetches that very item itself (vanilla's get-item for one given item walks over
        /// the docking hatch, as AIObjectiveOperate's suture fetch), and the Help task goes meanwhile. Not again within
        /// <see cref="OwnRetry"/> s after one failed.
        /// </summary>
        private static void OwnFetch(Fetch f, double now)
        {
            // Review round 3 (correct-r3-3): never over the dock with <CareFixes bringacross> off (RunnerTick drops the record too).
            // Review round 4 (correct-r4-2): nor once the station undocked or <Resuscitation runner> is off (AskAcross's own terms).
            if (!Fixes.CareBringAcross.On || !Settings.Runner || HomeScope.Station == null || !HomeScope.Joined) { return; }
            if (OwnFetching(f) || (!double.IsNaN(f.OwnFailed) && now - f.OwnFailed < OwnRetry)) { return; }
            var item = f.Item;
            if (!Config.IsManagedBot(f.Rescuer) || f.Rescuer.AIController is not HumanAIController ai || !Takeable(f, item)) { return; }
            var get = SupplySource.Fetch(f.Rescuer, item, ai.ObjectiveManager, equip: false);
            if (get == null || !Executor.Trips.Add(ai.ObjectiveManager, get, new TripInfo(GearKind.Carry, $"{SupplySource.Name(item)}（救 {f.Patient.Name}）", Teamwork.LifeSaverPriority, Cond.None) { Medical = true }))
            {
                f.OwnFailed = now;
                return;
            }
            ai.SortTimer = 0f;
            f.OwnRun = get;
            ResolveHelp(f, "自己去拿");
            CrewWorkPriorities.Log.Key(LogArea.Medical, $"[CWP 急救] {f.Rescuer.Name}：沒人能從碼頭另一側送 {SupplySource.Name(item)}，自己去拿（{Place(item)}，{f.Patient.Name} 要用）", Color.Orange);
        }

        /// <summary>
        /// The rescuer may fetch the errand's copy itself: there, free, one it can interact with, and (2.22.10.2 K1) still passed by
        /// the supply rule for the errand (RescueGate.AcrossAsk: not locked or claimed by another errand since it was judged).
        /// </summary>
        private static bool Takeable(Fetch f, Item item) =>
            item != null && !item.Removed && item.GetRootInventoryOwner() is not Character && item.IsInteractable(f.Rescuer) &&
            SupplySource.Judge(item, RescueGate.AcrossAsk(f.Rescuer, f.Patient)) == SupplyMiss.None;

        /// <summary>The rescuer's own fetch over the dock ended without the item in hand: noted, and the board looks for a runner again.</summary>
        private static void SettleOwn(Fetch f, double now)
        {
            if (f.OwnRun == null || OwnFetching(f)) { return; }
            var run = f.OwnRun;
            f.OwnRun = null;
            f.OwnRescue = null;
            if (run.IsCompleted) { return; }
            f.OwnFailed = now;
            // Review round 4: a CPR record decides again at the rescue's next look (a runner, a call, CPR); no Help task from here.
            CrewWorkPriorities.Log.Problem(LogArea.Medical, $"[CWP 急救] {f.Rescuer.Name}：自己去碼頭另一側拿 {(f.Item != null ? SupplySource.Name(f.Item) : "救命品")} 沒拿到（{f.Patient.Name}）{(f.Across ? "→ 工作板再找人" : "→ 先 CPR")}", Color.Orange);
            if (f.Across && WorkBoard.IsOn(WorkKind.Help) && !Teamwork.LifeSaverComing(f.Patient)) { PublishHelp(f, now); }
        }
    }
}
