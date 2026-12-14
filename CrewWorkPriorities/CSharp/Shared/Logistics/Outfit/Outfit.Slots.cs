using Barotrauma;
using Barotrauma.Items.Components;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 2.21.1: a worn item's slots, one by one, by what fits in each: an ordinary slot takes a screwdriver or a flashlight,
    /// a medicine-only one a bandage and nothing ordinary, an ammo-only one a box of rounds and nothing ordinary; the rest
    /// (ore, tanks, fuel, batteries only) count for nothing, though a bag of them is still a bag (a mining bag for
    /// <see cref="FindBag"/>). Every open container of the item counts, a bag's and a uniform's pockets alike (the EK
    /// medical backpack: 6 ordinary + 9 medicine-only; before, the medicine slots counted as ordinary ones).
    /// </summary>
    internal static partial class Outfit
    {
        /// <summary>The probes: two ordinary items, a medicine, a box of rounds (null: not loaded yet).</summary>
        private static ItemPrefab[] probes;
        private static readonly Identifier SmallItem = "smallitem".ToIdentifier();
        private static readonly Identifier MediumItem = "mediumitem".ToIdentifier();
        private static readonly Identifier MedicalTag = "medical".ToIdentifier();
        private static readonly Identifier AmmoTag = "handheldammo".ToIdentifier();

        /// <summary>The probes are looked up again (the content may have changed).</summary>
        private static void ResetProbes() => probes = null;

        /// <summary>Counts the item's slots by kind into <paramref name="info"/>.</summary>
        private static void MeasureSlots(WearInfo info, Item item)
        {
            probes ??= new[]
            {
                Prefab("screwdriver"), Prefab("flashlight"),
                Prefab("antibleeding1") ?? ItemPrefab.Prefabs.FirstOrDefault(p => p.Tags.Contains(MedicalTag) && p.Tags.Contains(SmallItem)),
                Prefab("revolverround") ?? ItemPrefab.Prefabs.FirstOrDefault(p => p.Tags.Contains(AmmoTag))
            };
            foreach (var container in item.GetComponents<ItemContainer>())
            {
                if (!Open(container)) { continue; }
                // Without the ordinary probes (a total conversion): a container listing small or medium items is ordinary.
                bool listed = container.ContainableItemIdentifiers.Contains(SmallItem) || container.ContainableItemIdentifiers.Contains(MediumItem);
                for (int i = 0; i < container.Inventory.Capacity; i++)
                {
                    if (Takes(container, probes[0], i) || Takes(container, probes[1], i) || (probes[0] == null && probes[1] == null && listed)) { info.General++; }
                    else if (Takes(container, probes[2], i)) { info.MedicalSlots++; }
                    else if (Takes(container, probes[3], i)) { info.AmmoSlots++; }
                    else { info.OtherSlots++; }
                }
            }
        }

        /// <summary>The slot takes this probe.</summary>
        private static bool Takes(ItemContainer container, ItemPrefab probe, int slot) => probe != null && container.CanBeContained(probe, slot);

        /// <summary>A prefab by identifier, or null.</summary>
        private static ItemPrefab Prefab(string id) => ItemPrefab.Prefabs.TryGet(id.ToIdentifier(), out ItemPrefab p) ? p : null;
    }
}
