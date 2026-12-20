// 2.22.2 K4 (SPEC-2.22.2.md §2.7, ADDENDUM §4.7). The contract (Start, Watch, Owns, Register, Reset) is C0's; the bodies, the
// un-leased run (Run: M5's overhaul and skill take-over) and the stop are K4's. The watch is in Actuator.Watch.cs.
using Barotrauma;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The executor's actuator (SPEC-2.22.2 §2.7): starts a granted lease's objective from its kind's <see cref="Actuation"/>
    /// (vanilla's objective first), labels it, binds it to the lease, watches it once a second (Actuator.Watch.cs) and ends
    /// the lease with a cause; when the lease ends (whoever ends it) the objective is stopped and removed at the safe point
    /// and the failure memory remembers the cause (Cooldowns). An un-leased run (<see cref="Run"/>) is the same objective with
    /// a fixed priority and no lease (the overhaul, the skill take-over). Board layer: names no feature.
    /// </summary>
    internal static partial class Actuator
    {
        /// <summary>A kind whose Make failed (threw or gave nothing) this many times in a row is handed to vanilla for the round (2.22.9 D-9.7).</summary>
        public const int StrikesToFallBack = 3;

        /// <summary>One objective the actuator runs.</summary>
        internal sealed class ActRun
        {
            /// <summary>The lease it carries out (null: an un-leased run).</summary>
            public BoardLease Lease;
            /// <summary>The bot.</summary>
            public Character Bot;
            /// <summary>The bot's objective manager.</summary>
            public AIObjectiveManager Manager;
            /// <summary>How it is carried out.</summary>
            public Actuation Act;
            /// <summary>The objective (vanilla's, or CWP's).</summary>
            public AIObjective Objective;
            /// <summary>The report's group ("損管", "工作", "整修"…).</summary>
            public string Group;
            /// <summary>What it is, for the lines.</summary>
            public string What;
            /// <summary>An un-leased run's priority (null: the lease's band through Executor.Adjust).</summary>
            public Func<float> Priority;
            /// <summary>When it started.</summary>
            public double StartedAt;
            /// <summary>Since when the bot has been working on site (NaN: not on site).</summary>
            public double OnSiteAt = double.NaN;
            /// <summary>The best progress measured (NaN: none yet).</summary>
            public float Best = float.NaN;
            /// <summary>When the progress last improved by the actuation's MinStep.</summary>
            public double BestAt;
            /// <summary>Since when the risk has been above its abort line (NaN: it isn't).</summary>
            public double RiskSince = double.NaN;
            /// <summary>Stopped (forgotten at the next watch).</summary>
            public bool Stopped;
            /// <summary>How it ended (for the report).</summary>
            public EndCause Cause;
            /// <summary>
            /// 2.22.7 recheck 3 (r3a-2): ended by its actuation's own Abort for the feature's time limit (Actuation.AbortTimedOut):
            /// a failure. Any other Abort (peace over, a recall, the site hostile) is the bot called away.
            /// </summary>
            public bool AbortTimedOut;
            /// <summary>
            /// 2.22.7 recheck 3 (r3a-1): the cause the watch ended the run's lease with, kept whatever &lt;HandoverFixes endcause&gt;
            /// says (off: the lease's cause, and so <see cref="Cause"/>, stays Unknown). Unknown: the watch didn't end it.
            /// </summary>
            public EndCause Meant;
            /// <summary>An un-leased run its owner let go while in hand: it finishes, and stops once it isn't current any more.</summary>
            public bool Finishing;
        }

        /// <summary>The runs under way (and the stopped ones until the next watch).</summary>
        private static readonly List<ActRun> runs = new List<ActRun>();
        /// <summary>The runs by their objective.</summary>
        private static readonly Dictionary<AIObjective, ActRun> byObjective = new Dictionary<AIObjective, ActRun>();
        /// <summary>The runs by their lease.</summary>
        private static readonly Dictionary<BoardLease, ActRun> byLease = new Dictionary<BoardLease, ActRun>();
        /// <summary>Make failures in a row per kind.</summary>
        private static readonly Dictionary<WorkKind, int> misses = new Dictionary<WorkKind, int>();
        /// <summary>Runs a new objective replaced (reused by Begin).</summary>
        private static readonly List<ActRun> replaced = new List<ActRun>();

        /// <summary>
        /// Starts the lease's actuation when its kind has an Act and Act gives one (called from the kind's wrapped OnGrant at the
        /// safe point, Executor.Define); true: started, the kind's own OnGrant is not run. False: no Act now, or Make failed (the
        /// third failure in a row isolates the kind for the round: WorkBoard.Isolate, vanilla does that work; 2.22.9 D-9.7).
        /// </summary>
        public static bool Start(BoardLease lease, AIObjectiveManager manager)
        {
            if (lease == null || !lease.Live || lease.Bot == null || manager == null) { return false; }
            var kind = lease.Kind;
            var spec = Executor.Spec(kind);
            if (spec.Act == null || WorkBoard.StruckOut(kind)) { return false; }
            Actuation act;
            AIObjective objective;
            try
            {
                act = spec.Act(lease);
                if (act == null) { return false; }
                objective = act.Make?.Invoke(lease, manager);
            }
            catch (Exception e)
            {
                Miss(kind, e.Message);
                return false;
            }
            if (objective == null)
            {
                Miss(kind, "Make 沒有給目標");
                return false;
            }
            misses.Remove(kind);
            var run = Begin(lease, lease.Bot, manager, act, objective, kind == WorkKind.Job ? BoardJobs.GroupOf(lease) : GroupOf(kind), lease.Label, null);
            if (run == null) { return false; }
            Executor.Bind(lease, objective);
            WorkBoard.Rerank(lease.Bot);
            return true;
        }

        /// <summary>
        /// An un-leased run (M5: the overhaul, the skill take-over): the actuation's objective with a fixed priority, the same
        /// labels and watch, no lease and no failure memory. Its callbacks get a null lease. Null: nothing was started.
        /// </summary>
        public static AIObjective Run(Character bot, Actuation act, Func<float> priority, string group, string what)
        {
            var manager = (bot?.AIController as HumanAIController)?.ObjectiveManager;
            if (manager == null || act?.Make == null) { return null; }
            AIObjective objective;
            try { objective = act.Make(null, manager); }
            catch (Exception e)
            {
                Log.Problem(LogArea.Board, $"[CWP 執行器] {group}：{bot.Name} 的 {what} 建不起來（{e.Message}）");
                return null;
            }
            if (objective == null) { return null; }
            var run = Begin(null, bot, manager, act, objective, group, what, priority);
            if (run == null) { return null; }
            WorkBoard.Rerank(bot);
            return objective;
        }

        /// <summary>The objective is one the actuator runs (for Executor.CwpOwned).</summary>
        public static bool Owns(AIObjective objective) => objective != null && byObjective.Count > 0 && byObjective.ContainsKey(objective);

        /// <summary>The live run of a lease (null: it isn't actuated).</summary>
        internal static ActRun Of(BoardLease lease) => lease != null && byLease.TryGetValue(lease, out var run) && !run.Stopped ? run : null;

        /// <summary>The bot's actuated objective of a leased kind (null: none): Dispatch's presence and duty objective.</summary>
        internal static AIObjective ObjectiveOf(Character bot, WorkKind kind)
        {
            foreach (var run in runs)
            {
                if (!run.Stopped && run.Bot == bot && run.Lease != null && run.Lease.Kind == kind) { return run.Objective; }
            }
            return null;
        }

        /// <summary>
        /// Another bot's run is repairing <paramref name="item"/> (an actuated repair duty, the overhaul, a take-over): vanilla's
        /// repair loops don't see a top-level repair (AIObjectiveRepairItems.IsItemRepairedByAnother, ds 89693, looks only at
        /// the loops' own sub-objectives), so RepairRules keeps the device off the others' loops instead.
        /// </summary>
        internal static bool Repairing(Item item, Character except)
        {
            if (item == null || byObjective.Count == 0) { return false; }
            foreach (var run in runs)
            {
                if (!run.Stopped && run.Bot != except && run.Objective is AIObjectiveRepairItem r && r.Item == item) { return true; }
            }
            return false;
        }

        /// <summary>
        /// An un-leased run's priority (PriorityRules, after the 2.20.7 rules and the executor): true with the run's fixed value
        /// while vanilla's own value is above 0 (a value vanilla set to 0, e.g. someone else repairing it, stays 0).
        /// </summary>
        internal static bool FixedPriority(AIObjective objective, float vanilla, out float priority)
        {
            priority = vanilla;
            if (vanilla <= 0f || byObjective.Count == 0 || !byObjective.TryGetValue(objective, out var run) || run.Priority == null || run.Stopped) { return false; }
            priority = run.Priority();
            return !float.IsNaN(priority);
        }

        /// <summary>
        /// Stops an un-leased run now (its owner let it go). <paramref name="stopHands"/> false leaves one the bot is working at
        /// on site to finish (the watch ends it when it completes). A leased run is stopped by its lease's end. 2.22.7 recheck 2
        /// (r2a-5): <paramref name="cause"/> how it is recorded (Handed: let go; Stalled: the owner's timeout, a legacy claim's lapse).
        /// </summary>
        internal static void Cancel(AIObjective objective, bool stopHands, string why, EndCause cause = EndCause.Handed)
        {
            if (objective == null || !byObjective.TryGetValue(objective, out var run) || run.Lease != null || run.Stopped) { return; }
            if (!stopHands && Executor.InCurrent(run.Bot, objective) && objective.CurrentSubObjective is not AIObjectiveGoTo)
            {
                run.Finishing = true;
                return;
            }
            Stop(run, cause, why);
        }

        /// <summary>
        /// The kind's lease ended (the wrapped OnEnd, at the safe point; whoever ended it): the run stops, its objective is
        /// removed, and the failure memory remembers the cause (Cooldowns).
        /// </summary>
        internal static void Ended(BoardLease lease, LeaseEnd end, string why)
        {
            if (lease == null || !byLease.TryGetValue(lease, out var run) || run.Stopped) { return; }
            var cause = lease.EndCause;
            Stop(run, cause, why);
            if (lease.Bot != null) { FailMemory.Note(lease.Bot, lease.Key, cause, Timing.TotalTime, why); }
        }

        /// <summary>Labels the objective, adds it to the bot's list and records the run (null: vanilla didn't keep it).</summary>
        private static ActRun Begin(BoardLease lease, Character bot, AIObjectiveManager manager, Actuation act, AIObjective objective, string group, string what,
            Func<float> priority)
        {
            // 2.22.7 review (jobs-1): an objective the trip table refused (another job's of its type kept) is never added here.
            if (Executor.Trips.WasRefused(objective) && !manager.Objectives.Contains(objective)) { return null; }
            Labels.Apply(objective, act.Label, act.Option);
            if (!manager.Objectives.Contains(objective))
            {
                // 2.22.7 review (jobs-10): a plain trip of the table this add drops is a silent replacement (self-check 執行器 (b)).
                Executor.Trips.BeforeActuatedAdd(manager, objective);
                manager.AddObjective(objective);
                Executor.Trips.AfterActuatedAdd(manager, objective);
            }
            if (!manager.Objectives.Contains(objective)) { return null; }
            // Vanilla keeps one objective per type for most types (AIObjectiveManager.AddObjective, Ref R78): one this replaced has
            // stopped (its cleanup not run: it would let go of what the new one may be doing). 2.22.2 review fix: its lease ends
            // too (it stayed live with no objective until its presence lapsed).
            foreach (var other in runs)
            {
                if (!other.Stopped && other.Bot == bot && other.Objective != objective && other.Objective.GetType() == objective.GetType() &&
                    !manager.Objectives.Contains(other.Objective))
                {
                    other.Stopped = true;
                    other.Cause = EndCause.Outranked;
                    replaced.Add(other);
                }
            }
            foreach (var other in replaced)
            {
                if (other.Lease != null && other.Lease.Live) { End(other, LeaseEnd.Expired, EndCause.Outranked, "被同類的新目標換掉"); }
            }
            replaced.Clear();
            double now = Timing.TotalTime;
            var run = new ActRun
            {
                Lease = lease, Bot = bot, Manager = manager, Act = act, Objective = objective, Group = group, What = what, Priority = priority,
                StartedAt = now, BestAt = now,
            };
            runs.Add(run);
            byObjective[objective] = run;
            if (lease != null) { byLease[lease] = run; }
            Count(group, Started);
            return run;
        }

        /// <summary>Stops a run: its cleanup (the repair or weld in hand let go), the objective out of the bot's list.</summary>
        private static void Stop(ActRun run, EndCause cause, string why)
        {
            if (run.Stopped) { return; }
            run.Stopped = true;
            run.Cause = cause;
            var o = run.Objective;
            try { run.Act.OnStop?.Invoke(run.Lease, o); }
            catch (Exception e) { Log.Problem(LogArea.Board, $"[CWP 執行器] {run.Group}：{run.What} 收尾出錯（{e.Message}）"); }
            if (o != null && !o.IsCompleted && run.Manager != null && run.Manager.Objectives.Contains(o))
            {
                o.Abandon = true;
                // 2.22.2 review (runtime-11): taken out of the list at the bot's safe point (WorkBoard.Apply, the SortObjectives
                // prefix), not here: Watch runs from WorldState.Refreshed, which can fire inside vanilla's own objective loops.
                var manager = run.Manager;
                WorkBoard.Defer(run.Bot, () =>
                {
                    if (!manager.Objectives.Remove(o)) { return; }
                    WorkBoard.Rerank(run.Bot);
                });
            }
            Count(run.Group, Outcome(cause));
            if (cause is not (EndCause.Done or EndCause.Handed or EndCause.Unknown))
            {
                Journal.Note(Journal.Board, $"執行器：{run.Bot?.Name} 的 {run.What} 停下（{EndCauses.Words(cause)}{(string.IsNullOrEmpty(why) ? "" : $"：{why}")}）");
            }
        }

        /// <summary>
        /// A Make failure for a kind; the third in a row isolates the kind for the round (2.22.9 K1, §3.1, D-9.7: no old path is
        /// left; WorkBoard.Isolate ends its leases and says so once, and vanilla's own objectives do the work).
        /// </summary>
        private static void Miss(WorkKind kind, string why)
        {
            misses.TryGetValue(kind, out int n);
            misses[kind] = ++n;
            if (n < StrikesToFallBack || WorkBoard.StruckOut(kind)) { return; }
            Count(GroupOf(kind), FellBack);
            Log.Problem(LogArea.Board, $"[CWP 執行器] {WorkKinds.Label(kind)} 交給原版（連續 {n} 次建不起原版目標：{why}）");
            WorkBoard.Isolate(kind, $"{n} 次建不起原版目標：{why}");
        }

        /// <summary>
        /// A repair in hand let go (an actuation's OnStop): each of the item's repairables the bot is fixing stops
        /// (Repairable.StopRepairing, as vanilla's own abandon does, ds 89186), and the item is deselected.
        /// </summary>
        internal static void LetGo(Character bot, Item item)
        {
            if (bot == null || item == null) { return; }
            foreach (var r in item.Repairables)
            {
                if (r.CurrentFixer == bot) { r.StopRepairing(bot); }
            }
            if (bot.SelectedItem == item) { bot.SelectedItem = null; }
        }

        /// <summary>
        /// Transitional (2.22.9 K1): the kind is isolated for the round (WorkBoard.StruckOut; IsOn is already false then). Read
        /// only by K2/K4 owners until their merges drop it; deleted at the K1 merge once LINT R36 shows no caller (NOTES-K1).
        /// </summary>
        internal static bool FellBackFor(WorkKind kind) => WorkBoard.StruckOut(kind);

        /// <summary>The report's group of a leased kind.</summary>
        private static string GroupOf(WorkKind kind) => kind == WorkKind.DamageDuty ? DamageGroup : WorkKinds.Label(kind);

        /// <summary>The module: the round reset of the actuator, the failure memory and the board's jobs.</summary>
        internal static Module Register() => new Module("執行器")
        {
            Reset = () => { Reset(); FailMemory.Reset(); Labels.Reset(); BoardJobs.Reset(); RoundReset?.Invoke(); },
        };

        /// <summary>The features' round resets that ride on this module (App connects them: the checklist, salvage, the misses).</summary>
        internal static Action RoundReset;

        /// <summary>Round start: forgets every run, the strikes and the counts.</summary>
        public static void Reset()
        {
            runs.Clear();
            byObjective.Clear();
            byLease.Clear();
            misses.Clear();
            ResetWatch();
        }
    }
}
