using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 救命品跑腿 (2.21.0 g2, the CPR runner): a crewmate brings the life-saver to a rescuer who stays at CPR. First one a
    /// crewmate carries (no walk to the cabinet; asked in a fight too, unlike an ordinary loan), else the nearest spare
    /// nobody holds, by the nearest free crewmate (not the rescuer, not the patient), handed into the rescuer's inventory
    /// (<see cref="AIObjectiveHandOver"/>, as the medic's resupply: <see cref="Kind.MedicSupply"/>, a rescue's draw) at the
    /// priority of the downed (<see cref="LifeSaverPriority"/>). Asked by Resuscitation's runner rule, directly with the work
    /// board off, from the Help lease's grant with it on.
    /// </summary>
    internal static partial class Teamwork
    {
        /// <summary>The runner's priority: the downed's (just below orders).</summary>
        internal const float LifeSaverPriority = Bands.LifeSaver;
        /// <summary>A failed run can be asked again this soon.</summary>
        private const double LifeSaverCooldown = 5.0;

        /// <summary>The key of a patient's life-saver run.</summary>
        internal static string LifeSaverKey(Character patient) => $"lifesaver:{patient?.ID}";

        /// <summary>
        /// The best runner for this life-saver (null: nobody) and its trip in seconds (to the item, or none when it carries
        /// one, and on to the rescuer): a crewmate carrying one, else the free crewmate with the shortest trip to
        /// <paramref name="item"/>. <paramref name="only"/>: just this bot (the board's pick). Read-only.
        /// </summary>
        internal static Character RunnerFor(Character rescuer, Character patient, IReadOnlyCollection<Identifier> ids, Item item, out float trip, Character only = null)
        {
            trip = float.PositiveInfinity;
            if (!Settings.Enabled || rescuer == null || patient == null || ids == null) { return null; }
            Character best = null;
            if (Lending.LifeSaverLender(rescuer, LifeSaverMatch(ids), out var carried) is Character lender && lender != patient && (only == null || only == lender))
            {
                best = lender;
                trip = HullChart.Seconds(lender, rescuer.CurrentHull) + 2f;
            }
            if (item == null) { return best; }
            var helper = PickHelper(item.WorldPosition, LifeSaverPriority, c => c != patient && (only == null || c == only) && item.IsInteractable(c), c => RunSeconds(c, item, rescuer), except: rescuer,
                cls: WorkClass.Life, looking: true);
            if (helper != null && RunSeconds(helper, item, rescuer) is float run && run < trip)
            {
                best = helper;
                trip = run;
            }
            return best;
        }

        /// <summary>Walking seconds for <paramref name="runner"/> to the item and on to the rescuer, plus the hand-over.</summary>
        internal static float RunSeconds(Character runner, Item item, Character rescuer)
        {
            if (runner == null || item == null || rescuer == null) { return float.PositiveInfinity; }
            if (item.GetRootInventoryOwner() == runner) { return HullChart.Seconds(runner, rescuer.CurrentHull) + 2f; }
            var hull = item.CurrentHull ?? (item.GetRootInventoryOwner() as Character)?.CurrentHull;
            return HullChart.Seconds(runner, hull) + HullChart.Seconds(hull, rescuer.CurrentHull) + 2f;
        }

        /// <summary>A usable item of these life-savers, not banned.</summary>
        internal static Func<Item, bool> LifeSaverMatch(IReadOnlyCollection<Identifier> ids) =>
            i => i != null && !i.Removed && i.Condition > 0f && ids.Contains(i.Prefab.Identifier) && !ItemBans.Banned(i.Prefab);

        /// <summary>
        /// Starts the run (null: it couldn't): <paramref name="runner"/> (the board's pick; 2.22.9 review, spec-14: required, no direct pick) brings one
        /// of <paramref name="ids"/> to <paramref name="rescuer"/> for <paramref name="patient"/>, from its own pocket, a
        /// crewmate's (that crewmate runs), or the nearest spare. 2.22.10.1 review (correct-r1-3): <paramref name="preferred"/>, the
        /// item the rescue gate chose (one over the dock, which the spare search below would not find or would replace by a
        /// locked one), goes first while nobody holds it and the runner can take it; <paramref name="across"/>: it is brought
        /// over the dock for a patient who needs no CPR (the console line says so). Returns the hand-over objective; a run
        /// already going for this patient is returned as it is. Called where objectives may be added (a module tick, the board's Apply).
        /// </summary>
        internal static AIObjectiveHandOver RequestLifeSaver(Character runner, Character rescuer, Character patient, IReadOnlyCollection<Identifier> ids,
            Item preferred = null, bool across = false)
        {
            if (!Settings.Enabled || !Config.IsAuthority || runner == null || rescuer == null || patient == null || ids == null || ids.Count == 0) { return null; }
            double now = Timing.TotalTime;
            string key = LifeSaverKey(patient);
            // A stopped run waiting for Settle doesn't count (a relieved runner's run, cancelled before the new runner's).
            if (jobs.FirstOrDefault(j => j.Key == key && !j.Objective.Abandon && !j.Objective.IsCompleted) is Job running) { return running.Objective as AIObjectiveHandOver; }
            // The board's pick is the Help lease's grant, which the clearing paces: a lease handed on within the first run's 5 s
            // stops that run and starts this one (2.22.9 review, spec-14: the direct path and its cooldown are gone).
            var match = LifeSaverMatch(ids);
            Item item = null;
            Character helper = null;
            // Its own pocket, or a crewmate's (asked in a fight too).
            if (runner.Inventory?.FindItem(i => match(i) && !DivingGear.IsDivingGear(i.Container), recursive: true) is Item own) { helper = runner; item = own; }
            else if (Lending.LifeSaverLender(rescuer, match, out var lent) is Character lender && lender != patient && runner == lender)
            {
                helper = lender;
                item = lent;
            }
            else if (preferred != null && !preferred.Removed && preferred.GetRootInventoryOwner() is not Character && match(preferred) &&
                Usable(runner, rescuer, patient) && preferred.IsInteractable(runner))
            {
                helper = runner;
                item = preferred;
            }
            if (helper == null)
            {
                item = NearestSpare(rescuer, match, DrawNeed.Rescue, 0);
                if (item == null) { return null; }
                helper = Usable(runner, rescuer, patient) && item.IsInteractable(runner) ? runner : null;
            }
            if (helper?.AIController is not HumanAIController ai) { return null; }
            var objective = new AIObjectiveHandOver(helper, ai.ObjectiveManager, item, rescuer, LifeSaverPriority);
            Start(Kind.MedicSupply, key, helper, rescuer, item, objective, $"{item.Name}（救 {patient.Name}）", LifeSaverCooldown, now);
            if (!ai.ObjectiveManager.Objectives.Contains(objective)) { return null; }
            ai.SortTimer = 0f;
            Log.Line(across
                ? $"[CWP 協作] 醫療補給：{helper.Name} 替 {patient.Name} 從碼頭另一側拿 {item.Name} → 送到 {Room(rescuer)} 給 {rescuer.Name}"
                : $"[CWP 協作] 醫療補給：{rescuer.Name} 在 {Room(rescuer)} 替 {patient.Name} CPR → {helper.Name} 把 {item.Name} 送過去", Color.LightBlue);
            return objective;
        }

        /// <summary>The board's pick may run: a managed bot at home, able, not the rescuer or the patient, not badly hurt.</summary>
        private static bool Usable(Character runner, Character rescuer, Character patient) =>
            runner != rescuer && runner != patient && Config.IsManagedBot(runner) && WorldState.IsAvailable(runner) && HomeScope.IsAtHome(runner) &&
            !Casualty.IsWounded(runner) && !Triage.OffDuty(runner) && WorldState.HasHands(runner, both: false);

        /// <summary>A life-saver is on its way to someone treating this patient (a live run): the resuscitation watch counts it as acting.</summary>
        internal static bool LifeSaverComing(Character patient)
        {
            if (patient == null) { return false; }
            string key = LifeSaverKey(patient);
            return jobs.Any(j => j.Key == key && !j.Objective.Abandon && !j.Objective.IsCompleted);
        }

        /// <summary>The running life-saver runs: patient, runner, recipient, item, objective (for the smoke check and the runner rule).</summary>
        internal static IEnumerable<(Character Patient, Character Runner, Character Recipient, Item Item, AIObjective Objective)> LifeSaverRuns()
        {
            foreach (var j in jobs)
            {
                if (!j.Key.StartsWith("lifesaver:", StringComparison.Ordinal) || j.Objective.Abandon || j.Objective.IsCompleted) { continue; }
                if (!int.TryParse(j.Key.Substring("lifesaver:".Length), out int id) || Entity.FindEntityByID((ushort)id) is not Character patient) { continue; }
                yield return (patient, j.Helper, j.Client, j.Target, j.Objective);
            }
        }

        /// <summary>
        /// Stops a patient's run (the Help lease that asked for it ended, or the patient no longer needs it);
        /// <paramref name="runner"/>: only that runner's run (null: any).
        /// </summary>
        internal static void CancelLifeSaver(Character patient, string why, Character runner = null)
        {
            string key = LifeSaverKey(patient);
            foreach (var j in jobs.Where(j => j.Key == key).ToList())
            {
                if (j.Objective.IsCompleted || j.Objective.Abandon || (runner != null && j.Helper != runner)) { continue; }
                j.Objective.Abandon = true;
                Log.Line($"[CWP 協作] 醫療補給：{j.Helper?.Name} 不用再送 {j.Target?.Name} 給 {j.Client?.Name}（{why}）", Color.LightBlue);
            }
        }
    }
}
