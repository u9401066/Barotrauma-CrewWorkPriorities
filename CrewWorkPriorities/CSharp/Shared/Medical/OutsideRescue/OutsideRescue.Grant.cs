// 2.22.6 K3 (SPEC-2.22.6 §3.6, §9). A board grant of the outside rescue: the existing AIObjectiveOutsideRescue made through the
// actuator (run mode with <CareFixes outsideretry> on), the outside.go Life line (replacing the 2.22.5 literal), and what the
// lease's end means for the run: brought in (Inside → Done), an enemy before the grip (Threat → Waiting), lost (Lost →
// GaveUp with its line), this rescuer can't (the run goes on with the next grant; the board's failure memory keeps this bot
// off it for the Failed seconds), the patient died. Pulled away or revoked: the run goes on (the board grants it again). With
// outsideretry off a failure waits FailCooldown (30 s) and the run starts again, as 2.22.5's Prune.
using Barotrauma;
using Microsoft.Xna.Framework;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>The outside rescue's board grants (2.22.6 §3.6): the act and the end of a lease.</summary>
    internal static partial class OutsideRescue
    {
        /// <summary>The objective each live grant runs.</summary>
        private static readonly Dictionary<BoardLease, AIObjectiveOutsideRescue> granted = new Dictionary<BoardLease, AIObjectiveOutsideRescue>();

        /// <summary>
        /// The grant: the outside.go line, the turret gunner told (FiringLanes.Announce), one key line, and the objective made by
        /// the actuator (registered as the rescuer's job, so IsRescuer and KeepsOut see it). Null: nothing to do now.
        /// </summary>
        private static Actuation Act(Run run, BoardLease lease)
        {
            var bot = lease?.Bot;
            var patient = run.Patient;
            if (run.Ended || bot?.AIController is not HumanAIController || !OnBoard) { return null; }
            var state = run.Machine ? StateOf(run) : RescueRunState.Going;
            if (state == RescueRunState.Waiting || state == RescueRunState.Done || state == RescueRunState.GaveUp) { return null; }
            AIObjectiveOutsideRescue objective = null;
            string text = Lines.Get("outside.go", "我出去把[patient]帶回來！", ("patient", patient.DisplayName));
            Speech.Say(bot, Talk.Report, Topic.Rescue, text, $"cwpoutsiderescue{patient.ID}", $"outside:{patient.ID}", run.Stake, 60f);
            FiringLanes.Announce(bot, patient);
            float meters = Vector2.Distance(bot.WorldPosition, patient.WorldPosition) / 100f;
            Log.Key(LogArea.Medical, $"[CWP 出艙救援] {bot.Name} → 出艙救 {patient.Name}（{meters:0} 公尺{(run.Exit != null ? $"，從 {Storage.HullName(run.Exit)}" : "")}；工作板）", Color.LightGreen);
            return new Actuation
            {
                Make = (l, manager) =>
                {
                    objective = new AIObjectiveOutsideRescue(l.Bot, manager, patient)
                    {
                        RunMode = run.Machine,
                        Exit = run.Exit,
                        Avoid = run.Failed,
                        Blocked = Rerouted,
                    };
                    var job = new Job { Rescuer = l.Bot, Patient = patient, Objective = objective, LastCurrent = Timing.TotalTime, Board = true };
                    jobs[patient] = job;
                    rescuers[l.Bot] = job;
                    granted[l] = objective;
                    run.Lease = l;
                    run.Objective = objective;
                    return objective;
                },
                Done = l => objective != null && objective.Succeeded,
                Abort = l => run.Ended ? "這次救援已結束" : run.Machine && StateOf(run) == RescueRunState.Waiting ? "等掩護" : null,
                OnStop = (l, o) =>
                {
                    if (l?.Bot != null && l.Bot.SelectedCharacter == patient && objective?.Succeeded != true) { l.Bot.DeselectCharacter(); }
                },
            };
        }

        /// <summary>A grant ended: the rescuer's job is forgotten and the objective's end becomes the run's event.</summary>
        private static void Ended(Run run, BoardLease lease)
        {
            if (lease == null || !granted.TryGetValue(lease, out var objective)) { return; }
            granted.Remove(lease);
            var patient = run.Patient;
            if (jobs.TryGetValue(patient, out var job) && job.Objective == objective)
            {
                jobs.Remove(patient);
                rescuers.Remove(job.Rescuer);
            }
            if (run.Lease == lease)
            {
                run.Lease = null;
                run.Objective = null;
            }
            if (run.Ended || objective == null) { return; }
            double now = Timing.TotalTime;
            if (objective.Succeeded)
            {
                if (!patient.IsIncapacitated) { End(run, RunEnd.Over, "傷患已經恢復行動"); return; }
                string room = patient.CurrentHull != null ? Storage.HullName(patient.CurrentHull) : "船內";
                if (run.Machine)
                {
                    var state = StateOf(run);
                    if (state == RescueRunState.Going || state == RescueRunState.Retry) { Fire(run, RescueRunEvent.Grip, now, $"{objective.Rescuer.Name} 抓到人了"); }
                    Fire(run, RescueRunEvent.Inside, now, $"帶回 {room}");
                }
                End(run, RunEnd.Done, $"帶回 {room}");
                return;
            }
            if (!objective.Failed) { return; }
            if (!run.Machine)
            {
                // 2.22.5 (Prune): a real failure waits FailCooldown, then the same way again.
                cooldowns[patient] = (objective.FailReason, now + FailCooldown);
                End(run, RunEnd.Cancelled, objective.FailReason);
                return;
            }
            switch (objective.Kind)
            {
                case AIObjectiveOutsideRescue.FailKind.Patient:
                    End(run, RunEnd.Over, objective.FailReason);
                    break;
                case AIObjectiveOutsideRescue.FailKind.Threat:
                    var state = StateOf(run);
                    if (state == RescueRunState.Going || state == RescueRunState.Retry) { Fire(run, RescueRunEvent.Threat, now, objective.FailReason); }
                    break;
                case AIObjectiveOutsideRescue.FailKind.Lost:
                case AIObjectiveOutsideRescue.FailKind.Way:
                    GiveUp(run, RescueRunEvent.Lost, objective.FailReason, now);
                    break;
            }
        }

        /// <summary>The run's status for the casualty lines (Status): waiting for cover, who is out, or why nobody is.</summary>
        private static string RunStatus(Run run)
        {
            if (run.Machine && StateOf(run) == RescueRunState.Waiting) { return run.Enemy != null ? $"等掩護：附近還有 {run.Enemy}" : "等掩護"; }
            if (run.Lease != null && run.Lease.Live && run.Objective != null) { return $"{run.Objective.Rescuer.Name} 出艙救援中"; }
            return string.IsNullOrEmpty(run.LastBlock) ? "出艙救援：等人接手" : $"出艙救援：沒有人能去（{run.LastBlock}）";
        }

        /// <summary>
        /// The plan's outside reason for this patient (§3.6: "出艙：…"; null: none): waiting for cover (the enemy and its
        /// distance), nobody can go (the last block), or the last give-up while its pause runs. Read by the CarePlan (K1).
        /// </summary>
        internal static string PlanWhy(Character patient)
        {
            if (patient == null) { return null; }
            if (runs.TryGetValue(patient, out var run) && !run.Ended)
            {
                if (run.Machine && StateOf(run) == RescueRunState.Waiting) { return run.Enemy != null ? $"出艙：等掩護（{run.Enemy} {run.Gap / 100f:0} 公尺）" : "出艙：等掩護"; }
                if (run.Lease != null && run.Lease.Live) { return null; }
                return string.IsNullOrEmpty(run.LastBlock) ? null : $"出艙：沒有人能去（{run.LastBlock}）";
            }
            return cooldowns.TryGetValue(patient, out var c) && Timing.TotalTime < c.Until && !string.IsNullOrEmpty(c.Reason) ? $"出艙：{c.Reason}" : null;
        }

        /// <summary>Round start: the runs, the grants and the round's counts.</summary>
        private static void ResetBoard()
        {
            ResetRuns();
            granted.Clear();
            exits.Clear();
        }
    }
}
