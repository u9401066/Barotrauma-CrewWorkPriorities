using Barotrauma;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// What a bot carries for nobody, to be put back. 2.20.7 (&lt;Carry ledger="on"&gt;): the carry ledger's orphans, the
    /// bags included (<see cref="CarryLedger.Orphans"/>). "shadow" and "off": 2.20.6's choice (the backpack slots, and from
    /// the bags only spent tanks, replaced tools and stray ammo); "shadow" logs what the ledger would put back besides.
    /// </summary>
    internal static partial class Tidy
    {
        /// <summary>The stacks to put back, by the ledger or 2.20.6's choice (see the class summary).</summary>
        private static List<Item> Junk(Character character, Profile profile, IReadOnlyList<CarryEntry> carryList, HumanAIController ai, CharacterInventory inv, bool full, double now)
        {
            var kept = Kept(character, profile, carryList, ai, inv, full);
            // A restock waiting for a backpack slot: only what frees one (the backpack slots).
            if (CarryLedger.Settings.On) { return CarryLedger.Orphans(character, kept, now, slotsOnly: full); }
            var today = OldJunk(character, inv, kept);
            if (CarryLedger.Settings.Shadow) { CarryLedger.NoteShadow(character, CarryLedger.Orphans(character, kept, now), new HashSet<Item>(today), now); }
            return today;
        }

        /// <summary>What tidying would put back now (the smoke check): the same choice as a trip, without starting one.</summary>
        internal static List<Item> JunkFor(Character character)
        {
            var profile = Config.GetProfile(character);
            if (profile == null || character.Inventory is not CharacterInventory inv || character.AIController is not HumanAIController ai) { return new List<Item>(); }
            var kept = Kept(character, profile, Loadout.CarryFor(character, profile), ai, inv, full: false);
            return CarryLedger.Settings.On ? CarryLedger.Orphans(character, kept, Timing.TotalTime) : OldJunk(character, inv, kept);
        }

        /// <summary>The item the bot's tidying trip is carrying now (null: none).</summary>
        internal static Item TripItem(Character character) => states.TryGetValue(character, out var state) && state.Objective != null ? state.Item : null;

        /// <summary>2.20.6's choice: backpack-slot stacks with nothing kept in them (or inside them), and a few things from the bags.</summary>
        private static List<Item> OldJunk(Character character, CharacterInventory inv, Dictionary<Item, string> kept)
        {
            bool Holds(Item it) => kept.ContainsKey(it) || (it.OwnInventory != null && it.OwnInventory.FindAllItems(kept.ContainsKey, recursive: true).Count > 0);
            var junk = new List<Item>();
            for (int i = 0; i < inv.Capacity; i++)
            {
                if (inv.SlotTypes[i] != InvSlotType.Any) { continue; }
                var stack = inv.GetItemsAt(i).ToList();
                if (stack.Count == 0 || stack.Any(Holds)) { continue; }
                junk.Add(stack[0]);
            }
            // In its bags only spent tanks and cells (a swap trades the spent one into the bag): to a shelf or dock, and
            // the wrench or screwdriver a tool it now carries does the job of (not one a player handed it).
            // Nothing else in a bag is touched (a player may have put it there).
            foreach (var bag in Pockets.Bags(character, inv))
            {
                foreach (var item in bag.Inventory.AllItems)
                {
                    if (Holds(item)) { continue; }
                    if ((Storage.IsRefillable(item, out _) && item.ConditionPercentage < SpentBelow) || Toolkit.Replaced(item, kept.Keys) || IsStrayAmmo(character, item)) { junk.Add(item); }
                }
            }
            return junk;
        }

        /// <summary>
        /// Hand-weapon ammo that fits none of the guns the bot carries: left in a bag from a gun it gave back or swapped
        /// (in play an escort kept harpoons in its belt after its harpoon gun went back to the cabinet).
        /// </summary>
        private static bool IsStrayAmmo(Character character, Item item)
        {
            if (ItemCatalog.Of(item) is not ItemFacts facts || !facts.AmmoFor.Any(p => Weapons.Get(p)?.IsWeapon == true)) { return false; }
            var guns = character.Inventory.FindAllItems(i => Weapons.Get(i.Prefab)?.IsWeapon == true, recursive: true);
            return !guns.Any(g => Weapons.IsAmmoFor(item, Weapons.Get(g.Prefab)));
        }
    }
}
