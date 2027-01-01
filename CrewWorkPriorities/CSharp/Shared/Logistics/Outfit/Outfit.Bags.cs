using Barotrauma;
using Barotrauma.Items.Components;
using Barotrauma.Networking;
using System;
using Microsoft.Xna.Framework;

namespace CrewWorkPriorities
{
    /// <summary>Who needs a free bag now, and the safeguards for offering a packed one.</summary>
    internal static partial class Outfit
    {
        /// <summary>First give a useful bag to someone without one. A departure and tight pockets break ties before a discretionary upgrade.</summary>
        internal static int BagNeed(bool empty, bool task, bool crowded) =>
            (empty ? 4 : 0) + (task ? 2 : 0) + (crowded ? 1 : 0);

        /// <summary>The kit check itself knows whether a departure needs another bag.</summary>
        private static bool Departing(Character bot) => Escort.Of(bot)?.Preparing == true || Haul.Of(bot)?.IsMining == true;

        /// <summary>Leave an ordinary slot free for a pickup. An idle crewmate with room doesn't interrupt a player.</summary>
        internal static bool NeedsBag(Character bot)
        {
            if (bot?.Inventory is not CharacterInventory inv || inv.GetItemInLimbSlot(InvSlotType.Bag) != null) { return false; }
            int free = Pockets.FreeAnySlots(inv);
            return Departing(bot) || (free <= 1 && free + Pockets.FreeBagSlots(bot) <= 1);
        }

        /// <summary>Read personal space only after the crew can share needs.</summary>
        private static int NeedOf(Character bot, bool task)
        {
            if (bot.Inventory is not CharacterInventory inv) { return -1; }
            return BagNeed(inv.GetItemInLimbSlot(InvSlotType.Bag) == null, task, Pockets.FreeAnySlots(inv) <= 1);
        }

        /// <summary>Only compare a crewmate one can see or who can report a need. No orders or work are assigned here.</summary>
        private static bool BagPeer(Character bot, Character other)
        {
            if (other.Inventory is not CharacterInventory || other.LockHands || HasTrip(other) || CombatGear.Busy(other) || Armory.LeftBe(other) != null) { return false; }
            if (!Awareness.Enabled) { return true; }
            if (Awareness.CanReport(other.IsUnconscious, other.SpeechImpediment) &&
                ChatMessage.CanUseRadio(other, out var radio) && Awareness.Receives(bot, radio)) { return true; }
            return bot.CurrentHull != null && other.CurrentHull == bot.CurrentHull && Awareness.SeesThroughWindows(bot, other);
        }

        /// <summary>Don't leave a pack waiting on a bot who can't make the trip or has another bag on the way.</summary>
        private static bool CanCollectBag(Character other, Item item, double now, bool departing)
        {
            foreach (var entry in reserved)
            {
                if (entry.Value.By == other && entry.Value.Until > now && entry.Key != item && !entry.Key.Removed &&
                    Info(entry.Key).Slot == InvSlotType.Bag) { return false; }
            }
            return departing || Roster.Free(other, new FreeNeed(WorkKind.Errand, WorkClass.Upkeep, Settings.Priority,
                item.CurrentHull, FreeFlags.Aboard | FreeFlags.IdleLikeIsFree, FreeClaims.Leased | FreeClaims.Trip | FreeClaims.Escape | FreeClaims.Unfit));
        }

        /// <summary>Only ordinary storage, a loose item or the bot's own loose gear. Check all enclosing crates too.</summary>
        private static bool BagSource(Character bot, Item bag)
        {
            if (bag.GetRootInventoryOwner() is Character holder && holder != bot) { return false; }
            if (Storage.PlayerPlaced(bag) || bag.IsSalvageMissionItem || bag.NonInteractable || bag.HiddenInGame || bag.OrderedToBeIgnored ||
                TakeGate.Judge(bag) != PlayerFirstVerdict.Free || Storage.InSalePile(bag) || Storage.InMovingCrate(bag) || SupplySource.Claimed(bag, out _)) { return false; }
            for (var child = bag; child.Container != null; child = child.Container)
            {
                var box = child.Container;
                if (child.ParentInventory is not ItemInventory cabinet || cabinet.Locked || !Open(cabinet.Container) ||
                    !cabinet.Container.HasRequiredItems(bot, addMessage: false) || !Storage.HoldsSpares(box) ||
                    box.Removed || box.NonInteractable || box.HiddenInGame || box.OrderedToBeIgnored ||
                    box.IgnoreByAI(bot) || box.IsSalvageMissionItem || HomeScope.NotOurs(box) || Storage.PlayerPlaced(box) ||
                    box.GetComponent<Fabricator>() != null || box.GetComponent<Deconstructor>() != null) { return false; }
            }
            return true;
        }

        /// <summary>Inspect every occupied compartment, also in a kit inside a bag. Decline deep or hidden contents as a whole.</summary>
        private static bool SafeContents(Character bot, Item bag, int depth)
        {
            foreach (var container in bag.GetComponents<ItemContainer>())
            {
                if (container.Inventory == null || container.Inventory.IsEmpty()) { continue; }
                if (depth <= 0 || container.Inventory != bag.OwnInventory || !Open(container) || container.Inventory.Locked ||
                    !container.HasRequiredItems(bot, addMessage: false)) { return false; }
                foreach (var item in container.Inventory.AllItems)
                {
                    if (item.Removed || item.IgnoreByAI(bot) || item.OrderedToBeIgnored || item.NonInteractable || item.HiddenInGame ||
                        item.IsSalvageMissionItem || item.HasTag(DespawnContainer) || ItemBans.Banned(item.Prefab) || !Loadout.MayFetch(item, bot) ||
                        Storage.PlayerPlaced(item) || Tidy.IsGiven(item, bot) || Ownership.PlayerTouchedWithin(item, Settings.PlayerWait) ||
                        Item.DeconstructItems.Contains(item) || Precious.IsPrecious(item) || Hazards.CarriesSource(item) ||
                        Armory.Promised(item, bot) || Sidearm.Reserved(item, bot) || !Storage.MayOffer(item, GameClock.Now, out _, put: false) ||
                        !SafeContents(bot, item, depth - 1)) { return false; }
                }
            }
            return true;
        }

        /// <summary>A packed spare needs agreement. A player may authorise one bag only when its contents are crew stock.</summary>
        internal static bool CanOfferBag(Character bot, Item item)
        {
            if (!Settings.Enabled || !Settings.AskBags || item == null || item.Removed || bot?.Inventory is not CharacterInventory inv ||
                inv.GetItemInLimbSlot(InvSlotType.Bag) != null || !Config.IsManagedBot(bot) || bot.Removed || bot.IsDead || bot.IsIncapacitated ||
                bot.LockHands || Armory.LeftBe(bot) != null || !Loadout.AtHome(bot) || item.GetRootInventoryOwner() is Character ||
                Info(item).Slot != InvSlotType.Bag || !HasContents(item) || !BagSource(bot, item) || !Reachable(bot, item, Get(bot), GameClock.Now) ||
                Unfit(bot, Info(item)) != null || LeavesAlone(bot, InvSlotType.Bag) || Claimed(item, bot) || WantedByOther(item, bot) ||
                Hazards.CarriesSource(item) || !SafeContents(bot, item, 4)) { return false; }
            return OrdinarySpace(item);
        }

        /// <summary>At least one usable general slot, even on a mixed pack that still has medical slots free.</summary>
        private static bool OrdinarySpace(Item item)
        {
            foreach (var container in item.GetComponents<ItemContainer>())
            {
                if (!Open(container) || container.Inventory.Locked) { continue; }
                for (int slot = 0; slot < container.Inventory.Capacity; slot++)
                {
                    if (container.Inventory.IsSlotEmpty(slot) && Storage.Ordinary(container, slot)) { return true; }
                }
            }
            return false;
        }

        /// <summary>Remember just one proposal during the existing search. Never ask while evaluating a teammate's gain.</summary>
        private static void ConsiderBagOffer(Character bot, Item bag, ItemPrefab load, ref Item ask, ref float best)
        {
            if (!Settings.AskBags || GameClock.Now < Mine.Bags.Next || Mine.Bags.Declined.Contains(bag) ||
                bag.GetRootInventoryOwner() is Character || !HasContents(bag) || !NeedsBag(bot)) { return; }
            float score = load == null ? Score(bot, bag, Info(bag)) : Room(bag, load) * Settings.SlotValue + bag.Quality * 0.5f;
            if (score <= Math.Max(best, Threshold(InvSlotType.Bag, 0f)) || !CanOfferBag(bot, bag)) { return; }
            ask = bag;
            best = score;
        }

        /// <summary>The target may have been packed, claimed, taken or protected while the bot was walking.</summary>
        internal static bool MayWearBag(Character bot, Item bag, Item original, bool packed)
        {
            if (!Settings.Enabled || bag == null || bag.Removed || bot?.Inventory is not CharacterInventory inv ||
                inv.GetItemInLimbSlot(InvSlotType.Bag) != original || Armory.LeftBe(bot) != null || packed != HasContents(bag) ||
                Claimed(bag, bot) || WantedByOther(bag, bot) || !Candidate(bot, bag, Get(bot), GameClock.Now)) { return false; }
            return original == null || (CanTakeOff(original, bot) && Info(original).Slot == InvSlotType.Bag);
        }

        /// <summary>A pocket inside the garment coming off cannot be spare space for that garment's contents.</summary>
        internal static bool SeparatePocket(Item pocket, Item old, Item replacement)
        {
            for (var item = pocket; item != null; item = item.Container)
            {
                if (item == old || item == replacement) { return false; }
            }
            return true;
        }

        /// <summary>
        /// The bag this bot would pick for its empty bag slot (same scoring as a normal outfit swap: slots, minus any
        /// speed penalty), for an escort that is to carry its kit and the haul. Null with a bag on or none aboard.
        /// </summary>
        internal static Item FindBag(Character character, double now, ItemPrefab load = null)
        {
            if (!Settings.Enabled || character?.Inventory is not CharacterInventory inv || Armory.LeftBe(character) != null) { return null; }
            // With something to carry: an empty bag it wears may make way for one that takes clearly more of it.
            var worn = inv.GetItemInLimbSlot(InvSlotType.Bag);
            if (worn != null && (load == null || worn.OwnInventory == null || HasContents(worn) || !Swappable(worn, character))) { return null; }
            var state = Get(character);
            Item best = null, ask = null;
            float askScore = 0f;
            float bestScore = BagMargin + (worn == null ? 0f : (Room(worn, load) + MoreRoom) * Settings.SlotValue);
            float bestDistance = float.MaxValue;
            foreach (var item in Item.ItemList)
            {
                if (item.Removed) { continue; }
                var info = Info(item);
                if (info.Slot != InvSlotType.Bag) { continue; }
                if (!Candidate(character, item, state, now))
                {
                    if (worn == null && best == null) { ConsiderBagOffer(character, item, load, ref ask, ref askScore); }
                    continue;
                }
                if (Claimed(item, character) || WantedByOther(item, character) || Unfit(character, info) != null) { continue; }
                float score = load == null ? Score(character, item, info) : Room(item, load) * Settings.SlotValue + item.Quality * 0.5f;
                if (worn == null && score >= BagMargin && ReservedBy(item) == character) { return item; }
                float distance = Vector2.DistanceSquared(item.WorldPosition, character.WorldPosition);
                if (score < bestScore - 0.5f || (score <= bestScore + 0.5f && distance >= bestDistance)) { continue; }
                if (worn != null && BetterFor(item, character, score - Room(worn, load) * Settings.SlotValue, now, task: true) != null) { continue; }
                best = item;
                bestScore = Math.Max(score, bestScore);
                bestDistance = distance;
            }
            if (best == null && ask != null) { BagConsent.Suggest(character, ask); }
            return best;
        }

        /// <summary>At least this many more places to swap an empty bag for another.</summary>
        private const int MoreRoom = 3;
    }
}
