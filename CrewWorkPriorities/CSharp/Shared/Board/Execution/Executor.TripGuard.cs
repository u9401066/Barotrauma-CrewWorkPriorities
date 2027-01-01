// 2.22.7 K2 (SPEC-2.22.7 §3.8 W2, §10.3 執行器). The no-silent-replace rule at Executor.Trips.Add and the executor's
// self-check readings. Vanilla keeps one objective per type (AIObjectiveManager.AddObjective removes every other objective of
// the same runtime type unless AllowMultipleInstances, then only the first duplicate: official AIObjectiveManager.cs:108-132
// @ v1.15.40.0, Ref R78, V1), so a CWP trip added for one job silently took a live one of its type from another job. With
// <BoardFixes jobswave2> (read at round start) a trip that would drop a live CWP objective (a trip of the table or an actuator
// run, not yet ended) of another job that ranks at least as high is refused (EndCause.Outranked); one that outranks it takes
// over openly (recorded as preempted). Counted per round: refusals, silent replacements of actuated objectives (self-check
// 執行器 (b)) and placing failures (a stow, return or stock trip that vanilla abandoned: AIObjectiveMoveItem drops the item when
// it fails unless DropIfFails is false, AIObjectiveMoveItem.cs :40, :172, Ref R96, V4; self-check 執行器 (c) against the last round's count, scaled to the round's length, + 2).
using Barotrauma;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace CrewWorkPriorities
{
    /// <summary>The executor's trip guard (2.22.7 §3.8) and its self-check readings.</summary>
    internal static partial class Executor
    {
        /// <summary>
        /// The thing an objective brings somewhere, and where to: a move (vanilla's, ours, the ammo keeper's) or only its second half, putting
        /// it in (a weapon going back to its cabinet). (null, null) for anything else; no place named: null.
        /// </summary>
        internal static (Item Thing, Barotrauma.Items.Components.ItemContainer To) CarryOf(AIObjective o) => o switch
        {
            AIObjectiveMoveItem move => (move.TargetItem, move.TargetContainer),
            AIObjectiveContainItem contain => (contain.item ?? contain.ItemToContain, contain.container),
            _ => (null, null)
        };

        /// <summary>A canceled move may already have delivered to the exact inventory another hand was filling.</summary>
        internal static bool Delivered(Item thing, Barotrauma.Items.Components.ItemContainer destination) =>
            thing != null && !thing.Removed && destination?.Inventory != null && thing.ParentInventory == destination.Inventory;

        /// <summary>The trip table's no-silent-replace rule and counters.</summary>
        internal static partial class Trips
        {
            /// <summary>The same refusal line for the same bot at most this often (game seconds).</summary>
            private const double RefuseLineEvery = 30.0;
            /// <summary>When a refusal line was last printed per bot id.</summary>
            private static Dictionary<ushort, double> refuseSaid => Mine.refuseSaid;

            /// <summary>Trips added this round: whoever keeps a list of what the bots are carrying reads it anew when this moved (2.26.0, Storage.Arriving).</summary>
            internal static int Added { get => Mine.Added; private set => Mine.Added = value; }
            /// <summary>Trips refused this round (another job's objective of the type kept).</summary>
            internal static int Refused { get => Mine.Refused; private set => Mine.Refused = value; }
            /// <summary>Actuated CWP objectives (a board or legacy run's) replaced by one of their type this round (self-check 執行器 (b)).</summary>
            internal static int SilentReplaced { get => Mine.SilentReplaced; private set => Mine.SilentReplaced = value; }
            /// <summary>Placing trips (stow, return, stock) vanilla abandoned this round (the tally's 執行器：放置失敗).</summary>
            internal static int PlaceFailures { get => Mine.PlaceFailures; private set => Mine.PlaceFailures = value; }
            /// <summary>The last round's placing failures (-1: no round yet this session): self-check 執行器 (c)'s baseline.</summary>
            internal static int PlaceFailuresLast { get => Lasting.PlaceFailuresLast; private set => Lasting.PlaceFailuresLast = value; }

            /// <summary>A round has started this session (the first one has no baseline).</summary>
            private static ref bool roundSeen => ref Lasting.roundSeen;

            /// <summary>
            /// The guard is on: &lt;BoardFixes jobswave2&gt; as read at round start (2.22.9 K1: cwp_board legacy is retired, so
            /// only the kept switch decides; 2.22.10 decides jobswave2 itself).
            /// </summary>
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
            /// A new trip of this type and rank would be refused now: the bot is on another job's that ranks as high (the guard's own test,
            /// for a type of which vanilla keeps one). 2.26.1: asked before the trip is offered; at a round's start the board granted the
            /// standing weapon every second or two to bots that were still restocking, and each grant was refused.
            /// </summary>
            internal static bool Kept<T>(AIObjectiveManager manager, float priority) where T : AIObjective
            {
                if (!Guarded || manager == null) { return false; }
                foreach (var o in manager.Objectives)
                {
                    if (o.GetType() == typeof(T) && LiveOther(o, null, out float rank) && priority <= rank) { return true; }
                }
                return false;
            }

            /// <summary>
            /// <paramref name="o"/> is a live CWP objective of another job (not the same trip again: same kind and label; null: any trip),
            /// with the rank it holds now: a trip's recorded priority (PriorityFor), an actuated one's own.
            /// </summary>
            private static bool LiveOther(AIObjective o, TripInfo info, out float rank)
            {
                rank = 0f;
                if (o.Abandon || o.IsCompleted) { return false; }
                if (table.TryGetValue(o, out var other))
                {
                    if (endings.TryGetValue(o, out _) || (info != null && other.Kind == info.Kind && other.Label == info.Label)) { return false; }
                    rank = PriorityFor(other);
                    return true;
                }
                if (!Actuator.Owns(o)) { return false; }
                rank = o.Priority;
                return true;
            }

            /// <summary>The objectives <see cref="Add"/> refused (2.22.7 review jobs-1: the actuator never adds one of them later).</summary>
            private static ConditionalWeakTable<AIObjective, object> refusedAdds => Lasting.refusedAdds;
            /// <summary>Scratch: the live CWP objectives an actuated add may drop (<see cref="BeforeActuatedAdd"/>; reused).</summary>
            private static List<AIObjective> atRisk => Mine.atRisk;

            /// <summary>
            /// 2.22.7 review (jobs-1): <see cref="Add"/> refused this objective (another job's objective of its type was kept). A
            /// feature that ignored Add's answer must not get it onto the bot another way: ChoreBoard.Bound and Actuator.Begin ask.
            /// </summary>
            internal static bool WasRefused(AIObjective objective) => objective != null && refusedAdds.TryGetValue(objective, out _);

            /// <summary>
            /// 2.22.7 review (jobs-1): an objective added outside the trip table (a hand-over: AIObjectiveHandOver) would make vanilla
            /// drop a live CWP objective of another job ranking at least <paramref name="priority"/>; under the guard such an add is
            /// refused (counted and said like <see cref="Add"/>'s). True: refused, don't add it.
            /// </summary>
            internal static bool RefuseUntracked(AIObjectiveManager manager, AIObjective objective, GearKind kind, string label, float priority)
            {
                if (!Guarded || manager == null || objective == null) { return false; }
                var info = new TripInfo(kind, label, priority, Cond.None);
                if (Blocker(manager, objective, info) is not AIObjective keep) { return false; }
                Refuse(manager, objective, info, keep);
                return true;
            }

            /// <summary>
            /// 2.22.7 review (jobs-10): the actuator is about to add <paramref name="objective"/> itself (vanilla's AddObjective); the
            /// live trip-table objectives of its type it may drop are noted, so <see cref="AfterActuatedAdd"/> can count them.
            /// </summary>
            internal static void BeforeActuatedAdd(AIObjectiveManager manager, AIObjective objective)
            {
                atRisk.Clear();
                if (manager == null || objective == null) { return; }
                var type = objective.GetType();
                foreach (var o in manager.Objectives)
                {
                    if (o == objective || o.GetType() != type || o.Abandon || o.IsCompleted) { continue; }
                    if (table.TryGetValue(o, out _) && !endings.TryGetValue(o, out _)) { atRisk.Add(o); }
                }
            }

            /// <summary>
            /// 2.22.7 review (jobs-10): a live trip-table objective the actuator's own add dropped was replaced silently (another
            /// job's work lost): recorded as replaced and counted for self-check 執行器 (b).
            /// </summary>
            internal static void AfterActuatedAdd(AIObjectiveManager manager, AIObjective objective)
            {
                if (manager == null) { atRisk.Clear(); return; }
                foreach (var o in atRisk)
                {
                    if (manager.Objectives.Contains(o)) { continue; }
                    // An actuated one is counted by Mark (CountEnding); a plain trip of the table here.
                    bool owned = Actuator.Owns(o);
                    Mark(o, TripEnd.Replaced, Describe(objective));
                    if (owned) { continue; }
                    SilentReplaced++;
                    Audit.Count("執行器", "被同類取代");
                }
                atRisk.Clear();
            }

            /// <summary>A refused trip: recorded (preempted: no penalty, the feature retries), counted, said once per 30 s per bot.</summary>
            private static void Refuse(AIObjectiveManager manager, AIObjective objective, TripInfo info, AIObjective keep)
            {
                table.Remove(objective);
                table.Add(objective, info);
                refusedAdds.Remove(objective);
                refusedAdds.Add(objective, null);
                Mark(objective, TripEnd.Preempted, $"{Describe(keep)} 還在做");
                Refused++;
                Audit.Count("執行器", "拒絕取代");
                var bot = manager.HumanAIController?.Character;
                double now = GameClock.Now;
                if (bot == null || (refuseSaid.TryGetValue(bot.ID, out double said) && now - said < RefuseLineEvery)) { return; }
                refuseSaid[bot.ID] = now;
                // 2.26.1: a detail: what the bot was on goes on, and the refused trip is offered again. The round's count is in the audit.
                Log.Detail(LogArea.Board, $"[CWP 執行器] {bot.Name} 的 {Describe(keep)} 被同類目標取代（{info.Describe()}）→ 拒絕（Outranked）");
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
                    var (thing, _) = CarryOf(objective);
                    if (!InPlace(thing, objective.character)) { Mine.PendingPlaces.Add((thing, objective.character, info.Kind)); }
                }
            }

            /// <summary>
            /// 2.26.0 (play 12-23: 14 counted, two of them rifles that hung in their cabinet): what the trip carried lies in a container
            /// and on nobody, or somebody else has it: nothing failed to be put away.
            /// </summary>
            private static bool InPlace(Item thing, Character bot)
            {
                if (thing == null || thing.Removed) { return false; }
                var owner = thing.GetRootInventoryOwner() as Character;
                return Placed(owner != null, owner == bot, thing.Container != null);
            }

            /// <summary>A tool inside the carrier's own bag is still on the carrier. Another holder took over.</summary>
            internal static bool Placed(bool held, bool sameCarrier, bool stored) => held ? !sameCarrier : stored;

            /// <summary>Abandoned can fire inside the transfer. Check the same item on the next watch, or before the round report.</summary>
            internal static void SettlePlaces()
            {
                var pending = Mine.PendingPlaces;
                if (pending.Count == 0) { return; }
                foreach (var (thing, bot, kind) in pending)
                {
                    if (InPlace(thing, bot)) { continue; }
                    PlaceFailures++;
                    Audit.Count("執行器", "放置失敗");
                    string result = thing == null || thing.Removed ? "無物件" : thing.GetRootInventoryOwner() == bot ? "仍在身上" : "未入櫃";
                    Audit.Count("執行器", $"放置失敗/{kind}/{result}");
                }
                pending.Clear();
            }

            /// <summary>
            /// The actuator stopped the objective's run itself (an abort, a lease's end: Actuator.Stop marks the run before it
            /// sets Abandon, which fires the objective's Abandoned): a decision, not a placing failure.
            /// </summary>
            private static bool StoppedByActuator(AIObjective objective) => StopOf(objective, out _, out _);

            /// <summary>
            /// 2.22.7 recheck 2 (r2a-1): the actuator stopped the objective's run; <paramref name="cause"/> its recorded cause (recheck
            /// 3, r3a-1: the watch's own cause when the lease's is Unknown, &lt;HandoverFixes endcause&gt; off), <paramref name="timedOut"/>
            /// stopped by its actuation's Abort for the feature's time limit (r3a-2). False: not stopped by it.
            /// </summary>
            private static bool StopOf(AIObjective objective, out EndCause cause, out bool timedOut)
            {
                var runs = Actuator.Runs;
                for (int i = 0; i < runs.Count; i++)
                {
                    if (runs[i].Objective != objective) { continue; }
                    cause = runs[i].Cause == EndCause.Unknown ? runs[i].Meant : runs[i].Cause;
                    timedOut = runs[i].AbortTimedOut;
                    return runs[i].Stopped;
                }
                cause = EndCause.Unknown;
                timedOut = false;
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

            /// <summary>
            /// Self-check 執行器 (c): the placing failures this round within the last round's count, scaled to this round's length
            /// when it is the longer (2.22.7 review experience-12: a long mission after a short outpost round is no regression),
            /// plus 2 (no last round: true).
            /// </summary>
            internal static bool PlaceFailuresWithin() => PlaceFailuresLast < 0 || PlaceFailures <= PlaceFailuresBaseline() + 2;

            /// <summary>The last round's placing failures scaled to this round's length so far (at least the raw count; -1: no last round).</summary>
            internal static double PlaceFailuresBaseline()
            {
                if (PlaceFailuresLast < 0) { return -1; }
                double hours = (GameClock.Now - roundStartedAt) / 3600.0;
                return lastRoundHours > 0.01 && hours > lastRoundHours ? PlaceFailuresLast * hours / lastRoundHours : PlaceFailuresLast;
            }

            /// <summary>When this round started and how long the last one ran (hours), for <see cref="PlaceFailuresBaseline"/>.</summary>
            private static ref double roundStartedAt => ref Mine.roundStartedAt;
            private static ref double lastRoundHours => ref Lasting.lastRoundHours;
            /// <summary>When the round last ended (NaN: not since it started), so the lobby's time is not the round's.</summary>
            private static ref double roundEndedAt => ref Mine.roundEndedAt;

            /// <summary>
            /// 2.22.7 recheck 2 (r2a-4): the round ended (App's LuaCs "roundEnd"): its length is taken now, not at the next start
            /// (Timing.TotalTime runs on in the lobby and on the campaign map).
            /// </summary>
            internal static void RoundEnded()
            {
                if (roundSeen && double.IsNaN(roundEndedAt)) { roundEndedAt = GameClock.Now; }
            }

            /// <summary>The last round goes: its placing failures and its length are what the next one's are compared with.</summary>
            internal static void KeepBaseline()
            {
                if (roundSeen)
                {
                    PlaceFailuresLast = PlaceFailures;
                    double ended = double.IsNaN(roundEndedAt) ? GameClock.Now : roundEndedAt;
                    lastRoundHours = (ended - roundStartedAt) / 3600.0;
                }
                roundSeen = true;
            }
        }
    }
}
