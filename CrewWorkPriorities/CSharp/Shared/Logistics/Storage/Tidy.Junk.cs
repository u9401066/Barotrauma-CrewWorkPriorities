using Barotrauma;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// What a bot carries for nobody, to be put back: the carry ledger's orphans, the bags included
    /// (<see cref="CarryLedger.Orphans"/>).
    /// </summary>
    internal static partial class Tidy
    {
        /// <summary>The stacks to put back. A restock waiting for a backpack slot (<paramref name="full"/>): only what frees one (the backpack slots).</summary>
        private static List<Item> Junk(Character character, Profile profile, IReadOnlyList<CarryEntry> carryList, HumanAIController ai, CharacterInventory inv, bool full, double now) =>
            CarryLedger.Orphans(character, Kept(character, profile, carryList, ai, inv, full), now, slotsOnly: full);

        /// <summary>What tidying would put back now (the smoke check): the same choice as a trip, without starting one.</summary>
        internal static List<Item> JunkFor(Character character)
        {
            var profile = Config.GetProfile(character);
            if (profile == null || character.Inventory is not CharacterInventory inv || character.AIController is not HumanAIController ai) { return new List<Item>(); }
            return Junk(character, profile, Loadout.CarryFor(character, profile), ai, inv, full: false, GameClock.Now);
        }

        /// <summary>The item the bot's tidying trip is carrying now (null: none).</summary>
        internal static Item TripItem(Character character) => states.TryGetValue(character, out var state) && state.Objective != null ? state.Item : null;
    }
}
