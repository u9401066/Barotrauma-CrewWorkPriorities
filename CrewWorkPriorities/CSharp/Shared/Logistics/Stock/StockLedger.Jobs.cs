// 2.22.7 K1 (SPEC-2.22.7 §3.2 Move row, rules "Calm only", "Stake", "One job per need key", §11): the board-job source of the
// ledger's own work away from StockTargets' docked loop: a loose unit of a sub row with a gap is carried to its home
// (ErrandSource.StockMove 38, one unit a job: at most 2, §3.2), its fabricator runs (ErrandSource.StockCraft 39) are
// StockLedger.Crafts.cs. At most 3 live jobs a row and 8 on the board (Weights.LedgerJobsPerRow, LedgerJobsMax). Each job is
// built once and republished every second with a fresh offer (no allocation per second after the first, as Recovery.Doors).
// The vanilla move: AIObjectiveStockMove (AIObjectiveMoveItem by type, DropIfFails false); the board picks the bot.
using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>The ledger's own board jobs: the moves of loose units at sea, and the source that publishes them and the crafts.</summary>
    internal static partial class StockLedger
    {
        /// <summary>The report group of the ledger's jobs.</summary>
        private const string JobGroup = "庫存帳";
        /// <summary>The work on site of one move (s, the stake's d).</summary>
        private const float MoveWork = 10f;
        /// <summary>Measure scale (distance in hundreds of units).</summary>
        private const float DistanceScale = 100f;
        /// <summary>Measure offset once the unit is in hand (above any walk to it, so the pickup counts as progress).</summary>
        private const float Carried = 100000f;
        /// <summary>The crew-list label of a move (vanilla's cleanup order).</summary>
        private static readonly Identifier CleanupLabel = "cleanupitems".ToIdentifier();

        /// <summary>One loose unit's move job, built once.</summary>
        private sealed class MoveJob
        {
            /// <summary>The unit.</summary>
            public Item Item;
            /// <summary>The row it closes (its target row is read at each second).</summary>
            public Row Row;
            /// <summary>The job's key (Job, the item, StockMove).</summary>
            public WorkKey Key;
            /// <summary>The offer's label.</summary>
            public string Label;
            /// <summary>The job published each second.</summary>
            public BoardJob Job;
            /// <summary>Granted: the bot and the container it carries the unit to (null while not granted).</summary>
            public Character Bot;
            /// <summary>The container the granted bot carries the unit to.</summary>
            public ItemContainer Home;
        }

        /// <summary>The move jobs by item id.</summary>
        private static readonly Dictionary<int, MoveJob> moves = new Dictionary<int, MoveJob>();
        /// <summary>The items whose move was published this second.</summary>
        private static readonly HashSet<int> heardMoves = new HashSet<int>();
        /// <summary>Scratch: the jobs to forget.</summary>
        private static readonly List<int> staleJobs = new List<int>();
        /// <summary>2.23.1: why loose units stay where they lie, in words.</summary>
        private const string NoRoomWords = "船上能放它的櫃子都滿了或打不開：先空出位置或打開櫃子才收得進去";
        /// <summary>Items another planner has on its list (Fabrication.ClaimedItems), asked once per second when a move is looked for.</summary>
        private static HashSet<Item> claimed;

        /// <summary>The ledger's move and craft jobs open now (the domain's Respond count).</summary>
        internal static int LiveJobs => moves.Count + crafts.Count;

        /// <summary>
        /// The board-job source (App wires it, once a second): in a calm mode, away from StockTargets' docked loop (Covered),
        /// the ledger's moves and crafts for its sub rows whose first remedy they are, life-critical rows first.
        /// </summary>
        internal static void Publish(double now)
        {
            heardMoves.Clear();
            heardCrafts.Clear();
            claimed = null;
            if (On && BoardJobs.On && ShipMode.Gate(ShipGate.Ledger) && !Covered && order.Count > 0)
            {
                var w = Weights.Default;
                int total = LiveGranted();
                foreach (var row in order)
                {
                    if (total >= w.LedgerJobsMax) { break; }
                    if (row.Missing <= 0 || row.ReportOnly || row.Count == null || row.Side != HomeSide.Sub) { continue; }
                    if (row.First == RemedyKind.Move) { total += PublishMoves(row, now, Math.Min(w.LedgerJobsPerRow, w.LedgerJobsMax - total)); }
                    else if (row.First == RemedyKind.Craft && PlansAtSea) { total += PublishCraft(row, now); }
                }
            }
            DropStale();
        }

        /// <summary>The granted jobs still under way (they count against the caps).</summary>
        private static int LiveGranted()
        {
            int n = 0;
            foreach (var mj in moves.Values) { if (mj.Bot != null) { n++; } }
            foreach (var cj in crafts.Values) { if (cj.Bot != null) { n++; } }
            return n;
        }

        /// <summary>One row's moves: its loose units that are free, one job each, up to its missing count and <paramref name="room"/>.</summary>
        private static int PublishMoves(Row row, double now, float room)
        {
            int n = 0;
            foreach (var mj in moves.Values) { if (mj.Bot != null && mj.Row == row) { n++; } }
            row.Wait = null;
            if (n > 0) { row.JobAt = now; }
            int published = 0;
            bool kept = false, full = false;
            foreach (var item in row.Count.Loose)
            {
                if (n >= row.Missing || n >= room) { break; }
                if (moves.TryGetValue(item.ID, out var held) && held.Bot != null) { continue; }
                if (!Free(row, item, now))
                {
                    kept |= FloorSweep.Kept(item);
                    full |= NoPlaceFor(item, now);
                    continue;
                }
                if (OfferMove(row, item))
                {
                    n++;
                    published++;
                    row.JobAt = now;
                }
            }
            // 2.22.10.2 recheck 3 (r3a-1): only kept units (MoveWhy says so): a wait, not a missing job.
            // 2.23.1: only units no cabinet has room for: a wait with its reason (said by MoveWhy), until one is emptied.
            if (n == 0 && (kept || full)) { row.Wait = kept ? "開刀或交接要用" : NoRoomWords; }
            return published;
        }

        /// <summary>A unit nobody has, still loose, not set aside after a failed move, not another planner's, not a player's fresh output, not kept for an operation or a hand-over (FloorSweep.Kept), not one no cabinet has room for (2.23.1), and the players-first rule lets go.</summary>
        private static bool Free(Row row, Item item, double now)
        {
            if (item == null || item.Removed || item.GetRootInventoryOwner() is Character || StockTargets.Skipped(item, now)) { return false; }
            if (StockTargets.SpotOf(row.Count.Target, item) != StockTargets.Spot.SubLoose || Fabrication.PlayerMade(item)) { return false; }
            // 2.22.7 review (jobs-4): a unit the floor sweep carries or holds a job for is the sweep's (one job per physical item).
            if (BoardJobs.Busy(new WorkKey(WorkKind.Job, item.ID, (int)ErrandSource.FloorSweep))) { return false; }
            // 2.22.10.2 recheck 2 (r2b-3, SPEC K3.2): what a running operation keeps (Surgery.Keeps) or a hand-over set down is no move's.
            if (FloorSweep.Kept(item)) { return false; }
            if (NoPlaceFor(item, now)) { return false; }
            claimed ??= Fabrication.ClaimedItems();
            return !claimed.Contains(item) && TakeGate.Judge(item) == PlayerFirstVerdict.Free;
        }

        /// <summary>
        /// 2.23.1: the crew knows no cabinet has room for the kind (Storage's shared memory), or, 2.25.0, none of us can open one
        /// that has: no trip for it (the floor sweep's own test, Storage.Access.cs).
        /// </summary>
        private static bool NoPlaceFor(Item item, double now) => Storage.KnownNoPlace(item) || !Storage.AnyoneMayPut(item, now);

        /// <summary>2.22.7 review (jobs-4): the ledger's move of this unit is offered this second or under way (the floor sweep leaves it).</summary>
        internal static bool MoveLive(Item item) =>
            item != null && moves.TryGetValue(item.ID, out var mj) && mj.Item == item && (mj.Bot != null || heardMoves.Contains(item.ID));

        /// <summary>One unit's move job (Rest layer, Upkeep class): the cached job with this second's offer and stake.</summary>
        private static bool OfferMove(Row row, Item item)
        {
            if (!moves.TryGetValue(item.ID, out var mj) || mj.Item != item)
            {
                mj = NewMove(item, row);
                moves[item.ID] = mj;
            }
            mj.Row = row;
            var stake = new Stake(Layer.Rest, 0f, 0f, MoveWork, prevented: row.LivesPerUnit, points: row.Value);
            mj.Job.Offer = new WorkOffer(mj.Key, mj.Label, JobGroup, LeaseRules.ClassValue(WorkClass.Upkeep),
                siteHull: item.CurrentHull?.ID ?? 0, cls: WorkClass.Upkeep, ttl: 3f, stake: stake);
            // 2.23.1: heard first: Publish asks MoveWanted, which asks heardMoves, so the other way round no move was ever published
            // away from home (play 12-22: 補回 搬 0 in five rounds, "潛水衣（沒有工作）" in the self-check).
            heardMoves.Add(item.ID);
            if (BoardJobs.Publish(mj.Job)) { return true; }
            heardMoves.Remove(item.ID);
            return false;
        }

        /// <summary>Builds a unit's move job and its callbacks once.</summary>
        private static MoveJob NewMove(Item item, Row row)
        {
            var mj = new MoveJob
            {
                Item = item,
                Row = row,
                Key = new WorkKey(WorkKind.Job, item.ID, (int)ErrandSource.StockMove),
                Label = $"補{row.Label}：收好{item.Name}",
            };
            mj.Job = new BoardJob
            {
                Appraise = (bot, o) => AppraiseMove(bot, mj),
                Can = bot => !mj.Item.IgnoreByAI(bot) && Storage.MayPut(bot, mj.Item, Timing.TotalTime),
                Act = lease => ActMove(lease, mj),
                Wanted = () => MoveWanted(mj),
                Ended = (lease, end, why) => MoveEnded(lease, mj, end, why),
                Group = JobGroup,
            };
            return mj;
        }

        /// <summary>Still worth doing: granted, until the unit is put away; else still loose, published this second, the ledger on.</summary>
        private static bool MoveWanted(MoveJob mj)
        {
            var item = mj.Item;
            if (item == null || item.Removed) { return false; }
            if (mj.Bot != null) { return !Arrived(mj); }
            return On && heardMoves.Contains(item.ID);
        }

        /// <summary>
        /// One bot's appraisal: on our subs, the unit still loose and allowed to it by vanilla (IgnoreByAI), the walk there and
        /// back (the chart, twice), the way's risk within the Upkeep class's cap (property work: no life at stake).
        /// </summary>
        private static Appraisal AppraiseMove(Character bot, MoveJob mj)
        {
            var item = mj.Item;
            bool mine = mj.Bot == bot;
            if (!HomeScope.IsAtHome(bot)) { return Appraisal.Blocked("不在船上"); }
            var target = mj.Row.Count;
            if (!mine && (item.Removed || target == null || StockTargets.SpotOf(target.Target, item) != StockTargets.Spot.SubLoose)) { return Appraisal.Blocked("已經收好了"); }
            if (!mine && item.IgnoreByAI(bot)) { return Appraisal.Blocked("原版不讓拿"); }
            // 2.25.0: the grant's own search (HomeFor) would find nothing for this bot and set the unit aside for everyone.
            if (!mine && !Storage.MayPut(bot, item, Timing.TotalTime)) { return Appraisal.Blocked("打不開能放它的櫃子"); }
            var hull = (item.GetRootInventoryOwner() as Character)?.CurrentHull ?? item.CurrentHull;
            if (hull == null) { return Appraisal.Blocked("不在船艙裡"); }
            float seconds = HullChart.Seconds(bot, hull, running: false, out bool exact);
            if (float.IsInfinity(seconds) || float.IsNaN(seconds)) { return Appraisal.Blocked("走不到"); }
            var parts = HazardMap.Appraise(bot, hull.ID, MoveWork, running: false, fireWork: false, out string block);
            if (block != null) { return Appraisal.Blocked(block); }
            float risk = Risk.Combine(parts);
            if (!Risk.WithinCap(WorkClass.Upkeep, risk, 0f, Weights.Default, out string why)) { return Appraisal.Blocked(why ?? "太危險"); }
            return new Appraisal(seconds * 2f, exact, risk, parts, 0f, 0f, pickup: item.ID);
        }

        /// <summary>
        /// A grant: the unit's home on our subs (Storage.HomeFor; none: set aside 5 minutes and the lease let go), the take gate,
        /// then AIObjectiveStockMove to it (vanilla's GetItem and ContainItem), stopped once the ship leaves its calm mode or,
        /// before the pickup, once the unit is kept (FloorSweep.Kept).
        /// </summary>
        private static Actuation ActMove(BoardLease lease, MoveJob mj)
        {
            var bot = lease.Bot;
            var item = mj.Item;
            if (bot == null || item.Removed || mj.Row.Count == null) { return null; }
            var home = Storage.HomeFor(item, bot);
            if (home == null || home.Item.Removed || !WorldState.IsCrewSub(home.Item.Submarine))
            {
                StockTargets.Skip(item, Timing.TotalTime);
                Note($"{bot.Name}：{item.Name} 在船上沒有地方收（{Storage.HomeReason(item)}），5 分鐘內不再搬");
                return null;
            }
            if (!TakeGate.May(item, bot, Audit.Mechanism.Stock) || bot.AIController is not HumanAIController ai) { return null; }
            // 2.22.7 merge (NOTES-K3 §2): registered as a trip so it ranks at the home job's priority (an actuated StockMove reports
            // its own Priority field, 0: below Idle); refused by the executor's no-silent-replace rule: the lease is let go.
            var manager = ai.ObjectiveManager;
            var move = new AIObjectiveStockMove(bot, manager, item, home);
            if (!Executor.Trips.Add(manager, move, new TripInfo(GearKind.Stow, $"庫存→{item.Name}", Fixes.HomeJobPriority.Value, Cond.Peace)) ||
                !manager.Objectives.Contains(move)) { return null; }
            mj.Bot = bot;
            mj.Home = home;
            lease.Pickup = item.ID;
            Note($"{bot.Name} 收好 {item.Name} → {home.Item.Name} @ {Storage.HullName(home.Item.CurrentHull)}（{mj.Row.Label} 不夠）");
            return new Actuation
            {
                Label = CleanupLabel,
                Make = (l, m) => move,
                Measure = l => item.IsOwnedBy(l.Bot) ? Carried - Vector2.Distance(l.Bot.WorldPosition, home.Item.WorldPosition) / DistanceScale
                    : -Vector2.Distance(l.Bot.WorldPosition, item.WorldPosition) / DistanceScale,
                Done = l => Arrived(mj),
                // 2.22.10.2 recheck 3 (r3a-1, SPEC K3.2): Free only stops new moves; a granted one whose unit, not yet picked up,
                // an operation or a hand-over now keeps is stopped too (as FloorSweep.GuardKept); MoveEnded notes it.
                Abort = l => !ShipMode.Gate(ShipGate.Ledger) ? "船上有狀況" :
                    item.GetRootInventoryOwner() is not Character && FloorSweep.Kept(item) ? "開刀或交接要用" : null,
                StallAfter = Weights.Default.DefaultWork * 6f,
            };
        }

        /// <summary>The unit is put away: nobody holds it, it is in a container on our subs that is no fabricator or deconstructor.</summary>
        private static bool Arrived(MoveJob mj)
        {
            var item = mj.Item;
            if (item == null || item.Removed || item.GetRootInventoryOwner() is Character || item.Container == null) { return false; }
            return HomeScope.PlaceOf(item.Submarine) == HomePlace.Sub && item.Container.GetComponent<Fabricator>() == null &&
                item.Container.GetComponent<Deconstructor>() == null;
        }

        /// <summary>A move's lease ended: put away (counted as moved), or set aside 5 minutes with the reason (the failure memory is the board's).</summary>
        private static void MoveEnded(BoardLease lease, MoveJob mj, LeaseEnd end, string why)
        {
            var bot = mj.Bot;
            mj.Bot = null;
            mj.Home = null;
            if (bot == null || mj.Item == null || mj.Item.Removed) { return; }
            if (Arrived(mj))
            {
                Restored(RemedyKind.Move, 1);
                return;
            }
            StockTargets.Skip(mj.Item, Timing.TotalTime);
            if (mj.Item.GetRootInventoryOwner() == bot && bot.AIController is HumanAIController ai) { ai.StoreItem(mj.Item); }
            Note($"{bot.Name} 收 {mj.Item.Name} 沒完成（{(string.IsNullOrEmpty(why) ? end.ToString() : why)}），5 分鐘內不再搬");
        }

        /// <summary>Forgets the cached jobs not published this second and not under way (a lease keeps its own job in BoardJobs).</summary>
        private static void DropStale()
        {
            staleJobs.Clear();
            foreach (var pair in moves)
            {
                if (pair.Value.Bot == null && !heardMoves.Contains(pair.Key)) { staleJobs.Add(pair.Key); }
            }
            foreach (int id in staleJobs) { moves.Remove(id); }
            staleJobs.Clear();
            foreach (var pair in crafts)
            {
                if (pair.Value.Bot == null && !heardCrafts.Contains(pair.Key)) { staleJobs.Add(pair.Key); }
            }
            foreach (int id in staleJobs) { crafts.Remove(id); }
            staleJobs.Clear();
        }

        /// <summary>Round start: no jobs.</summary>
        private static void ResetJobs()
        {
            moves.Clear();
            crafts.Clear();
            heardMoves.Clear();
            heardCrafts.Clear();
            claimed = null;
        }
    }
}
