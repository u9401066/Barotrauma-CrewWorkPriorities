// 2.22.1 P3: the stock targets' jobs on the work board (SPEC §6.2 steps 1 and 2): a spare out of its home moved to its storage
// home, a station spare above the station's reserve drawn to the sub (re-owned once in the bot's hands). Every job goes
// through HomeJobs.Publish; nothing here picks its own bot.
using Barotrauma;
using Barotrauma.Items.Components;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>The registry of the stock targets' home jobs, the move and draw jobs, and how each one ends.</summary>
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
            /// <summary>The target itself (moves and draws).</summary>
            public StockTarget Target;
            /// <summary>The item moved, drawn or deconstructed.</summary>
            public Item Item;
            /// <summary>A draw from the station (re-owned to the sub once in hand).</summary>
            public bool Draw;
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
        private static readonly Dictionary<WorkKey, StockJob> jobs = new Dictionary<WorkKey, StockJob>();
        /// <summary>Items and fabricators not offered again before a time (a job for them failed).</summary>
        private static readonly Dictionary<Entity, double> skip = new Dictionary<Entity, double>();
        /// <summary>After a failed job its item or machine waits this long.</summary>
        private const double SkipFor = 300.0;

        /// <summary>The live jobs (the monitor, the live check, the decon bins).</summary>
        internal static IReadOnlyCollection<StockJob> Jobs => jobs.Values;

        /// <summary>The entity is not to be offered now (a job of it failed lately).</summary>
        internal static bool Skipped(Entity e, double now) => e != null && skip.TryGetValue(e, out double until) && now < until;

        /// <summary>Not offered again for <see cref="SkipFor"/> seconds.</summary>
        internal static void Skip(Entity e, double now)
        {
            if (e == null) { return; }
            if (skip.Count > 256) { foreach (var old in skip.Where(p => p.Value <= now).Select(p => p.Key).ToList()) { skip.Remove(old); } }
            skip[e] = now + SkipFor;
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
                refusedAt = Timing.TotalTime;
                return false;
            }
            jobs[job.Key] = job;
            return true;
        }

        /// <summary>
        /// Once a second: a job the board no longer has is forgotten; a drawn spare in its bot's hands becomes the sub's (the
        /// ownership guard would refuse a station thing in a sub cabinet); a granted move or draw whose item, not yet picked up,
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
                if (job.Draw && job.Bot != null && job.Item != null && !job.Item.Removed && job.Item.GetRootInventoryOwner() == job.Bot &&
                    (!HomeScope.Recorded(job.Item, out var origin) || origin != HomePlace.Sub))
                {
                    HomeScope.Record(job.Item, HomePlace.Sub);
                }
            }
            FollowOrders(now);
        }

        /// <summary>
        /// Steps 1 and 2 of closing a gap (SPEC §6.2), life targets first, then by value: the sub's spares out of their home are
        /// moved to it, then the station's spares above its reserve are drawn, one job per item, at most &lt;HomeStock maxjobs&gt;.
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
                var mine = jobs.Values.Where(j => j.TargetKey == t.Key && j.Task == HomeTask.Stock).ToList();
                int room = row.Gap.Missing - mine.Count;
                int draws = Math.Min(room - Math.Max(0, row.Loose.Count - mine.Count(j => !j.Draw)), row.Gap.Drawable - mine.Count(j => j.Draw));
                foreach (var item in row.Loose)
                {
                    if (room <= 0 || open >= Settings.MaxJobs) { break; }
                    claimed ??= Fabrication.ClaimedItems();
                    // 2.25.0: one nobody of ours can put away (locked cabinets) is no job (as the ledger's moves and the floor sweep).
                    if (!Free(item, now, claimed) || !Storage.AnyoneMayPut(item, now)) { continue; }
                    if (OfferMove(t, item, value, draw: false)) { room--; open++; }
                }
                foreach (var item in row.Spares)
                {
                    if (draws <= 0 || room <= 0 || open >= Settings.MaxJobs) { break; }
                    claimed ??= Fabrication.ClaimedItems();
                    if (!Free(item, now, claimed)) { continue; }
                    if (OfferMove(t, item, value, draw: true)) { room--; draws--; open++; }
                }
            }
        }

        /// <summary>
        /// An item nobody has, no job holds, no failed job set aside, another planner hasn't claimed, not kept for an operation or a
        /// hand-over (2.22.10.2 recheck 2, r2b-3: FloorSweep.Kept, SPEC K3.2), and the players-first rule lets go.
        /// </summary>
        private static bool Free(Item item, double now, HashSet<Item> claimed) =>
            !item.Removed && item.GetRootInventoryOwner() is not Character && !Skipped(item, now) && !claimed.Contains(item) && !Fabrication.PlayerMade(item) &&
            !FloorSweep.Kept(item) &&
            !jobs.ContainsKey(new WorkKey(WorkKind.Restock, item.ID, (int)HomeTask.Stock)) && TakeGate.Judge(item) == PlayerFirstVerdict.Free;

        /// <summary>One move (to its storage home on the sub) or draw (from the station's cabinet to the sub's) job for the item.</summary>
        private static bool OfferMove(StockTarget t, Item item, float value, bool draw)
        {
            var job = new StockJob
            {
                Key = new WorkKey(WorkKind.Restock, item.ID, (int)HomeTask.Stock),
                Task = HomeTask.Stock,
                TargetKey = t.Key,
                Target = t,
                Item = item,
                Draw = draw,
            };
            string label = draw ? $"從哨站拿{item.Name}補{t.Label}" : $"把{item.Name}收好補{t.Label}";
            return Offer(job, label, value, item.CurrentHull, draw ? HomePlace.Station : HomePlace.Sub,
                draw ? null : bot => Storage.MayPut(bot, item, Timing.TotalTime) ? HullChart.Seconds(bot, item.CurrentHull) : float.PositiveInfinity, bot => StartMove(job, bot), null,
                () => !item.Removed && (job.Bot != null ? item.GetRootInventoryOwner() == job.Bot || Waiting(job) : Waiting(job) && RowOpen(t.Key)));
        }

        /// <summary>The item still lies where the job finds it: loose on the sub (a move) or in the station's cabinet (a draw).</summary>
        private static bool Waiting(StockJob job) => SpotOf(job.Target, job.Item) == (job.Draw ? Spot.StationStocked : Spot.SubLoose);

        /// <summary>The target's gap is still open as of the last count.</summary>
        private static bool RowOpen(string key) => rows.Any(r => r.Target.Key == key && r.Gap.Missing > 0);

        /// <summary>
        /// Granted: the cabinet on the sub it goes into (a draw asks as if it were the sub's already: the ownership boundary would
        /// refuse every sub cabinet for a station thing), the take gate, then vanilla's move-item objective at the home job's
        /// priority. Null (the lease is released) when there is nowhere to put it or the gate refuses.
        /// </summary>
        private static AIObjective StartMove(StockJob job, Character bot)
        {
            var item = job.Item;
            if (item.Removed || bot.AIController is not HumanAIController ai || !TakeGate.May(item, bot, Audit.Mechanism.Stock)) { return null; }
            ItemContainer container;
            if (job.Draw)
            {
                bool had = HomeScope.Recorded(item, out var before);
                HomeScope.Record(item, HomePlace.Sub);
                container = Storage.ContainerIn(bot, item, HomePlace.Sub)?.GetComponent<ItemContainer>();
                if (had) { HomeScope.Record(item, before); } else { HomeScope.Forget(item); }
            }
            else
            {
                container = Storage.HomeFor(item, bot);
            }
            if (container == null)
            {
                Skip(item, Timing.TotalTime);
                Note($"{bot.Name}：{item.Name} 在船上沒有地方收（{Storage.HomeReason(item)}），{SkipFor / 60:0} 分鐘內不再搬");
                return null;
            }
            var manager = ai.ObjectiveManager;
            var move = new AIObjectiveMoveItem(bot, item, manager, null, container) { DropIfFails = false, Equip = false };
            // 2.22.7 S7-11: a draw from the station is shown as 母港搬運(…), not 整理彈藥(…); still Stock (damage control defers it).
            Executor.Trips.Add(manager, move, new TripInfo(job.Draw ? GearKind.Stock : GearKind.Stow, $"{(job.Draw ? "從哨站補" : "補庫存")}→{item.Name}", Fixes.HomeJobPriority.Value, Cond.Peace) { Word = job.Draw ? TripInfo.HarborWord : null });
            if (!manager.Objectives.Contains(move)) { return null; }
            Note($"{bot.Name} {(job.Draw ? "從哨站拿" : "收好")} {item.Name} → {container.Item.Name} @ {Storage.HullName(container.Item.CurrentHull)}（{job.Target.Label} 不夠）");
            return move;
        }

        /// <summary>
        /// A job ended: it leaves the registry. A move or draw that didn't arrive sets its item aside for a while; a drawn spare
        /// that didn't reach the sub is the station's again (and is put away there). Crafts and the bin's runs are told.
        /// </summary>
        private static void End(StockJob job, LeaseEnd end, string why)
        {
            job.Over = true;
            if (jobs.TryGetValue(job.Key, out var held) && held == job) { jobs.Remove(job.Key); }
            double now = Timing.TotalTime;
            switch (job.Task)
            {
                case HomeTask.Craft: CraftEnded(job, end, why, now); return;
                case HomeTask.Decon: DeconBins.Ended(job, end, why, now); return;
            }
            var item = job.Item;
            if (item == null || item.Removed || job.Bot == null) { return; }
            bool arrived = item.GetRootInventoryOwner() is not Character && HomeScope.PlaceOf(item.Submarine) == HomePlace.Sub && item.Container != null &&
                item.Container.GetComponent<Fabricator>() == null && item.Container.GetComponent<Deconstructor>() == null;
            if (arrived)
            {
                if (job.Draw) { HomeScope.Record(item, HomePlace.Sub); }
                return;
            }
            Skip(item, now);
            if (job.Draw) { HomeScope.Record(item, HomePlace.Station); }
            if (item.GetRootInventoryOwner() == job.Bot && job.Bot.AIController is HumanAIController ai) { ai.StoreItem(item); }
            Note($"{job.Bot.Name} {(job.Draw ? "從哨站拿" : "收")} {item.Name} 沒完成（{(string.IsNullOrEmpty(why) ? end.ToString() : why)}），{SkipFor / 60:0} 分鐘內不再搬");
        }
    }
}
