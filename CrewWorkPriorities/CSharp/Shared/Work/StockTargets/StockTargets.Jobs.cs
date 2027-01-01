// 2.22.1 P3: the stock targets' jobs on the work board (SPEC §6.2 step 1): a spare out of its home moved to its storage
// home. Step 2, the station's spares brought aboard, is the harbor's balance since 2.26.2 (Logistics/Harbor/Harbor.Balance.cs). Every
// job goes through HomeJobs.Publish; nothing here picks its own bot.
using Barotrauma;
using Barotrauma.Items.Components;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>The registry of the stock targets' home jobs, the move jobs, and how each one ends.</summary>
    internal static partial class StockTargets
    {
        /// <summary>One home job this module published, with what its callbacks need.</summary>
        internal sealed class StockJob
        {
            /// <summary>The board key (Restock, the entity, the HomeTask).</summary>
            public WorkKey Key;
            /// <summary>The task (Stock, Craft, Decon).</summary>
            public HomeTask Task;
            /// <summary>The published job.</summary>
            public HomeJob Home;
            /// <summary>The target it closes ("": a player's order or a bin).</summary>
            public string TargetKey = "";
            /// <summary>The target itself (moves).</summary>
            public StockTarget Target;
            /// <summary>The item moved or deconstructed.</summary>
            public Item Item;
            /// <summary>Craft: the fabricator, the recipe of this run and what it makes.</summary>
            public Fabricator Fab;
            /// <summary>Craft: the recipe this run makes.</summary>
            public FabricationRecipe Recipe;
            /// <summary>Craft: the player's order it serves (null: a stock target).</summary>
            public CraftOrder Order;
            /// <summary>Craft: the run makes the order's or target's product itself (not an ingredient first).</summary>
            public bool Final;
            /// <summary>The bot granted it, and its objective (null until granted).</summary>
            public Character Bot;
            /// <summary>The objective the granted bot runs.</summary>
            public AIObjective Objective;
            /// <summary>Decon: the bot's inventory and the machine's output before the run (what is new after is the run's).</summary>
            public HashSet<Item> Before;
            /// <summary>Decon: the deconstructor chosen at the start.</summary>
            public Deconstructor Machine;
            /// <summary>Decon: the bin's side (what comes out is recorded to it).</summary>
            public HomePlace Side;
            /// <summary>Ended (no longer wanted).</summary>
            public bool Over;
        }

        /// <summary>The live jobs by key.</summary>
        private static Dictionary<WorkKey, StockJob> jobs => Mine.jobs;
        /// <summary>Items and fabricators not offered again before a time (a job for them failed).</summary>
        private static Dictionary<Entity, double> skip => Mine.skip;
        /// <summary>After a failed job its item or machine waits this long.</summary>
        private const double SkipFor = 300.0;

        /// <summary>The live jobs (the monitor, the live check, the decon bins).</summary>
        internal static IReadOnlyCollection<StockJob> Jobs => jobs.Values;

        /// <summary>Only a real stock order joins the shortage, never the machine id or a player's unrelated order.</summary>
        internal static string StockGoalKey(WorkKey key) => jobs.TryGetValue(key, out var job) ? job.TargetKey : null;

        /// <summary>The entity is not to be offered now (a job of it failed lately).</summary>
        internal static bool Skipped(Entity e, double now) => e != null && skip.TryGetValue(e, out double until) && now < until;

        /// <summary>Not offered again for <see cref="SkipFor"/> seconds.</summary>
        internal static void Skip(Entity e, double now)
        {
            if (e == null) { return; }
            if (skip.Count > 256) { foreach (var old in skip.Where(p => p.Value <= now).Select(p => p.Key).ToList()) { skip.Remove(old); } }
            skip[e] = now + SkipFor;
        }

        /// <summary>After a job that ended without its work done: set aside, unless it was only handed to somebody else (2.27.0: that says nothing against the thing or the machine).</summary>
        internal static void SkipAfter(LeaseEnd end, Entity e, double now)
        {
            if (end != LeaseEnd.Relieved) { Skip(e, now); }
        }

        /// <summary>
        /// Publishes a job (HomeJobs.Publish); kept in the registry only when the board took it. Wanted false withdraws it;
        /// the end (Done, Released, Preempted...) is <see cref="End"/>.
        /// </summary>
        internal static bool Offer(StockJob job, string label, float value, Hull site, HomePlace place, Func<Character, float> cost,
            Func<Character, AIObjective> start, Func<BoardLease, bool> present, Func<bool> wanted)
        {
            if (jobs.ContainsKey(job.Key) || value <= 0f) { return false; }
            job.Home = new HomeJob
            {
                Offer = new WorkOffer(job.Key, label, Audit.Mechanism.Stock, value, siteHull: site?.ID ?? 0, cls: HomeTasks.ClassOf(job.Task)),
                Owner = Audit.Mechanism.Stock,
                Place = place,
                Cost = cost,
                Start = bot =>
                {
                    var objective = start(bot);
                    job.Bot = objective != null ? bot : null;
                    job.Objective = objective;
                    return objective;
                },
                Present = present,
                Wanted = () => !job.Over && wanted(),
                Ended = (lease, end, why) => End(job, end, why),
            };
            if (!HomeJobs.Publish(job.Home))
            {
                refusedAt = GameClock.Now;
                return false;
            }
            jobs[job.Key] = job;
            return true;
        }

        /// <summary>
        /// Once a second: a job the board no longer has is forgotten; a granted move whose item, not yet picked up,
        /// an operation or a hand-over now keeps (FloorSweep.Kept) is withdrawn; the player's crafts are followed.
        /// </summary>
        private static void Follow(double now)
        {
            foreach (var job in jobs.Values.ToList())
            {
                if (HomeJobs.Of(job.Key) != job.Home) { jobs.Remove(job.Key); continue; }
                // 2.22.10.2 recheck 3 (r3a-1, SPEC K3.2): Free only stops new moves; a granted one is stopped here (as FloorSweep.GuardKept).
                if (job.Task == HomeTask.Stock && job.Bot != null && job.Item != null && !job.Item.Removed &&
                    job.Item.GetRootInventoryOwner() is not Character && FloorSweep.Kept(job.Item))
                {
                    HomeJobs.Withdraw(job.Key, "開刀或交接要用");
                    continue;
                }
            }
            FollowOrders(now);
        }

        /// <summary>
        /// Step 1 of closing a gap (SPEC §6.2), life targets first, then by value: the sub's spares out of their home are
        /// moved to it, one job per item, at most &lt;HomeStock maxjobs&gt;.
        /// </summary>
        private static void PublishMoves(double now)
        {
            int open = jobs.Values.Count(j => j.Task == HomeTask.Stock);
            HashSet<Item> claimed = null;
            foreach (var row in rows.Where(r => r.Target.Side == HomeSide.Sub && r.Gap.Missing > 0).OrderByDescending(r => r.Target.LifeCritical)
                .ThenByDescending(r => HomeValue.OfStock(HomeTask.Stock, r.Target.Kind, r.Gap.Have, r.Gap.Want)).ToList())
            {
                var t = row.Target;
                float value = HomeValue.OfStock(HomeTask.Stock, t.Kind, row.Gap.Have, row.Gap.Want);
                int room = row.Gap.Missing - jobs.Values.Count(j => j.TargetKey == t.Key && j.Task == HomeTask.Stock);
                foreach (var item in row.Loose)
                {
                    if (room <= 0 || open >= Settings.MaxJobs) { break; }
                    claimed ??= Fabrication.ClaimedItems();
                    if (!Free(item, now, claimed)) { continue; }
                    if (OfferMove(t, item, value)) { room--; open++; }
                }
            }
        }

        /// <summary>
        /// An item nobody has, no job holds, no failed job set aside, another planner hasn't claimed, and one that may be offered at all
        /// (<see cref="Storage.MayOffer"/>).
        /// </summary>
        private static bool Free(Item item, double now, HashSet<Item> claimed) =>
            item.GetRootInventoryOwner() is not Character && !Skipped(item, now) && !claimed.Contains(item) &&
            !jobs.ContainsKey(new WorkKey(WorkKind.Restock, item.ID, (int)HomeTask.Stock)) && Storage.MayOffer(item, now, out _);

        /// <summary>One move (to its storage home on the sub) for the item.</summary>
        private static bool OfferMove(StockTarget t, Item item, float value)
        {
            var job = new StockJob
            {
                Key = new WorkKey(WorkKind.Restock, item.ID, (int)HomeTask.Stock),
                Task = HomeTask.Stock,
                TargetKey = t.Key,
                Target = t,
                Item = item,
            };
            return Offer(job, $"把{item.Name}收好補{t.Label}", value, item.CurrentHull, HomePlace.Sub,
                bot => Storage.MayPut(bot, item, GameClock.Now) ? HullChart.Seconds(bot, item.CurrentHull) : float.PositiveInfinity, bot => StartMove(job, bot), null,
                () => !item.Removed && (job.Bot != null ? item.GetRootInventoryOwner() == job.Bot || Waiting(job) : Waiting(job) && RowOpen(t.Key)));
        }

        /// <summary>The item still lies where the job finds it: loose on the sub.</summary>
        private static bool Waiting(StockJob job) => SpotOf(job.Target, job.Item) == Spot.SubLoose;

        /// <summary>The target's gap is still open as of the last count.</summary>
        private static bool RowOpen(string key) => rows.Any(r => r.Target.Key == key && r.Gap.Missing > 0);

        /// <summary>
        /// Granted: the cabinet on the sub it goes into, the take gate, then vanilla's move-item objective at the home job's
        /// priority. Null (the lease is released) when there is nowhere to put it or the gate refuses.
        /// </summary>
        private static AIObjective StartMove(StockJob job, Character bot)
        {
            var item = job.Item;
            if (item.Removed || bot.AIController is not HumanAIController ai || !TakeGate.May(item, bot, Audit.Mechanism.Stock)) { return null; }
            // Handed over with the thing in the last holder's pocket: he puts it away himself.
            if (item.GetRootInventoryOwner() is Character other && other != bot) { return null; }
            var container = Storage.HomeFor(item, bot);
            if (container == null)
            {
                Skip(item, GameClock.Now);
                Note($"{bot.Name}：{item.Name} 在船上沒有地方收（{Storage.HomeReason(item)}），{SkipFor / 60:0} 分鐘內不再搬");
                return null;
            }
            var manager = ai.ObjectiveManager;
            var move = new AIObjectiveMoveItem(bot, item, manager, null, container) { DropIfFails = false, Equip = false };
            Executor.Trips.Add(manager, move, new TripInfo(GearKind.Stow, $"補庫存→{item.Name}", Fixes.HomeJobPriority.Value, Cond.Peace));
            if (!manager.Objectives.Contains(move)) { return null; }
            Note($"{bot.Name} 收好 {item.Name} → {container.Item.Name} @ {Storage.HullName(container.Item.CurrentHull)}（{job.Target.Label} 不夠）");
            return move;
        }

        /// <summary>
        /// A job ended: it leaves the registry. A move that didn't arrive sets its item aside for a while. Crafts and the bin's runs are told.
        /// 2.27.0: handed to somebody else (who starts only after this, Leases.Grant) it stays offered for him, unless the machine runs already
        /// or the thing is gone: it was called over, so the next one was stopped within a second and the thing waited five minutes after all.
        /// </summary>
        private static void End(StockJob job, LeaseEnd end, string why)
        {
            bool goesOn = end == LeaseEnd.Relieved && job.Objective is not AIObjectiveFabricate { Started: true } && job.Item?.Removed != true;
            job.Over = !goesOn;
            if (!goesOn && jobs.TryGetValue(job.Key, out var held) && held == job) { jobs.Remove(job.Key); }
            double now = GameClock.Now;
            switch (job.Task)
            {
                case HomeTask.Craft: CraftEnded(job, end, why, now); break;
                case HomeTask.Decon: DeconBins.Ended(job, end, why, now); break;
                default: MoveEnded(job, end, why, now); break;
            }
            if (goesOn) { (job.Bot, job.Objective) = (null, null); }
        }

        /// <summary>A move ended: arrived, or its item is put away by the one who has it and (not handed over) set aside for a while.</summary>
        private static void MoveEnded(StockJob job, LeaseEnd end, string why, double now)
        {
            var item = job.Item;
            if (item == null || item.Removed || job.Bot == null) { return; }
            bool arrived = item.GetRootInventoryOwner() is not Character && HomeScope.PlaceOf(item.Submarine) == HomePlace.Sub && item.Container != null &&
                item.Container.GetComponent<Fabricator>() == null && item.Container.GetComponent<Deconstructor>() == null;
            if (arrived) { return; }
            SkipAfter(end, item, now);
            if (item.GetRootInventoryOwner() == job.Bot && job.Bot.AIController is HumanAIController ai) { ai.StoreItem(item); }
            Note($"{job.Bot.Name} 收 {item.Name} 沒完成（{(string.IsNullOrEmpty(why) ? end.ToString() : why)}）{(end == LeaseEnd.Relieved ? "" : $"，{SkipFor / 60:0} 分鐘內不再搬")}");
        }
    }
}
