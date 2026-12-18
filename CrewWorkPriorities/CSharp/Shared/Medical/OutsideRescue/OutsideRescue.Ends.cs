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
        /// <summary>
        /// Patients whose last run gave up waiting while the same wait stays (their next run is quiet), with what it waited for
        /// (<see cref="HostileCause"/> or <see cref="LaneCause"/>; recheck 3, r3a-2), the hostile it waited for and the place a
        /// Threat let the rescuer go (recheck 4, r4a-1, r4a-2).
        /// </summary>
        private static readonly Dictionary<Character, (string Cause, Character Enemy, Vector2? Spot, Submarine SpotSub)> quiet =
            new Dictionary<Character, (string Cause, Character Enemy, Vector2? Spot, Submarine SpotSub)>();
        /// <summary>The cause of a wait on a turret lane alone (no hostile in the gap).</summary>
        private const string LaneCause = "\u0001lane";
        /// <summary>The cause of a wait on a hostile (which one is <see cref="Run.CauseEnemy"/>; recheck 4, r4a-2).</summary>
        private const string HostileCause = "\u0001hostile";

        /// <summary>The wait's hostile is still there: active, hostile, within the hold of the patient or the spot hold of the Threat's place (r4a-2, recheck 6).</summary>
        private static bool Near(Run run, Character c, float hold)
        {
            if (c == null || c.Removed || c.IsDead || !c.Enabled || !HomeScope.HostileHere(c)) { return false; }
            if (Vector2.Distance(c.WorldPosition, run.Patient.WorldPosition) < hold) { return true; }
            return Spot(run, out var at) && Vector2.Distance(c.WorldPosition, at) < HoldFloor;
        }

        /// <summary>The qualifier of a distance measured from the place a Threat let the rescuer go (recheck 5, r5a-3).</summary>
        private const string SpotWords = "，在上次放手的地方";

        /// <summary>The place a Threat let the rescuer go in world coordinates now (false: none, or its sub is gone; recheck 5, r5a-2).</summary>
        private static bool Spot(Run run, out Vector2 at)
        {
            at = default;
            if (run.ThreatAt is not Vector2 offset) { return false; }
            if (run.SpotSub == null) { at = offset; return true; }
            if (run.SpotSub.Removed) { return false; }
            at = offset + run.SpotSub.WorldPosition;
            return true;
        }

        /// <summary>A hostile within the spot hold of the place a Threat let the rescuer go (recheck 5, r5a-2; recheck 6, rescue-3).</summary>
        private static bool SpotHostile(Run run) => Spot(run, out var at) && NearestHostile(at, HoldFloor, out _, out _);

        /// <summary>
        /// Waiting's least hold, of the patient and of the place a Threat let the rescuer go (2.22.6 recheck 6, rescue-3): the
        /// abort gap and a 3 m band (APPROX A62), so Waiting clears past it while Going goes back at the abort gap.
        /// </summary>
        private const float HoldFloor = AIObjectiveOutsideRescue.AbortGap + 300f;

        /// <summary>
        /// A hostile within <paramref name="hold"/> of the patient, else within <paramref name="spotHold"/> of the place a Threat
        /// let the rescuer go (<paramref name="spot"/>; 2.22.6 recheck 4, r4a-1): the one test of Waiting (holds at least
        /// <see cref="HoldFloor"/>) and the board's Going check (the abort gap).
        /// </summary>
        private static bool Hostile(Run run, float hold, float spotHold, out Character enemy, out float gap, out bool spot)
        {
            spot = false;
            if (NearestHostile(run.Patient.WorldPosition, hold, out enemy, out gap)) { return true; }
            spot = Spot(run, out var at) && NearestHostile(at, spotHold, out enemy, out gap);
            return spot;
        }

        /// <summary>Forgets the place a Threat let the rescuer go (no hostile there any more, or the wait cleared; recheck 5, r5a-2).</summary>
        private static void ClearSpot(Run run)
        {
            run.ThreatAt = null;
            run.SpotSub = null;
            run.SpotOnly = false;
        }

        /// <summary>
        /// GaveUp (from Waiting or Retry by NoWay, from Going, Retry or Bringing by Lost): the outside.giveup Life line (the rescuer,
        /// else anyone who can speak), one problem line with the reason, the cooldown before a new run; the run ends.
        /// <paramref name="rescuer"/>: the rescuer of the grant that just ended (its objective is already forgotten, rescue-5).
        /// <paramref name="why"/> is the detailed zh-TW reason for the log; <paramref name="say"/> the short cause in the
        /// speech language for the radio line (<see cref="SayWhy"/>, recheck 3 r3b-1).
        /// A quiet run (the same wait as the last give-up) ends with a Detail line only. <paramref name="cover"/>: a give-up for
        /// want of cover outside Waiting (Bringing held by a hostile; recheck 8, rounds8-1), remembered in <c>quiet</c> as Waiting's.
        /// </summary>
        private static void GiveUp(Run run, RescueRunEvent ev, string why, string say, double now, Character rescuer = null, bool cover = false)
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
            // Recheck 5 (r5a-2): the follow-up keeps the place a Threat let go only while a hostile is still there. Recheck 6
            // (rescue-1): the same rule as Wait's, also when a hostile near the patient is nearer (else the follow-up lost the
            // place, re-said the wait or was granted into the hostile still at the exit).
            // Recheck 8 (rounds8-1): also Bringing's give-up held by a hostile (<paramref name="cover"/>), the same hostile episode.
            if ((before == RescueRunState.Waiting && ev == RescueRunEvent.NoWay) || cover)
            {
                quiet[patient] = SpotHostile(run) ? (run.Cause, run.CauseEnemy, run.ThreatAt, run.SpotSub) : (run.Cause, run.CauseEnemy, null, null);
            }
            if (run.Quiet)
            {
                Log.Detail(LogArea.Medical, $"[CWP 出艙救援] {patient.Name}：還是{why}（同一段等待，不再廣播）", Color.Gray);
                End(run, RunEnd.GaveUp, why);
                return;
            }
            string who = rescuer != null ? rescuer.Name : "沒人";
            Log.Problem(LogArea.Medical, $"[CWP 出艙救援] {who} 放棄救 {patient.Name}：{why}", Color.Orange);
            string text = Lines.Get("outside.giveup", "我沒辦法把[patient]帶回來（[why]），需要別人幫忙！", ("patient", patient.DisplayName), ("why", say));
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
        /// The give-up's [why] in the speech language (2.22.6 recheck 3, r3b-1): a short cause by key (cover, lane, noway, time,
        /// gear, grip, room; else a general one); the detailed zh-TW reason stays in the log line.
        /// </summary>
        private static string SayWhy(string key, string enemy = null)
        {
            switch (key)
            {
                case "cover": return Lines.Get("outside.why.cover", "等不到掩護，[enemy]還在附近", ("enemy", enemy ?? ""));
                case "lane": return Lines.Get("outside.why.lane", "砲塔還在朝那邊開火");
                case "noway": return Lines.Get("outside.why.noway", "找不到過得去的路");
                case "time": return Lines.Get("outside.why.time", "拖太久了");
                case "gear": return Lines.Get("outside.why.gear", "我的潛水裝備撐不住了");
                case "grip": return Lines.Get("outside.why.grip", "一直抓不住人");
                case "room": return Lines.Get("outside.why.room", "船裡沒有安全的房間");
                default: return Lines.Get("outside.why.lost", "救援出了狀況");
            }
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
        /// water party off there is no cover to look for and nothing to check. Recheck 5 (r5a-1): a wait held only at the place
        /// a Threat let the rescuer go is not counted (Run.Uncovered stays unset: the water party covers the patient, not the exit).
        /// Recheck 6 (rescue-2): nor a wait the water party does not answer (its rule reads no need for this patient: a monster
        /// under its strength floor, a boarder aboard, the Boarding kind or reinforce off; Boarding.Water.Needs).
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
