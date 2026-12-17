// 2.22.2 (K4, SPEC M5 / ADDENDUM §3.3): a damage duty's vanilla objective, run by the actuator (Board/Execution/Actuator).
// The vanilla objective first (ADDENDUM table §3.3), labelled with the order the client shows:
//   Seal    new AIObjectiveFixLeak(gap, bot, mgr, 1, isPriority: true)                      label fixleaks
//   Repair  new AIObjectiveRepairItem(bot, item, mgr, 1, isPriority: true)                  label repairsystems
//   Pumps   new AIObjectiveOperateItem(pump, bot, mgr, "pumpout", requireEquip: false)    label pumpwater / pumpout
//   Power at the controls (the reactor still works): no Act; the 2.22.1 path (Rank raises the loop) runs it.
// Ref R3: Barotrauma v1.15.40.0 (0d8280eb) AIObjectiveFixLeak.cs (constructor, completes on Open <= 0 or Removed),
// AIObjectiveRepairItem.cs (isPriority → 59, completes at full condition, Abandon → StopRepairing),
// AIObjectiveOperateItem.cs (GetPriority 0 for another sub's item; done once CrewAIOperate returns true) and Pump.cs
// (CrewAIOperate "pumpout": IsActive, FlowPercentage −100). API use only.
using Barotrauma;
using Barotrauma.Items.Components;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>The damage duties' vanilla objectives, run by the actuator (SPEC M5, ADDENDUM §3.3).</summary>
    internal static partial class Dispatch
    {
        private static readonly Identifier RepairSystemsId = "repairsystems".ToIdentifier();
        private static readonly Identifier PumpOutId = "pumpout".ToIdentifier();
        /// <summary>Measure scale: a gap's openness and a room's water as percent (the watch's MinStep is 0.5).</summary>
        private const float Percent = 100f;
        /// <summary>The gap each actuated welder was sent to, and the pump each pump hand (M5 picks one per lease: two bots never get the same).</summary>
        private static readonly Dictionary<Character, Entity> sentTo = new Dictionary<Character, Entity>();

        /// <summary>
        /// The duty lease's actuation (KindSpec.Act): the board's offer names the target (a gap, a device, a pump); the dispatch's
        /// own claim (M5) names a room or the device, so the gap or pump in it is picked here. Null: the old path runs it (the
        /// reactor's controls, nothing left to pick, a device without repairs).
        /// </summary>
        internal static Actuation Actuate(BoardLease lease)
        {
            var bot = lease?.Bot;
            if (bot == null) { return null; }
            Job job;
            Entity target = null;
            if (offered.TryGetValue(lease.Key, out var d)) { job = d.Job; target = d.Target; }
            else if (duties.TryGetValue(bot, out var a)) { job = a.Job; }
            else { return null; }
            switch (job.Duty)
            {
                case Duty.Seal:
                    var gap = target as Gap ?? PickGap(bot, job);
                    return gap == null ? null : Seal(bot, gap);
                case Duty.Pumps:
                    var pump = (target as Item)?.GetComponent<Pump>() ?? PickPump(bot);
                    return pump == null ? null : PumpOut(bot, pump);
                case Duty.Power when job.Item != null && job.Item.Condition > 0f:
                    return null;
                default:
                    var item = job.Item;
                    // 2.22.2 review fix: someone else repairing it (a player at it): vanilla would complete ours at once; the
                    // old path (the loop, which leaves it to them) runs instead.
                    return item == null || item.Removed || !item.Repairables.Any() || AIObjectiveRepairItems.IsItemRepairedByAnother(bot, item) ? null : Repair(item);
            }
        }

        /// <summary>Welds the gap: vanilla's FixLeak, given up when the leak rules deny it now or it is to be welded from outside.</summary>
        private static Actuation Seal(Character bot, Gap gap)
        {
            sentTo[bot] = gap;
            return new Actuation
            {
                Label = FixLeaksId,
                Make = (l, m) => new AIObjectiveFixLeak(gap, l.Bot, m, 1f, isPriority: true),
                Measure = l => -gap.Open * Percent,
                Done = l => gap.Removed || gap.Open <= 0f,
                Abort = l => gap.Removed ? null : WeldReach.Holds(gap) ? "要從外面焊" : TaskSpawner.LeakDenied(l.Bot, gap),
                OnStop = (l, o) => sentTo.Remove(l.Bot),
            };
        }

        /// <summary>Repairs the device: vanilla's RepairItem; done early when the triage moves the bot on (DamageControl.NextOutage).</summary>
        private static Actuation Repair(Item item) => new Actuation
        {
            Label = RepairSystemsId,
            Make = (l, m) => new AIObjectiveRepairItem(l.Bot, item, m, 1f, isPriority: true),
            Measure = l => item.ConditionPercentage,
            Done = l => Triaged(l.Bot, item),
            Abort = l => item.Removed ? "裝置不見了" : RepairRules.Denied(l.Bot, item, quiet: true),
            OnStop = (l, o) => Actuator.LetGo(l.Bot, item),
        };

        /// <summary>Switches the pump to pumping out: vanilla's OperateItem with option pumpout; done once the pump no longer counts as idle.</summary>
        private static Actuation PumpOut(Character bot, Pump pump)
        {
            sentTo[bot] = pump.Item;
            return new Actuation
            {
                Label = PumpWaterId,
                Option = PumpOutId,
                Make = (l, m) => new AIObjectiveOperateItem(pump, l.Bot, m, PumpOutId, requireEquip: false),
                Measure = l => -(pump.Item.CurrentHull?.WaterPercentage ?? 0f),
                Done = l => !DamageControl.PumpIdle(pump),
                Abort = l => pump.Item.Removed ? "泵浦不見了" : null,
                OnStop = (l, o) => sentTo.Remove(l.Bot),
            };
        }

        /// <summary>The repair in hand is far enough along and another outage this bot can fix waits (the 2.20 triage).</summary>
        private static bool Triaged(Character bot, Item item) =>
            (bot?.AIController as HumanAIController)?.ObjectiveManager.GetObjective<AIObjectiveRepairItems>() is AIObjectiveRepairItems repairs &&
            DamageControl.NextOutage(item, bot, repairs) != null;

        /// <summary>
        /// M5: the gap of the seal job this bot may weld (the leak rules, not to be welded from outside, nobody else sent to it),
        /// the biggest share of the inflow first, then the nearest.
        /// </summary>
        private static Gap PickGap(Character bot, Job job)
        {
            Gap best = null;
            float bestScore = float.NegativeInfinity;
            foreach (var gap in job.Gaps ?? DamageControl.KnownBreaches)
            {
                if (gap.Removed || gap.Open <= 0f || WeldReach.Holds(gap) || Taken(gap, bot) || !TaskSpawner.LeakAllowed(bot, gap)) { continue; }
                float score = DamageControl.GapShare(gap) - Vector2Distance(bot, gap.WorldPosition) / PickDistance;
                if (score <= bestScore) { continue; }
                best = gap;
                bestScore = score;
            }
            return best;
        }

        /// <summary>M5: the nearest idle pump in the bot's sub nobody else was sent to.</summary>
        private static Pump PickPump(Character bot)
        {
            DamageControl.IdlePumps(idlePumps);
            Pump best = null;
            float bestDistance = float.PositiveInfinity;
            foreach (var pump in idlePumps)
            {
                if (pump.Item.Submarine != bot.Submarine || Taken(pump.Item, bot)) { continue; }
                float distance = Vector2Distance(bot, pump.Item.WorldPosition);
                if (distance >= bestDistance) { continue; }
                best = pump;
                bestDistance = distance;
            }
            return best;
        }

        /// <summary>Distance divisor of the gap pick (as the dispatch's seal score: 2000 units weigh one share).</summary>
        private const float PickDistance = 2000f;

        /// <summary>Another live bot was sent to this target and still runs it.</summary>
        private static bool Taken(Entity target, Character bot)
        {
            foreach (var pair in sentTo)
            {
                if (pair.Key != bot && pair.Value == target && !pair.Key.IsDead && Actuator.ObjectiveOf(pair.Key, WorkKind.DamageDuty) != null) { return true; }
            }
            return false;
        }

        /// <summary>The bot's distance to a point, the dispatch's way (vertical counts three times: ladders are slow).</summary>
        private static float Vector2Distance(Character bot, Microsoft.Xna.Framework.Vector2 p) =>
            Math.Abs(p.X - bot.WorldPosition.X) + 3f * Math.Abs(p.Y - bot.WorldPosition.Y);

        /// <summary>Forgets who was sent where (round start).</summary>
        private static void ResetActuate() => sentTo.Clear();
    }
}
