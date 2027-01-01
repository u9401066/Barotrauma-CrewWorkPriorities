// contract 2.22.7 C0 (SPEC-2.22.7 §3.7, §3.6, BoardJobs wave 2); body K2. App/BoardKinds.Logistics calls Publish once a second as
// a board-job source (its own try and perf slot). Each move the restock pass found (Storage.TryReshelve: a refill, a shelf
// rotation, a gather, the old zone move) is one job (ErrandSource.StorageMove 8, Target the item, Rest at the old band
// <Storage reshelvepriority>, class Chore, 0 lives: A-7.5) until a pass no longer finds it (two scans); at most <Storage
// moves> under way as before. 2.22.7 also carries the ledger's sale-pile remedies (StockLedger.Needs(SalePile): a remedy's
// Target is the item to move, the contract K2 reads; none until K1 merges) into the pile the players designated. The grant
// is 2.22.6's AIObjectiveMoveItem (DropIfFails false) through the trip table (Cond.Peace), timed out after 120 s; the end is
// Settle (Storage.Gather.cs), as 2.22.6 judged it.
using Barotrauma;
using Barotrauma.Items.Components;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>2.22.7 (K2): reshelving and the sale pile as wave-2 board jobs.</summary>
    internal static partial class Storage
    {
        /// <summary>The board's source number of a storage move (ErrandSource.StorageMove).</summary>
        private const int Source = (int)ErrandSource.StorageMove;
        /// <summary>The report group (the round line 雜務's 收納).</summary>
        private const string Group = "收納";
        /// <summary>A wanted move no pass has found again for this long is dropped (two scans and a little).</summary>
        private const double WantFor = 2 * ScanInterval + 2.0;
        /// <summary>The ledger's sale-pile needs (reused).</summary>
        private static List<Need> saleNeeds => Mine.saleNeeds;

        /// <summary>
        /// Once a second (BoardJobs.Sources, &lt;BoardFixes jobswave2&gt;, &lt;Storage enabled reshelve&gt;): the wanted moves as
        /// board jobs while storage work may go on, and the ledger's sale-pile remedies as new moves. No allocation for a move
        /// already found.
        /// </summary>
        internal static void Publish(double now)
        {
            // Revoke queued jobs immediately when consent expires or a player moves either end.
            for (int i = moves.Count - 1; i >= 0; i--)
            {
                var m = moves[i];
                if (m.Cargo && m.Bot == null && (!CargoSpace.Clearing || !CargoOccupant(m.From, m.Item, now) ||
                    !CargoFurniture(m.From) || !CargoFurniture(m.To) || !StillFits(m))) { moves.RemoveAt(i); }
            }
            if (!BoardJobs.Wave2 || !Settings.Enabled || !Settings.Reshelve || !Config.Enabled || !Config.IsAuthority || !ShipMode.Gate(ShipGate.Chores)) { return; }
            FindSales(now);
            FindCargoMove(now);
            if (moves.Count == 0) { return; }
            DropStale(now);
            // 2.25.0 (play 12-22: 226 grants, 61 moves done): none beyond the moves at once, nor one that has no room any more.
            if (Running(null) >= MaxMoves) { return; }
            foreach (var m in moves)
            {
                if (m.Bot != null || m.Item.Removed || !StillFits(m)) { continue; }
                m.Job.Offer = BoardJobs.ChoreOffer(m.Item.ID, Source, m.Job.Offer.Label, "Storage", Settings.ReshelvePriority, WorkClass.Chore, m.From.Item.CurrentHull);
                BoardJobs.Publish(m.Job);
            }
        }

        /// <summary>The move can still be made: the thing where it was found, and room where it goes that nobody else is about to fill.</summary>
        private static bool StillFits(Move m) =>
            Stationary(m.From) && (m.Item.Container == m.From.Item || m.Item.RootContainer == m.From.Item) && HasPlace(m.To.Container, m.Item, m.Bot);

        /// <summary>If an item move started first, the floor sweep waits for the crate to be free.</summary>
        internal static bool UsingCrate(Item crate)
        {
            if (!IsCrate(crate)) { return false; }
            foreach (var move in moves)
            {
                if (move.Bot == null || move.Item.Removed) { continue; }
                if (move.To.Item == crate || (move.From.Item == crate && move.Item.Container == crate)) { return true; }
            }
            return false;
        }

        /// <summary>Moves under way (by <paramref name="bot"/>; null: by anyone).</summary>
        private static int Running(Character bot)
        {
            int n = 0;
            foreach (var m in moves)
            {
                if (m.Bot != null && (bot == null || m.Bot == bot)) { n++; }
            }
            return n;
        }

        /// <summary>A move found: wanted (its board job built once), or found again (fresh again).</summary>
        private static void Want(Move job, double now)
        {
            job.WantAt = now;
            string label = job.Sale ? $"待售：{job.Item.Name}" : $"{(job.Gather ? "集中" : "歸位")}：{job.Item.Name}";
            var move = job;
            job.Job = new BoardJob
            {
                Offer = BoardJobs.ChoreOffer(job.Item.ID, Source, label, "Storage", Settings.ReshelvePriority, WorkClass.Chore, job.From.Item.CurrentHull),
                Appraise = (bot, offer) => Appraise(bot, move),
                Can = bot => move.Cargo ? CargoReady(move, bot) : Stationary(move.From) && Stationary(move.To) &&
                    move.From.Item.HasAccess(bot) && move.To.Item.HasAccess(bot) && !Unreachable(bot, move.To.Item),
                ActFor = bot => ActFor(bot, move),
                Wanted = () => moves.Contains(move) && (move.Bot != null || (Settings.Enabled && Settings.Reshelve && ShipMode.Gate(ShipGate.Chores) &&
                    !move.Item.Removed && Stationary(move.From) && Stationary(move.To) &&
                    (!move.Cargo || (CargoSpace.Clearing && move.Item.Container == move.From.Item)))),
                Closed = (bot, cause, why) => Closed(move, bot, cause, why),
                Group = Group,
                AtOnce = MaxMoves,
            };
            moves.Add(job);
        }

        /// <summary>Wanted moves no pass found again within <see cref="WantFor"/> are dropped (their item may have moved meanwhile).</summary>
        private static void DropStale(double now)
        {
            for (int i = moves.Count - 1; i >= 0; i--)
            {
                var m = moves[i];
                if (m.Bot == null && (now - m.WantAt > WantFor || m.Item.Removed)) { moves.RemoveAt(i); }
            }
        }

        /// <summary>
        /// The ledger's sale-pile remedies (K1: a Storage gap whose remedy is the sale pile, Target the surplus item): a move of
        /// that item into the pile the players designated, when it may be sold (ItemPrefab.CanBeSold, ItemPrefab.cs :643, Ref R97, V18), a bot
        /// may move it, and it lies at the pile's home place. Nothing without a pile. 2.22.7 recheck 4: the pile of the zone's
        /// own home place (r4b-3), and the named item judged again (ForSale: the kind's surplus less the sales under way, r4b-1).
        /// </summary>
        private static void FindSales(double now)
        {
            if (!SalesRun) { return; }
            if (!RoomOn || StockLedger.Needs(RemedyKind.SalePile, saleNeeds) == 0) { return; }
            int added = 0;
            foreach (var need in saleNeeds)
            {
                var place = need.Key.Stock.Scope != 0 ? HomePlace.Station : HomePlace.Sub;
                var to = SaleBoxAt(place);
                if (to == null || !PileSells(to.Item)) { continue; }
                foreach (var r in need.Remedies)
                {
                    if (r.Kind != RemedyKind.SalePile || added >= Weights.Default.MaxLivePerSource) { continue; }
                    // 2.22.7 review (ledger-1): the remedy names the zone's surplus item (StockLedger.BuildNeed); gone or taken
                    // since: the zone's next one.
                    var item = Entity.FindEntityByID((ushort)r.Target) as Item;
                    if (item == null || item.Removed || Busy(item) || InSalePile(item) || !ForSale(item, now, place)) { item = SaleCandidate(need.Key.Stock, now); }
                    if (item == null || item.Removed || !Sellable(item) || Busy(item) || InSalePile(item)) { continue; }
                    if (item.Container is not Item holder || BoxOf(holder) is not Box from || from.Place != to.Place || !to.Container.Inventory.CanBePut(item)) { continue; }
                    Want(new Move { Item = item, From = from, To = to, Sale = true, Toward = "待售櫃" }, now);
                    SaleWantAt = now;
                    added++;
                }
            }
        }

        /// <summary>The sale pile's box at <paramref name="place"/> (FindSales; 2.22.7 review jobs-14: built once per pile, no allocation per second).</summary>
        private static Box SaleBoxAt(HomePlace place)
        {
            var pile = SalePileAt(place);
            var box = pile?.GetComponent<ItemContainer>();
            if (box?.Inventory == null) { return null; }
            ref var cached = ref saleBoxes[(int)place];
            if (cached == null || cached.Item != pile || cached.Container != box)
            {
                cached = new Box { Item = pile, Container = box, Zone = BoxOf(pile)?.Zone ?? Zone.None, Place = HomeScope.PlaceOf(pile.Submarine), Why = "待售" };
            }
            return cached;
        }

        /// <summary>The sale piles' boxes by home place (SaleBoxAt; rebuilt when a pile changes).</summary>
        private static Box[] saleBoxes => Mine.saleBoxes;

        /// <summary>2.22.7 review (ledger-1): the sale pile's moves are published now (the reshelving source runs on the board).</summary>
        internal static bool SalesRun => BoardJobs.Wave2 && Settings.Enabled && Settings.Reshelve && Config.Enabled && Config.IsAuthority;

        /// <summary>Game seconds a sale-pile move was last wanted (self-check 物流 (b); -infinity: none this round).</summary>
        internal static double SaleWantAt { get => Mine.SaleWantAt; private set => Mine.SaleWantAt = value; }

        /// <summary>One bot's cell: at the move's home place with a free pocket and access to the cabinet; the walk to it.</summary>
        private static Appraisal Appraise(Character bot, Move m)
        {
            if (!Stationary(m.From) || !Stationary(m.To)) { return Appraisal.Blocked("整箱搬運中"); }
            if (bot.CurrentHull == null || !HomeScope.IsHome(bot.Submarine) || HomeScope.PlaceOf(bot.Submarine) != m.From.Place) { return Appraisal.Blocked("不在這個家"); }
            if (bot.Inventory is not CharacterInventory inv || !HasFreeSlot(inv)) { return Appraisal.Blocked("口袋滿了"); }
            if (m.Cargo)
            {
                if (!CargoReady(m, bot)) { return Appraisal.Blocked("目前不能搬這件裝備"); }
                return ChoreBoard.Trip(bot, m.From.Item.CurrentHull, m.To.Item.CurrentHull, WorkClass.Chore, m.Item.ID);
            }
            if (!m.From.Item.HasAccess(bot)) { return Appraisal.Blocked("打不開這個櫃子"); }
            // 2.25.0: found by a bot with the key, granted to one without it (12-22: magazines for the locked cabinet, given up twice).
            if (!m.To.Item.HasAccess(bot) || Unreachable(bot, m.To.Item)) { return Appraisal.Blocked("打不開或走不到要放的櫃子"); }
            return BoardJobs.ChoreAppraisal(bot, m.From.Item.CurrentHull, Weights.Default.DefaultWork, WorkClass.Chore, m.Item.ID);
        }

        /// <summary>
        /// The grant (or the old pick): fewer than &lt;Storage moves&gt; other moves under way, the item still where it was found
        /// and movable by this bot, room where it goes; then 2.22.6's move at the reshelve priority. Null: not now.
        /// </summary>
        private static Actuation ActFor(Character bot, Move m)
        {
            double now = GameClock.Now;
            var manager = (bot?.AIController as HumanAIController)?.ObjectiveManager;
            if (manager == null || m.Bot != null || !ShipMode.Gate(ShipGate.Chores) || !moves.Contains(m)) { return null; }
            if (Running(null) >= MaxMoves || bot.Inventory is not CharacterInventory inv || !HasFreeSlot(inv) || DivingGear.OrderKeepsGear(manager)) { return null; }
            if (!Stationary(m.From) || !Stationary(m.To) || !(m.Item.Container == m.From.Item || m.Item.RootContainer == m.From.Item) ||
                !m.From.Item.HasAccess(bot) || !m.From.Item.IsInteractable(bot)) { return null; }
            if (m.Cargo ? !CargoReady(m, bot) : !Movable(m.Item, bot, now, spent: m.Refill) || !HasPlace(m.To.Container, m.Item, bot)) { return null; }
            AIObjectiveMoveItem objective = m.Cargo ? new AIObjectiveStockMove(bot, manager, m.Item, m.To.Container)
            {
                // One specific piece, never remove a destination's contents, never drop on failure.
                KeepOnFail = true,
                CanTake = item => CargoReady(m, bot)
            } : new AIObjectiveMoveItem(bot, m.Item, manager, null, m.To.Container)
            {
                TakeWholeStack = true,
                // Can't put it in: the bot keeps it and tidies it away later (never left on the floor).
                DropIfFails = false,
                Equip = false
            };
            string what = m.Sale ? $"待售{m.Item.Name}" : m.Gather ? $"集中{m.Item.Name}" : $"歸位{m.Item.Name}";
            var act = BoardJobs.Carry(bot, objective, new TripInfo(GearKind.Stow, what, Settings.ReshelvePriority, Cond.Peace), lease => AbortMove(m));
            if (act == null) { return null; }
            // 2.22.7 recheck 3 (r3a-2): only its own time limit is a failure; its other stops are the bot called away.
            act.AbortTimedOut = lease => m.TimedOut;
            m.Bot = bot;
            m.Objective = objective;
            m.Started = now;
            m.TimedOut = false;
            m.HeldSince = double.NaN;
            m.StartGap = Microsoft.Xna.Framework.Vector2.Distance(m.Item.WorldPosition, m.To.Item.WorldPosition);
            SayStart(bot, m);
            return act;
        }

        /// <summary>
        /// The run's own stop: the bot no longer free (called away), no place left for what it carries (2.26.0: it keeps it), or 120 s (a
        /// timeout while it was its current work: a failure).
        /// </summary>
        private static string AbortMove(Move m)
        {
            if (m.Bot == null) { return null; }
            if (m.Item.Container == m.From.Item && !Stationary(m.From)) { return "整箱搬運中"; }
            if (m.Cargo && m.Item.Container != m.To.Item && !CargoReady(m, m.Bot)) { return "貨架搬運條件已變"; }
            if (double.IsNaN(m.HeldSince) && m.Item.GetRootInventoryOwner() == m.Bot) { m.HeldSince = GameClock.Now; }
            if (LostPlace(m.To.Item, m.Item, m.Bot) is string lost) { return lost; }
            var manager = (m.Bot.AIController as HumanAIController)?.ObjectiveManager;
            bool running = manager != null && m.Bot.IsBot && WorldState.IsAvailable(m.Bot);
            if (running && GameClock.Now - m.Started < MoveTimeout) { return null; }
            m.TimedOut = running && manager.CurrentObjective == m.Objective;
            return manager == null ? "人不在了" : WhyOff(manager, m.Objective, running, MoveTimeout);
        }

        /// <summary>A move's run ended (leased or legacy): no longer under way, judged by Settle.</summary>
        private static void Closed(Move m, Character bot, EndCause cause, string why)
        {
            if (m.Bot == null || bot != m.Bot) { return; }
            moves.Remove(m);
            if (!m.Item.Removed)
            {
                Settle(m, cause, why, GameClock.Now);
                if (m.Cargo && m.Item.Container != m.To.Item && m.Item.RootContainer != m.To.Item)
                {
                    CargoSpace.CheckArrival(m.Item);
                }
            }
            m.Bot = null;
        }
    }
}
