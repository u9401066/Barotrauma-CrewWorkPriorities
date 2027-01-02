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
        /// <paramref name="item"/>. <paramref name="only"/>: just this bot (the board's pick). Read-only. 2.22.10.2 integration:
        /// each trip carries <see cref="RunWait"/> as the board's HelpCost does, so the direct path too sends a busy medic only
        /// when nobody else gets there sooner (SPEC-2.22.10.2 K3.1).
        /// </summary>
        internal static Character RunnerFor(Character rescuer, Character patient, IReadOnlyCollection<Identifier> ids, Item item, out float trip, Character only = null)
        {
            trip = float.PositiveInfinity;
            if (!Settings.Enabled || rescuer == null || patient == null || ids == null) { return null; }
            Character best = null;
            if (Lending.LifeSaverLender(rescuer, Resuscitation.DeliveryMatch(ids), out var carried) is Character lender && lender != patient && (only == null || only == lender))
            {
                best = lender;
                trip = HullChart.Seconds(lender, rescuer.CurrentHull) + 2f + RunWait(lender, patient, out _);
            }
            if (item == null) { return best; }
            var helper = PickHelper(item.WorldPosition, LifeSaverPriority, c => c != patient && (only == null || c == only) && item.IsInteractable(c), c => RunSeconds(c, item, rescuer) + RunWait(c, patient, out _), except: rescuer,
                cls: WorkClass.Life, looking: true);
            if (helper != null && RunSeconds(helper, item, rescuer) + RunWait(helper, patient, out _) is float run && run < trip)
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

        /// <summary>
        /// Starts the run (null: it couldn't): <paramref name="runner"/> (the board's pick; 2.22.9 review, spec-14: required, no direct pick) brings one
        /// of <paramref name="ids"/> to <paramref name="rescuer"/> for <paramref name="patient"/>, from its own pocket, a
        /// crewmate's (that crewmate runs), or the nearest spare. 2.22.10.1 review (correct-r1-3): <paramref name="preferred"/>, the
        /// item the rescue gate chose (one over the dock, which the spare search below would not find or would replace by a
        /// locked one), goes first while nobody holds it and the runner can take it; <paramref name="across"/>: it is brought
        /// over the dock for a patient who needs no CPR (the console line says so). Returns the hand-over objective; a run
        /// already going for this patient is returned as it is. Called where objectives may be added (a module tick, the board's Apply).
        /// 2.22.10.2 K1: the preferred copy goes first only while the supply rule passes it for this run, and the fall-back is
        /// SupplySource's pick for the runner (the patient's side nearest first, over the dock with bringacross) instead of the
        /// spare search that let a locked copy through: the item judged is the item fetched. The copy is claimed by the
        /// patient's Help errand until the run ends, and the line names it by its id.
        /// </summary>
        internal static AIObjectiveHandOver RequestLifeSaver(Character runner, Character rescuer, Character patient, IReadOnlyCollection<Identifier> ids,
            Item preferred = null, bool across = false, bool airway = false)
        {
            if (!Settings.Enabled || !Config.IsAuthority || runner == null || rescuer == null || patient == null || ids == null || ids.Count == 0) { return null; }
            double now = GameClock.Now;
            string key = LifeSaverKey(patient);
            // A stopped run waiting for Settle doesn't count (a relieved runner's run, cancelled before the new runner's).
            if (jobs.FirstOrDefault(j => j.Key == key && !j.Objective.Abandon && !j.Objective.IsCompleted) is Job running)
            {
                if (running.Helper == runner && running.Client == rescuer) { return running.Objective as AIObjectiveHandOver; }
                CancelLifeSaver(patient, "救護人員換手", running.Helper);
            }
            // The board's pick is the Help lease's grant, which the clearing paces: a lease handed on within the first run's 5 s
            // stops that run and starts this one (2.22.9 review, spec-14: the direct path and its cooldown are gone).
            var match = Resuscitation.DeliveryMatch(ids);
            var ask = SupplyAsk.Runner(runner, rescuer, patient, Resuscitation.HelpKey(patient));
            Item item = null;
            Character helper = null;
            // The runner has the lease now. Recheck its own offer without asking the roster to free it again.
            if (runner != patient && runner != rescuer && Awareness.KnowsGearNeed(runner, rescuer) &&
                runner.Inventory?.FindItem(i => !AIObjectiveHandOver.Committed(runner, i) && Lending.MayLend(runner, rescuer, i, match, life: true), recursive: true) is Item own)
            {
                helper = runner;
                item = own;
            }
            else if (preferred != null && !preferred.Removed && preferred.GetRootInventoryOwner() is not Character && match(preferred) &&
                SupplySource.Judge(preferred, ask) == SupplyMiss.None && Usable(runner, rescuer, patient) && preferred.IsInteractable(runner))
            {
                helper = runner;
                item = preferred;
            }
            if (helper == null)
            {
                item = SupplySource.PickNearest(ToList(ids), ask, out _, out bool far, NeurotraumaCare.BagReady);
                if (item == null) { return null; }
                across |= far;
                helper = Usable(runner, rescuer, patient) && item.IsInteractable(runner) ? runner : null;
            }
            if (helper?.AIController is not HumanAIController ai) { return null; }
            var claim = Resuscitation.HelpKey(patient);
            bool loose = item.GetRootInventoryOwner() is not Character;
            if (loose && !SupplySource.Claim(item, claim)) { return null; }
            AIObjectiveHandOver objective = null;
            objective = new AIObjectiveHandOver(helper, ai.ObjectiveManager, item, rescuer, LifeSaverPriority,
                loose ? null : () => Lending.MayLend(helper, objective.Recipient, item, match, life: true),
                stillWanted: () => Resuscitation.HelpRecipient(patient, objective.Recipient));
            Start(Kind.MedicSupply, key, helper, rescuer, item, objective, $"{SupplySource.Name(item)}（救 {patient.Name}）", LifeSaverCooldown, now);
            if (!ai.ObjectiveManager.Objectives.Contains(objective))
            {
                SupplySource.Unclaim(item, claim);
                return null;
            }
            if (loose) { SupplySource.Watch(objective, helper, item, claim); }
            ai.SortTimer = 0f;
            Log.Line(across
                ? $"[CWP 協作] 醫療補給：{helper.Name} 替 {patient.Name} 從碼頭另一側拿 {SupplySource.Name(item)} → 送到 {Room(rescuer)} 給 {rescuer.Name}"
                : $"[CWP 協作] 醫療補給：{rescuer.Name} 在 {Room(rescuer)} 替 {patient.Name} {(airway ? "準備通氣" : "CPR")} → {helper.Name} 把 {SupplySource.Name(item)} 送過去", Color.LightBlue);
            return objective;
        }

        /// <summary>Bind a spoken change to this exact job. Only a confirmed delivery can change the hand and the receipt.</summary>
        internal static bool PassLifeSaver(Character patient, Character next, AIObjectiveHandOver run, Func<bool> wanted, Action changed, double until)
        {
            if (!Settings.Enabled || run == null || run.AwaitingRecipient != null || patient == null || next == null ||
                next == run.Recipient || next == patient || next == run.character || wanted == null || changed == null) { return false; }
            var job = jobs.FirstOrDefault(j => j.Objective == run && j.Key == LifeSaverKey(patient));
            if (job == null) { return false; }
            var old = run.Recipient;
            var runner = job.Helper;
            var item = run.Item;
            bool Current() => Settings.Enabled && !job.Lapsed && job.Client == old && job.Target == item &&
                run.Recipient == old && !run.Done && !run.Abandon && !run.IsCompleted && !item.Removed && !patient.Removed &&
                !patient.IsDead && Speech.HandoffBot(next) && Speech.HandoffBot(runner) && jobs.Contains(job) &&
                runner.AIController is HumanAIController ai && Executor.Alive(ai.ObjectiveManager, run) && wanted();
            if (!Current()) { return false; }
            string name = SupplySource.Name(item);
            string call = Lines.Get("care.runner.handoff", "[runner]，我接手救[p]了，[item]改送給我！",
                ("runner", runner.DisplayName), ("p", patient.DisplayName), ("item", name));
            string relay = Lines.Get("care.runner.handoffrelay", "[runner]，[medic]接手救[p]了，[item]改送給[medic]！",
                ("runner", runner.DisplayName), ("medic", next.DisplayName), ("p", patient.DisplayName), ("item", name));
            string id = $"cwpcarehandoff{patient.ID}";
            if (!Speech.TryHandoff(next, runner, Topic.Medic, call, id, Current, Heard, relay)) { return false; }
            run.AwaitingRecipient = () => GameClock.Now < until && Speech.HasPendingHandoff(runner, Topic.Medic, id);
            return true;

            void Heard()
            {
                if (!Current() || !run.Redirect(old, next)) { return; }
                job.Client = next;
                changed();
                Journal.Note(Journal.Handover, $"{patient.Name} 換主救，{runner.Name} 將 {name} 改送給 {next.Name}");
                Speech.Say(runner, Talk.Help, Topic.Medic, Lines.Get("care.runner.handoffack", "收到，[item]改送給[medic]！",
                    ("item", name), ("medic", next.DisplayName)), $"cwpcarehandoffack{patient.ID}", 5f, delay: 0.5f, type: null, fresh: true);
            }
        }

        /// <summary>
        /// The board's pick may run: not the rescuer, and <see cref="MayRun"/> (2.22.10.2 C0: the runner test moved there, the
        /// one rule K3 fills with the wait a busy medic's run costs its patient).
        /// </summary>
        private static bool Usable(Character runner, Character rescuer, Character patient) => runner != rescuer && MayRun(runner, patient, out _);

        /// <summary>The identifiers as a list (SupplySource's picks take them in order; a list given is used as it is).</summary>
        private static IReadOnlyList<Identifier> ToList(IReadOnlyCollection<Identifier> ids) => ids as IReadOnlyList<Identifier> ?? new List<Identifier>(ids);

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
                SupplySource.Unclaim(j.Target, Resuscitation.HelpKey(patient));
                Log.Line($"[CWP 協作] 醫療補給：{j.Helper?.Name} 不用再送 {SupplySource.Name(j.Target)} 給 {j.Client?.Name}（{why}）", Color.LightBlue);
            }
        }
    }
}
