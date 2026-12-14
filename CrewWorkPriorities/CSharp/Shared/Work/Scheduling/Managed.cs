using Barotrauma;
using System;
using System.Linq;
using System.Runtime.CompilerServices;

namespace CrewWorkPriorities
{
    /// <summary>What a trip made by CWP is for (shown as the bot's job in logs and reports).</summary>
    internal enum GearKind { Carry, Wear, Fill, Arm, Ammo, Return, Dive, Load, Stow, Craft, Stock, Fuel, Clear, Combat }

    /// <summary>What CWP knows about an objective it created: what for, how important, and when it still applies.</summary>
    internal sealed class ManagedInfo
    {
        public readonly GearKind Kind;
        public readonly string Label;
        public readonly float Priority;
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

        public ManagedInfo(GearKind kind, string label, float priority, Cond when)
        {
            Kind = kind;
            Label = label;
            Priority = priority;
            When = when;
        }

        public string Describe()
        {
            string kind = Kind switch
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

    /// <summary>
    /// Get/Contain objectives created by CWP. The game keeps only one GetItem and one ContainItem
    /// per bot (AddObjective replaces duplicates), so these share a single queue per bot.
    /// </summary>
    internal static partial class Managed
    {
        private static readonly ConditionalWeakTable<AIObjective, ManagedInfo> table = new ConditionalWeakTable<AIObjective, ManagedInfo>();

        public static void Add(AIObjectiveManager manager, AIObjective objective, ManagedInfo info)
        {
            table.Remove(objective);
            table.Add(objective, info);
            // What vanilla's AddObjective is about to drop for this one is recorded as replaced (Managed.Endings.cs).
            Track(manager, objective, info);
            manager.AddObjective(objective);
        }

        public static bool TryGet(AIObjective objective, out ManagedInfo info) => table.TryGetValue(objective, out info);

        /// <summary>
        /// A trip under way became more or less important (the air failing where a machine feeds it, Refuel): the work priority rules
        /// rank a managed objective by what is recorded here, not by what it says itself.
        /// </summary>
        public static void SetPriority(AIObjective objective, float priority)
        {
            if (!table.TryGetValue(objective, out var info) || info.Priority == priority) { return; }
            table.Remove(objective);
            table.Add(objective, new ManagedInfo(info.Kind, info.Label, priority, info.When) { Medical = info.Medical, Errand = info.Errand });
        }

        /// <summary>What a bot is doing, in words (logs and reports).</summary>
        internal static string Describe(AIObjective objective)
        {
            if (objective == null) { return "無"; }
            if (TryGet(objective, out var managed)) { return managed.Describe(); }
            return objective.Option.IsEmpty ? objective.Identifier.Value : $"{objective.Identifier}({objective.Option})";
        }

        /// <summary>The managed objective the bot is still working on, if any.</summary>
        public static AIObjective Active(AIObjectiveManager manager, out ManagedInfo info)
        {
            foreach (var objective in manager.Objectives)
            {
                if (table.TryGetValue(objective, out info)) { return objective; }
            }
            info = null;
            return null;
        }

        /// <summary>During damage control medicine on hand buys time for the next casualty: right after the bot's first task.</summary>
        public static float MedicalUrgentPriority => Config.TopPriority - Config.Step - 0.5f;

        /// <summary>Suiting up or swapping the oxygen tank while flooding: above every automatic task except rescuing the downed, below orders.</summary>
        public static float DivePriority => Math.Min(Config.TopPriority + 0.6f, AIObjectiveManager.LowestOrderPriority - 0.15f);

        /// <summary>A medicine run already under way: above the crisis repairs, below pumping out, critical patients and the reactor.</summary>
        public static float MedicalTripPriority => Config.TopPriority - Config.Step * 0.6f;

        public static float CarryPriority(float priority, bool medical) =>
            medical && DamageControl.Active ? Math.Max(priority, MedicalUrgentPriority) : priority;

        public static float PriorityFor(ManagedInfo info) => WorldState.Holds(info.When) ? CarryPriority(info.Priority, info.Medical) : 0f;

        /// <summary>Drops managed objectives whose condition no longer holds or that rank below <paramref name="below"/>.</summary>
        public static void Prune(AIObjectiveManager manager, float below = float.NegativeInfinity)
        {
            foreach (var objective in manager.Objectives.ToList())
            {
                if (!table.TryGetValue(objective, out var info)) { continue; }
                bool holds = WorldState.Holds(info.When);
                if (holds && info.Priority >= below) { continue; }
                Mark(objective, holds ? ManagedEnd.Preempted : ManagedEnd.Pruned, holds ? $"讓給優先度 {below:0.#} 以上的差事" : $"條件不再成立（{info.When}）");
                manager.Objectives.Remove(objective);
                // Dropped for something more urgent: retried in a minute, not counted as a trip that found nothing.
                if (manager.HumanAIController?.Character is Character owner) { TaskSpawner.Forget(owner, objective); }
            }
        }
    }
}
