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
            /// <summary>The live grant: its lease and the objective it runs (null: none).</summary>
            public BoardLease Lease;
            /// <summary>The objective of <see cref="Lease"/>.</summary>
            public AIObjectiveOutsideRescue Objective;
            /// <summary>The last reason a bot could not take the job (the give-up's reason when nobody could).</summary>
            public string LastBlock;
            /// <summary>Ended (the job's Wanted is false from here on).</summary>
            public bool Ended;
        }

        /// <summary>The live runs by patient.</summary>
        private static readonly Dictionary<Character, Run> runs = new Dictionary<Character, Run>();
        /// <summary>The live runs in begin order (stepped without allocating).</summary>
        private static readonly List<Run> runList = new List<Run>();
        /// <summary>The runs stepped this second (a copy: a step may end its run).</summary>
        private static readonly List<Run> stepping = new List<Run>();
        /// <summary>The give-up reasons of this round and how often (the round line's most common one).</summary>
        private static readonly Dictionary<string, int> giveUpWhy = new Dictionary<string, int>(StringComparer.Ordinal);

        /// <summary>The machine's tracker (built on first use; rebuilt when coverwait changes).</summary>
        private static Tracked<RescueRunState, RescueRunEvent> runMachine;
        /// <summary>The cover wait <see cref="runMachine"/> was built with.</summary>
        private static float runWait = float.NaN;

        /// <summary>Runs begun with the machine this round (the round line's N).</summary>
        internal static int RunCount { get; private set; }
        /// <summary>Runs that brought the patient in this round (a).</summary>
        internal static int Brought { get; private set; }
        /// <summary>Runs that waited for cover this round (w).</summary>
        internal static int Waited { get; private set; }
        /// <summary>Retries that went through an exit the run had given up (self-check 出艙救援 (c): must stay 0).</summary>
        internal static int ExitReused { get; private set; }

        /// <summary>The machine tracker; a changed coverwait rebuilds it at once, the runs carried over.</summary>
        private static Tracked<RescueRunState, RescueRunEvent> RunMachine(double now)
        {
            float wait = Fixes.CoverWait.Value;
            if (runMachine != null && runWait == wait) { return runMachine; }
            var old = runMachine;
            runMachine = new Tracked<RescueRunState, RescueRunEvent>(RescueRunMachine.Spec(wait), RunGroup);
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
            if (machine)
            {
                RunCount++;
                RunMachine(now).Begin(patient.ID, patient.Name, now, $"{DistanceToMainSub(patient.WorldPosition) / 100f:0} 公尺外");
            }
            return run;
        }

        /// <summary>
        /// The Waiting second: no hostile in the gap and no turret lane → Clear; a hostile with the water party's cover out or
        /// at an exit → Clear (they go together); otherwise wait, the line once per run; past coverwait → NoWay → GaveUp.
        /// </summary>
        private static void Wait(Run run, double now)
        {
            var patient = run.Patient;
            bool bleeding = BleedingOut(patient);
            float hold = bleeding ? Math.Min(Settings.HostileGap, CriticalHostileGap) : Settings.HostileGap;
            bool hostile = NearestHostile(patient.WorldPosition, hold, out var enemy, out float gap);
            string lane = hostile ? null : FiringLanes.RescueHold(patient);
            if (!hostile && lane == null)
            {
                run.Uncovered = double.NaN;
                Fire(run, RescueRunEvent.Clear, now, run.Waited ? "敵人離開了" : "附近沒有敵人");
                return;
            }
            if (hostile)
            {
                run.Enemy = enemy.DisplayName;
                run.Gap = gap;
                if (CoverOut(patient, out var guard))
                {
                    run.Uncovered = double.NaN;
                    Log.Key(LogArea.Medical, $"[CWP 出艙救援] {patient.Name}：水中小隊 {guard.Name} 已出發，一起出去（{enemy.DisplayName} {gap / 100f:0} 公尺）", Color.LightGreen);
                    Fire(run, RescueRunEvent.Clear, now, $"水中小隊 {guard.Name} 已出發");
                    return;
                }
                if (double.IsNaN(run.Uncovered)) { run.Uncovered = now; }
            }
            if (!run.Waited)
            {
                run.Waited = true;
                Waited++;
            }
            if (!run.WaitSaid)
            {
                run.WaitSaid = true;
                SayWait(run, hostile ? enemy : null, gap, lane, bleeding);
            }
            if (InState(run, now) < runWait) { return; }
            string why = hostile ? $"等不到掩護（{enemy.DisplayName} {gap / 100f:0} 公尺）" : $"等不到開火停下（{lane}）";
            GiveUp(run, RescueRunEvent.NoWay, why, now);
        }

        /// <summary>The wait's line (outside.wait, a Life line, once per run) and its key line.</summary>
        private static void SayWait(Run run, Character enemy, float gap, string lane, bool bleeding)
        {
            var patient = run.Patient;
            string party = Fixes.IncidentWaterParty.On ? Boarding.Water.Covers(patient) ? "；水中小隊已在找人" : "；水中小隊還沒有人去" : "";
            Log.Key(LogArea.Medical, enemy != null
                ? $"[CWP 出艙救援] {patient.Name}：等掩護（{enemy.DisplayName} {gap / 100f:0} 公尺{(bleeding ? "，傷患在失血，只等貼身的敵人" : "")}{party}）"
                : $"[CWP 出艙救援] {lane}（lanerescue）", Color.Orange);
            if (enemy == null) { return; }
            var speaker = Speech.Anyone(c => HomeScope.IsAtHome(c) && HumanAIController.HasDivingSuit(c, MinTank, true, true));
            string text = Lines.Get("outside.wait", "[patient]附近有[enemy]，等掩護一起出去！", ("patient", patient.DisplayName), ("enemy", enemy.DisplayName));
            Speech.Say(speaker, Talk.Help, Topic.Rescue, text, $"cwpoutsidewait{patient.ID}", $"outside:{patient.ID}", run.Stake, 60f);
        }

        /// <summary>A live water lease (Boarding, Vessel 0) on <paramref name="patient"/> whose holder is outside or at an exit.</summary>
        private static bool CoverOut(Character patient, out Character guard)
        {
            guard = null;
            var table = Leases.Table;
            for (int i = 0; i < table.Count; i++)
            {
                var lease = table[i];
                if (lease == null || !lease.Live || lease.Bot == null || lease.Kind != WorkKind.Boarding || lease.Key.Target != patient.ID) { continue; }
                if (!Boarding.Water.IsWater(lease.Key)) { continue; }
                var bot = lease.Bot;
                if (!HomeScope.IsAtHome(bot) || (bot.CurrentHull is Hull h && Escort.IsExit(h)))
                {
                    guard = bot;
                    return true;
                }
            }
            return false;
        }

        /// <summary>
        /// The run's answer to a failed way (the objective's Blocked, run mode): Blocked → Retry; another exit when retries are
        /// left (the outside.retry line), else NoWay → GaveUp. True: the objective goes on by <see cref="Run.Exit"/>.
        /// </summary>
        private static bool Rerouted(AIObjectiveOutsideRescue objective, string reason, Hull failed)
        {
            if (objective?.Patient == null || !runs.TryGetValue(objective.Patient, out var run) || !run.Machine || run.Ended) { return false; }
            double now = Timing.TotalTime;
            if (failed != null) { run.Failed.Add(failed); }
            var state = StateOf(run);
            if (state != RescueRunState.Retry) { state = Fire(run, RescueRunEvent.Blocked, now, reason); }
            if (state != RescueRunState.Retry) { return false; }
            var bot = objective.Rescuer;
            var next = run.Retries < Hysteresis.RescueRetries ? PickExit(run, bot, objective.Holding) : null;
            if (next == null)
            {
                GiveUp(run, RescueRunEvent.NoWay, run.Retries >= Hysteresis.RescueRetries ? $"換了 {run.Retries} 次路還是過不去（{reason}）" : $"沒有別的出口（{reason}）", now);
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

        /// <summary>
        /// GaveUp (from Waiting or Retry by NoWay, from Going, Retry or Bringing by Lost): the outside.giveup Life line (the rescuer,
        /// else anyone who can speak), one problem line with the reason, the cooldown before a new run; the run ends.
        /// </summary>
        private static void GiveUp(Run run, RescueRunEvent ev, string why, double now)
        {
            if (run.Ended) { return; }
            var state = Fire(run, ev, now, why);
            if (state != RescueRunState.GaveUp)
            {
                RunMachine(now).Set(run.Patient.ID, RescueRunState.GaveUp, now, run.Patient.Name, why);
                Log.Problem(LogArea.Medical, $"[CWP 出艙救援] {run.Patient.Name} 的救援在「{state}」收到 {ev}，表上沒有往放棄的路，仍照放棄處理");
            }
            var patient = run.Patient;
            var rescuer = run.Objective?.Rescuer;
            string who = rescuer != null ? rescuer.Name : "沒人";
            Log.Problem(LogArea.Medical, $"[CWP 出艙救援] {who} 放棄救 {patient.Name}：{why}", Color.Orange);
            string text = Lines.Get("outside.giveup", "我沒辦法把[patient]帶回來（[why]），需要別人幫忙！", ("patient", patient.DisplayName), ("why", why));
            var stake = run.Stake;
            if (!Speech.Say(rescuer, Talk.Help, Topic.Rescue, text, $"cwpoutsidegiveup{patient.ID}", $"outside:{patient.ID}", stake, 0f))
            {
                Speech.Say(Speech.Anyone(), Talk.Help, Topic.Rescue, text, $"cwpoutsidegiveup{patient.ID}", $"outside:{patient.ID}", stake, 0f);
            }
            if (string.IsNullOrEmpty(why)) { Silent++; }
            else
            {
                giveUpWhy.TryGetValue(why, out int n);
                giveUpWhy[why] = n + 1;
            }
            GaveUp++;
            cooldowns[patient] = (why, now + FailCooldown);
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
        /// seconds with neither a live water offer (Boarding.Water.Covers, with the water party on) nor a dead letter (the
        /// plan's reason, CarePlan.Why, with careplan on). Neither switch on: nothing to check.
        /// </summary>
        internal static void Uncovered(double now, double grace, List<string> into)
        {
            bool water = Fixes.IncidentWaterParty.On, plan = Fixes.CareCarePlan.On;
            if (!water && !plan) { return; }
            foreach (var run in runList)
            {
                if (run.Ended || !run.Machine || double.IsNaN(run.Uncovered) || now - run.Uncovered <= grace || StateOf(run) != RescueRunState.Waiting) { continue; }
                var patient = run.Patient;
                if ((water && Boarding.Water.Covers(patient)) || (plan && !string.IsNullOrEmpty(CarePlan.Why(patient)))) { continue; }
                into.Add($"{patient.Name}（{run.Enemy} {run.Gap / 100f:0} 公尺）");
            }
        }

        /// <summary>Round start: the runs, the machine's runs and the round's counts.</summary>
        private static void ResetRuns()
        {
            runs.Clear();
            runList.Clear();
            stepping.Clear();
            giveUpWhy.Clear();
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
