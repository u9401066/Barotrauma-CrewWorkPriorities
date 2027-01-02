using Barotrauma;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Who took an item: the CWP trip (<see cref="Executor.Trips"/>) or vanilla's own task on the bot's current chain of
    /// objectives (a repair, a leak, first aid, a fight, a cleanup...), past the standing loops (repair items, fix leaks...)
    /// and the fetch steps. That task claims the item while it runs and a grace minute more; a fight while it or the
    /// crew's combat lasts. Nothing running (round start, a direct move): no claim, tidying's list decides.
    /// </summary>
    internal static partial class CarryLedger
    {
        private static readonly Dictionary<Type, bool> loops = new Dictionary<Type, bool>();

        /// <summary>A standing loop objective (repair items, fix leaks, rescue all...): never itself what an item is for.</summary>
        private static bool IsLoop(AIObjective objective)
        {
            var type = objective.GetType();
            if (loops.TryGetValue(type, out bool loop)) { return loop; }
            loop = false;
            for (var t = type; t != null && t != typeof(AIObjective); t = t.BaseType)
            {
                if (t.IsGenericType && t.GetGenericTypeDefinition() == typeof(AIObjectiveLoop<>)) { loop = true; break; }
            }
            loops[type] = loop;
            return loop;
        }

        /// <summary>The fetch and carry steps of a task: they say how, not what for.</summary>
        private static bool IsStep(AIObjective o) =>
            o is AIObjectiveGetItem || o is AIObjectiveGoTo || o is AIObjectiveContainItem || o is AIObjectiveMoveItem || o is AIObjectiveGetItems;

        /// <summary>The task an item was taken for, in words.</summary>
        internal static string TaskName(AIObjective o) => o switch
        {
            null => "沒有工作",
            AIObjectiveRepairItem => "原版 修理",
            AIObjectiveFixLeak => "原版 補洞",
            AIObjectiveRescue => "原版 急救",
            AIObjectiveCombat => "原版 戰鬥",
            AIObjectiveExtinguishFire => "原版 滅火",
            AIObjectiveCleanupItem => "原版 整理",
            AIObjectiveFindSafety => "原版 避難",
            AIObjectiveFindDivingGear => "原版 找潛水裝",
            AIObjectiveLoadItem => "原版 裝填",
            AIObjectiveOperateItem => "原版 操作",
            AIObjectiveDeconstructItem => "原版 拆解",
            AIObjectiveIdle => "閒著",
            _ => o.Identifier.Value
        };

        /// <summary>
        /// Fills in who took the item for what, and claims it for that task: the first managed trip on the current chain,
        /// else the first task that isn't a standing loop or a fetch step (the step itself if that's all there is).
        /// </summary>
        private static void Claimant(Character bot, Entry entry, double now)
        {
            var manager = (bot.AIController as HumanAIController)?.ObjectiveManager;
            var top = manager?.CurrentObjective;
            if (top == null)
            {
                entry.Taker = "沒有工作時（開局、直接移動）";
                return;
            }
            AIObjective task = null, step = null;
            bool fight = false;
            int depth = 0;
            for (var o = top; o != null && depth < 12; o = o.CurrentSubObjective, depth++)
            {
                if (Executor.Trips.TryGet(o, out var info))
                {
                    entry.Taker = info.Describe();
                    AddTaskClaim(entry, manager, o, "CWP", info.Describe(), false, now, info.Kind == GearKind.Wear);
                    return;
                }
                if (o is AIObjectiveCombat) { fight = true; }
                if (IsLoop(o)) { continue; }
                if (IsStep(o)) { step ??= o; continue; }
                task ??= o;
            }
            task ??= step;
            if (task == null || task is AIObjectiveIdle)
            {
                entry.Taker = TaskName(task ?? top);
                return;
            }
            string name = fight && task is not AIObjectiveCombat ? $"原版 戰鬥（{TaskName(task)}）" : TaskName(task);
            entry.Taker = name;
            AddTaskClaim(entry, manager, task, name, name, fight, now);
        }

        /// <summary>
        /// The task's claim: while <paramref name="task"/> is still somewhere in the bot's objectives (and, for a fight, while
        /// the crew is in combat), then the grace period. The task's own end events date the end exactly.
        /// </summary>
        private static void AddTaskClaim(Entry entry, AIObjectiveManager manager, AIObjective task, string owner, string reason, bool fight, double now, bool ownWear = false)
        {
            var claim = new CarryClaim
            {
                Owner = owner, Reason = reason, Since = now, Grace = Settings.Grace, OwnWear = ownWear,
                TaskIdentity = task,
                MayPack = task is AIObjectiveEscort || ownWear
            };
            // Only the original holder's exact parked objective can bridge a temporary removal from the manager.
            var lease = Leases.CurrentOf(entry.Bot);
            if (lease?.Objective != task) { lease = null; }
            claim.Holds = () => Alive(manager, task) || (fight && WorldState.InCombat) ||
                (lease != null && lease.Live && lease.Bot == entry.Bot && lease.Objective == task &&
                    lease.State == LeaseState.Parked && !task.Abandon && !task.IsCompleted);
            entry.Claims.Add(claim);
        }

        /// <summary>The objective is still under way somewhere in the bot's list or orders (not done, not given up).</summary>
        internal static bool Alive(AIObjectiveManager manager, AIObjective objective)
        {
            if (manager == null || objective == null || objective.IsCompleted || objective.Abandon) { return false; }
            foreach (var o in manager.Objectives)
            {
                if (o == objective || Contains(o, objective)) { return true; }
            }
            foreach (var order in manager.CurrentOrders)
            {
                if (order?.Objective is AIObjective o && (o == objective || Contains(o, objective))) { return true; }
            }
            return false;
        }

        private static bool Contains(AIObjective root, AIObjective objective)
        {
            foreach (var sub in root.SubObjectives)
            {
                if (sub == objective || Contains(sub, objective)) { return true; }
            }
            return false;
        }
    }
}
