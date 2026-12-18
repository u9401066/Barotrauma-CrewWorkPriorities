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
        /// <summary>The actuator's own stall seconds (Actuation.StallAfter's default), kept for a weld with weldboard off (2.22.7).</summary>
        private const float StallDefault = 30f;
        /// <summary>The gap each actuated welder was sent to, and the pump each pump hand (M5 picks one per lease: two bots never get the same).</summary>
        private static readonly Dictionary<Character, Entity> sentTo = new Dictionary<Character, Entity>();

        /// <summary>
        /// The duty lease's actuation (KindSpec.Act): the board's offer names the target (a gap, a device, a pump); the dispatch's
        /// own claim (M5) names a room or the device, so the gap or pump in it is picked here. Null: the old path runs it (the
        /// reactor's controls, nothing left to pick, a device without repairs). 2.22.4 (§10.2): metered (board grant, fallback).
        /// </summary>
        internal static Actuation Actuate(BoardLease lease)
        {
            if (lease?.Bot == null) { return null; }
            bool board = offered.ContainsKey(lease.Key);
            var run = ActuateDuty(lease);
            if (board) { OldPathMeter.NoteGranted(); }
            if (run == null) { OldPathMeter.NoteFallback(); }
            return run;
        }

        /// <summary>The actuation of <see cref="Actuate"/> for a lease with a bot (null: the old path runs it).</summary>
        private static Actuation ActuateDuty(BoardLease lease)
        {
            var bot = lease.Bot;
            Job job;
            Entity target = null;
            if (offered.TryGetValue(lease.Key, out var d)) { job = d.Job; target = d.Target; }
            else if (duties.TryGetValue(bot, out var a)) { job = a.Job; }
            else { return null; }
            switch (job.Duty)
            {
                case Duty.Seal:
                    var gap = target as Gap ?? PickGap(bot, job);
                    if (gap != null) { WatchSwitch(bot, gap); }
                    // 2.22.8 (K4, weldboard): the method the appraisal chose for this bot (Dispatch.Seal.cs).
                    return gap == null ? null : SealBy(lease, bot, gap);
                case Duty.Pumps:
                    var pump = (target as Item)?.GetComponent<Pump>() ?? PickPump(bot);
                    if (pump != null && Unheld(Duty.Pumps, lease.Key) > 0) { secondPumpWaits++; }
                    return pump == null ? null : PumpOut(bot, pump);
                case Duty.Power when job.Item != null && job.Item.Condition > 0f:
                    return null;
                default:
                    var item = job.Item;
                    // 2.22.2 review fix: someone else repairing it (a player at it): vanilla would complete ours at once; the
                    // old path (the loop, which leaves it to them) runs instead.
                    if (item == null || item.Removed || !item.Repairables.Any() || AIObjectiveRepairItems.IsItemRepairedByAnother(bot, item)) { return null; }
                    if (BreachesWaitingNow(lease.Key) >= BreachesWaiting) { repairBeforeBreaches++; }
                    return Repair(item);
            }
        }

        /// <summary>
        /// 2.22.2 review (spec-12, SPEC M5 "in game"): the known damage-control regressions, counted when they happen and named
        /// in the executor's round line: a welder moved to another breach while its last one is still open (2.21 switching), a
        /// repair started while <see cref="BreachesWaiting"/> or more breaches had no hand (2.17.1), a pump started while another
        /// pump's offer had no hand (the second pump waiting for the first). 2.22.4 (§3.4 use 3): with breach incidents on
        /// (&lt;IncidentFixes breach&gt;) and running, the first two read the breach incidents' states instead of the timer and
        /// the offers; otherwise the 2.22.3 rules.
        /// </summary>
        private static int sealSwitches, repairBeforeBreaches, secondPumpWaits;

        /// <summary>Seconds within which a welder's move to another breach counts as switching (2.22.3 rule, breach incidents off).</summary>
        private const double SwitchWindow = 30.0;
        /// <summary>Breaches without a hand that make a repair "first" (APPROX).</summary>
        private const int BreachesWaiting = 2;
        /// <summary>The breach each welder was last sent to, and when.</summary>
        private static readonly Dictionary<Character, (Gap Gap, double At)> lastSeal = new Dictionary<Character, (Gap, double)>();
        /// <summary>Scratch of <see cref="BreachesWaitingNow"/>: the live breach incidents (hull ID, state).</summary>
        private static readonly List<(int Key, IncidentState State)> breachRuns = new List<(int, IncidentState)>();

        /// <summary>The breach incidents decided a regression count this round (the round line says so).</summary>
        private static bool regressionByIncidents;

        /// <summary>The breach incidents decide the regression counts: their switch is on and the book has one running.</summary>
        private static bool BreachStates
        {
            get
            {
                bool on = Fixes.IncidentBreach.On && IncidentBook.Any(IncidentKind.Breach);
                if (on) { regressionByIncidents = true; }
                return on;
            }
        }

        /// <summary>A welder sent to <paramref name="gap"/>: switching if its last breach is another one, still open, and still being worked.</summary>
        private static void WatchSwitch(Character bot, Gap gap)
        {
            double now = Timing.TotalTime;
            if (lastSeal.TryGetValue(bot, out var last) && last.Gap != gap && !last.Gap.Removed && last.Gap.Open > 0f &&
                (BreachOpen(last.Gap) ?? now - last.At < SwitchWindow)) { sealSwitches++; }
            lastSeal[bot] = (gap, now);
        }

        /// <summary>
        /// With breach incidents running: the gap's room still has its breach incident before Contained (true) or none past it
        /// (false); null without one for its rooms, or with incidents off (the timer decides).
        /// </summary>
        private static bool? BreachOpen(Gap gap)
        {
            if (!BreachStates) { return null; }
            bool? open = null;
            foreach (var linked in gap.linkedTo)
            {
                if (linked is not Hull hull || IncidentBook.State(IncidentKind.Breach, hull.ID) is not IncidentState state) { continue; }
                if (state is IncidentState.Detected or IncidentState.Unstaffed or IncidentState.Assigned or IncidentState.Working) { return true; }
                open = false;
            }
            return open;
        }

        /// <summary>
        /// Breaches nobody holds now, for a repair about to start under <paramref name="except"/>: the breach incidents in Detected
        /// or Unstaffed (rooms, with incidents running), else the seal offers' unheld targets (2.22.3). 2.22.4 review
        /// (machines-6, incidents-8): only those with no declared reason (IncidentBook.Deferred: a ballast or airlock hole left
        /// for later, an outer weld, a player welding it, no fuel), I1's rule, so a deliberate deferral is not counted as the
        /// 2.17.1 regression; 2.22.3 counted only published seal offers, which those holes never had.
        /// </summary>
        private static int BreachesWaitingNow(WorkKey except)
        {
            if (!BreachStates) { return Unheld(Duty.Seal, except); }
            breachRuns.Clear();
            IncidentBook.Of(IncidentKind.Breach, breachRuns);
            int waiting = 0;
            foreach (var run in breachRuns)
            {
                if ((run.State is IncidentState.Detected or IncidentState.Unstaffed) && IncidentBook.Deferred(IncidentKind.Breach, run.Key) == null) { waiting++; }
            }
            return waiting;
        }

        /// <summary>
        /// The targets (breaches, pumps) of a duty's board offers, <paramref name="except"/>'s own target aside, that no hand
        /// holds now. 2.22.2 deep review 2: counted per target, not per offer: a breach is offered once per hand slot, so one
        /// breach with two unheld slots, or a breach with one hand on it and a second slot open, is not "two breaches waiting".
        /// </summary>
        private static int Unheld(Duty duty, WorkKey except)
        {
            heldTargets.Clear();
            waitingTargets.Clear();
            Entity own = offered.TryGetValue(except, out var mine) ? mine.Target : null;
            foreach (var pair in offered)
            {
                if (pair.Value.Job.Duty != duty || pair.Key.Equals(except)) { continue; }
                object target = (object)pair.Value.Target ?? pair.Key;
                if (own != null && ReferenceEquals(target, own)) { continue; }
                if (Leases.Holder(pair.Key) != null) { heldTargets.Add(target); }
                else { waitingTargets.Add(target); }
            }
            waitingTargets.ExceptWith(heldTargets);
            return waitingTargets.Count;
        }

        /// <summary>Scratch of <see cref="Unheld"/>: targets with a hand, targets with an offer and no hand.</summary>
        private static readonly HashSet<object> heldTargets = new HashSet<object>(), waitingTargets = new HashSet<object>();

        /// <summary>
        /// The executor line's regression part ("" when none moved): 「損管回歸（依破洞事故）：焊工換洞 a、破洞沒人管先修裝置 b、第二台泵等第一台 c」.
        /// 2.22.8 (K4, W3, SPEC-2.22.8 §10.2): then the seal part 「焊料用完 n；船外焊 o、泡沫 p」 (Dispatch.Seal.cs) when any.
        /// </summary>
        internal static string RegressionLine()
        {
            var parts = new List<string>();
            if (sealSwitches > 0) { parts.Add($"焊工換洞 {sealSwitches}"); }
            if (repairBeforeBreaches > 0) { parts.Add($"破洞沒人管先修裝置 {repairBeforeBreaches}"); }
            if (secondPumpWaits > 0) { parts.Add($"第二台泵等第一台 {secondPumpWaits}"); }
            string regressions = parts.Count == 0 ? "" : (regressionByIncidents ? "損管回歸（依破洞事故）：" : "損管回歸：") + string.Join("、", parts);
            string seal = SealLine();
            return seal.Length == 0 ? regressions : regressions.Length == 0 ? seal : regressions + "；" + seal;
        }

        /// <summary>
        /// Welds the gap: vanilla's FixLeak, given up when the leak rules deny it now or it is to be welded from outside.
        /// 2.22.8 (K4, W2, &lt;BoardFixes weldboard&gt; deciding): WeldWatch's stall rule (15 s on site without the opening
        /// shrinking by 0.5 %) instead of the actuator's 30 s, and the run remembered for its end (W3, Dispatch.Seal.cs).
        /// </summary>
        private static Actuation Seal(Character bot, Gap gap)
        {
            sentTo[bot] = gap;
            return new Actuation
            {
                Label = FixLeaksId,
                Make = (l, m) =>
                {
                    var fix = new AIObjectiveFixLeak(gap, l.Bot, m, 1f, isPriority: true);
                    NoteSeal(l, gap, WeldReach.Method.Beam, fix);
                    return fix;
                },
                StallAfter = WeldReach.OnBoard ? (float)WeldWatch.Stall : StallDefault,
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
        private static void ResetActuate()
        {
            sentTo.Clear();
            lastSeal.Clear();
            sealSwitches = repairBeforeBreaches = secondPumpWaits = 0;
            regressionByIncidents = false;
            breachRuns.Clear();
            ResetSeal();
        }
    }
}
