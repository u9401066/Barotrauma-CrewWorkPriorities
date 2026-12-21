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
                CrewWorkPriorities.Log.Key(LogArea.Medical, $"[CWP 急救] {rescuer.Name}：{patient.Name} 要的 {item.Name} 只在碼頭另一側（{Place(item)}）→ 請人送過來", Color.LightBlue);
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

        /// <summary>The rescuer's own fetch over the dock is under way.</summary>
        private static bool OwnFetching(Fetch f) => f.OwnRun != null && !f.OwnRun.IsCompleted && !f.OwnRun.Abandon;

        /// <summary>
        /// 2.22.10.1 review round 2 (medical-r2-1): the board gave the across errand to nobody within its grace (no runner
        /// free, or none at all): the rescuer fetches that very item itself (vanilla's get-item for one given item walks over
        /// the docking hatch, as AIObjectiveOperate's suture fetch), and the Help task goes meanwhile. Not again within
        /// <see cref="OwnRetry"/> s after one failed.
        /// </summary>
        private static void OwnFetch(Fetch f, double now)
        {
            // Review round 3 (correct-r3-3): never over the dock with <CareFixes bringacross> off (RunnerTick drops the record too).
            if (!Fixes.CareBringAcross.On) { return; }
            if (OwnFetching(f) || (!double.IsNaN(f.OwnFailed) && now - f.OwnFailed < OwnRetry)) { return; }
            var item = f.Item;
            if (item == null || item.Removed || item.GetRootInventoryOwner() is Character || !Config.IsManagedBot(f.Rescuer) ||
                f.Rescuer.AIController is not HumanAIController ai || !item.IsInteractable(f.Rescuer)) { return; }
            var get = new AIObjectiveGetItem(f.Rescuer, item, ai.ObjectiveManager, equip: false) { MustBeSpecificItem = true, AllowStealing = false, SpeakIfFails = false };
            if (!Executor.Trips.Add(ai.ObjectiveManager, get, new TripInfo(GearKind.Carry, $"{item.Name}（救 {f.Patient.Name}）", Teamwork.LifeSaverPriority, Cond.None) { Medical = true }))
            {
                f.OwnFailed = now;
                return;
            }
            ai.SortTimer = 0f;
            f.OwnRun = get;
            ResolveHelp(f, "自己去拿");
            CrewWorkPriorities.Log.Key(LogArea.Medical, $"[CWP 急救] {f.Rescuer.Name}：沒人能從碼頭另一側送 {item.Name}，自己去拿（{Place(item)}，{f.Patient.Name} 要用）", Color.Orange);
        }

        /// <summary>The rescuer's own fetch over the dock ended without the item in hand: noted, and the board looks for a runner again.</summary>
        private static void SettleOwn(Fetch f, double now)
        {
            if (f.OwnRun == null || OwnFetching(f)) { return; }
            var run = f.OwnRun;
            f.OwnRun = null;
            if (run.IsCompleted) { return; }
            f.OwnFailed = now;
            CrewWorkPriorities.Log.Problem(LogArea.Medical, $"[CWP 急救] {f.Rescuer.Name}：自己去碼頭另一側拿 {f.Item?.Name ?? "救命品"} 沒拿到（{f.Patient.Name}）→ 工作板再找人", Color.Orange);
            if (WorkBoard.IsOn(WorkKind.Help) && !Teamwork.LifeSaverComing(f.Patient)) { PublishHelp(f, now); }
        }
    }
}
