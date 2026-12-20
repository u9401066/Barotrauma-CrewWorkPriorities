using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The trips: one per bot (a stow handed over by another job), the routine's one crew-wide; started through
    /// <see cref="Executor.Trips"/> at &lt;Empties priority&gt; (between reshelving and tidying), judged by how they ended
    /// (<see cref="Executor.Trips.EndOf"/>, 2.22.7: and the run's EndCause): called away is no failure, the item just waits
    /// for the next round. 2.22.7: each trip is a board job's run (Empties.Board.cs); its end comes through the job's Closed.
    /// 2.22.9 (K4, SPEC-2.22.9 §3.11, D-7.2): 2.21's trip table (by bot) is folded into the item's BoardJob.State; what is
    /// left is the list of the jobs carrying one (an index, no record of its own), walked without allocating.
    /// </summary>
    internal static partial class Empties
    {
        private const double TripTimeout = 240.0;
        private static readonly Identifier CleanupItems = "cleanupitems".ToIdentifier();

        private sealed class Trip
        {
            public Character Bot;
            public AIObjectiveManager Manager;
            public AIObjective Objective;
            public Item Item;
            public Item Target;
            public Plan Plan;
            public Batch Batch;
            public Source From;
            public bool Routine;
            public string What;
            public double Started;
            public HashSet<Item> Before;
            /// <summary>2.22.7: the run was ended by its timeout while it was the bot's current work (a failure).</summary>
            public bool TimedOut;
        }

        /// <summary>The jobs whose <see cref="BoardJob.State"/> is a trip under way (at most one per bot).</summary>
        private static readonly List<EmptyJob> tripJobs = new List<EmptyJob>();
        private static Trip routineTrip;
        /// <summary>2.21.0 g4 (S7): a scrap start refused at the machine, and why (read by <see cref="Judge"/>).</summary>
        private static readonly Dictionary<Item, string> scrapRefused = new Dictionary<Item, string>();
        /// <summary>2.21.0 g4: an item whose scrap was refused at the machine isn't sent there again for a while, and why.</summary>
        private static readonly Dictionary<Item, (double Until, string Why)> scrapHeld = new Dictionary<Item, (double, string)>();

        /// <summary>Round start: no trip, no scrap refusal or hold.</summary>
        private static void ResetTrips()
        {
            tripJobs.Clear();
            routineTrip = null;
            scrapRefused.Clear();
            scrapHeld.Clear();
        }

        /// <summary>
        /// A free hand at home for something at <paramref name="near"/>: a managed bot, available, idle or on something
        /// ranked below the empties, no CWP trip of its own, no order, not a gunner, firefighter, helper or rescuer, hands and
        /// room to carry; one that may go into our station when the item or the target is there. Crew who clean up by
        /// profile first, then the nearest; the caregiver last.
        /// </summary>
        private static Character PickBot(Item near, Item target)
        {
            Character best = null;
            float bestScore = float.MinValue;
            bool station = HomeScope.Station != null && (near?.Submarine == HomeScope.Station || target?.Submarine == HomeScope.Station);
            foreach (var c in Character.CharacterList)
            {
                // 2.22.7: on the board the pick only names the bot the plan is made for (the board picks who goes): no busy test.
                if (!(!BoardJobs.OldPicks ? Fits(c, near) : Free(c, near, far: station))) { continue; }
                if (station && HomeScope.WhyNotAt(c, HomeScope.Station, HomeWork.Upkeep, false, quiet: true) != null) { continue; }
                var profile = Config.GetProfile(c);
                float score = (profile != null && profile.Tasks.Any(t => t.Order == CleanupItems) ? 10f : 0f)
                    - (near == null ? 0f : Math.Min((Math.Abs(c.WorldPosition.X - near.WorldPosition.X) + 3f * Math.Abs(c.WorldPosition.Y - near.WorldPosition.Y)) / 100f, 40f))
                    - (WorldState.IsCaregiver(c) ? 20f : 0f);
                if (score > bestScore)
                {
                    bestScore = score;
                    best = c;
                }
            }
            return best;
        }

        /// <summary>
        /// The trip a plan names for this bot, with its log line: the actuation of the item's board job (2.22.7; the grant or
        /// the old pick). Null if the plan has nothing to start or the trip table refused it.
        /// </summary>
        private static Actuation TripFor(Character bot, EmptyJob job, Plan plan)
        {
            var item = job.Item;
            var from = job.From;
            bool routine = job.Routine;
            var abort = job.Abort;
            if (bot.AIController is not HumanAIController ai) { return null; }
            var manager = ai.ObjectiveManager;
            double now = Timing.TotalTime;
            AIObjective objective;
            string what, line;
            string fromText = FromText(item, from, bot);
            HashSet<Item> before = null;
            switch (plan.Exit)
            {
                case Exit.Recycle:
                {
                    var b = plan.Batch;
                    objective = new AIObjectiveFabricate(bot, manager, b.Fab, b.Recipe, b.Items) { Batches = b.Sets };
                    before = new HashSet<Item>(b.Fab.OutputContainer?.Inventory.AllItems ?? Enumerable.Empty<Item>());
                    string pct = b.Spent.Count == 0 ? "" : b.Spent.Min(i => i.ConditionPercentage) == b.Spent.Max(i => i.ConditionPercentage)
                        ? $"（{b.Spent[0].ConditionPercentage:0}%）" : $"（{b.Spent.Min(i => i.ConditionPercentage):0}-{b.Spent.Max(i => i.ConditionPercentage):0}%）";
                    what = $"回收{item.Name}×{b.Spent.Count}";
                    var materials = b.Items.Where(i => !b.Spent.Contains(i)).GroupBy(i => i.Name).Select(g => g.Count() > 1 ? $"{g.Key} ×{g.Count()}" : g.Key);
                    line = $"[CWP 回收] 合成機回收 {item.Name} ×{b.Spent.Count}{pct}（{bot.Name} → {b.Fab.Item.Name} @ {Storage.HullName(b.Fab.Item.CurrentHull)}；材料：{string.Join("、", materials)}；{fromText}）";
                    break;
                }
                case Exit.Scrap:
                {
                    var machine = plan.Machine;
                    // 2.21.0 g4 (S7): under scrap="safe" the start is checked at the machine (StartScrap); "spent" starts as 2.20.7.
                    bool safe = Settings.Scrap == "safe";
                    objective = new AIObjectiveStockMove(bot, manager, item, machine.InputContainer)
                    {
                        Then = safe ? () => StartScrap(machine, item, bot) : () =>
                        {
                            ItemLedger.Deconstruct(machine, bot, "空容器拆解"); // 2.22.2 (ADDENDUM §11.3): through the item-removal ledger.
                            return machine.IsActive;
                        }
                    };
                    what = $"拆{item.Name}";
                    line = safe ? $"[CWP 回收] {bot.Name} 把用完的 {Label(item)} 拿去 {machine.Item.Name} 拆掉（不能充、沒有回收配方；拆得出：{MachineOutputs(item, machine.Item)}｜{fromText}）"
                        : $"[CWP 回收] {bot.Name} 把用完的 {Label(item)}（{fromText}）拿去 {machine.Item.Name} 拆掉（沒有回收配方）";
                    break;
                }
                case Exit.Swap:
                {
                    if (plan.To?.Item == null || plan.Full == null || plan.Then?.Item == null) { return null; }
                    objective = new AIObjectiveShelfSwap(bot, manager, item, plan.To, plan.Full, plan.Then);
                    bool battery = Storage.IsRefillable(item, out bool b) && b;
                    what = $"換位{(battery ? "充電" : "充氣")}{item.Name}";
                    line = $"[CWP 回收] {bot.Name} 把 {Label(item)}（{fromText}）拿去 {plan.To.Item.Name} @ {Storage.HullName(plan.To.Item.CurrentHull)} 換下充好的 {plan.Full.Name}，" +
                        $"再放進 {plan.Then.Item.Name} @ {Storage.HullName(plan.Then.Item.CurrentHull)}（{plan.Why}）";
                    break;
                }
                case Exit.Refill:
                case Exit.Cross:
                case Exit.Back:
                case Exit.Bin:
                case Exit.Home:
                {
                    if (plan.To?.Item == null) { return null; }
                    objective = new AIObjectiveStowEmpty(bot, item, manager, plan.To);
                    var to = $"{plan.To.Item.Name} @ {Storage.HullName(plan.To.Item.CurrentHull)}";
                    var origin = HomeScope.Origin(item, quiet: true);
                    bool battery = Storage.IsRefillable(item, out bool b) && b;
                    (what, line) = plan.Exit switch
                    {
                        Exit.Refill => ($"{(battery ? "充電" : "充氣")}{item.Name}", $"[CWP 回收] {bot.Name} 把 {Label(item)}（{fromText}）放上 {to} {(battery ? "充電" : "充氣")}"),
                        Exit.Cross => ($"跨處充{item.Name}", $"[CWP 回收] {HomeScope.PlaceName(origin)}的 {Label(item)} 拿到{HomeScope.PlaceName(HomeScope.PlaceOf(plan.To.Item.Submarine))}的架子{(battery ? "充電" : "充氣")}（{bot.Name}，{fromText} → {to}；{plan.Why}）"),
                        Exit.Back => ($"帶回{item.Name}", $"[CWP 回收] {HomeScope.PlaceName(origin)}的 {Label(item)} {(RefilledAway(item) ? "充好" : "那個架子不充了，")}帶回{HomeScope.PlaceName(origin)}（{bot.Name}，{fromText} → {to}）"),
                        Exit.Bin => ($"空罐箱{item.Name}", $"[CWP 回收] {bot.Name} 把 {Label(item)}（{fromText}）放進空罐箱 {to}（{BinReason(item, plan)}）"),
                        _ => ($"收{item.Name}", $"[CWP 回收] {bot.Name} 把 {Label(item)}（{fromText}）收進 {to}（{plan.Why}）")
                    };
                    // 2.21.0 g5: kept on its own side because the sub is about to leave.
                    if (plan.Leaving && plan.Exit is Exit.Bin or Exit.Home)
                    {
                        line = $"[CWP 回收] {LeavingWhy}：{item.Name} 放回{HomeScope.PlaceName(HomeScope.PlaceOf(plan.To.Item.Submarine))}的{(plan.Exit == Exit.Bin ? "空罐箱" : plan.To.Item.Name)}（{bot.Name}，{fromText} → {to}）";
                    }
                    break;
                }
                default:
                    return null;
            }
            var act = BoardJobs.Carry(bot, objective, new TripInfo(plan.Exit == Exit.Recycle ? GearKind.Craft : GearKind.Stow, what, Settings.Priority, Cond.Peace), abort);
            if (act == null || !manager.Objectives.Contains(objective)) { return null; }
            var trip = new Trip { Bot = bot, Manager = manager, Objective = objective, Item = item, Target = plan.To?.Item ?? plan.Batch?.Fab.Item, Plan = plan, Batch = plan.Batch, From = from, Routine = routine, What = what, Started = now, Before = before };
            job.Job.State = trip;
            tripJobs.Add(job);
            if (routine) { routineTrip = trip; }
            // 2.22.7 recheck 3 (r3a-2): only its own time limit is a failure; its other stops are the bot called away.
            act.AbortTimedOut = lease => trip.TimedOut;
            if (plan.Exit == Exit.Cross)
            {
                // Its place goes with it in a saved tag, in case the round ends before it is back (the undock tags the rest).
                HomeScope.TagOrigin(item, HomeScope.Origin(item, quiet: true));
            }
            Log.Line(line, Color.LightBlue);
            // 2.22.7 review (experience-8, spec-3): the stock.refill line (SPEC-2.22.7 §9) on the first refill or recycle of a
            // kind per hour (crew-wide cooldown keyed by the prefab), in the players' language.
            if (plan.Exit is Exit.Recycle or Exit.Refill or Exit.Swap)
            {
                Speech.Say(bot, Talk.Chatter, Topic.Tidy, Lines.Get("stock.refill", "我把空的[item]拿去充／回收。", ("item", item.Name)), $"cwpstockrefill{item.Prefab.Identifier}", 3600f, crew: true);
            }
            else if (plan.Exit is Exit.Cross or Exit.Back) { Speech.Say(bot, Talk.Chatter, Topic.Tidy, plan.Exit == Exit.Cross ? $"{item.Name}拿去另一邊充。" : $"充好的{item.Name}拿回去。", "cwpempties", 300f); }
            return act;
        }

        private static string FromText(Item item, Source from, Character bot) => from switch
        {
            Source.Pocket => item.GetRootInventoryOwner() is Character c && c != bot ? $"{c.Name} 身上" : "身上",
            Source.Floor => $"地上 @ {Storage.HullName(item.CurrentHull)}",
            _ => item.Container != null ? $"{item.Container.Name} @ {Storage.HullName(item.Container.CurrentHull)}" : "地上"
        };

        private static string BinReason(Item item, Plan plan)
        {
            var kind = Classify(item);
            string wait = kind == EmptyKind.Recycle ? "等回收" : kind == EmptyKind.Refill ? "等有架子充" : "等拆解";
            return string.IsNullOrEmpty(plan.Why) ? wait : $"{wait}：{plan.Why}";
        }

        /// <summary>
        /// The trip's own stop (2.22.6's settle): after <see cref="TripTimeout"/> s, a timeout when it was the bot's current work
        /// (a failure), else it waited behind other work all that time (called away). Null: it goes on.
        /// </summary>
        private static string TripAbort(EmptyJob job)
        {
            if (job.Job.State is not Trip trip || Timing.TotalTime - trip.Started < TripTimeout) { return null; }
            trip.TimedOut = trip.Manager.CurrentObjective == trip.Objective;
            return "空罐回收做太久";
        }

        /// <summary>The trip of <paramref name="job"/> on <paramref name="bot"/> ended (the job's Closed): judged and counted.</summary>
        private static void TripEnded(Character bot, EmptyJob job, EndCause cause, string why)
        {
            if (bot == null || job.Job.State is not Trip trip || trip.Bot != bot) { return; }
            job.Job.State = null;
            tripJobs.Remove(job);
            if (routineTrip == trip) { routineTrip = null; }
            Judge(trip, Timing.TotalTime, cause, why);
        }

        /// <summary>How the trip ended, counted for the round and the routine, and said in one line when it didn't work.</summary>
        private static void Judge(Trip trip, double now, EndCause cause, string endWhy)
        {
            var item = trip.Item;
            if (trip.Plan.Exit == Exit.Scrap && scrapRefused.Remove(item, out string refused))
            {
                ScrapRefused(trip, refused, now);
                return;
            }
            var ending = Executor.Trips.EndOf(trip.Objective, trip.Manager);
            // 2.22.7: taken away for other work (the run's cause; a timeout is not) counts as called away too.
            bool interrupted = (!trip.TimedOut && BoardJobs.Interrupted(cause)) || ending?.Interrupted == true || !Peace();
            if (trip.Plan.Exit == Exit.Recycle)
            {
                var fab = trip.Objective as AIObjectiveFabricate;
                if (fab?.Started == true)
                {
                    // Only the sets that fit in the input are made; the rest of what the bot carried is its to put away.
                    int n = Math.Min(trip.Batch.Spent.Count, fab.BatchesStarted);
                    recycledItems += n;
                    pass?.Count(Exit.Recycle, n);
                    StockLedger.Restored(RemedyKind.Recycle, n); // 2.22.7 K1 merge (NOTES-K1 §5): the ledger's 補回 part and D8's used sum
                    Watch(trip.Batch.Fab, trip.Batch.Recipe, trip.Bot, fab.BatchesStarted, $"{item.Name} ×{n}", trip.Before, now);
                    Log.Line($"[CWP 回收] {trip.Bot.Name}：{trip.Batch.Fab.Item.Name} 開始回收 {item.Name}（{fab.BatchesStarted} 批，約 {trip.Batch.Fab.GetRequiredTime(trip.Batch.Recipe, trip.Bot) * fab.BatchesStarted:0} 秒）", Color.LightGreen);
                    return;
                }
                Failed(trip, interrupted, fab?.Failure ?? ending?.Describe() ?? endWhy, now);
                return;
            }
            // Scrap: in the machine and the machine started (the item may be gone already); the rest: in the target.
            bool done = trip.Plan.Exit == Exit.Scrap ? trip.Objective.IsCompleted : !item.Removed && trip.Target != null && item.Container == trip.Target;
            if (done)
            {
                switch (trip.Plan.Exit)
                {
                    case Exit.Refill:
                    case Exit.Swap: refilled++; StockLedger.Restored(RemedyKind.Refill, 1); break;
                    case Exit.Cross: crossed++; break;
                    case Exit.Back: broughtBack++; break;
                    case Exit.Scrap: scrapped++; break;
                    case Exit.Bin: binned++; break;
                }
                pass?.Count(trip.Plan.Exit, 1);
                if (trip.Plan.Exit == Exit.Back) { Log.Line($"[CWP 回收] {Label(item)} 帶回{HomeScope.PlaceName(HomeScope.PlaceOf(item.Submarine))}了（{item.Container?.Name}）", Color.LightGreen); }
                return;
            }
            Failed(trip, interrupted, (trip.Objective as AIObjectiveStockMove)?.Failure ?? (trip.Objective as AIObjectiveShelfSwap)?.Failure ?? ending?.Describe() ?? endWhy, now);
        }

        private static void Failed(Trip trip, bool interrupted, string why, double now)
        {
            var item = trip.Item;
            if (interrupted)
            {
                pass?.Leave("被打斷（下一輪再做）");
                return;
            }
            failures++;
            skip[item] = now + SkipTime;
            // 2.22.8 (W5, <BoardFixes jobswave2>): the same wait is the bot's failure memory on this item's job (a batch or a scrap
            // run: CraftRetry; a carry: Failed), so the board's appraisal says why; the item's own wait stays its eligibility.
            if (BoardJobs.Wave2) { FailMemory.Note(trip.Bot, JobKey(item), trip.Plan.Exit is Exit.Scrap or Exit.Recycle ? EndCause.CraftRetry : EndCause.Failed, now, why, (float)SkipTime); }
            // Had it in hand and never got there: the shelf, bin, cabinet or machine is left out of this bot's next plans
            // (HomeFor, the bin, the crossing, the deconstructor), so the next try goes somewhere else. Not reaching the item
            // itself is the item's wait (skip), not the target's.
            bool carried = !item.Removed && item.GetRootInventoryOwner() == trip.Bot;
            if (trip.Target != null && carried && Vector2.Distance(trip.Bot.WorldPosition, trip.Target.WorldPosition) > 250f) { Storage.MarkUnreachable(trip.Bot, trip.Target); }
            // A batch that didn't start: its kind isn't recycled for a while (another batch would fetch the materials again).
            if (trip.Plan.Exit == Exit.Recycle) { noBatch[item.Prefab] = (now + SkipTime, $"上次回收沒做成（{why ?? "?"}），{SkipTime / 60:0} 分鐘內不再試"); }
            string where = item.Removed ? "不見了" : item.GetRootInventoryOwner() == trip.Bot ? "還在身上" : item.ParentInventory == null ? "在地上" : $"在 {item.Container?.Name}";
            pass?.Leave($"沒做成（{why ?? "?"}）");
            Log.Line($"[CWP 回收] {trip.Bot.Name} {trip.What} 沒做成（{why ?? "?"}；{item.Name} {where}）→ {SkipTime / 60:0} 分鐘內不再試", Color.Orange);
        }
    }
}
