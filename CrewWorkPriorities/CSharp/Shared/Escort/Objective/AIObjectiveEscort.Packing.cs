using Barotrauma;
using Barotrauma.Items.Components;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>Match the actual piece of kit to a free slot and keep it out of occupied hands.</summary>
    internal sealed partial class AIObjectiveEscort
    {
        internal static bool FitsMain(Character bot, Item item) =>
            item != null && !item.Removed && bot?.Inventory != null &&
            item.AllowedSlots.Contains(InvSlotType.Any) && bot.Inventory.IsAnySlotAvailable(item);

        // Use the same checks when planning, when vanilla selects a candidate and at a direct pickup.
        private bool AvailableKit(KitNeed need, Item item)
        {
            if (item == null || item.Removed || item.Illegitimate || item.Condition <= 0f || !item.HasIdentifierOrTags(need.Ids) ||
                item.GetRootInventoryOwner() is Character || !need.Source(item) || item.IgnoreByAI(character) ||
                item.IsSalvageMissionItem || item.OrderedToBeIgnored || item.HiddenInGame || item.NonInteractable || !item.HasAccess(character) ||
                Storage.PlayerPlaced(item) || TakeGate.PlayerMovedWithin(item, Fixes.PlayerHold.Value) ||
                Precious.IsPrecious(item) || Tidy.IsGiven(item, character) ||
                Armory.IsLocked(item, character) || Storage.InSalePile(item) || Item.DeconstructItems.Contains(item) ||
                SupplySource.Claimed(item, out _) || Storage.InMovingCrate(item) || Surgery.Keeps(item)) { return false; }
            for (var child = item; child.Container is Item box; child = box)
            {
                if (child.ParentInventory is not ItemInventory inside || inside.Locked || !inside.Container.AllowAccess ||
                    inside.Container.AutoInject || !inside.Container.DrawInventory || !Storage.MayTakeFrom(box) ||
                    !inside.Container.HasRequiredItems(character, addMessage: false) || box.IgnoreByAI(character) ||
                    box.NonInteractable || box.HiddenInGame || box.OrderedToBeIgnored || box.IsSalvageMissionItem || HomeScope.NotOurs(box) ||
                    (TakeGate.PortableKit(box) && (Storage.PlayerPlaced(box) || TakeGate.PlayerMovedWithin(box, Fixes.PlayerHold.Value) || Outfit.ReservedBy(box) != null ||
                        Outfit.Claimed(box, character) || SupplySource.Claimed(box, out _)))) { return false; }
            }
            return TakeGate.Judge(item) == PlayerFirstVerdict.Free;
        }

        /// <summary>One shelf item, straight into a real pocket. Vanilla TakeItem would try to free hands first.</summary>
        private AIObjective ReachKit(KitNeed need, Item item)
        {
            var target = item.RootContainer ?? item;
            bool Gone() => item.Removed || item.GetRootInventoryOwner() is Character || (item.RootContainer ?? item) != target;
            bool Pick()
            {
                if (Gone() || LeftAsIs || character.LockHands || character.IsIncapacitated || !AvailableKit(need, item) ||
                    target.Submarine != character.Submarine || !HomeScope.IsHome(character.Submarine) ||
                    !character.CanInteractWith(target) || !target.HasAccess(character) || !TakeGate.May(item, character, "陪同")) { return false; }
                if (need.ForMedic && (need != reserveNeed || !StillRequested() || !PersonalDoseCovered(item, collected: false))) { return false; }
                if (need.Have() >= need.Count) { return true; }
                return StowDirectly(character, item, character);
            }
            return new AIObjectiveEscortReach(character, objectiveManager, target, () => Gone() || character.CanInteractWith(target), Pick, 30f);
        }

        /// <summary>A pickup or handoff succeeds only when the item really arrived. Never swap a held item.</summary>
        internal static bool StowDirectly(Character recipient, Item item, Character giver)
        {
            if (!Pockets.HasRoomFor(recipient, item)) { return false; }
            return ((FitsMain(recipient, item) && recipient.Inventory.TryPutItem(item, giver, CharacterInventory.AnySlot)) ||
                Pockets.TryPack(recipient, item)) && item.GetRootInventoryOwner() == recipient;
        }

        /// <summary>A tight main inventory can also borrow a slot from a nonessential daily work tool.</summary>
        private bool PutAwayForKit(KitNeed need, CharacterInventory inv, double now)
        {
            if (Auto || LeftAsIs || !Pockets.Settings.Enabled || !HomeScope.IsHome(character.Submarine) ||
                !CanSortKit || !double.IsNaN(excursionStart)) { return false; }
            var incoming = need.Specific ?? need.Sample;
            if (incoming == null || !incoming.AllowedSlots.Contains(InvSlotType.Any)) { return false; }
            var item = OutsideLoad.NotNeeded(character, i => IsKit(i) || haul.Contains(i) || OnCooldown(i, now), Charge)
                .FirstOrDefault(i => i.ParentInventory == inv && !OnCooldown(i, now) && !haul.Contains(i) && !IsKit(i) &&
                    Tidy.IsLoadout(character, i) && ItemCatalog.Of(i)?.ToolTags.Count > 0);
            if (item == null) { return false; }
            haul.Add(item);
            strays.Add(item);
            leftBehind.Add(item);
            Loadout.NotePutAway(character, new[] { item });
            Escort.Log(character, $"身上放不下 {need.Label}：先把 {item.Name} 收回櫃子");
            return true;
        }
    }
}
