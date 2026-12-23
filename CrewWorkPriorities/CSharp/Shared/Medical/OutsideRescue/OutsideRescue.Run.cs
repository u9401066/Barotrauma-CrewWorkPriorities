// 2.22.6 K3 (SPEC-2.22.6 §3.6, design A7; switches <CareFixes rescueboard>, <CareFixes outsideretry>, <CareFixes coverwait>).
// One run per crewmate down in the water, stepped once a second by the board's job source (Publish). With outsideretry on the
// run is a RescueRunMachine run (built from the catalog's factory, CWP103): Waiting (等掩護) while a hostile is within the
// gap, until it leaves or the 2.22.5 water party's cover for this patient is out or at an exit (Boarding.Water: a live
// Boarding lease with Vessel 0 on the patient); past coverwait (60 s, APPROX A50) NoWay → GaveUp. Going (出艙) and Bringing (帶回) are the
// granted rescue; a way that fails is Retry (換路) with another exit, at most Hysteresis.RescueRetries; an enemy near the
// rescuer or the patient before the grip is Threat (back to Waiting). Every GaveUp speaks (outside.giveup, a Life line) and
// prints one [CWP 出艙救援] problem line with its reason; Silent counts a run that ended with no reason (must stay 0). With
// outsideretry off the run keeps the 2.22.5 rules on the board: wait while a hostile is near, a failure waits 30 s, the
// same way again.
using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>The outside rescue's runs (2.22.6 §3.6): the machine, the cover wait, the end of each run with its line.</summary>
    internal static partial class OutsideRescue
    {
        /// <summary>The machine's journal tag and the report group of the job.</summary>
        private const string RunGroup = "出艙救援";

        /// <summary>How one run ended (the round line's counts; only Done and GaveUp are the machine's own ends).</summary>
        private enum RunEnd : byte
        {
            /// <summary>Brought inside (帶回).</summary>
            Done,
            /// <summary>Given up with a line and a reason (放棄).</summary>
            GaveUp,
            /// <summary>The patient died, recovered, came in another way, or someone else has them: the run has no work left.</summary>
            Over,
            /// <summary>A switch changed or the board went off: the run is dropped (the next one starts by the new rules).</summary>
            Cancelled,
        }

        /// <summary>One crewmate down in the water and what is being done about it.</summary>
        private sealed class Run
        {
            /// <summary>The one down outside.</summary>
            public Character Patient;
            /// <summary>The job's key (Job, the patient's id, ErrandSource.OutsideRescue).</summary>
            public WorkKey Key;
            /// <summary>The offer's label ("出艙救援@Lindy").</summary>
            public string Label;
            /// <summary>The job published each second (built once).</summary>
            public BoardJob Job;
            /// <summary>The patient's stake now (S = 1, the patient's q, WorkCarry).</summary>
            public Stake Stake;
            /// <summary>The patient's clock now (+infinity: none).</summary>
            public float Clock = float.PositiveInfinity;
            /// <summary>Runs with the machine (outsideretry on when it began).</summary>
            public bool Machine;
            /// <summary>The exits that failed this run (never chosen again).</summary>
            public readonly HashSet<Hull> Failed = new HashSet<Hull>();
            /// <summary>The exit a retry chose (null: vanilla's own way).</summary>
            public Hull Exit;
            /// <summary>Retries used this run.</summary>
            public int Retries;
            /// <summary>Waited for cover at least once (the round line's w), and said so.</summary>
            public bool Waited, WaitSaid;
            /// <summary>The hostile last seen within the gap and how far (for the wait's reason).</summary>
            public string Enemy;
            /// <summary>Its distance in world units.</summary>
            public float Gap;
            /// <summary>Since when the run waits with a hostile in the gap and no cover (NaN: not now; self-check (b)).</summary>
            public double Uncovered = double.NaN;
            /// <summary>
            /// Seconds spent in Waiting before the current stay (2.22.6 review rescue-1: coverwait is the run's whole wait, so
            /// a Threat that sends a going run back doesn't start the wait over).
            /// </summary>
            public double WaitSpent;
            /// <summary>The water party's guard the cover line last named (the line once per guard, rescue-1).</summary>
            public Character CoverGuard;
            /// <summary>
            /// The run follows a give-up for want of cover on this patient while the same hostile stays (2.22.6 review rescue-8,
            /// experience-3): it waits and gives up without a line or a count, until the hostile leaves or cover comes.
            /// </summary>
            public bool Quiet;
            /// <summary>
            /// Where a Threat let the rescuer go (2.22.6 recheck 4, r4a-1: the rescuer's place when a hostile came within the abort
            /// gap of it, not of the patient; null: none), relative to <see cref="SpotSub"/>. Waiting and the board's Going check
            /// also hold while a hostile is within the abort gap of it, so a rescuer let go at the exit is not granted again while
            /// the hostile stays. Recheck 5 (r5a-2): forgotten once no hostile is there or the wait clears; a quiet follow-up keeps
            /// it only when the spot alone held the wait that gave up.
            /// </summary>
            public Vector2? ThreatAt;
            /// <summary>The sub <see cref="ThreatAt"/> is relative to (null: a world position).</summary>
            public Submarine SpotSub;
            /// <summary>
            /// The wait is held only by a hostile at <see cref="ThreatAt"/>, none near the patient (recheck 5, r5a-1, r5a-3): the
            /// water party can't answer it (it covers the patient's surroundings), so self-check (b) leaves it out, and the
            /// distance shown is from that place.
            /// </summary>
            public bool SpotOnly;
            /// <summary>
            /// The let-go spot is where a rescuer was knocked down while the water party's cover was out (consolidation review
            /// fresh-3): the cover did not keep the hostile off, so the spot holds the run even with the cover out.
            /// </summary>
            public bool CoverBeaten;
            /// <summary>How far a hostile holds the spot: <see cref="HoldFloor"/>, a knocked-down rescuer's a patient's berth (final review fresh-3).</summary>
            public float SpotBand = HoldFloor;
            /// <summary>
            /// The Bringing clock (consolidation review walk-3): when the current Bringing stint began (the tracker's Since),
            /// the seconds of it held with nobody holding, and since when it is held now (NaN: not held).
            /// </summary>
            public double BringSince = double.NaN, HeldSpent, HeldFrom = double.NaN;
            /// <summary>
            /// What the run waits for (2.22.6 recheck 3, r3a-2; recheck 4, r4a-2): <see cref="HostileCause"/> or
            /// <see cref="LaneCause"/>; a quiet run whose wait changes cause is no longer the same wait, so it is said and its
            /// give-up speaks.
            /// </summary>
            public string Cause;
            /// <summary>
            /// The hostile the wait is about (2.22.6 recheck 4, r4a-2): kept while it stays within the hold, so another monster
            /// coming nearer is the same wait; a quiet run's wait changes only once this one is gone or out of the hold.
            /// </summary>
            public Character CauseEnemy;
            /// <summary>The live grant: its lease and the objective it runs (null: none).</summary>
            public BoardLease Lease;
            /// <summary>The objective of <see cref="Lease"/>.</summary>
            public AIObjectiveOutsideRescue Objective;
            /// <summary>The last reason a bot could not take the job (the give-up's reason when nobody could).</summary>
            public string LastBlock;
            /// <summary>When a bot was last appraised fit (a later refusal in the same solve keeps <see cref="LastBlock"/> clear).</summary>
            public double FitAt = double.NaN;
            /// <summary>When the board last granted the run (NaN: never; 2.22.7 review rescue-3: a Going stint with no grant gives up as 'nobody').</summary>
            public double GrantAt = double.NaN;
            /// <summary>Ended (the job's Wanted is false from here on).</summary>
            public bool Ended;
        }

        /// <summary>The live runs by patient.</summary>
        private static Dictionary<Character, Run> runs => Mine.runs;
        /// <summary>The live runs in begin order (stepped without allocating).</summary>
        private static List<Run> runList => Mine.runList;
        /// <summary>The runs stepped this second (a copy: a step may end its run).</summary>
        private static readonly List<Run> stepping = new List<Run>();
        /// <summary>The give-up reasons of this round and how often (the round line's most common one).</summary>
        private static Dictionary<string, int> giveUpWhy => Mine.giveUpWhy;

        /// <summary>The machine's tracker (built on first use; rebuilt when coverwait changes).</summary>
        private static ref Tracked<RescueRunState, RescueRunEvent> runMachine => ref Lasting.runMachine;
        /// <summary>The cover wait <see cref="runMachine"/> was built with.</summary>
        private static ref float runWait => ref Lasting.runWait;

        /// <summary>Runs begun with the machine this round (the round line's N).</summary>
        internal static int RunCount { get => Mine.RunCount; private set => Mine.RunCount = value; }
        /// <summary>Runs that brought the patient in this round (a).</summary>
        internal static int Brought { get => Mine.Brought; private set => Mine.Brought = value; }
        /// <summary>Runs that waited for cover this round (w).</summary>
        internal static int Waited { get => Mine.Waited; private set => Mine.Waited = value; }
        /// <summary>Retries that went through an exit the run had given up (self-check 出艙救援 (c): must stay 0).</summary>
        internal static int ExitReused { get => Mine.ExitReused; private set => Mine.ExitReused = value; }

        /// <summary>The machine tracker; a changed coverwait rebuilds it at once, the runs carried over.</summary>
        private static Tracked<RescueRunState, RescueRunEvent> RunMachine(double now)
        {
            float wait = Fixes.CoverWait.Value;
            if (runMachine != null && runWait == wait) { return runMachine; }
            var old = runMachine;
            runMachine = new Tracked<RescueRunState, RescueRunEvent>(RescueRunMachine.Spec(wait), RunGroup) { Excused = BringingExcused };
            runWait = wait;
            if (old == null) { return runMachine; }
            foreach (var run in runList)
            {
                if (run.Machine && old.TryGet(run.Patient.ID, out var r)) { runMachine.Set(run.Patient.ID, r.State, now, run.Patient.Name, "等掩護秒數改了"); }
            }
            old.Reset();
            return runMachine;
        }

        /// <summary>The run's machine state (Waiting when it has none).</summary>
        private static RescueRunState StateOf(Run run) =>
            run.Machine && runMachine != null && runMachine.TryGet(run.Patient.ID, out var r) ? r.State : RescueRunState.Waiting;

        /// <summary>Seconds the run has been in its state (0 when it has none).</summary>
        private static double InState(Run run, double now) =>
            runMachine != null && runMachine.TryGet(run.Patient.ID, out var r) ? now - r.Since : 0.0;

        /// <summary>Steps the run's machine with an event; the state after it.</summary>
        private static RescueRunState Fire(Run run, RescueRunEvent ev, double now, string why) =>
            RunMachine(now).Step(run.Patient.ID, ev, now, why).State;

        /// <summary>A new run for a crewmate down outside (the machine's run begins in Waiting).</summary>
        private static Run Begin(Character patient, bool machine, double now)
        {
            var run = new Run
            {
                Patient = patient,
                Key = new WorkKey(WorkKind.Job, patient.ID, (int)ErrandSource.OutsideRescue),
                Label = $"出艙救援@{patient.Name}",
                Machine = machine,
            };
            run.Job = NewJob(run);
            runs[patient] = run;
            runList.Add(run);
            if (machine && quiet.TryGetValue(patient, out var q))
            {
                // The same wait as the run that gave up (rescue-8): no new line, counted as a run only when it goes out (Cleared)
                // or when the wait's cause changes (Wait, r3a-2, r4a-2); the place a Threat let go stays held (r4a-1).
                run.Quiet = run.WaitSaid = run.Waited = true;
                run.Cause = q.Cause;
                run.CauseEnemy = q.Enemy;
                run.ThreatAt = q.Spot;
                run.SpotSub = q.SpotSub;
                run.CoverBeaten = q.Spot != null && q.CoverBeaten;
                run.SpotBand = q.Spot != null ? q.Band : HoldFloor;
            }
            if (machine)
            {
                if (!run.Quiet) { RunCount++; }
                RunMachine(now).Begin(patient.ID, patient.Name, now, $"{DistanceToMainSub(patient.WorldPosition) / 100f:0} 公尺外");
            }
            return run;
        }

        /// <summary>
        /// The Waiting second: no hostile in the gap and no turret lane → Clear; a hostile with the water party's cover out or
        /// at an exit → Clear (they go together); otherwise wait, the line once per run; past coverwait (the run's whole wait,
        /// rescue-1) with a hostile or a turret lane → NoWay → GaveUp (2.22.6 recheck r2a-3: Waiting has its coverwait horizon,
        /// D10); the next run's give-up is quiet while the same wait lasts (rescue-8, A62). 2.22.6 recheck 4 (r4a-3): the hold
        /// is never under the abort gap (the objective lets go at 8 m whatever the hold, so a nearer hold only flipped Going and
        /// Waiting), so a patient bleeding out shortens the wait to 8 m at most; (r4a-1) a hostile at the place a Threat let the
        /// rescuer go holds the run too. Recheck 6 (rescue-3): both holds are at least <see cref="HoldFloor"/> (11 m, a band past
        /// the abort gap; a bleeding patient's wait is shortened to that), so a hostile circling at 8 m doesn't clear, grant and
        /// abort the run over and over.
        /// </summary>
        private static void Wait(Run run, double now)
        {
            var patient = run.Patient;
            bool bleeding = BleedingOut(patient);
            float hold = WaitFloor(bleeding);
            // The one hold (OutsideRescue.Hold): the patient within the wait hold, the let-go spot within the band, not the cover.
            bool held = Held(run, RescueRunState.Waiting, out var enemy, out float gap, out bool spot, out var guard);
            if (guard != null)
            {
                if (guard != run.CoverGuard)
                {
                    run.CoverGuard = guard;
                    Log.Key(LogArea.Medical, $"[CWP 出艙救援] {patient.Name}：水中小隊 {guard.Name} 已出發，一起出去（{enemy.DisplayName} {gap / 100f:0} 公尺）", Color.LightGreen);
                }
                Cleared(run, now, $"水中小隊 {guard.Name} 已出發");
                return;
            }
            string lane = held ? null : FiringLanes.RescueHold(patient);
            if (!held && lane == null)
            {
                Cleared(run, now, run.Waited ? "敵人離開了" : "附近沒有敵人");
                return;
            }
            // Recheck 5 (r5a-1): self-check (b) asks for the water party's cover around the patient; a spot hold isn't one.
            // Recheck 6 (rescue-2): nor a hostile the water party's rule reads no need for (it will send nobody).
            if (!held || spot || !Boarding.Water.Needs(patient)) { run.Uncovered = double.NaN; }
            else if (double.IsNaN(run.Uncovered)) { run.Uncovered = now; }
            string cause = held ? HostileCause : LaneCause;
            // 2.22.6 recheck 4 (r4a-2): the same wait while its hostile stays within the hold, whichever monster is nearest now
            // and whatever its name; another one is a new wait only once the first is gone.
            bool same = string.Equals(cause, run.Cause, StringComparison.Ordinal) && (!held || Near(run, run.CauseEnemy, hold));
            if (run.Quiet && !same)
            {
                // 2.22.6 recheck 3 (r3a-2): a lane give-up is no reason to keep quiet about a monster (or the other way round).
                Log.Detail(LogArea.Medical, $"[CWP 出艙救援] {patient.Name}：等待的原因變了，重新廣播", Color.Gray);
                run.Quiet = run.WaitSaid = run.Waited = false;
                QuietEpisode(patient, null);
                RunCount++;
            }
            run.Cause = cause;
            if (!held) { run.CauseEnemy = null; }
            else if (!same) { run.CauseEnemy = enemy; }
            if (!run.Waited)
            {
                run.Waited = true;
                Waited++;
            }
            if (!run.WaitSaid)
            {
                run.WaitSaid = true;
                SayWait(run, held ? enemy : null, gap, lane, bleeding && hold < Settings.HostileGap ? hold : 0f, spot);
            }
            if (run.WaitSpent + InState(run, now) < runWait) { return; }
            // 2.22.6 recheck r2a-3: a turret lane alone gives up at coverwait too (Waiting is Watched, not Held: D10, and an
            // endless wait tripped the I2 horizon); said once, then quiet while the lane holds (A62's quiet follow-up).
            GiveUp(run, RescueRunEvent.NoWay, held ? $"等不到掩護（{enemy.DisplayName} {gap / 100f:0} 公尺{(spot ? SpotWords : "")}）" : $"等不到開火停下（{lane}）",
                held ? SayWhy("cover", enemy.DisplayName) : SayWhy("lane"), now, cover: true);
        }

        /// <summary>
        /// Waiting → Going: the wait so far is kept (coverwait is per run), the episode ends (the hostile left or cover came:
        /// the quiet registry is forgotten). The let-go spot is kept (final review walk-3): a clear by the cover leaves its
        /// hostile there, and Going's abort gap at it must still send the run back if the cover lapses; <see cref="Held"/>
        /// forgets it once no hostile is within its band. A quiet run becomes a run of its own (consolidation: counted as a run
        /// that waited, and a later wait in it is a new episode, said once).
        /// </summary>
        private static void Cleared(Run run, double now, string why)
        {
            run.Uncovered = double.NaN;
            run.WaitSpent += InState(run, now);
            // 2.22.6 recheck r2a-5: a quiet run that goes out after all is a run of its own in the round's count.
            if (run.Quiet && run.Machine)
            {
                RunCount++;
                Waited++;
                run.WaitSaid = false;
            }
            run.Quiet = false;
            QuietEpisode(run.Patient, null);
            // 2.22.6 recheck 8 (rescue8-3): a refusal from before or during the wait ("等掩護") is no reason now.
            run.LastBlock = null;
            Fire(run, RescueRunEvent.Clear, now, why);
        }

        /// <summary>
        /// The wait's line (outside.wait, a Life line, once per run) and its key line. Said by the run's rescuer when it has one
        /// (spec-11: the one who waits to go), else by a suited crewmate at home (nobody holds the job yet). <paramref name="bleedHold"/>:
        /// the shortened hold of a patient bleeding out (0: not shortened); <paramref name="spot"/>: the hostile is at the place a
        /// Threat let the rescuer go.
        /// </summary>
        private static void SayWait(Run run, Character enemy, float gap, string lane, float bleedHold, bool spot)
        {
            var patient = run.Patient;
            // Recheck 5 (r5a-1): no water-party clause for a spot hold (the party covers the patient's surroundings, not the exit).
            // Recheck 6 (rescue-2): "not gone yet" only when the party's rule wants someone out for this patient.
            string party = !spot ? Boarding.Water.Covers(patient) ? "；水中小隊已在找人" : Boarding.Water.Needs(patient) ? "；水中小隊還沒有人去" : "" : "";
            string where = spot ? SpotWords : "";
            string bleed = bleedHold > 0f ? $"，傷患在失血，只等 {bleedHold / 100f:0} 公尺內的敵人" : "";
            Log.Key(LogArea.Medical, enemy != null
                ? $"[CWP 出艙救援] {patient.Name}：等掩護（{enemy.DisplayName} {gap / 100f:0} 公尺{where}{bleed}{party}）"
                : $"[CWP 出艙救援] {lane}（lanerescue）", Color.Orange);
            if (enemy == null) { return; }
            var speaker = run.Objective?.Rescuer ?? (run.Lease != null && run.Lease.Live ? run.Lease.Bot : null)
                ?? Speech.Anyone(c => HomeScope.IsAtHome(c) && HumanAIController.HasDivingSuit(c, MinTank, true, true));
            string text = Lines.Get("outside.wait", "[patient]附近有[enemy]，等掩護一起出去！", ("patient", patient.DisplayName), ("enemy", enemy.DisplayName));
            Speech.Say(speaker, Talk.Help, Topic.Rescue, text, $"cwpoutsidewait{patient.ID}", $"outside:{patient.ID}", run.Stake, 60f);
        }

        /// <summary>
        /// The run's answer to a failed way (the objective's Blocked, run mode): Blocked → Retry; another exit when retries are
        /// left (the outside.retry line), else NoWay → GaveUp. True: the objective goes on by <see cref="Run.Exit"/>.
        /// </summary>
        private static bool Rerouted(AIObjectiveOutsideRescue objective, string reason, Hull failed)
        {
            if (objective?.Patient == null || !runs.TryGetValue(objective.Patient, out var run) || !run.Machine || run.Ended) { return false; }
            double now = GameClock.Now;
            if (failed != null) { run.Failed.Add(failed); }
            var state = StateOf(run);
            if (state != RescueRunState.Retry) { state = Fire(run, RescueRunEvent.Blocked, now, reason); }
            if (state != RescueRunState.Retry) { return false; }
            var bot = objective.Rescuer;
            var next = run.Retries < Hysteresis.RescueRetries ? PickExit(run, bot, objective.Holding) : null;
            if (next == null)
            {
                GiveUp(run, RescueRunEvent.NoWay, run.Retries >= Hysteresis.RescueRetries ? $"換了 {run.Retries} 次路還是過不去（{reason}）" : $"沒有別的出口（{reason}）",
                    SayWhy("noway"), now);
                return false;
            }
            var was = run.Exit ?? failed;
            run.Retries++;
            Retries++;
            run.Exit = next;
            objective.Exit = next;
            Log.Key(LogArea.Medical, $"[CWP 出艙救援] {bot.Name} 換路：{(was == null ? "原路" : Storage.HullName(was))} → {Storage.HullName(next)}（{reason} ×{run.Retries}）", Color.Orange);
            string text = Lines.Get("outside.retry", "這條路過不去，我改從[exit]出去接[patient]！", ("exit", Storage.HullName(next)), ("patient", run.Patient.DisplayName));
            Speech.Say(bot, Talk.Report, Topic.Rescue, text, $"cwpoutsideretry{run.Patient.ID}x{run.Retries}", $"outside:{run.Patient.ID}", run.Stake, 0f);
            return true;
        }

        /// <summary>The objective went through an exit its run had given up (self-check 出艙救援 (c)): counted, one problem line.</summary>
        internal static void NoteReused(AIObjectiveOutsideRescue objective, Hull exit)
        {
            ExitReused++;
            Log.Problem(LogArea.Medical, $"[CWP 出艙救援] {objective.Rescuer.Name} 又走了換路前失敗的出口 {Storage.HullName(exit)}（救 {objective.Patient?.Name}）");
        }

        /// <summary>Round start: the runs, the machine's runs and the round's counts.</summary>
        private static void ResetRuns()
        {
            runs.Clear();
            runList.Clear();
            stepping.Clear();
            giveUpWhy.Clear();
            quiet.Clear();
            nobodySaid.Clear();
            beatenCover.Clear();
            outUnderCover.Clear();
            runMachine?.Reset();
            RunCount = 0;
            Brought = 0;
            Waited = 0;
            ExitReused = 0;
            Retries = 0;
            GaveUp = 0;
            Silent = 0;
        }
    }
}
