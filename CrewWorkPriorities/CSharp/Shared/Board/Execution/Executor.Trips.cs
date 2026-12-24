// 2.22.7 C0 (SPEC-2.22.7 §3.8, W2): the trip table of Work/Scheduling/Managed.cs moved here unchanged as the nested
// Executor.Trips (ManagedInfo -> TripInfo; every Managed.X( call site -> Executor.Trips.X(). Behaviour-equal: the only edits
// are the two feature calls, now delegates App/Wiring.cs connects (Forget: TaskSpawner.Forget; DamageActive:
// DamageControl.Active); Minds.Feel (Board) and WorldState.Holds (Crew) are lower layers and stay direct calls. K2: the end
// causes (EndCauses.Of, §3.8) and the no-silent-replace rule at Add (Executor.TripGuard.cs). The endings are in
// Executor.TripEndings.cs.
using Barotrauma;
using System;
using System.Linq;
using System.Runtime.CompilerServices;

namespace CrewWorkPriorities
{
    /// <summary>What a trip made by CWP is for (shown as the bot's job in logs and reports).</summary>
    internal enum GearKind { Carry, Wear, Fill, Arm, Ammo, Return, Dive, Load, Stow, Craft, Stock, Fuel, Clear, Combat }

    /// <summary>What CWP knows about an objective it created: what for, how important, and when it still applies.</summary>
    internal sealed class TripInfo
    {
        /// <summary>What the trip is for.</summary>
        public readonly GearKind Kind;
        /// <summary>What it is about, in words (an item, a person).</summary>
        public readonly string Label;
        /// <summary>The priority the work priority rules rank it by.</summary>
        public readonly float Priority;
        /// <summary>When it still applies (pruned when it no longer holds).</summary>
        public readonly Cond When;
        /// <summary>Restocking medicine: never deferred by damage control.</summary>
        public bool Medical;
        /// <summary>
        /// The medic's own errand for medicine (making it, salvaging for it, taking it out of a machine): its standby
        /// steps aside for it. Unlike <see cref="Medical"/> it is not raised during damage control: a salvage run stands by
        /// a deconstructor for a minute and more, and marked medical it would have outranked the medic's own leak and fire
        /// duties at 57 (review of 2.20.5).
        /// </summary>
        public bool Errand;
        /// <summary>2.26.2: the bot's own gear out of our station's stock: what it takes is the crew's from then on, what it leaves there the station's (Ownership).</summary>
        public bool FromStation;
        /// <summary>
        /// 2.22.7 (FIXPLAN-1218 S7-11, W2): the trip's own word in place of its kind's (<see cref="HarborWord"/>,
        /// <see cref="TablePrepWord"/>). A home-port, upkeep or table-prep move keeps <see cref="GearKind.Stock"/> (damage control
        /// still defers it, PriorityRules) but is no longer shown as "整理彈藥". Read only while the executor's trip guard is on
        /// (&lt;BoardFixes jobswave2&gt;: <see cref="Executor.Trips.Guarded"/>); null: the kind's word.
        /// </summary>
        public string Word;

        /// <summary>2.22.7 S7-11: the word of a move between the sub and our station (harbor carries, upkeep, the stock targets' draw).</summary>
        public const string HarborWord = "母港搬運";
        /// <summary>2.22.7 S7-11: the word of the operating table's prep.</summary>
        public const string TablePrepWord = "手術台整備";

        /// <summary>Builds the record of a trip.</summary>
        public TripInfo(GearKind kind, string label, float priority, Cond when)
        {
            Kind = kind;
            Label = label;
            Priority = priority;
            When = when;
        }

        /// <summary>The trip in the crew's words ("補給(繃帶)").</summary>
        public string Describe()
        {
            string kind = Word != null && Executor.Trips.Guarded ? Word : Kind switch
            {
                GearKind.Carry => "補給",
                GearKind.Wear => "穿戴",
                GearKind.Fill => "補充",
                GearKind.Arm => "領武器",
                GearKind.Ammo => "補彈藥",
                GearKind.Dive => "潛水裝",
                GearKind.Load => "送砲彈",
                GearKind.Stow => "收納",
                GearKind.Craft => "合成",
                GearKind.Stock => "整理彈藥",
                GearKind.Fuel => "補燃料",
                GearKind.Clear => "搬開擋路",
                GearKind.Combat => "戰備換裝",
                _ => "歸還"
            };
            return $"{kind}({Label})";
        }
    }

    /// <summary>The executor's trip table (2.22.7 W2: the former Work/Scheduling/Managed).</summary>
    internal static partial class Executor
    {
        /// <summary>
        /// Get/Contain objectives created by CWP. The game keeps only one GetItem and one ContainItem
        /// per bot (AddObjective replaces duplicates), so these share a single queue per bot.
        /// </summary>
        internal static partial class Trips
        {
            private static ConditionalWeakTable<AIObjective, TripInfo> table => Lasting.table;

            /// <summary>A trip dropped for something more urgent is forgotten by the task spawner (App connects TaskSpawner.Forget; Board can't name Work).</summary>
            internal static Action<Character, AIObjective> Forget;

            /// <summary>Damage control's crisis is on (App connects DamageControl.Active; Board can't name DamageControl). Null: false.</summary>
            internal static Func<bool> DamageActive;

            /// <summary>
            /// Registers a CWP trip and adds its objective to the bot's list. 2.22.7 (K2, §3.8): with &lt;BoardFixes jobswave2&gt;
            /// a trip that would make vanilla drop a live CWP objective of its type that another job owns and that ranks at least
            /// as high is refused (no silent replace, V1: Executor.TripGuard.cs): false, recorded as preempted (Outranked), not
            /// added. One that outranks it takes over openly (the old one recorded as preempted, not replaced).
            /// </summary>
            public static bool Add(AIObjectiveManager manager, AIObjective objective, TripInfo info)
            {
                bool guarded = Guarded;
                if (guarded && Blocker(manager, objective, info) is AIObjective keep)
                {
                    Refuse(manager, objective, info, keep);
                    return false;
                }
                table.Remove(objective);
                table.Add(objective, info);
                // What vanilla's AddObjective is about to drop for this one is recorded (Executor.TripEndings.cs): replaced, or
                // under the guard preempted by a trip that outranks it.
                Track(manager, objective, info, guarded);
                manager.AddObjective(objective);
                if (info.FromStation) { HomeScope.LeavesForGear(manager.HumanAIController?.Character); }
                Added++;
                return true;
            }

            /// <summary>The record of a CWP trip (false: not one).</summary>
            public static bool TryGet(AIObjective objective, out TripInfo info) => table.TryGetValue(objective, out info);

            /// <summary>
            /// A trip under way became more or less important (the air failing where a machine feeds it, Refuel): the work priority rules
            /// rank a managed objective by what is recorded here, not by what it says itself.
            /// </summary>
            public static void SetPriority(AIObjective objective, float priority)
            {
                if (!table.TryGetValue(objective, out var info) || info.Priority == priority) { return; }
                table.Remove(objective);
                table.Add(objective, new TripInfo(info.Kind, info.Label, priority, info.When) { Medical = info.Medical, Errand = info.Errand, FromStation = info.FromStation, Word = info.Word });
            }

            /// <summary>What a bot is doing, in words (logs and reports).</summary>
            internal static string Describe(AIObjective objective)
            {
                if (objective == null) { return "無"; }
                if (TryGet(objective, out var managed)) { return managed.Describe(); }
                return objective.Option.IsEmpty ? objective.Identifier.Value : $"{objective.Identifier}({objective.Option})";
            }

            /// <summary>The managed objective the bot is still working on, if any.</summary>
            public static AIObjective Active(AIObjectiveManager manager, out TripInfo info)
            {
                foreach (var objective in manager.Objectives)
                {
                    if (table.TryGetValue(objective, out info)) { return objective; }
                }
                info = null;
                return null;
            }

            /// <summary>The bot is out for its own gear from our station (<see cref="TripInfo.FromStation"/>).</summary>
            internal static bool FromStation(Character bot) =>
                HomeScope.Supplying && (bot?.AIController as HumanAIController)?.ObjectiveManager is AIObjectiveManager manager && Active(manager, out var info) != null && info.FromStation;

            /// <summary>During damage control medicine on hand buys time for the next casualty: right after the bot's first task.</summary>
            public static float MedicalUrgentPriority => Config.TopPriority - Config.Step - 0.5f;

            /// <summary>Suiting up or swapping the oxygen tank while flooding: above every automatic task except rescuing the downed, below orders.</summary>
            public static float DivePriority => Math.Min(Config.TopPriority + 0.6f, AIObjectiveManager.LowestOrderPriority - 0.15f);

            /// <summary>A medicine run already under way: above the crisis repairs, below pumping out, critical patients and the reactor.</summary>
            public static float MedicalTripPriority => Config.TopPriority - Config.Step * 0.6f;

            /// <summary>A trip's priority, raised for a medical trip while damage control's crisis is on.</summary>
            public static float CarryPriority(float priority, bool medical) =>
                medical && DamageActive != null && DamageActive() ? Math.Max(priority, MedicalUrgentPriority) : priority;

            /// <summary>A trip's priority now: 0 when its condition no longer holds.</summary>
            public static float PriorityFor(TripInfo info) => Applies(info) ? CarryPriority(info.Priority, info.Medical) : 0f;

            /// <summary>The trip's condition holds; one for gear out of our station only while that supplies the crew (no alarm there, no recall).</summary>
            private static bool Applies(TripInfo info) => WorldState.Holds(info.When) && (!info.FromStation || HomeScope.Supplying);

            /// <summary>Drops managed objectives whose condition no longer holds or that rank below <paramref name="below"/>.</summary>
            public static void Prune(AIObjectiveManager manager, float below = float.NegativeInfinity)
            {
                foreach (var objective in manager.Objectives.ToList())
                {
                    if (!table.TryGetValue(objective, out var info)) { continue; }
                    bool holds = Applies(info);
                    if (holds && info.Priority >= below) { continue; }
                    Mark(objective, holds ? TripEnd.Preempted : TripEnd.Pruned, holds ? $"讓給優先度 {below:0.#} 以上的差事" : $"條件不再成立（{info.When}）");
                    manager.Objectives.Remove(objective);
                    // Dropped for something more urgent: retried in a minute, not counted as a trip that found nothing.
                    if (manager.HumanAIController?.Character is Character owner) { Forget?.Invoke(owner, objective); }
                }
            }
        }
    }
}
