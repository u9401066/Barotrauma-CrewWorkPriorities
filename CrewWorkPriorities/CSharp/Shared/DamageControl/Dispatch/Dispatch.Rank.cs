using Barotrauma;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Damage control in the priority rules (<see cref="PriorityRules"/>): the job a bot was given goes ahead of its own
    /// list. 2.22.4 (D1): 2.17.1's base-first order (dispatch off) is deleted. 2.22.9 (D-9.1, D2 met): P1, these rules
    /// deciding without the board, is deleted too: each rule here holds only while the board decides the duties
    /// (<see cref="BoardDecides"/>; the shared "P3" points, counted as 共用規則), else vanilla's order stands.
    /// </summary>
    internal static partial class Dispatch
    {
        private static readonly Identifier[] CrisisDeferred = { "loaditems".ToIdentifier(), "cleanupitems".ToIdentifier(), "refuelitems".ToIdentifier() };

        /// <summary>
        /// A profile task's priority during damage control (everything but the reactor's controls); the board not deciding the
        /// duties (2.22.9, D1): vanilla's own value.
        /// </summary>
        internal static float Rank(AIObjective objective, Character c, float priority)
        {
            if (!BoardDecides) { return priority; }
            if (CrisisDeferred.Contains(objective.Identifier)) { return Math.Min(priority, Config.MinPriority); }
            float ranked = Raise(objective, c, priority);
            // 2.22.4 (§10.2): a raise above the bot's own list; 2.22.9: a shared rule's second (共用規則).
            if (ranked > priority) { NoteShared(); }
            return ranked;
        }

        /// <summary>The raise (or ceiling) <see cref="Rank"/> gives one objective: the bot's job first, sealing before repairs.</summary>
        private static float Raise(AIObjective objective, Character c, float priority)
        {
            var duty = DutyOf(c, out var item);
            // 2.22.2 (SPEC M5): the actuator runs the duty's own objective; the loops aren't raised for it meanwhile.
            if (duty != Duty.None && Actuator.ObjectiveOf(c, WorkKind.DamageDuty) != null) { duty = Duty.None; }
            switch (objective)
            {
                case AIObjectivePumpWater:
                    return duty == Duty.Pumps ? Math.Max(priority, DutyPriority) : priority;
                case AIObjectiveRepairItems repairs:
                    if (duty is Duty.Device or Duty.Air or Duty.Power && item != null && repairs.Targets.Contains(item)) { return Math.Max(priority, DutyPriority); }
                    // Hull before power even when every clock is long (all rooms full, the sub not sinking): the repairs
                    // stay below the leaks while a known breach still lets water into a dry room.
                    return RepairCeiling(priority, DamageControl.DryBreaches);
                case AIObjectiveFixLeaks:
                    if (duty == Duty.Seal) { return Math.Max(priority, DutyPriority); }
                    return DamageControl.Breaches > 0 ? Math.Max(priority, Config.TopPriority - Config.Step) : priority;
            }
            return priority;
        }

        /// <summary>
        /// The bot's objective its job runs through (<see cref="Rank"/> raises it): its leaks (seal), pumping out (pumps), its
        /// repairs with the device among their targets (device, oxygen), the reactor's controls, its repairs or a rod swap
        /// (power); null without a job or such an objective. Dispatched bots have no orders (<see cref="CanTake(Character)"/>).
        /// </summary>
        internal static AIObjective DutyObjective(AIObjectiveManager manager, Character c)
        {
            var duty = DutyOf(c, out var item);
            if (duty == Duty.None || manager == null) { return null; }
            // 2.22.2 (SPEC M5): an actuated duty runs through its own objective.
            if (Actuator.ObjectiveOf(c, WorkKind.DamageDuty) is AIObjective run) { return run; }
            foreach (var o in manager.Objectives)
            {
                if (o.Abandon || o.IsCompleted) { continue; }
                bool carries = duty switch
                {
                    Duty.Seal => o is AIObjectiveFixLeaks,
                    Duty.Pumps => o is AIObjectivePumpWater,
                    Duty.Power => (o is AIObjectiveOperateItem op && op.Component?.Item == item) || (o is AIObjectiveRepairItems r && r.Targets.Contains(item)) || o is AIObjectiveSwapRod,
                    _ => o is AIObjectiveRepairItems repairs && item != null && repairs.Targets.Contains(item)
                };
                if (carries) { return o; }
            }
            return null;
        }

        /// <summary>The bot acts on its job: the objective it runs through is raised to the duty's priority (every duty boost is at least that).</summary>
        internal static bool Acting(Character c) =>
            c?.AIController is HumanAIController ai && DutyObjective(ai.ObjectiveManager, c) is AIObjective o && Ranked(o);

        /// <summary>The bot does its job right now: what the job runs through (a board duty's own weld or repair, else its loop) is its current work.</summary>
        internal static bool OnDuty(Character c) =>
            c?.AIController is HumanAIController ai && Executor.InCurrent(c, DutyObjective(ai.ObjectiveManager, c));

        /// <summary>The objective is ranked at the duty's priority.</summary>
        private static bool Ranked(AIObjective o) => o.Priority >= DutyPriority - 0.01f;

        /// <summary>When each board duty's run was last acted on (current or ranked at the duty's priority).</summary>
        private static Dictionary<BoardLease, double> actingAt => Mine.actingAt;

        /// <summary>
        /// A board duty's run counts as present while the bot acts on it, or within max(5, Settings.Hold) seconds of the last
        /// time it did (the base's Release guard on the board: an objective vanilla holds at 0 never ends by itself).
        /// </summary>
        private static bool ActingOnRun(BoardLease lease, AIObjective objective, double now)
        {
            if (actingAt.Count > 0)
            {
                foreach (var gone in actingAt.Keys.Where(l => !l.Live).ToList()) { actingAt.Remove(gone); }
            }
            if (objective != null && (Executor.InCurrent(lease.Bot, objective) || Ranked(objective)))
            {
                actingAt[lease] = now;
                return true;
            }
            if (!actingAt.TryGetValue(lease, out double at)) { actingAt[lease] = at = now; }
            return now - at < Math.Max(5f, Settings.Hold);
        }

        /// <summary>
        /// After damage control (<see cref="DamageControl.SealTail"/>): while a known breach still lets water into a dry room,
        /// sealing stays ahead of routine repairs (56 against at most 55).
        /// </summary>
        internal static float TailRank(AIObjective o, float p) => TailRank(o is AIObjectiveFixLeaks, o is AIObjectiveRepairItems, p, DamageControl.DryBreaches);

        /// <summary>The tail's ranks on plain numbers. Checked by cwp:selftest.</summary>
        internal static float TailRank(bool leaks, bool repairs, float p, int dry) =>
            dry <= 0 ? p : leaks ? Math.Max(p, Config.TopPriority - Config.Step) : repairs ? RepairCeiling(p, dry) : p;

        /// <summary>
        /// The hand of a reactor that isn't producing: the job if it has the power job, else the lowest (the board deciding the
        /// duties, damage control running); otherwise as before, right after its first task. A hand the dispatch can't give
        /// jobs to (only picked when nobody else could) also runs it as before, or nobody would.
        /// </summary>
        internal static float NoPowerPriority(Character c, Item reactor, float normal)
        {
            if (!BoardDecides) { return normal; }
            if (DutyOf(c, out var item) == Duty.Power && item == reactor) { return Math.Max(normal, DutyPriority); }
            return CanTake(c) ? Math.Min(normal, Config.MinPriority) : normal;
        }

        /// <summary>
        /// Fuel rods during damage control (the board deciding the duties): only the bot with the power job; 2.21.0 (D3, with
        /// the reactor warden's fixes): not deferred either for the warden or for a trip whose reactor would run out before the
        /// bot gets there.
        /// </summary>
        internal static bool DefersFuel(Character c) => BoardDecides && DutyOf(c) != Duty.Power && !ReactorFuel.FuelUrgent(c);

        /// <summary>The reactor isn't a repair target during damage control (the board deciding the duties) for anyone without the power job.</summary>
        internal static bool KeepsOffReactor(Character c, Item item) => BoardDecides && DamageControl.IsReactor(item) && DutyOf(c) != Duty.Power;

        /// <summary>
        /// A3: repairing a device nobody is skilled enough for: only the bot the board gave that device. 2.22.9 (D-9.1): the
        /// board not deciding the duties, nobody is forced (vanilla's skill gate stands; P1's forced repair is deleted).
        /// </summary>
        internal static bool MayForce(Character c, Item item) => BoardDecides && DutyItem(c) == item;

        /// <summary>
        /// A skill take-over of the reactor hands the power job over; otherwise the reactor isn't taken over. Not while the
        /// reactor has its hand (overheating, or not producing while still working): the power job is that hand's only
        /// (<see cref="Job.Designated"/>), so it would go straight back and leave two on the reactor.
        /// </summary>
        internal static bool AllowsTakeOver(Character fixer, Item item) =>
            !BoardDecides || !DamageControl.IsReactor(item) || (DutyOf(fixer) == Duty.Power && DamageControl.ReactorHand(item) == null);

        /// <summary>The reactor's power job goes with the repair to the more skilled bot; the other one is free again.</summary>
        internal static void HandOver(Character fixer, Character helper, Item item)
        {
            if (!BoardDecides || !DamageControl.IsReactor(item) || !duties.TryGetValue(fixer, out var a) || a.Job.Duty != Duty.Power) { return; }
            duties.Remove(fixer);
            duties[helper] = new Assignment { Job = a.Job, Since = GameClock.Now };
        }
    }
}
