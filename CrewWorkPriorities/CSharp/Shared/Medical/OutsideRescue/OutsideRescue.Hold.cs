// 2.22.6 consolidation (SPEC-2.22.6 §3.6, APPROX A62; the decision table RESCUE-RUN-TABLE, summarised in docs/ARCHITECTURE).
// Rechecks 2-8 had grown one copy of the hold and of the quiet give-up registry per state; here is the one of each:
// - Held: whether a run nobody is out on is held by a hostile (at the patient, or at the place the last rescuer was let go,
//   with the 11 m band past the 8 m abort gap) and not let out by the water party's cover. Waiting, Going, Retry and
//   Bringing ask it each second and the grant (Act) asks it again, so the board never sends a second rescuer into a hostile
//   that already stopped one and a hostile circling at 8 m doesn't grant and abort over and over. It forgets the let-go spot
//   in every state once no hostile is within the band of it.
// - QuietEpisode: the only writer of the quiet registry (a give-up for want of cover is said once per hostile episode; the
//   next run for that patient waits and gives up without a radio line until the wait clears or its cause changes).
using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>The outside rescue's one hold rule and one quiet registry (2.22.6 §3.6, A62).</summary>
    internal static partial class OutsideRescue
    {
        /// <summary>
        /// The hold's least distance, of the patient and of the let-go spot (2.22.6 recheck 6, rescue-3): the abort gap and a
        /// 3 m band (APPROX A62), so a held run is let out only past it while Going and Retry go back at the abort gap.
        /// </summary>
        private const float HoldFloor = AIObjectiveOutsideRescue.AbortGap + 300f;

        /// <summary>The refusal of a bot while the run is held (Unfit); forgotten once the hold is gone.</summary>
        private const string CoverBlock = "等掩護";

        /// <summary>The qualifier of a distance measured from the place a rescuer was let go (recheck 5, r5a-3).</summary>
        private const string SpotWords = "，在上次放手的地方";

        /// <summary>The cause of a wait on a turret lane alone (no hostile in the gap).</summary>
        private const string LaneCause = "\u0001lane";
        /// <summary>The cause of a wait on a hostile (which one is <see cref="Run.CauseEnemy"/>; recheck 4, r4a-2).</summary>
        private const string HostileCause = "\u0001hostile";

        /// <summary>
        /// Patients whose last run gave up for want of cover while the same wait stays (their next run is quiet), with what it
        /// waited for, the hostile it waited for and the let-go spot while a hostile is still there. Written only by
        /// <see cref="QuietEpisode"/>.
        /// </summary>
        private static readonly Dictionary<Character, (string Cause, Character Enemy, Vector2? Spot, Submarine SpotSub, bool CoverBeaten, float Band)> quiet =
            new Dictionary<Character, (string Cause, Character Enemy, Vector2? Spot, Submarine SpotSub, bool CoverBeaten, float Band)>();
        /// <summary>The registry's patients whose episode ended with no run to end it (reused each second).</summary>
        private static readonly List<Character> quietGone = new List<Character>();
        /// <summary>
        /// Crew out under the water party's cover or as it (final review fresh-1): its guards out or at an exit, and rescuers
        /// granted or out while it was out. One knocked down in the water gets a run of its own whose own cover would let the
        /// next rescuer out into the same hostile; <see cref="Held"/> makes its place a cover-beaten spot. Forgotten once the
        /// bot is back aboard and able (or gone), and with the machine off.
        /// </summary>
        private static readonly HashSet<Character> outUnderCover = new HashSet<Character>();
        /// <summary>
        /// 2.22.7 review (rescue-1): crew knocked down outside while out under the cover, with a hostile still within a
        /// patient's berth of them: the cover was beaten there, for every patient within that berth (not only their own run).
        /// Filled once a second (<see cref="PruneQuiet"/>); dropped when the crewmate is able, back aboard, gone or no hostile
        /// is near it any more.
        /// </summary>
        private static readonly List<Character> beatenCover = new List<Character>();
        /// <summary><see cref="BackAboard"/> as a delegate built once.</summary>
        private static readonly Predicate<Character> backAboard = BackAboard;

        /// <summary>Waiting's hold at the patient: hostilegap (a bleeding patient's shorter one), never under <see cref="HoldFloor"/>.</summary>
        private static float WaitFloor(bool bleeding) => Math.Max(WaitHold(bleeding), HoldFloor);

        /// <summary>
        /// THE hold of a run nobody is out on: a hostile within the state's distance of the patient, else of the let-go spot,
        /// and the water party's cover not out (<paramref name="guard"/>: its guard when it is out; then nothing holds).
        /// Waiting and Bringing (nobody holding; consolidation review fresh-2: the same berth as Waiting, hostilegap included):
        /// <see cref="WaitFloor"/> at the patient, the spot's band at the spot (<see cref="Run.SpotBand"/>: <see cref="HoldFloor"/>,
        /// a knocked-down rescuer's a patient's berth); Going and Retry: the abort gap at both (Threat back to Waiting). A spot
        /// where a rescuer was knocked down under the cover holds even with the cover out (<see cref="Run.CoverBeaten"/>,
        /// fresh-3), and so does the place of a run's own patient knocked down out there under it (final review fresh-1).
        /// The spot is forgotten in every state once no hostile is within its band; the run's Enemy, Gap and SpotOnly become the
        /// hold's (the status, the plan, self-check (b)), and a stale <see cref="CoverBlock"/> refusal is dropped when nothing holds.
        /// </summary>
        private static bool Held(Run run, RescueRunState state, out Character enemy, out float gap, out bool spot, out Character guard)
        {
            float atPatient, atSpot;
            switch (state)
            {
                case RescueRunState.Going:
                case RescueRunState.Retry:
                    atPatient = atSpot = AIObjectiveOutsideRescue.AbortGap;
                    break;
                default:
                    atPatient = WaitFloor(BleedingOut(run.Patient));
                    atSpot = run.SpotBand;
                    break;
            }
            // Final review fresh-1: a crewmate knocked down out there under the cover (a rescuer it let out, or its guard) is
            // a run of its own; the place it went down is where the cover was beaten (held at a patient's berth, as a downed
            // rescuer's spot, fresh-3) while a hostile is still there.
            if (outUnderCover.Remove(run.Patient) && !run.CoverBeaten)
            {
                float berth = WaitFloor(BleedingOut(run.Patient));
                if (NearestHostile(run.Patient.WorldPosition, berth, out _, out _)) { RecordSpot(run, run.Patient.WorldPosition, run.Patient.Submarine, true, berth); }
            }
            // 2.22.7 review (rescue-1): a guard (or rescuer) knocked down under the cover near this patient beat the cover here
            // too: this run holds on its place even with other guards out, as for its own downed crewmate (fresh-3).
            if (!run.CoverBeaten && beatenCover.Count > 0) { BeatenNear(run); }
            guard = null;
            spot = false;
            bool hostile = NearestHostile(run.Patient.WorldPosition, atPatient, out enemy, out gap);
            if (!hostile) { hostile = spot = Spot(run, out var at) && NearestHostile(at, atSpot, out enemy, out gap); }
            if (run.ThreatAt != null && !spot && !SpotHostile(run)) { ClearSpot(run); }
            bool held = hostile && !CoverOut(run.Patient, out guard);
            if (!held && hostile && run.CoverBeaten && (spot || SpotHostile(run)))
            {
                // The cover is out, but a rescuer was already knocked down under it here: no second one into the same hostile.
                held = true;
                guard = null;
            }
            run.Enemy = held ? enemy.DisplayName : null;
            run.Gap = held ? gap : 0f;
            run.SpotOnly = held && spot;
            if (!held && run.LastBlock == CoverBlock) { run.LastBlock = null; }
            return held;
        }

        /// <summary>
        /// A live, unparked water lease (Boarding, Vessel 0) on <paramref name="patient"/> whose holder is outside or at an exit.
        /// <paramref name="parked"/>: a parked one counts too (self-check (b) only: the party did answer).
        /// </summary>
        private static bool CoverOut(Character patient, out Character guard, bool parked = false)
        {
            guard = null;
            var table = Leases.Table;
            for (int i = 0; i < table.Count; i++)
            {
                var lease = table[i];
                if (lease == null || !lease.Live || lease.Bot == null || lease.Kind != WorkKind.Boarding || lease.Key.Target != patient.ID) { continue; }
                // Consolidation review fresh-3: a guard parked by an order or other work is not covering anyone.
                if (!parked && lease.State == LeaseState.Parked) { continue; }
                if (!Boarding.Water.IsWater(lease.Key)) { continue; }
                var bot = lease.Bot;
                if (!HomeScope.IsAtHome(bot) || (bot.CurrentHull is Hull h && Escort.IsExit(h)))
                {
                    guard ??= bot;
                    // Final review fresh-1: a guard knocked down out there is where the cover was beaten (Held). 2.22.7 review
                    // (rescue-1): every guard out is noted, not only the first found.
                    if (!parked) { outUnderCover.Add(bot); }
                    else { return true; }
                }
            }
            return guard != null;
        }

        /// <summary>The wait's hostile is still there: active, hostile, within <paramref name="hold"/> of the patient or the band of the spot (r4a-2, recheck 6).</summary>
        private static bool Near(Run run, Character c, float hold)
        {
            if (c == null || c.Removed || c.IsDead || !c.Enabled || !HomeScope.HostileHere(c)) { return false; }
            if (Vector2.Distance(c.WorldPosition, run.Patient.WorldPosition) < hold) { return true; }
            return Spot(run, out var at) && Vector2.Distance(c.WorldPosition, at) < run.SpotBand;
        }

        /// <summary>The let-go spot in world coordinates now (false: none, or its sub is gone; recheck 5, r5a-2).</summary>
        private static bool Spot(Run run, out Vector2 at)
        {
            at = default;
            if (run.ThreatAt is not Vector2 offset) { return false; }
            if (run.SpotSub == null) { at = offset; return true; }
            if (run.SpotSub.Removed) { return false; }
            at = offset + run.SpotSub.WorldPosition;
            return true;
        }

        /// <summary>A hostile within the band of the let-go spot (recheck 5, r5a-2; recheck 6, rescue-3; <see cref="Run.SpotBand"/>).</summary>
        private static bool SpotHostile(Run run) => Spot(run, out var at) && NearestHostile(at, run.SpotBand, out _, out _);

        /// <summary>
        /// The let-go spot is <paramref name="world"/>, kept relative to <paramref name="sub"/> (else the main sub) as it moves
        /// (r5a-2); <paramref name="coverBeaten"/>: a rescuer was knocked down there with the cover out (fresh-3);
        /// <paramref name="band"/>: how far a hostile holds it (never under <see cref="HoldFloor"/>; final review fresh-3).
        /// </summary>
        private static void RecordSpot(Run run, Vector2 world, Submarine sub, bool coverBeaten = false, float band = HoldFloor)
        {
            run.SpotSub = sub ?? Submarine.MainSub;
            run.ThreatAt = world - (run.SpotSub?.WorldPosition ?? Vector2.Zero);
            run.CoverBeaten = coverBeaten;
            run.SpotBand = Math.Max(band, HoldFloor);
        }

        /// <summary>Forgets the let-go spot (no hostile there any more, or the wait cleared; recheck 5, r5a-2).</summary>
        private static void ClearSpot(Run run)
        {
            run.ThreatAt = null;
            run.SpotSub = null;
            run.SpotOnly = false;
            run.CoverBeaten = false;
            run.SpotBand = HoldFloor;
        }

        /// <summary>
        /// The one writer of the quiet registry. <paramref name="from"/>: a machine run that gave up for want of cover (Waiting's
        /// NoWay, Bringing held at its limit): the episode is remembered (its cause, its hostile, the let-go spot while a hostile
        /// is still there). Null: the patient's episode is over (the wait cleared or changed cause, any other end or give-up,
        /// the patient no longer down outside, the machine off).
        /// </summary>
        private static void QuietEpisode(Character patient, Run from)
        {
            if (patient == null) { return; }
            if (from == null || !from.Machine)
            {
                quiet.Remove(patient);
                return;
            }
            bool there = SpotHostile(from);
            quiet[patient] = (from.Cause, from.CauseEnemy, there ? from.ThreatAt : null, there ? from.SpotSub : null, there && from.CoverBeaten, there ? from.SpotBand : HoldFloor);
        }

        /// <summary>
        /// A grant whose lease has ended while its rescuer is down, its end not run yet (consolidation review walk-1, fresh-1):
        /// a knocked-down bot's AI is frozen (HumanAIController.Update returns early while incapacitated), so the lease's queued
        /// end waits for the board's stale pass (2+ s). Meanwhile the run is held: no bot may take it (Unfit, Act) until
        /// <see cref="Settle"/> takes the end.
        /// </summary>
        private static bool Pending(Run run)
        {
            var lease = run.Lease;
            if (!run.Machine || run.Ended || lease == null || lease.Live || !granted.ContainsKey(lease)) { return false; }
            var rescuer = run.Objective?.Rescuer ?? lease.Bot;
            return rescuer == null || rescuer.Removed || !WorldState.IsAble(rescuer);
        }

        /// <summary>
        /// The run's second takes a <see cref="Pending"/> end now (the let-go spot measured where the rescuer went down, not
        /// 2+ s later); the queued end then finds the grant already forgotten.
        /// </summary>
        private static void Settle(Run run)
        {
            if (Pending(run)) { Ended(run, run.Lease); }
        }

        /// <summary>
        /// The Bringing clocks (consolidation review walk-3; final review walk-1/2): the seconds of this Bringing stint less
        /// those held with nobody holding (the "time" limit), and the held seconds alone (<paramref name="heldFor"/>, the cover
        /// give-up's limit), so a rescuer sent once the hold lets go gets the time the hold took and a later hold gets its own
        /// wait, not a give-up in its first second.
        /// </summary>
        private static double BringingSeconds(Run run, bool held, double now, out double heldFor)
        {
            double inState = InState(run, now);
            double since = now - inState;
            if (double.IsNaN(run.BringSince) || Math.Abs(since - run.BringSince) > 0.01)
            {
                run.BringSince = since;
                run.HeldSpent = 0.0;
                run.HeldFrom = double.NaN;
            }
            if (held && double.IsNaN(run.HeldFrom)) { run.HeldFrom = now; }
            else if (!held && !double.IsNaN(run.HeldFrom))
            {
                run.HeldSpent += now - run.HeldFrom;
                run.HeldFrom = double.NaN;
            }
            heldFor = HeldFor(run, now);
            return inState - heldFor;
        }

        /// <summary>The seconds of the current Bringing stint held with nobody holding, the hold now included.</summary>
        private static double HeldFor(Run run, double now) => run.HeldSpent + (double.IsNaN(run.HeldFrom) ? 0.0 : now - run.HeldFrom);

        /// <summary>
        /// The machine's I2 excuse (final review walk-1): a Bringing run past the state's horizon only by its held seconds, its
        /// two clocks (<see cref="BringingSeconds"/>) both under the limit, is not late: its own give-ups are still to come.
        /// </summary>
        private static bool BringingExcused(int key)
        {
            foreach (var run in runList)
            {
                if (run.Ended || !run.Machine || run.Patient.ID != key) { continue; }
                double now = Timing.TotalTime;
                double inState = InState(run, now);
                if (StateOf(run) != RescueRunState.Bringing || double.IsNaN(run.BringSince) || Math.Abs(now - inState - run.BringSince) > 0.01) { return false; }
                double held = HeldFor(run, now);
                return inState - held < Hysteresis.RescueBringing && held < Hysteresis.RescueBringing;
            }
            return false;
        }

        /// <summary>
        /// Once a second before new runs begin: an episode whose patient has no run and is no longer down outside within range
        /// (died, got up, brought in by someone else during the pause) is over, and with the machine off every one is.
        /// </summary>
        private static void PruneQuiet(bool machine)
        {
            NoteBeaten(machine);
            if (!machine) { outUnderCover.Clear(); }
            else if (outUnderCover.Count > 0) { outUnderCover.RemoveWhere(backAboard); }
            // 2.22.7 review (misc-2): the 'nobody can go' memory ends with the episode, as the quiet registry does (R3, M4).
            if (!machine) { nobodySaid.Clear(); }
            else if (nobodySaid.Count > 0)
            {
                foreach (var patient in nobodySaid.Keys)
                {
                    if (!runs.ContainsKey(patient) && !IsCandidate(patient, out _)) { quietGone.Add(patient); }
                }
                foreach (var patient in quietGone) { nobodySaid.Remove(patient); }
                quietGone.Clear();
            }
            if (quiet.Count == 0) { return; }
            foreach (var patient in quiet.Keys)
            {
                if (!machine || (!runs.ContainsKey(patient) && !IsCandidate(patient, out _))) { quietGone.Add(patient); }
            }
            foreach (var patient in quietGone) { QuietEpisode(patient, null); }
            quietGone.Clear();
        }

        /// <summary>
        /// 2.22.7 review (rescue-1): once a second, the crew out under the cover now down out there with a hostile within a
        /// patient's berth join <see cref="beatenCover"/>; those able again, back aboard, gone or with no hostile near leave it.
        /// </summary>
        private static void NoteBeaten(bool machine)
        {
            if (!machine)
            {
                beatenCover.Clear();
                return;
            }
            for (int i = beatenCover.Count - 1; i >= 0; i--)
            {
                var c = beatenCover[i];
                if (BackAboard(c) || WorldState.IsAble(c) || !NearestHostile(c.WorldPosition, WaitFloor(BleedingOut(c)), out _, out _)) { beatenCover.RemoveAt(i); }
            }
            foreach (var c in outUnderCover)
            {
                if (c == null || c.Removed || c.IsDead || WorldState.IsAble(c) || HomeScope.IsAtHome(c) || beatenCover.Contains(c)) { continue; }
                if (NearestHostile(c.WorldPosition, WaitFloor(BleedingOut(c)), out _, out _)) { beatenCover.Add(c); }
            }
        }

        /// <summary>
        /// The run's patient lies within a patient's berth of a crewmate knocked down under the cover (<see cref="beatenCover"/>)
        /// with a hostile still there: that place becomes the run's cover-beaten spot (held at the berth).
        /// </summary>
        private static void BeatenNear(Run run)
        {
            float berth = WaitFloor(BleedingOut(run.Patient));
            foreach (var c in beatenCover)
            {
                if (c == run.Patient || Vector2.Distance(c.WorldPosition, run.Patient.WorldPosition) >= berth) { continue; }
                if (!NearestHostile(c.WorldPosition, berth, out _, out _)) { continue; }
                RecordSpot(run, c.WorldPosition, c.Submarine, true, berth);
                return;
            }
        }

        /// <summary>No longer out under the cover (<see cref="outUnderCover"/>): gone, dead, or aboard, able and not at an exit.</summary>
        private static bool BackAboard(Character c) =>
            c == null || c.Removed || c.IsDead || (WorldState.IsAble(c) && HomeScope.IsAtHome(c) && !(c.CurrentHull is Hull h && Escort.IsExit(h)));

        /// <summary>
        /// The rescuer's cover (its objective's Covered: no 8 m abort while it is out); a rescuer let out by it is out under
        /// the cover (fresh-1).
        /// </summary>
        private static bool CoveredBy(Character rescuer, Character patient)
        {
            if (!CoverOut(patient, out _)) { return false; }
            if (rescuer != null) { outUnderCover.Add(rescuer); }
            return true;
        }
    }
}
