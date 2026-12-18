// 2.22.7 K2 (SPEC-2.22.7 §3.8 W2, §10.3 執行器). The no-silent-replace rule at Executor.Trips.Add and the executor's
// self-check readings. Vanilla keeps one objective per type (AIObjectiveManager.AddObjective removes every other objective of
// the same runtime type unless AllowMultipleInstances, then only the first duplicate: official AIObjectiveManager.cs:119-131
// @ v1.15.40.0, ds 87264, V1), so a CWP trip added for one job silently took a live one of its type from another job. With
// <BoardFixes jobswave2> (read at round start) a trip that would drop a live CWP objective (a trip of the table or an actuator
// run, not yet ended) of another job that ranks at least as high is refused (EndCause.Outranked); one that outranks it takes
// over openly (recorded as preempted). Counted per round: refusals, silent replacements of actuated objectives (self-check
// 執行器 (b)) and placing failures (a stow, return or stock trip that vanilla abandoned: AIObjectiveMoveItem drops the item when
// it fails unless DropIfFails is false, ds 88124/88266, V4; self-check 執行器 (c) against the last round's count + 2).
using Barotrauma;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>The executor's trip guard (2.22.7 §3.8) and its self-check readings.</summary>
    internal static partial class Executor
    {
        /// <summary>The trip table's no-silent-replace rule and counters.</summary>
        internal static partial class Trips
        {
            /// <summary>The same refusal line for the same bot at most this often (game seconds).</summary>
            private const double RefuseLineEvery = 30.0;
            /// <summary>When a refusal line was last printed per bot id.</summary>
            private static readonly Dictionary<ushort, double> refuseSaid = new Dictionary<ushort, double>();

            /// <summary>Trips refused this round (another job's objective of the type kept).</summary>
            internal static int Refused { get; private set; }
            /// <summary>Actuated CWP objectives (a board or legacy run's) replaced by one of their type this round (self-check 執行器 (b)).</summary>
            internal static int SilentReplaced { get; private set; }
            /// <summary>Placing trips (stow, return, stock) vanilla abandoned this round (the tally's 執行器：放置失敗).</summary>
            internal static int PlaceFailures { get; private set; }
            /// <summary>The last round's placing failures (-1: no round yet this session): self-check 執行器 (c)'s baseline.</summary>
            internal static int PlaceFailuresLast { get; private set; } = -1;

            /// <summary>A round has started this session (the first one has no baseline).</summary>
            private static bool roundSeen;

            /// <summary>The guard is on: &lt;BoardFixes jobswave2&gt; as read at round start.</summary>
            internal static bool Guarded => BoardJobs.Wave2Switch;

            /// <summary>
            /// The live CWP objective of another job that <paramref name="objective"/> would make vanilla drop and that ranks at
            /// least as high as <paramref name="info"/> (null: none; the add may go on). Walks the bot's list once; no allocation.
            /// </summary>
            private static AIObjective Blocker(AIObjectiveManager manager, AIObjective objective, TripInfo info)
            {
                if (manager == null || objective == null || info == null) { return null; }
                var type = objective.GetType();
                bool firstOnly = objective.AllowMultipleInstances;
                foreach (var o in manager.Objectives)
                {
                    if (o == objective || o.GetType() != type) { continue; }
                    // A type that allows several: vanilla drops only the first of the type, and only when it is a duplicate.
                    bool dropped = !firstOnly || o.IsDuplicate(objective);
                    if (dropped && LiveOther(o, info, out float rank) && info.Priority <= rank) { return o; }
                    if (firstOnly) { return null; }
                }
                return null;
            }

            /// <summary>
            /// <paramref name="o"/> is a live CWP objective of another job (not the same trip again: same kind and label), with the
            /// rank it holds now: a trip's recorded priority (PriorityFor), an actuated one's own.
            /// </summary>
            private static bool LiveOther(AIObjective o, TripInfo info, out float rank)
            {
                rank = 0f;
                if (o.Abandon || o.IsCompleted) { return false; }
                if (table.TryGetValue(o, out var other))
                {
                    if (endings.TryGetValue(o, out _) || (other.Kind == info.Kind && other.Label == info.Label)) { return false; }
                    rank = PriorityFor(other);
                    return true;
                }
                if (!Actuator.Owns(o)) { return false; }
                rank = o.Priority;
                return true;
            }

            /// <summary>A refused trip: recorded (preempted: no penalty, the feature retries), counted, said once per 30 s per bot.</summary>
            private static void Refuse(AIObjectiveManager manager, AIObjective objective, TripInfo info, AIObjective keep)
            {
                table.Remove(objective);
                table.Add(objective, info);
                Mark(objective, TripEnd.Preempted, $"{Describe(keep)} 還在做");
                Refused++;
                Audit.Count("執行器", "拒絕取代");
                var bot = manager.HumanAIController?.Character;
                double now = Timing.TotalTime;
                if (bot == null || (refuseSaid.TryGetValue(bot.ID, out double said) && now - said < RefuseLineEvery)) { return; }
                refuseSaid[bot.ID] = now;
                Log.Problem(LogArea.Board, $"[CWP 執行器] {bot.Name} 的 {Describe(keep)} 被同類目標取代（{info.Describe()}）→ 拒絕（Outranked）");
            }

            /// <summary>An ending was recorded: a silent replacement of an actuated objective, a placing trip abandoned.</summary>
            private static void CountEnding(AIObjective objective, TripInfo info, TripEnd end)
            {
                if (end == TripEnd.Replaced && Actuator.Owns(objective))
                {
                    SilentReplaced++;
                    Audit.Count("執行器", "被同類取代");
                }
                else if (end == TripEnd.Abandoned && info.Kind is GearKind.Stow or GearKind.Return or GearKind.Stock && !StoppedByActuator(objective))
                {
                    PlaceFailures++;
                    Audit.Count("執行器", "放置失敗");
                }
            }

            /// <summary>
            /// The actuator stopped the objective's run itself (an abort, a lease's end: Actuator.Stop marks the run before it
            /// sets Abandon, which fires the objective's Abandoned): a decision, not a placing failure.
            /// </summary>
            private static bool StoppedByActuator(AIObjective objective)
            {
                var runs = Actuator.Runs;
                for (int i = 0; i < runs.Count; i++)
                {
                    if (runs[i].Objective == objective) { return runs[i].Stopped; }
                }
                return false;
            }

            /// <summary>
            /// Self-check 執行器 (a): what is tracked outside the one trip table, in words (null: nothing): a type of the former
            /// second table (Work/Scheduling/Managed*) still in the assembly, or a wave-2 job's live objective missing from the table.
            /// </summary>
            internal static string OutsideTable(IReadOnlyList<AIObjective> jobObjectives)
            {
                var asm = typeof(Executor).Assembly;
                foreach (string name in LeftoverTypes)
                {
                    if (asm.GetType("CrewWorkPriorities." + name) != null) { return name; }
                }
                if (jobObjectives == null) { return null; }
                foreach (var o in jobObjectives)
                {
                    if (o != null && !o.Abandon && !o.IsCompleted && !table.TryGetValue(o, out _)) { return Describe(o); }
                }
                return null;
            }

            /// <summary>The former second table's type names (2.22.7 C0 moved them here).</summary>
            private static readonly string[] LeftoverTypes = { "Managed", "ManagedInfo", "ManagedEnd", "ManagedEnding" };

            /// <summary>Self-check 執行器 (c): the placing failures this round within the last round's count + 2 (no last round: true).</summary>
            internal static bool PlaceFailuresWithin() => PlaceFailuresLast < 0 || PlaceFailures <= PlaceFailuresLast + 2;

            /// <summary>Round start (ResetEndings): the counters start again, the placing failures kept as the next baseline.</summary>
            private static void ResetGuard()
            {
                if (roundSeen) { PlaceFailuresLast = PlaceFailures; }
                roundSeen = true;
                Refused = 0;
                SilentReplaced = 0;
                PlaceFailures = 0;
                refuseSaid.Clear();
            }
        }
    }
}
