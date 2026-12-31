using Barotrauma;
using Barotrauma.Items.Components;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>Protect the main sub's delivery slots. Existing equipment leaves only on an agreed board job.</summary>
    internal static partial class Storage
    {
        private static readonly Identifier CargoTag = "cargocontainer".ToIdentifier();
        private static readonly Identifier CoilgunAmmoTag = "coilgunammo".ToIdentifier();

        /// <summary>Fixed crate shelves and pallets, including modded ones. A portable crate on one is a separate inventory.</summary>
        internal static bool CargoRack(Item item) =>
            item != null && !item.Removed && item.HasTag(CargoTag) && item.ParentInventory == null &&
            !IsMobile(item) && item.GetComponent<ItemContainer>()?.Inventory != null;

        /// <summary>Turret boxes only. Some mods also mark handcuff cases and portable supply crates as ammobox,
        /// and mark their combinable hybrid coilgun boxes only as coilgunammo.</summary>
        internal static bool CargoAmmo(Item item) =>
            (AmmoStock.IsBox(item) || (item.HasTag(CoilgunAmmoTag) && item.GetComponent<Holdable>()?.CanBeCombined == true)) &&
            !item.HasTag(CrateTag) && !item.HasTag(SmallItemTag);

        /// <summary>The two independent choices on a cargo rack. A temporary reservation also excludes ordinary stock.</summary>
        internal static bool CargoAllowed(bool suit, bool ammo, bool reserved, bool suitsOnCargo, bool ammoOnCargo) =>
            !reserved && (!suit || suitsOnCargo) && (!ammo || ammoOnCargo);

        /// <summary>One placement rule for the zone plan, the suit and ammunition keepers and direct stowage paths.
        /// The game's mission cargo is outside this rule. This predicate must never call HomeScope.MayStore.</summary>
        internal static bool MayStoreOnCargo(Item destination, Item item)
        {
            if (item == null || !CargoRack(destination) || destination.Submarine == null || destination.Submarine != MapVessel ||
                item.HasTag(Tags.CargoMissionItem)) { return true; }
            return CargoAllowed(item.HasTag(Tags.HeavyDivingGear), CargoAmmo(item), CargoSpace.Reserved, Settings.SuitsOnCargo, Settings.AmmoOnCargo);
        }

        /// <summary>Ordinary gathering and sale must not turn the placement policy into an order to remove existing gear.</summary>
        private static bool OnCargoRack(Item item) =>
            CargoRack(item.Container) && item.Container.Submarine == MapVessel && (item.HasTag(Tags.HeavyDivingGear) || CargoAmmo(item));

        /// <summary>Only plain, unlocked furniture on the main vessel, with no player designation on either end.</summary>
        private static bool CargoFurniture(Box box)
        {
            var cabinet = box.Item;
            return !box.Mobile && !box.Craft && !box.Kit && mapSub != null && cabinet.Submarine == mapSub &&
                cabinet.ParentInventory == null && !cabinet.Removed && !cabinet.NonInteractable && !cabinet.HiddenInGame &&
                cabinet.Condition > 0f && cabinet.CurrentHull != null && box.Container?.Inventory?.Locked == false && box.Container.RequiredItems.Count == 0 &&
                !cabinet.HasTag(Tags.IgnoredByAI) && !cabinet.OrderedToBeIgnored &&
                !HomeScope.NotOurs(cabinet) && !Kept(cabinet) && !PlayerHome(cabinet) && !cabinet.HasTag(OnlyTag) &&
                !cabinet.HasTag(SecureTag) && !cabinet.HasTag(Tags.DontTakeItems) && !cabinet.HasTag(Tags.DontTakeItemsUnlessEmergency) &&
                !IsSalePile(cabinet) && !DeconBins.IsBin(cabinet) && !cabinet.HasTag(Empties.BinTag);
        }

        /// <summary>Count direct occupants only. Never empty a crate, move a mission item, or touch saved player placements.
        /// A temporary lack of room, free hands or a route does not mean the rack has been cleared.</summary>
        private static bool CargoOccupant(Box from, Item item, double now, bool counting = false)
        {
            if (item == null || item.Removed || item.Container != from.Item || item.Submarine != mapSub || item.NonInteractable ||
                item.HasTag(Tags.IgnoredByAI) || item.OrderedToBeIgnored ||
                (!item.HasTag(Tags.HeavyDivingGear) && !CargoAmmo(item))) { return false; }
            return !PlayerPlaced(item) && !HomeScope.NotOurs(item) && HomeScope.SalvageOrigin(item) == HomePlace.Sub &&
                !Item.DeconstructItems.Contains(item) && !Empties.WaitsForScrap(item) && !ProtectedCargoInside(item) &&
                !Stays(item, cargo: true) && (MayOffer(item, now, out _, put: false) ||
                    // A player looking inside pauses pickup. It must not make the last rack look cleared.
                    (counting && TakeGate.Judge(item) == PlayerFirstVerdict.PlayerOpen));
        }

        /// <summary>Move a suit or box intact, leaving it on the rack if even one of its contents belongs to someone else.</summary>
        private static bool ProtectedCargoInside(Item item)
        {
            if (item.OwnInventory == null) { return false; }
            foreach (var inside in item.OwnInventory.AllItems)
            {
                if (HomeScope.NotOurs(inside) || PlayerPlaced(inside) || HomeScope.SalvageOrigin(inside) == HomePlace.Station ||
                    ProtectedCargoInside(inside)) { return true; }
            }
            return false;
        }

        /// <summary>Delivery slots and removable suits or ammunition boxes on this sub. No movement or search for a carrier.</summary>
        internal static int CargoBlockers(out int free)
        {
            double now = GameClock.Now;
            EnsureMap(now);
            free = 0;
            int count = 0;
            foreach (var box in boxes.Values)
            {
                if (!CargoRack(box.Item) || !CargoFurniture(box)) { continue; }
                var inv = box.Container.Inventory;
                for (int i = 0; i < inv.Capacity; i++) { if (inv.GetItemAt(i) == null) { free++; } }
                foreach (var item in inv.AllItems) { if (CargoOccupant(box, item, now, counting: true)) { count++; } }
            }
            return count;
        }

        /// <summary>The last slot looks empty as soon as a carrier picks up its occupant. Wait for the job's end.</summary>
        internal static bool CargoInTransit => moves.Any(m => m.Cargo && m.Bot != null);

        /// <summary>Seconds between destination searches. Try one occupant per pass, cycling past those with nowhere to go.</summary>
        private const double CargoScanInterval = 2.0;

        /// <summary>One agreed move as an ordinary chore. Only the board picks and assigns a carrier.</summary>
        private static void FindCargoMove(double now)
        {
            if (!CargoSpace.Clearing || Running(null) >= MaxMoves || moves.Count(m => m.Cargo) >= MaxMoves ||
                !Cadence.Due(ref Mine.nextCargoScan, now, CargoScanInterval)) { return; }
            EnsureMap(now);
            Item first = null, next = null;
            foreach (var box in boxes.Values)
            {
                if (!CargoRack(box.Item) || !CargoFurniture(box)) { continue; }
                foreach (var item in box.Container.Inventory.AllItems)
                {
                    if (!CargoOccupant(box, item, now) || Busy(item) || (skip.TryGetValue(item, out double until) && now < until)) { continue; }
                    if (first == null || item.ID < first.ID) { first = item; }
                    if (item.ID > Mine.cargoCursor && (next == null || item.ID < next.ID)) { next = item; }
                }
            }
            next ??= first;
            if (next == null) { return; }
            Mine.cargoCursor = next.ID;
            var from = boxes[next.Container];
            foreach (var bot in Character.CharacterList)
            {
                if (bot.Submarine != mapSub || bot.CurrentHull == null || !Opens(bot, from.Item) || !WorldState.IsAvailable(bot) ||
                    !CargoPickup(from, next, bot)) { continue; }
                var choices = Candidates(next, bot, HomePlace.Sub, HomePlace.Sub, null, from);
                choices.RemoveAll(c => !CargoTarget(c.Box, next, bot) || moves.Any(m => m.To.Item == c.Box.Item));
                if (choices.Count == 0) { return; }
                Want(new Move { Cargo = true, Item = next, From = from, To = Best(choices).Box, Count = 1 }, now);
                return;
            }
        }

        /// <summary>Both hands must be available without dropping anything. A loader or a player always has first claim.</summary>
        private static bool CargoPickup(Box from, Item item, Character bot)
        {
            if (bot.LockHands || bot.Inventory is not CharacterInventory inv || !HasFreeSlot(inv) ||
                !OpenTo(from.Item, bot, HomePlace.Sub) || Unreachable(bot, from.Item) || item.IgnoreByAI(bot) ||
                Armory.IsLocked(item, bot) || Outfit.Claimed(item, bot) || (CargoAmmo(item) && !AmmoStock.CanReshelve(item))) { return false; }
            int free = Pockets.FreeAnySlots(inv);
            foreach (var held in bot.HeldItems)
            {
                if (held != null && (--free < 0 || !inv.CanBePut(held, InvSlotType.Any))) { return false; }
            }
            return true;
        }

        /// <summary>The destination still belongs to us, takes the item and has unclaimed room. No other cargo rack.</summary>
        private static bool CargoTarget(Box to, Item item, Character bot) =>
            !CargoRack(to.Item) && CargoFurniture(to) && HomeScope.MayStore(item, to.Item) &&
            to.Item.HasAccess(bot) && OpenTo(to.Item, bot, HomePlace.Sub) && !Unreachable(bot, to.Item) &&
            TakeGate.Judge(to.Item) == PlayerFirstVerdict.Free && to.Container.ShouldBeContained(item, out _) && HasPlace(to.Container, item, bot);

        /// <summary>Recheck the actual carrier and both ends at grant and on the walk. A player's pickup cancels our move.</summary>
        private static bool CargoReady(Move m, Character bot)
        {
            if (!CargoSpace.Clearing || !Settings.Enabled || !Settings.Reshelve || !BoardJobs.Wave2 || !ShipMode.Gate(ShipGate.Chores) ||
                m.Item.Removed || bot.Submarine != mapSub || !CargoTarget(m.To, m.Item, bot)) { return false; }
            if (m.Item.GetRootInventoryOwner() == bot) { return m.Bot == bot; }
            return CargoRack(m.From.Item) && CargoFurniture(m.From) && m.From.Item.HasAccess(bot) &&
                CargoOccupant(m.From, m.Item, GameClock.Now) && CargoPickup(m.From, m.Item, bot);
        }
    }
}
