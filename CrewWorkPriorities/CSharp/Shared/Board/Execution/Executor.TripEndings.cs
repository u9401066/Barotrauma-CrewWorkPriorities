// 2.22.7 C0 (SPEC-2.22.7 §3.8, W2): Work/Scheduling/Managed.Endings.cs moved here unchanged (ManagedEnding -> TripEnding,
// ManagedEnd -> TripEnd in Domain/Scheduling/TripEnd.cs). K2: TripEnd maps to EndCause (EndCauses.Of) for BoardJobs' legacy
// ends; every recorded ending is counted (CountEnding: the silent replacements and the placing failures, Executor.TripGuard.cs).
using Barotrauma;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;

namespace CrewWorkPriorities
{
    /// <summary>When and why a managed objective ended, and what took over.</summary>
    internal sealed class TripEnding
    {
        /// <summary>How it ended.</summary>
        public TripEnd End;
        /// <summary>What took over or why (an objective in words, a condition), when known.</summary>
        public string By;
        /// <summary>Game seconds it was recorded.</summary>
        public double At;
        /// <summary>The trip in words (<see cref="TripInfo.Describe"/>) and its priority.</summary>
        public string Trip;
        /// <summary>The trip's recorded priority.</summary>
        public float Priority;
        /// <summary>Game seconds the trip started.</summary>
        public double Started;

        /// <summary>Taken away for something else, not a failure of its own: no penalty, try again later.</summary>
        public bool Interrupted => End is TripEnd.Replaced or TripEnd.Pruned or TripEnd.Preempted or TripEnd.Removed;

        /// <summary>The ending in the crew's words.</summary>
        public string Describe()
        {
            string what = End switch
            {
                TripEnd.Running => "還在做",
                TripEnd.Completed => "完成",
                TripEnd.Abandoned => "自己放棄",
                TripEnd.Replaced => "被同類的差事換掉",
                TripEnd.Pruned => "條件不再成立",
                TripEnd.Preempted => "被更急的事搶先",
                TripEnd.TimedOut => "做太久",
                _ => "被拿掉"
            };
            return By == null ? what : $"{what}（{By}）";
        }
    }

    /// <summary>The trip table's endings (2.22.7 W2: the former Managed.Endings).</summary>
    internal static partial class Executor
    {
        /// <summary>
        /// Why each managed objective ended (2.20.7): completed, abandoned, replaced by a new one of its type, pruned, preempted
        /// by something more urgent, removed, or timed out, and what took over. Features that judged a trip by "it's gone and
        /// the item is still on the bot" (tidying, the floor sweep, reshelving) ask <see cref="EndOf"/> instead, so being
        /// called away is no longer counted as "no cabinet". The trace (cwp_trace) prints one line per ending.
        /// </summary>
        internal static partial class Trips
        {
            /// <summary>A tracked trip still on a bot's list.</summary>
            private sealed class Live
            {
                /// <summary>The objective.</summary>
                public AIObjective Objective;
                /// <summary>Its record.</summary>
                public TripInfo Info;
                /// <summary>The bot.</summary>
                public Character Bot;
                /// <summary>Game seconds it started.</summary>
                public double Started;
            }

            private static readonly ConditionalWeakTable<AIObjective, TripEnding> endings = new ConditionalWeakTable<AIObjective, TripEnding>();
            private static readonly Dictionary<AIObjectiveManager, List<Live>> live = new Dictionary<AIObjectiveManager, List<Live>>();
            /// <summary>Endings not yet printed by the trace, per bot (kept only while the trace is on).</summary>
            private static readonly List<(Character Bot, TripEnding Ending)> unseen = new List<(Character, TripEnding)>();
            private static readonly TripEnding Running = new TripEnding { End = TripEnd.Running };
            private const int UnseenMax = 64;

            /// <summary>A new round: nothing of the last one is tracked (from the trace module's reset).</summary>
            internal static void ResetEndings()
            {
                live.Clear();
                unseen.Clear();
                ResetGuard();
            }

            /// <summary>Starts tracking a managed objective; the ones vanilla is about to drop for it are recorded as replaced.</summary>
            private static void Track(AIObjectiveManager manager, AIObjective objective, TripInfo info, bool guarded)
            {
                if (manager == null || objective == null) { return; }
                Sweep(manager);
                var type = objective.GetType();
                // Vanilla's AddObjective: of a type that allows several, only the first one that is a duplicate; else all of the type.
                var dropped = objective.AllowMultipleInstances
                    ? manager.Objectives.Where(o => o != objective && o.GetType() == type).Take(1).Where(o => o.IsDuplicate(objective))
                    : manager.Objectives.Where(o => o != objective && o.GetType() == type);
                // 2.22.7 (K2): under the guard what is still dropped was outranked openly (Add refused the rest): preempted.
                foreach (var old in dropped.ToList()) { Mark(old, guarded ? TripEnd.Preempted : TripEnd.Replaced, info.Describe()); }
                if (!live.TryGetValue(manager, out var list))
                {
                    list = new List<Live>();
                    live[manager] = list;
                }
                if (list.Any(l => l.Objective == objective)) { return; }
                var bot = manager.HumanAIController?.Character;
                list.Add(new Live { Objective = objective, Info = info, Bot = bot, Started = Timing.TotalTime });
                objective.Completed += () => Mark(objective, TripEnd.Completed, null);
                objective.Abandoned += () => MarkAbandoned(objective);
            }

            /// <summary>
            /// 2.22.7 review (jobs-2): an abandoned trip. Stopped by the actuator for something else (an outranking, a player's
            /// order, a reflex, a hand-over, a rule, the bot unfit or never there, the work done, the board's revoke) it was taken
            /// away, not given up: recorded as preempted, no TaskFailed for the bot's mind. 2.22.7 recheck 2 (r2a-1): a stall is
            /// timed out, a failure stays abandoned, so the features keep their back-offs. Recheck 3: an Abort is the bot called
            /// away (peace over, a recall, the site hostile) unless the feature says it is its time limit (r3a-2,
            /// Actuation.AbortTimedOut: timed out); an Unknown cause (&lt;HandoverFixes endcause&gt; off and the board ended the lease)
            /// is taken away too (r3a-1). Only those failures and the bot's own abandon count as failures.
            /// </summary>
            private static void MarkAbandoned(AIObjective objective)
            {
                if (!StopOf(objective, out var cause, out bool timedOut)) { Mark(objective, TripEnd.Abandoned, null); }
                else if (cause == EndCause.Stalled) { Mark(objective, TripEnd.TimedOut, "沒有進展"); }
                else if (timedOut) { Mark(objective, TripEnd.TimedOut, "超過時限"); }
                else if (cause is EndCause.Failed or EndCause.Unreachable) { Mark(objective, TripEnd.Abandoned, null); }
                else { Mark(objective, TripEnd.Preempted, "工作板收回"); }
            }

            /// <summary>Records how a managed objective ended (the first record stands).</summary>
            private static void Mark(AIObjective objective, TripEnd end, string by)
            {
                if (objective == null || !table.TryGetValue(objective, out var info) || endings.TryGetValue(objective, out _)) { return; }
                var entry = FindLive(objective);
                var ending = new TripEnding { End = end, By = by, At = Timing.TotalTime, Trip = info.Describe(), Priority = info.Priority, Started = entry?.Started ?? Timing.TotalTime };
                endings.Add(objective, ending);
                // 2.22.7 (K2): self-check 執行器 (b) and (c), the round's tally (Executor.TripGuard.cs).
                CountEnding(objective, info, end);
                // 2.21.0 minds: the bot's own trip done or failed (being called away is neither).
                if (end == TripEnd.Completed) { Minds.Feel(entry?.Bot, MindEvent.TaskDone); }
                else if (end is TripEnd.Abandoned or TripEnd.TimedOut) { Minds.Feel(entry?.Bot, MindEvent.TaskFailed); }
                if (Config.Trace && entry?.Bot != null)
                {
                    if (unseen.Count >= UnseenMax) { unseen.RemoveAt(0); }
                    unseen.Add((entry.Bot, ending));
                }
            }

            /// <summary>The tracked entry of an objective (null: none).</summary>
            private static Live FindLive(AIObjective objective)
            {
                foreach (var list in live.Values)
                {
                    foreach (var l in list)
                    {
                        if (l.Objective == objective) { return l; }
                    }
                }
                return null;
            }

            /// <summary>
            /// A feature takes its own managed objective off the bot and says why (a timeout, its target gone): recorded first,
            /// so <see cref="EndOf"/> doesn't guess.
            /// </summary>
            public static void Drop(AIObjectiveManager manager, AIObjective objective, TripEnd end, string by)
            {
                if (objective == null) { return; }
                Mark(objective, end, by);
                manager?.Objectives.Remove(objective);
            }

            /// <summary>
            /// How a managed objective ended: <see cref="TripEnd.Running"/> while it is still on <paramref name="manager"/>'s
            /// list; otherwise what was recorded, or worked out now (completed, abandoned, replaced by one of its type still
            /// there, preempted when what runs now ranks higher, else removed) and recorded. Null for an objective CWP didn't make.
            /// </summary>
            public static TripEnding EndOf(AIObjective objective, AIObjectiveManager manager)
            {
                if (objective == null) { return null; }
                if (endings.TryGetValue(objective, out var ending)) { return ending; }
                if (manager != null && manager.Objectives.Contains(objective)) { return Running; }
                if (!table.TryGetValue(objective, out var info)) { return null; }
                if (objective.IsCompleted) { Mark(objective, TripEnd.Completed, null); }
                else if (objective.Abandon) { MarkAbandoned(objective); }
                else if (manager?.Objectives.FirstOrDefault(o => o != objective && o.GetType() == objective.GetType()) is AIObjective same)
                {
                    Mark(objective, TripEnd.Replaced, Describe(same));
                }
                else if (manager?.CurrentObjective is AIObjective current && current != objective && current.Priority > PriorityFor(info))
                {
                    Mark(objective, TripEnd.Preempted, $"{Describe(current)} p={current.Priority:0.#}");
                }
                else
                {
                    Mark(objective, TripEnd.Removed, manager?.CurrentObjective is AIObjective now ? $"現在做 {Describe(now)}" : null);
                }
                return endings.TryGetValue(objective, out ending) ? ending : null;
            }

            /// <summary>Records the endings of this bot's tracked objectives that left its list; called when a trip is added and by the trace.</summary>
            public static void Sweep(AIObjectiveManager manager)
            {
                if (manager == null || !live.TryGetValue(manager, out var list)) { return; }
                for (int i = list.Count - 1; i >= 0; i--)
                {
                    var l = list[i];
                    if (manager.Objectives.Contains(l.Objective) && l.Bot is { Removed: false }) { continue; }
                    EndOf(l.Objective, manager);
                    list.RemoveAt(i);
                }
                if (list.Count == 0) { live.Remove(manager); }
            }

            /// <summary>The endings the trace hasn't printed yet for this bot (taken off the queue).</summary>
            public static List<TripEnding> TakeEndings(Character bot)
            {
                var result = new List<TripEnding>();
                for (int i = 0; i < unseen.Count; i++)
                {
                    if (unseen[i].Bot != bot) { continue; }
                    result.Add(unseen[i].Ending);
                    unseen.RemoveAt(i--);
                }
                return result;
            }
        }
    }
}
