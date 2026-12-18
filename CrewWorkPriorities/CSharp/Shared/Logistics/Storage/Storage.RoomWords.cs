// 2.22.7, from the 12-18 rounds (FIXPLAN-1218 S7-8, analysis canisters-4; package F2; with <StockFixes storage>): the sale
// pile's shop rules and the storage numbers the docked summary reads (split from Storage.Room.cs by the 400-line rule).
using Barotrauma;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>2.22.7 (12-18): what vanilla's shop takes from the sale pile, and the storage numbers for the docked summary.</summary>
    internal static partial class Storage
    {
        /// <summary>
        /// 2.22.7 (12-18, canisters-4): vanilla's shop would take the item (CargoManager.IsItemSellable, ds 31744-31760 and
        /// AllContainersAllowSellingItems, ds 31708-31727, Ref V19): sellable by its prefab, not barred one by one, at 90 % or
        /// more unless its prefab allows selling it broken; the sale pile's own refusal is <see cref="PileSells"/>. The pile is
        /// sold from by the players, so what the shop refuses never goes there (12-18: every empty or part-used canister).
        /// </summary>
        internal static bool Sellable(Item item) =>
            item?.Prefab != null && item.Prefab.CanBeSold && !item.DisallowSelling && (item.Prefab.AllowSellingWhenBroken || item.ConditionPercentage >= 90f);

        /// <summary>2.22.7 (12-18, canisters-4): the shop sells out of this pile (no dontsellitems tag, no component that forbids it).</summary>
        internal static bool PileSells(Item pile) =>
            pile != null && !pile.HasTag(Tags.DontSellItems) && !pile.Components.Any(c => c.DisallowSellingItemsFromContainer);

        /// <summary>
        /// 2.22.7 (12-18, S7-8): the free and total slots of every zone's fixed cabinets at <paramref name="place"/> as of the
        /// last 30 s count (the docked summary's storage line). False: nothing counted there.
        /// </summary>
        internal static bool PlaceRoom(HomePlace place, out int free, out int total)
        {
            free = total = 0;
            foreach (var pair in roomCount)
            {
                if (pair.Key.Item1 != place) { continue; }
                free += pair.Value.Free;
                total += pair.Value.Total;
            }
            return total > 0;
        }

        /// <summary>2.22.7 (12-18, S7-8): the kinds said this round to have no cabinet (the count), and up to <paramref name="max"/> of their names.</summary>
        internal static int HomelessKinds(int max, out string names)
        {
            names = string.Join("、", homelessSaid.Take(max).Select(p => p.Name.Value));
            return homelessSaid.Count;
        }

        /// <summary>2.22.7 (12-18, S7-8): the remedy of a full zone at <paramref name="place"/> in words (the docked summary's storage line).</summary>
        internal static string FullRemedyWords(HomePlace place) => FullRemedy(place);

        /// <summary>A zone at <paramref name="place"/> is full as of the last count.</summary>
        internal static bool AnyFull(HomePlace place) => fullZones.Any(z => z.Item1 == place);
    }
}
