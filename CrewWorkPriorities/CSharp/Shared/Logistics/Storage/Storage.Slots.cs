// 2.26.0 (play 12-23): "the armory is full" and "the cargo hold is full" counted what isn't room. A cabinet has slots that take bags only,
// a shelf for turret ammunition takes nothing else, and the pallet takes crates only, ten of twelve of them the mission's own.
using Barotrauma;
using Barotrauma.Items.Components;

namespace CrewWorkPriorities
{
    /// <summary>Which slots of a cabinet are room for ordinary things.</summary>
    internal static partial class Storage
    {
        private static readonly Identifier SmallItemTag = "smallitem".ToIdentifier(), MediumItemTag = "mediumitem".ToIdentifier();
        private static readonly Identifier CargoMissionTag = "cargomission".ToIdentifier();

        /// <summary>
        /// The slot takes ordinary things. Vanilla writes the size of everything that goes into any cabinet as a tag (smallitem,
        /// mediumitem), and what a slot takes names these tags or nothing at all; a slot for bags, a pallet, a rack for shells, weapons
        /// or suits names what it is for (looked at in vanilla and in 77 mods, 12-23). Asked of the cabinet itself, slot by slot: a
        /// cabinet of an old campaign takes ordinary things in its bag slots too. No allocation.
        /// </summary>
        private static bool Ordinary(ItemContainer container, int slot)
        {
            var slots = container.slotRestrictions;
            if (slot < 0 || slot >= slots.Length) { return false; }
            var takes = slots[slot].ContainableItems;
            if (takes == null || takes.Count == 0) { return true; }
            foreach (var rule in takes)
            {
                if (rule.Identifiers.Contains(SmallItemTag) || rule.Identifiers.Contains(MediumItemTag)) { return true; }
            }
            return false;
        }

        /// <summary>The cabinet is for one sort of thing only (a weapon rack, a suit locker, a pallet): none of its slots is <see cref="Ordinary"/>.</summary>
        private static bool SingleUse(ItemContainer container)
        {
            for (int i = 0; i < container.Capacity; i++)
            {
                if (Ordinary(container, i)) { return false; }
            }
            return true;
        }

        /// <summary>
        /// The mission's cargo, or something else that isn't ours to sell. The tag as well: an outpost of our own team makes the game call
        /// nothing illegitimate.
        /// </summary>
        private static bool NotOurs(Item item) => item.Illegitimate || item.HasTag(CargoMissionTag);
    }
}
