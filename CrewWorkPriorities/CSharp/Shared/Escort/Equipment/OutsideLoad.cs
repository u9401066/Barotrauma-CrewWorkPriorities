using Barotrauma;
using Barotrauma.Items.Components;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>What a bot carries that it has no use for out in the water.</summary>
    internal static class OutsideLoad
    {
        internal static int FreePlaces(Character character) =>
            character.Inventory is CharacterInventory inv ? Pockets.FreeAnySlots(inv) + Pockets.FreeBagSlots(character) : 0;

        /// <summary>
        /// In the order they go: a scooter that won't be used, stray things, spare tanks beyond the first, then its work
        /// tools and supplies. Kept: the kit (<paramref name="keep"/>), diving gear, the weapon with its ammo, the
        /// cutter, medicine, lights, what a player handed over and what's loaded in something else.
        /// </summary>
        internal static IEnumerable<Item> NotNeeded(Character character, Func<Item, bool> keep, Character charge)
        {
            if (character.Inventory is not CharacterInventory inv) { return Enumerable.Empty<Item>(); }
            var loose = new List<Item>();
            for (int i = 0; i < inv.Capacity; i++)
            {
                if (inv.SlotTypes[i] == InvSlotType.Any) { loose.AddRange(inv.GetItemsAt(i)); }
            }
            foreach (var bag in Pockets.Bags(character, inv)) { loose.AddRange(bag.Inventory.AllItems); }
            var bags = Pockets.Bags(character, inv).Select(b => b.Item).ToHashSet();
            var kept = Tidy.KeptFor(character);
            var weapons = inv.FindAllItems(Weapons.IsWeapon, recursive: true).Select(i => Weapons.Get(i)).Where(w => w != null).ToList();
            var spare = inv.FindAllItems(i => i.HasTag(Tags.OxygenSource) && (i.Container == null || bags.Contains(i.Container)), recursive: true)
                .OrderByDescending(i => i.ConditionPercentage).FirstOrDefault();
            bool scooterUsed = UsesScooter(charge);

            int Rank(Item item)
            {
                if (item == null || item.Removed || bags.Contains(item) || Tidy.IsGiven(item, character) || Armory.IsIssued(item)) { return -1; }
                if (item.HasTag(Tags.Scooter)) { return scooterUsed && Scooters.Charged(item) ? -1 : 0; }
                if (item.HasTag(Tags.OxygenSource)) { return item == spare ? -1 : 2; }
                if (keep(item) || DivingGear.IsDivingGear(item) || Weapons.IsWeapon(item) || weapons.Any(w => Weapons.IsUsableAmmoFor(item, w))) { return -1; }
                if (ItemCatalog.Of(item)?.IsMedicine == true || item.GetComponent<LightComponent>() != null || item.HasTag("cuttingequipment".ToIdentifier())) { return -1; }
                if (item.GetComponent<IdCard>() != null || Escort.IsMineral(item)) { return -1; }
                return kept.Contains(item) ? 3 : 1;
            }
            return loose.Distinct().Select(i => (Item: i, Rank: Rank(i))).Where(x => x.Rank >= 0)
                .OrderBy(x => x.Rank).ThenBy(x => x.Item.AllowedSlots.Contains(InvSlotType.Any) ? 1 : 0).Select(x => x.Item).ToList();
        }

        /// <summary>Worth taking a scooter along: the one to keep up with has one that runs.</summary>
        internal static bool UsesScooter(Character charge) =>
            charge?.Inventory?.FindItem(i => i.HasTag(Tags.Scooter) && Scooters.Charged(i), recursive: true) != null;
    }
}
