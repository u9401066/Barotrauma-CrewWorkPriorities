// 2.22.6 K3 (SPEC-2.22.6 §3.6 "GaveUp always speaks", §10.2, §10.3 出艙救援 (a)(b)), split from OutsideRescue.Run.cs by the 2.22.6
// review: how a run ends (GaveUp with its line and reason, Done, Over, Cancelled), the round's most common give-up reason and the
// self-check (b). A give-up for want of cover is said once per hostile episode (review rescue-8, experience-3): the patient is
// remembered in `quiet`, and the next run for them waits and gives up without a radio line or a count until the hostile leaves
// or the water party's cover comes (OutsideRescue.Run.Cleared; APPROX A62: an episode is the wait not clearing); the Detail line
// still names the reason.
using Barotrauma;
using Microsoft.Xna.Framework;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>The end of an outside rescue run (2.22.6 §3.6): its line, its counts, the self-check (b).</summary>
    internal static partial class OutsideRescue
    {
        /// <summary>Patients whose last run gave up waiting for cover while the hostile stays (their next run is quiet).</summary>
        private static readonly HashSet<Character> quiet = new HashSet<Character>();

        /// <summary>
        /// GaveUp (from Waiting or Retry by NoWay, from Going, Retry or Bringing by Lost): the outside.giveup Life line (the rescuer,
        /// else anyone who can speak), one problem line with the reason, the cooldown before a new run; the run ends.
        /// <paramref name="rescuer"/>: the rescuer of the grant that just ended (its objective is already forgotten, rescue-5).
        /// A quiet run (the same wait as the last give-up) ends with a Detail line only.
        /// </summary>
        private static void GiveUp(Run run, RescueRunEvent ev, string why, double now, Character rescuer = null)
        {
            if (run.Ended) { return; }
            var before = StateOf(run);
            var state = Fire(run, ev, now, why);
            if (state != RescueRunState.GaveUp)
            {
                RunMachine(now).Set(run.Patient.ID, RescueRunState.GaveUp, now, run.Patient.Name, why);
                Log.Problem(LogArea.Medical, $"[CWP 出艙救援] {run.Patient.Name} 的救援在「{state}」收到 {ev}，表上沒有往放棄的路，仍照放棄處理");
            }
            var patient = run.Patient;
            rescuer ??= run.Objective?.Rescuer;
            if (string.IsNullOrEmpty(why)) { Silent++; }
            cooldowns[patient] = (why, now + FailCooldown);
            if (before == RescueRunState.Waiting && ev == RescueRunEvent.NoWay) { quiet.Add(patient); }
            if (run.Quiet)
            {
                Log.Detail(LogArea.Medical, $"[CWP 出艙救援] {patient.Name}：還是{why}（同一段等待，不再廣播）", Color.Gray);
                End(run, RunEnd.GaveUp, why);
                return;
            }
            string who = rescuer != null ? rescuer.Name : "沒人";
            Log.Problem(LogArea.Medical, $"[CWP 出艙救援] {who} 放棄救 {patient.Name}：{why}", Color.Orange);
            string text = Lines.Get("outside.giveup", "我沒辦法把[patient]帶回來（[why]），需要別人幫忙！", ("patient", patient.DisplayName), ("why", why));
            var stake = run.Stake;
            if (!Speech.Say(rescuer, Talk.Help, Topic.Rescue, text, $"cwpoutsidegiveup{patient.ID}", $"outside:{patient.ID}", stake, 0f))
            {
                Speech.Say(Speech.Anyone(), Talk.Help, Topic.Rescue, text, $"cwpoutsidegiveup{patient.ID}", $"outside:{patient.ID}", stake, 0f);
            }
            if (!string.IsNullOrEmpty(why))
            {
                giveUpWhy.TryGetValue(why, out int n);
                giveUpWhy[why] = n + 1;
            }
            GaveUp++;
            End(run, RunEnd.GaveUp, why);
        }

        /// <summary>
        /// Ends a run: the machine forgets it, the job is withdrawn (its Wanted is false), a live grant is revoked by its
        /// actuation (Abort). Done and Over print their line here; GaveUp printed its own; Cancelled is board detail.
        /// </summary>
        private static void End(Run run, RunEnd how, string why)
        {
            if (run.Ended) { return; }
            run.Ended = true;
            runs.Remove(run.Patient);
            runList.Remove(run);
            if (run.Machine) { runMachine?.End(run.Patient.ID); }
            if (how != RunEnd.GaveUp) { quiet.Remove(run.Patient); }
            BoardJobs.Withdraw(run.Key, why);
            switch (how)
            {
                case RunEnd.Done:
                    Brought++;
                    break;
                case RunEnd.Over:
                    Log.Key(LogArea.Medical, $"[CWP 出艙救援] {run.Patient.Name}：{why}，這次救援結束", Color.LightBlue);
                    break;
                case RunEnd.Cancelled:
                    Log.Detail(LogArea.Medical, $"[CWP 出艙救援] {run.Patient.Name} 的救援取消（{why}）", Color.Gray);
                    break;
            }
            // GaveUp counted its own; a Done or Over end with no reason is a silent end (self-check 出艙救援 (a)).
            if (run.Machine && (how == RunEnd.Done || how == RunEnd.Over) && string.IsNullOrEmpty(why)) { Silent++; }
        }

        /// <summary>Every run ends (the board or the rescue switched off, the round over).</summary>
        private static void CancelRuns(string why)
        {
            stepping.Clear();
            stepping.AddRange(runList);
            foreach (var run in stepping) { End(run, RunEnd.Cancelled, why); }
            stepping.Clear();
        }

        /// <summary>The most common give-up reason this round ("" none).</summary>
        internal static string TopGiveUp
        {
            get
            {
                string top = "";
                int most = 0;
                foreach (var pair in giveUpWhy)
                {
                    if (pair.Value > most || (pair.Value == most && string.CompareOrdinal(pair.Key, top) < 0)) { top = pair.Key; most = pair.Value; }
                }
                return top;
            }
        }

        /// <summary>
        /// Self-check 出艙救援 (b): the patients whose run waits with a hostile in the gap for longer than <paramref name="grace"/>
        /// seconds with neither a live water offer or dead letter for them (Boarding.Water.Covers) nor the water party's guard
        /// out (CoverOut). 2.22.6 review (care-9): the plan's reason no longer counts (a waiting run always has one); with the
        /// water party off there is no cover to look for and nothing to check.
        /// </summary>
        internal static void Uncovered(double now, double grace, List<string> into)
        {
            if (!Fixes.IncidentWaterParty.On) { return; }
            foreach (var run in runList)
            {
                if (run.Ended || !run.Machine || double.IsNaN(run.Uncovered) || now - run.Uncovered <= grace || StateOf(run) != RescueRunState.Waiting) { continue; }
                var patient = run.Patient;
                if (Boarding.Water.Covers(patient) || CoverOut(patient, out _)) { continue; }
                into.Add($"{patient.Name}（{run.Enemy} {run.Gap / 100f:0} 公尺）");
            }
        }
    }
}
