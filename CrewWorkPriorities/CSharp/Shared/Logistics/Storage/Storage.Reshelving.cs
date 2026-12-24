using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>Misplaced things moved back (refills, the shelf rotation, the old zone moves); what players put somewhere stays there.</summary>
    internal static partial class Storage
    {
        /// <summary>A player put it there on purpose (2.22.2 M4: called by Ownership.PutPostfix for a container's inventory).</summary>
        internal static void PlayerPutPostfix(ItemInventory __instance, Item item, Character user, bool __result)
        {
            try
            {
                // FIXPLAN-1218 S7-1: any put of a kind into a home cabinet ends that place's "nowhere" memory of it.
                if (__result && Config.IsAuthority) { NoPlacePut(__instance, item); }
                if (!__result || item == null || user == null || !user.IsPlayer || !Config.IsAuthority) { return; }
                var container = __instance?.Container?.Item;
                // 2.26.2: a sled in his hands too: he loaded it for a trip, put it down, and two minutes later its battery was gone.
                if (container == null || !(IsHomeStorage(container.RootContainer ?? container) || (IsSled(container) && IsStorageLike(container)))) { return; }
                if (placedByPlayer.Count > 2048) { placedByPlayer.Clear(); }
                placedByPlayer[item] = GameClock.Now;
                if (!item.HasTag(PlacedTag)) { item.AddTag(PlacedTag); }
            }
            catch (Exception e) { ModLog.Error("Storage.PlayerPut", e); }
        }

        // ---------------- moving misplaced items ----------------

        /// <summary>
        /// Called from the bot's restock pass after tidying found nothing: one move found from this bot's place (a spent tank to
        /// a working shelf, a full one off a full shelf, scattered stock to its main cabinet, or with homes="false" the old zone
        /// move) at the reshelve priority (below every task in <paramref name="above"/>), only in peace, at most &lt;Storage
        /// moves&gt; under way crew-wide. An idle bot looks again sooner (idlescan) than a busy one (30 s). 2.22.7: the move is
        /// a board job (Storage.Board.cs): with &lt;BoardFixes jobswave2&gt; on the board picks who carries it (false here); off,
        /// this bot carries it now through BoardJobs.Legacy (true).
        /// </summary>
        internal static bool TryReshelve(AIObjectiveManager manager, Character character, float above, double now)
        {
            if (!Settings.Enabled || !Settings.Reshelve || !Config.Enabled || Settings.ReshelvePriority <= above) { return false; }
            if (Running(null) >= MaxMoves || now < nextScan || Running(character) > 0 || !ShipMode.Gate(ShipGate.Chores)) { return false; }
            var current = manager.CurrentObjective;
            bool wave2 = BoardJobs.Wave2;
            // 2.21: the common part through the roster (2.22.7: on the board, the board's).
            if (BoardJobs.OldPicks && !RosterSweep.Free(character, new FreeNeed(WorkKind.Errand, WorkClass.Upkeep, Settings.ReshelvePriority, null, FreeFlags.MainSub | FreeFlags.AllowOrdered, FreeClaims.None), "Storage.TryReshelve")) { return false; }
            if (character.CurrentHull == null || !HomeScope.IsHome(character.Submarine)) { return false; }
            if (character.Inventory is not CharacterInventory inv || !HasFreeSlot(inv) || DivingGear.OrderKeepsGear(manager)) { return false; }
            nextScan = now + (current == null || current is AIObjectiveIdle ? Settings.IdleScan : ScanInterval);
            EnsureMap(now);
            if (wave2 && Settings.Homes && Spread.Active) { return LookForBoard(character, now); }
            var job = FindMisplaced(character, now);
            lastFound = job == null ? 0 : 1;
            if (job == null) { return false; }
            Want(job, now);
            if (wave2) { return false; }
            if (!BoardJobs.Legacy(job.Job, () => character)) // R36 kept jobswave2 2.22.10
            {
                moves.Remove(job);
                return false;
            }
            // 2.21: an Errand lease. Its expiry is the move's own timeout, now (the run's abort takes it off with "一直在做…").
            // R36 kept jobswave2 2.22.10
            RosterSweep.Claim(character, ErrandSource.StorageMove, job.Item.ID, $"{(job.Gather ? "集中" : "歸位")}@{job.Item.Name}", "Storage", WorkClass.Upkeep, job.To.Item.CurrentHull,
                job.Objective, held: () => moves.Contains(job) && job.Bot != null, lapse: () => job.Started = double.NegativeInfinity);
            return true;
        }

        /// <summary>The move's start line (from its grant): what goes where and why, quietly (B6).</summary>
        private static void SayStart(Character character, Move job)
        {
            if (job.Sale)
            {
                Note($"[CWP 收納] 待售：{character.Name} 把多出來的 {job.Item.Name} 從 {Where(job.From)} 搬到待售櫃 {Where(job.To)}", Color.LightBlue, change: false);
                return;
            }
            if (job.Rotate)
            {
                Note($"[CWP 收納] 騰位：{character.Name} 把充好的 {job.Item.Name} 從 {job.From.Item.Name} 拿到 {Where(job.To)}（{job.Toward}），空出位置給沒電/沒氣的", Color.LightBlue, change: false);
                return;
            }
            if (job.Refill)
            {
                Note($"[CWP 收納] {job.To.Why}：{character.Name} 把 {job.Item.Name}（剩 {job.Item.ConditionPercentage:0}%）從 {Where(job.From)} 拿到 {Where(job.To)}", Color.LightBlue, change: false);
                Speech.Say(character, Talk.Chatter, Topic.Tidy, $"{job.Item.Name}快沒了，拿去{job.To.Why}。", "cwprefill", 300f);
                return;
            }
            if (job.Gather)
            {
                Note($"[CWP 收納] 集中 {job.Item.Name} ×{job.Count} → {job.Toward} {Where(job.To)}（{character.Name}，從 {Where(job.From)}）", Color.LightBlue, change: false);
                Speech.Say(character, Talk.Chatter, Topic.Tidy, $"把{job.Item.Name}收到同一個櫃子。", "cwpgather", 300f);
                return;
            }
            Note($"[CWP 收納] 歸位：{character.Name} 把 {job.Item.Name}（屬於{Name(job.Want)}）從 {Where(job.From)}（{Name(job.From.Zone)}）" +
                $"搬到 {Where(job.To)}（{Name(job.To.Zone)}，{job.To.Why}）", Color.LightBlue, change: false);
            Speech.Say(character, Talk.Chatter, Topic.Tidy, $"{job.Item.Name}放錯地方了，我拿回{Name(job.Want)}。", "cwpreshelve", 300f);
        }

        /// <summary>Moves under way at once: &lt;Storage moves&gt; with gathering, one with the old reshelving.</summary>
        private static int MaxMoves => Settings.Homes && Settings.Gather ? Settings.Moves : 1;

        private static bool HasFreeSlot(CharacterInventory inv)
        {
            for (int i = 0; i < inv.Capacity; i++)
            {
                if (inv.SlotTypes[i] == InvSlotType.Any && inv.GetItemAt(i) == null) { return true; }
            }
            return false;
        }

        /// <summary>
        /// Working tank shelves, oxygen generators and charging docks at home (any mod using vanilla's tags;
        /// <see cref="IsRefiller"/>): our sub's, and our station's while it is joined (a spent station tank tops up on the
        /// station's own shelf; who may use which is the ownership boundary's, <see cref="HomeScope.MayStore(HomePlace, Item)"/>).
        /// </summary>
        internal static IEnumerable<Item> Refillers(bool battery) =>
            Item.ContainerItems.Where(i => !i.Removed && IsRefiller(i, battery) && i.CurrentHull != null && HomeScope.IsHome(i.Submarine));

        /// <summary>
        /// The nearest working shelf/dock of the right kind with room for <paramref name="item"/> that the bot may use, in
        /// the item's own home place (a spent station tank never goes onto the sub's shelf, nor the reverse).
        /// </summary>
        internal static Item NearestRefiller(Item item, bool battery, Character character, Vector2 from)
        {
            Item best = null;
            float bestDistance = float.MaxValue;
            var origin = HomeScope.Origin(item);
            foreach (var refiller in Refillers(battery))
            {
                var container = refiller.GetComponent<ItemContainer>();
                if (container == null || !refiller.HasAccess(character) || !refiller.IsInteractable(character) || !container.Inventory.CanBePut(item)) { continue; }
                if (!HomeScope.MayStore(origin, refiller)) { continue; }
                if (!container.ShouldBeContained(item, out _)) { continue; }
                float distance = Vector2.DistanceSquared(from, refiller.WorldPosition);
                if (distance >= bestDistance) { continue; }
                bestDistance = distance;
                best = refiller;
            }
            return best;
        }

        /// <summary>A spent tank or cell lying in a cabinet (or on a dead shelf): to the nearest working shelf or dock.</summary>
        private static Move FindRefill(Character character, double now)
        {
            Move best = null;
            float bestDistance = float.MaxValue;
            var place = HomeScope.PlaceOf(character.Submarine);
            foreach (var from in boxes.Values)
            {
                // The bot's own place only: the station's chores are the station's (its staffing is HomeScope's).
                if (from.Place != place || from.Kit || from.Sled || DeconBins.IsBin(from.Item) || from.Item.Removed || from.Item.HasTag(SecureTag) || !from.Item.HasAccess(character) || !from.Item.IsInteractable(character)) { continue; }
                foreach (var item in from.Container.Inventory.AllItems)
                {
                    if (!NeedsRefill(item, out bool battery) || item.ConditionPercentage >= RefillTripBelow || IsRefiller(from.Item, battery) || !Movable(item, character, now, spent: true)) { continue; }
                    if (Busy(item)) { continue; }
                    float distance = Vector2.Distance(character.WorldPosition, from.Item.WorldPosition);
                    if (distance >= bestDistance) { continue; }
                    var refiller = NearestRefiller(item, battery, character, from.Item.WorldPosition);
                    if (refiller == null)
                    {
                        // Every shelf/dock is full, of topped-up ones nobody took: one of those goes to its own home, and the
                        // spent one takes its place on the next round.
                        if (MakeRoom(item, battery, from, character, now) is Move rotate)
                        {
                            bestDistance = distance;
                            best = rotate;
                            break;
                        }
                        continue;
                    }
                    bestDistance = distance;
                    var want = ZoneOf(item.Prefab);
                    best = new Move
                    {
                        Item = item,
                        From = from,
                        To = new Box { Item = refiller, Container = refiller.GetComponent<ItemContainer>(), Zone = BoxOf(refiller)?.Zone ?? want, Place = HomeScope.PlaceOf(refiller.Submarine), Why = battery ? "充電" : "充氣" },
                        Want = want,
                        Refill = true
                    };
                    break;
                }
            }
            // 2.22.7 (12-18, S7-3, <StockFixes shelfswap>): nothing spent to take there now, and every shelf of a kind at the
            // bot's place is full of full ones: one goes to its cabinet, so the next spent one has a slot.
            if (best == null && Fixes.ShelfSwap.On) { best = KeepSlotFree(character, place, now); }
            return best;
        }

        /// <summary>
        /// 2.22.7 (12-18, S7-3, &lt;StockFixes shelfswap&gt;): each kind of shelf (tank shelves, charging docks) at
        /// <paramref name="place"/> keeps one slot free. When no working one of the kind has an empty slot, one that holds only
        /// topped-up ones (≥ 99 %) gives one to its own cabinet (<see cref="Home"/>, the shelf left out, never a crate or
        /// another shelf); no cabinet takes it: it stays (the ledger counts it, nothing is forced). Gathering never fills a
        /// shelf's last free slot (<see cref="LastShelfSlot"/>), so the two never carry a tank back and forth.
        /// </summary>
        private static Move KeepSlotFree(Character character, HomePlace place, double now)
        {
            foreach (bool battery in new[] { false, true })
            {
                var shelves = Refillers(battery).Where(r => HomeScope.PlaceOf(r.Submarine) == place).ToList();
                // 2.22.7 review (canisters-2): only a free slot that takes the kind counts (not an empty diving-suit locker's).
                var tankKind = shelves.SelectMany(r => r.OwnInventory?.AllItems ?? Enumerable.Empty<Item>())
                    .FirstOrDefault(i => IsRefillable(i, out bool b) && b == battery)?.Prefab;
                if (shelves.Count == 0 || shelves.Any(r => EmptySlots(r, tankKind) > 0)) { continue; }
                foreach (var refiller in shelves)
                {
                    var container = refiller.GetComponent<ItemContainer>();
                    if (container?.Inventory == null || !refiller.HasAccess(character) || !refiller.IsInteractable(character) || Unreachable(character, refiller)) { continue; }
                    if (container.Inventory.AllItems.Any(i => !IsRefillable(i, out bool kind) || kind != battery || i.ConditionPercentage < 99f)) { continue; }
                    var full = container.Inventory.AllItems.FirstOrDefault(i => Movable(i, character, now) && !Busy(i));
                    if (full == null) { continue; }
                    var to = Home(full, character, place, new List<Item> { refiller });
                    if (to == null || to.Mobile || to.Item == refiller || IsRefillerKind(to.Item, battery) || !HomeScope.MayStore(full, to.Item)) { continue; }
                    return new Move
                    {
                        Item = full,
                        From = new Box { Item = refiller, Container = container, Zone = BoxOf(refiller)?.Zone ?? Zone.None, Place = place },
                        To = to,
                        Want = ZoneOf(full.Prefab),
                        Rotate = true,
                        Toward = HomeReason(full)
                    };
                }
            }
            return null;
        }

        /// <summary>Empty slots of a container item (0 with no inventory); with <paramref name="kind"/>, only those that take it.</summary>
        private static int EmptySlots(Item container, ItemPrefab kind = null)
        {
            var inv = container?.OwnInventory;
            if (inv == null) { return 0; }
            var slots = kind != null ? container.GetComponent<ItemContainer>() : null;
            int free = 0;
            for (int i = 0; i < inv.Capacity; i++)
            {
                if (inv.GetItemAt(i) == null && (slots == null || slots.CanBeContained(kind, i))) { free++; }
            }
            return free;
        }

        /// <summary>
        /// 2.22.7 (12-18, S7-3, &lt;StockFixes shelfswap&gt;): putting <paramref name="item"/> (a refillable) into
        /// <paramref name="shelf"/> would take a shelf's last free slot (gathering leaves it free for the next spent one).
        /// </summary>
        internal static bool LastShelfSlot(Item item, Item shelf) =>
            Fixes.ShelfSwap.On && item != null && IsRefillable(item, out bool battery) && IsRefillerKind(shelf, battery) && EmptySlots(shelf, item.Prefab) <= 1;

        /// <summary>
        /// 2.22.7 (12-18, S7-3, &lt;StockFixes shelfswap&gt;): a spent tank or cell in a bot's hands (or on the floor) whose
        /// place's shelves are all full: the nearest working shelf of its kind and place that the bot may use and that holds a
        /// topped-up one (≥ 99 %) a bot may move, and that one's own cabinet (<see cref="Home"/>, the shelf left out, not a crate
        /// or a shelf). The swap is one trip: the topped-up one into the pocket and the spent one into its slot in the same
        /// frame, then the topped-up one to that cabinet (12-18: 「身上的 氧氣罐 沒有去處」 with every shelf full, the spent one
        /// never reached MakeRoom, which only looks at cabinets). False: none.
        /// </summary>
        internal static bool ShelfSwapFor(Item spent, bool battery, Character bot, HomePlace place, out Item shelf, out Item full, out ItemContainer then)
        {
            shelf = full = null;
            then = null;
            if (!Fixes.ShelfSwap.On || spent == null || bot == null) { return false; }
            double now = GameClock.Now;
            EnsureMap(now);
            float best = float.MaxValue;
            foreach (var refiller in Refillers(battery))
            {
                var container = refiller.GetComponent<ItemContainer>();
                if (container?.Inventory == null || HomeScope.PlaceOf(refiller.Submarine) != place || !refiller.HasAccess(bot) || !refiller.IsInteractable(bot)) { continue; }
                if (!container.ShouldBeContained(spent, out _) || !HomeScope.MayStore(spent, refiller) || Unreachable(bot, refiller)) { continue; }
                float distance = Vector2.DistanceSquared(bot.WorldPosition, refiller.WorldPosition);
                if (distance >= best) { continue; }
                var topped = container.Inventory.AllItems.FirstOrDefault(i => IsRefillable(i, out bool kind) && kind == battery && i.ConditionPercentage >= 99f &&
                    (i.Prefab == spent.Prefab || container.CanBeContained(spent, container.Inventory.FindIndex(i))) && Movable(i, bot, now) && !Busy(i));
                if (topped == null) { continue; }
                var to = Home(topped, bot, place, new List<Item> { refiller });
                if (to == null || to.Mobile || to.Item == refiller || IsRefillerKind(to.Item, battery) || !HomeScope.MayStore(topped, to.Item)) { continue; }
                best = distance;
                shelf = refiller;
                full = topped;
                then = to.Container;
            }
            return shelf != null;
        }

        /// <summary>
        /// A topped-up tank/cell on a full working shelf/dock of the right kind, to its own home (<see cref="HomeFor"/>, the
        /// shelf it is on left out): never into the cabinet the spent one waits in, nor a crate (2.20.5: the rotation put
        /// full tanks into whatever engineering or armory cabinet the spent one lay in, and reshelving carried them back).
        /// </summary>
        private static Move MakeRoom(Item spent, bool battery, Box cabinet, Character character, double now)
        {
            foreach (var refiller in Refillers(battery))
            {
                var container = refiller.GetComponent<ItemContainer>();
                if (container?.Inventory == null || HomeScope.PlaceOf(refiller.Submarine) != cabinet.Place || !refiller.HasAccess(character) || !refiller.IsInteractable(character)) { continue; }
                if (!container.ShouldBeContained(spent, out _) || !HomeScope.MayStore(spent, refiller)) { continue; }
                var full = container.Inventory.AllItems.FirstOrDefault(i => IsRefillable(i, out bool kind) && kind == battery && i.ConditionPercentage >= 99f &&
                    Movable(i, character, now) && !Busy(i));
                if (full == null) { continue; }
                var to = Home(full, character, HomeScope.PlaceOf(refiller.Submarine), new List<Item> { refiller, cabinet.Item });
                if (to == null || to.Mobile || to.Item == refiller || to.Item == cabinet.Item || !HomeScope.MayStore(full, to.Item)) { continue; }
                return new Move
                {
                    Item = full,
                    From = new Box { Item = refiller, Container = container, Zone = BoxOf(refiller)?.Zone ?? Zone.None, Place = HomeScope.PlaceOf(refiller.Submarine) },
                    To = to,
                    Want = ZoneOf(full.Prefab),
                    Rotate = true,
                    Toward = HomeReason(full)
                };
            }
            return null;
        }

        private static readonly Identifier SecureTag = "securecontainer".ToIdentifier();

        private static Move FindMisplaced(Character character, double now)
        {
            // Topping up spent tanks and cells comes first: the next one to grab one gets a full one.
            if (FindRefill(character, now) is Move refill) { return refill; }
            if (Settings.Homes) { return Settings.Gather ? FindGather(character) : null; }
            Move best = null;
            float bestDistance = float.MaxValue;
            var place = HomeScope.PlaceOf(character.Submarine);
            foreach (var from in boxes.Values)
            {
                if (from.Place != place || from.Zone == Zone.None || from.Item.Removed || from.Item.HasTag(SecureTag) || !from.Item.HasAccess(character)) { continue; }
                if (!from.Item.IsInteractable(character)) { continue; }
                foreach (var item in from.Container.Inventory.AllItems.ToList())
                {
                    var want = ZoneOf(item.Prefab);
                    if (want == Zone.None || want == from.Zone || Fallback(want, from.Zone)) { continue; }
                    if (!Movable(item, character, now) || Busy(item) || Empties.InBin(item)) { continue; }
                    // A labelled spot (the item's own cabinet type) is right wherever it is.
                    if (InOwnPlace(from.Container, item)) { continue; }
                    float distance = Vector2.Distance(character.WorldPosition, from.Item.WorldPosition);
                    if (distance >= bestDistance) { continue; }
                    float currentScore = ZoneFactor(from, want) * KindFactor(from.Container, item, want) * Math.Max(LabelHere(from.Container, item), 0.5f);
                    var to = BestTarget(item, character, want, currentScore * MoveGain);
                    if (to == null) { continue; }
                    bestDistance = distance;
                    best = new Move { Item = item, From = from, To = to, Want = want };
                }
            }
            return best;
        }

        /// <summary>
        /// Something a bot may move: not a player's placing, not a treasure or an issued weapon, not turret ammo, not left alone for now.
        /// <paramref name="spent"/> (2.26.2): a tank or cell to top up; where a player once put it is no reason to leave it empty for good (93 %
        /// of what lay in one boat's cabinets carried that mark), what he put away this round is.
        /// </summary>
        private static bool Movable(Item item, Character character, double now, bool spent = false)
        {
            if (item.Removed || item.IgnoreByAI(character) || !item.IsInteractable(character)) { return false; }
            if (skip.TryGetValue(item, out double until) && now < until) { return false; }
            if (placedByPlayer.ContainsKey(item) || (!spent && item.HasTag(PlacedTag))) { return false; }
            // 2.22.7: what lies in the players' sale pile stays there (nothing is taken out of it). 2.23.0 K4: a haul's pieces and crate.
            if (InSalePile(item) || BulkHaul.Claims(item) || Empties.WaitsForScrap(item)) { return false; }
            // 2.26.0 (play 12-23): put back for a crewmate, who is on the way to put it on: gathering carried it off under his hands.
            if (Stays(item) || Outfit.Claimed(item, character)) { return false; }
            // 2.22.1: a player's thing (in hand, just put down, made by them, in a machine they have open) is never taken (TakeGate).
            return TakeGate.May(item, character, Audit.Mechanism.Harbor);
        }

        /// <summary>Another move (wanted or under way) already carries it.</summary>
        private static bool Busy(Item item)
        {
            foreach (var m in moves)
            {
                if (m.Item == item) { return true; }
            }
            return false;
        }

        /// <summary>2.20.6's reshelving target (&lt;Storage homes="false"&gt;): the best fixed cabinet of the zone, by score without distance.</summary>
        private static Box BestTarget(Item item, Character character, Zone want, float minScore)
        {
            Box best = null;
            float bestScore = minScore;
            var origin = HomeScope.Origin(item);
            foreach (var box in boxes.Values)
            {
                if (box.Zone != want || box.Mobile || box.Item.Removed || !box.Item.IsInteractable(character)) { continue; }
                if (!HomeScope.MayStore(origin, box.Item)) { continue; }
                float score = Score(box.Item, box.Container, item, character, want, withDistance: false);
                if (score > bestScore)
                {
                    bestScore = score;
                    best = box;
                }
            }
            return best;
        }
    }
}
