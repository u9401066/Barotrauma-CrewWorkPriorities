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
            // The offer may be a second old: the hold is asked again now (Going and Retry at the abort gap, Bringing as Waiting),
            // so no grant goes into a hostile that came back meanwhile (the next Step holds or sends the run back).
            // Consolidation review walk-1/fresh-1: nor while the last rescuer lies knocked down with its end not run yet (the
            // run's next second takes it and records where it went down).
            if (run.Machine && (Pending(run) || Held(run, state, out _, out _, out _, out _))) { return null; }
            // Final review fresh-1: let out by the cover (Held found it out), so out under it.
            if (run.Machine && CoverOut(patient, out _)) { outUnderCover.Add(bot); }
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
                        Covered = () => CoveredBy(l.Bot, patient),
                    };
                    var job = new Job { Rescuer = l.Bot, Patient = patient, Objective = objective, LastCurrent = Timing.TotalTime, Board = true };
                    jobs[patient] = job;
                    rescuers[l.Bot] = job;
                    granted[l] = objective;
                    run.Lease = l;
                    run.GrantAt = Timing.TotalTime;
                    nobodySaid.Remove(patient);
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

        /// <summary>
        /// A grant ended: the rescuer's job is forgotten and the objective's end becomes the run's event. 2.22.6 recheck 6
        /// (rounds-1): vanilla clearing the rescuer's objectives (<paramref name="why"/> = Actuator.RemovedWhy) with no order left
        /// is not the rescuer's failure: the actuator's failure memory is forgotten (as Rounds.Ended, r5b-1), so the board may
        /// grant the same bot again at once (2.22.5's Prune: pulled away).
        /// </summary>
        private static void Ended(Run run, BoardLease lease, string why = null)
        {
            if (lease == null || !granted.TryGetValue(lease, out var objective)) { return; }
            granted.Remove(lease);
            var patient = run.Patient;
            var rescuer = objective?.Rescuer;
            if (jobs.TryGetValue(patient, out var job) && job.Objective == objective) { jobs.Remove(patient); }
            // Consolidation review walk-2: the rescuer's own entry by its objective, whoever holds the patient's job now (a
            // second grant made meanwhile replaced it), else the bot stays "在艙外救人" for the round.
            var holder = rescuer ?? lease.Bot;
            if (holder != null && rescuers.TryGetValue(holder, out var mine) && mine.Objective == objective) { rescuers.Remove(holder); }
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
            if (!objective.Failed)
            {
                LetGo(run, rescuer, lease, false, now);
                if (why == Actuator.RemovedWhy && lease.Bot?.AIController is HumanAIController ai && !ai.ObjectiveManager.HasOrders())
                {
                    FailMemory.Note(lease.Bot, run.Key, EndCause.Revoked, now, null, 0f);
                }
                return;
            }
            // 2.22.6 review (rescue-2): the actuator noted this end as Failed (60 s on this bot). An enemy, the patient's own end
            // or the 2.22.5 rules (a 30 s pause for everyone, then the same rescuer may go) are not this rescuer's failure: the
            // hold is forgotten; only a rescuer that can't (FailKind.Rescuer) or a lost run keeps it.
            if (!run.Machine || objective.Kind == AIObjectiveOutsideRescue.FailKind.Threat || objective.Kind == AIObjectiveOutsideRescue.FailKind.Patient)
            {
                FailMemory.Note(lease.Bot, run.Key, EndCause.Revoked, now, null, 0f);
            }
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
                    // 2.22.6 recheck r2a-2, recheck 4 (r4a-1): Waiting clears only past the abort gap of the patient and of the
                    // place the rescuer was let go (no grant, abort, grant loop).
                    // Recheck 5 (r5a-2): kept relative to the sub the rescuer was in (else the main sub), so it moves with it.
                    if (objective.ThreatAt is Vector2 at) { RecordSpot(run, at, objective.ThreatSub); }
                    var state = StateOf(run);
                    if (state == RescueRunState.Going || state == RescueRunState.Retry) { Fire(run, RescueRunEvent.Threat, now, objective.FailReason); }
                    break;
                case AIObjectiveOutsideRescue.FailKind.Lost:
                case AIObjectiveOutsideRescue.FailKind.Way:
                    GiveUp(run, RescueRunEvent.Lost, objective.FailReason, SayWhy(objective.FailWord ?? (objective.Kind == AIObjectiveOutsideRescue.FailKind.Way ? "noway" : null)), now, rescuer);
                    break;
                case AIObjectiveOutsideRescue.FailKind.Rescuer:
                    LetGo(run, rescuer, lease, true, now);
                    break;
            }
        }

        /// <summary>
        /// 2.22.6 recheck 8 (rescue8-2), generalised by the consolidation: a rescuer stopped by anything but its own Threat
        /// check (knocked down: vanilla's reset on the hit removes the objective, or it fails as Rescuer; or able but taken off:
        /// vanilla removed the objective, the risk watch or an order) with a hostile within <see cref="HoldFloor"/> of it and
        /// the cover not out: its place becomes the let-go spot and a going run goes back to Waiting (Threat), so the next
        /// rescuer is not sent the same way while the monster stays. Bringing keeps its state (it ignores Threat) and holds on
        /// the spot. <paramref name="own"/>: the rescuer's own failure, a hostile's doing only when it is down (no suit is not).
        /// Consolidation review fresh-4: only a rescuer that was on the rescue when it was stopped: not parked away by an order
        /// or other work (a reflex or absence park is part of the moment), and when able only when vanilla removed the objective
        /// or the risk watch revoked it (a hand-over, preemption, order or stall is no hostile's doing, and its place by the
        /// time the lease ends is unrelated). Fresh-3: a rescuer knocked down with the cover out records the spot too (the cover
        /// did not keep the hostile off; <see cref="Run.CoverBeaten"/>). Final review fresh-3: a knocked-down rescuer holds
        /// the run with a hostile within a patient's berth of it or of the patient (a ranged attacker, or one that fell back
        /// after its bite), and its spot holds at that berth. Walk-5: a run already back in Waiting (Step's Threat ran before
        /// this end) records the spot too, without the Fire.
        /// </summary>
        private static bool LetGo(Run run, Character rescuer, BoardLease lease, bool own, double now)
        {
            if (!run.Machine || run.Ended || rescuer == null || rescuer.Removed) { return false; }
            bool down = !WorldState.IsAble(rescuer);
            if (own && !down) { return false; }
            if (lease != null && lease.State == LeaseState.Parked && lease.Cause is not (Leases.ParkCause.Reflex or Leases.ParkCause.Absent)) { return false; }
            // 2.22.7 review (rescue-2): an able rescuer vanilla's combat reaction took off the job (RespondToAttack's combat
            // objective outranks the rescue: the lease ends Outranked or Stalled) was stopped by a hostile too.
            bool fought = !own && !down && lease != null && lease.EndCause is EndCause.Outranked or EndCause.Stalled && FoughtOff(rescuer, now);
            if (!own && !down && !fought && lease != null && lease.EndCause is not (EndCause.Failed or EndCause.Revoked)) { return false; }
            var state = StateOf(run);
            if (state != RescueRunState.Going && state != RescueRunState.Retry && state != RescueRunState.Bringing && state != RescueRunState.Waiting) { return false; }
            bool cover = CoverOut(run.Patient, out _);
            if (cover && !down) { return false; }
            // A fought-off rescuer's attacker may be past the band by now (it bit and circled away): a patient's berth, as down.
            bool wide = down || fought;
            float reach = wide ? WaitFloor(BleedingOut(run.Patient)) : HoldFloor;
            if (!NearestHostile(rescuer.WorldPosition, reach, out var enemy, out float gap) && !(wide && NearestHostile(run.Patient.WorldPosition, reach, out enemy, out gap))) { return false; }
            RecordSpot(run, rescuer.WorldPosition, rescuer.Submarine, cover, reach);
            // Fresh-1: knocked down under the cover, its own run (it is down out there) holds on its place too.
            if (down && cover) { outUnderCover.Add(rescuer); }
            string what = down ? "倒下了" : fought ? "被攻擊、去應戰了" : "被叫走了";
            Log.Key(LogArea.Medical, $"[CWP 出艙救援] {rescuer.Name} 救 {run.Patient.Name} 時{what}（{enemy.DisplayName} {gap / 100f:0} 公尺），等掩護再派人", Color.Orange);
            if (state == RescueRunState.Going || state == RescueRunState.Retry) { Fire(run, RescueRunEvent.Threat, now, $"{rescuer.Name} {what}（{enemy.DisplayName} {gap / 100f:0} 公尺）"); }
            return true;
        }

        /// <summary>
        /// 2.22.7 review (rescue-2): vanilla's combat reaction has the rescuer now (its current objective is AIObjectiveCombat,
        /// added by HumanAIController.RespondToAttack, HumanAIController.cs :1472, Ref R99), or a hostile hurt it within the last 15 s.
        /// </summary>
        private static bool FoughtOff(Character rescuer, double now)
        {
            if ((rescuer.AIController as HumanAIController)?.ObjectiveManager?.CurrentObjective is AIObjectiveCombat) { return true; }
            return rescuer.LastAttacker is Character attacker && HomeScope.HostileHere(attacker) && now - rescuer.LastDamageTime < 15.0;
        }

        /// <summary>The run's status for the casualty lines (Status): waiting for cover, who is out, or why nobody is.</summary>
        private static string RunStatus(Run run)
        {
            if (Covering(run)) { return run.Enemy != null ? $"等掩護：{(run.SpotOnly ? "上次放手的地方" : "附近")}還有 {run.Enemy}" : "等掩護"; }
            if (run.Lease != null && run.Lease.Live && run.Objective != null) { return $"{run.Objective.Rescuer.Name} 出艙救援中"; }
            return string.IsNullOrEmpty(run.LastBlock) ? "出艙救援：等人接手" : $"出艙救援：沒有人能去（{run.LastBlock}）";
        }

        /// <summary>
        /// The run waits for cover: Waiting, or (2.22.6 recheck 8, rescue8-3) Bringing held with nobody out because a hostile is
        /// near the patient or the let-go spot (<see cref="Run.Enemy"/> set by that second's Step).
        /// </summary>
        private static bool Covering(Run run)
        {
            if (!run.Machine) { return false; }
            var state = StateOf(run);
            return state == RescueRunState.Waiting || (state == RescueRunState.Bringing && run.Enemy != null && !(run.Lease != null && run.Lease.Live));
        }

        /// <summary>What the outside run has to say to the patient's plan (2.22.6 review spec-6: the plan builds the words).</summary>
        internal enum OutsideWhy : byte
        {
            /// <summary>Nothing (no run, or a grant is out).</summary>
            None,
            /// <summary>Waiting for cover (the enemy and its distance; no enemy: a turret's lane).</summary>
            Cover,
            /// <summary>Nobody can take the run (the last block).</summary>
            Nobody,
            /// <summary>The pause after a give-up (its reason).</summary>
            Paused,
        }

        /// <summary>
        /// The plan's outside reason for this patient (§3.6; read by the CarePlan, K1): waiting for cover (<paramref name="enemy"/>
        /// and <paramref name="gap"/> in world units), nobody can go (<paramref name="detail"/>: the last block), or the last
        /// give-up while its pause runs (<paramref name="detail"/>: its reason). Builds no text (care-6). 2.22.6 recheck 5 (r5a-3):
        /// a wait held only at the place a Threat let the rescuer go has <paramref name="detail"/> = <see cref="SpotWords"/>, the
        /// distance being from there, not from the patient.
        /// </summary>
        internal static OutsideWhy PlanState(Character patient, out string enemy, out float gap, out string detail)
        {
            enemy = null;
            gap = 0f;
            detail = null;
            if (patient == null) { return OutsideWhy.None; }
            if (runs.TryGetValue(patient, out var run) && !run.Ended)
            {
                if (Covering(run))
                {
                    enemy = run.Enemy;
                    gap = run.Gap;
                    if (run.SpotOnly && enemy != null) { detail = SpotWords; }
                    return OutsideWhy.Cover;
                }
                if ((run.Lease != null && run.Lease.Live) || string.IsNullOrEmpty(run.LastBlock)) { return OutsideWhy.None; }
                detail = run.LastBlock;
                return OutsideWhy.Nobody;
            }
            if (cooldowns.TryGetValue(patient, out var c) && Timing.TotalTime < c.Until && !string.IsNullOrEmpty(c.Reason))
            {
                detail = c.Reason;
                return OutsideWhy.Paused;
            }
            return OutsideWhy.None;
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
