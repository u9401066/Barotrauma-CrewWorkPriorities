// 2.26.2 (<StockFixes craftset>; play 12-02 to 12-24): until 2.20.6 spare suits went into the cargo sled by the dock when the lockers were
// full; then a movable box took only what it already held, and gathering emptied it whenever a locker was free: once empty, empty for
// good, with seven suits on the floor beside it.
using Barotrauma;
using Barotrauma.Items.Components;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>A small craft keeps its own set: a docked shuttle or drone of ours, or a sled that carries things through the water.</summary>
    internal static partial class Storage
    {
        /// <summary>The tier of a place of the craft's own set: before the boat's lockers, for what the boat can spare.</summary>
        private const int CraftSet = -2;

        /// <summary>It moves through the water by itself and is no gun, tool or cabinet: what is in it is its own (its drive cell, its load).</summary>
        internal static bool IsSled(Item item) => item?.GetComponent<Propulsion>() != null;

        /// <summary>The storage is on a small craft: a sled that takes suits, or a cabinet of a crew sub that isn't <paramref name="boat"/>.</summary>
        private static bool IsCraft(Item storage, bool mobile, Submarine boat) =>
            mobile ? storage.ParentInventory == null && IsSled(storage) : storage.Submarine != boat && WorldState.IsCrewSub(storage.Submarine);

        /// <summary>The craft hangs on our boat, or on another craft that does; not only through an outpost (the station's own mining drone).</summary>
        private static bool DockedToUs(Submarine craft, Submarine boat) =>
            craft.DockedTo.Any(d => d == boat || (d.Info?.IsOutpost != true && d.DockedTo.Contains(boat)));

        private static bool IsSuit(ItemPrefab prefab) => prefab.Tags.Contains(Tags.HeavyDivingGear);

        /// <summary>
        /// The thing is of the set this craft carries: a diving suit, one for each place it has (a sled's slots, unless a player has it
        /// open or just put it down; a shuttle's suit lockers).
        /// </summary>
        private static bool OfSet(Box box, Item item) =>
            box.Craft && IsSuit(item.Prefab) && (box.Mobile ? box.Container.CanBeContained(item) && TakeGate.Judge(box.Item) == PlayerFirstVerdict.Free : InOwnPlace(box.Container, item));

        /// <summary>The boat has the suits it wants (the stock ledger's target: its crew and one) without this one and those on its craft.</summary>
        private static bool Spare(Item suit, HomePlace place)
        {
            if (place != HomePlace.Sub || !ShipLedger.TryWant(new StockId(StockKind.Suits), out var want)) { return false; }
            int own = 0;
            foreach (var other in ItemScan.Tagged(Tags.HeavyDivingGear))
            {
                if (other == suit || other.Removed || HomeScope.NotOurs(other) || HomeScope.LyingPlace(other) != place || HomeScope.Origin(other, quiet: true) == HomePlace.Station) { continue; }
                if (other.Container == null || !boxes.TryGetValue(other.Container, out var box) || !box.Craft) { own++; }
            }
            return own >= want.Want;
        }

        /// <summary>What lies aboard a craft is its own and isn't gathered to the boat: all of a sled's load, and of a shuttle's but its loot.</summary>
        private static bool StaysAboard(Box from, Item item) => from.Craft && (from.Mobile || KindOf(item.Prefab) is not (StoreKind.Material or StoreKind.Salvage));
    }
}
