using Barotrauma;
using Microsoft.Xna.Framework;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Where an item came from (the data; the patch that records it is the ownership boundary's, in Logistics). The record
    /// lives on the item and is sticky: it survives drops, hand-offs and vanilla's unequip drops, and only a store into
    /// its own place, a player's move, using it up or its removal clears it. Records are kept for the round only (they
    /// don't survive save/load).
    /// </summary>
    internal static partial class HomeScope
    {
        private static readonly Dictionary<Item, HomePlace> origins = new Dictionary<Item, HomePlace>();
        /// <summary>"No record" was logged this round (once is enough to know the record point missed a move).</summary>
        private static bool unrecordedSaid;

        /// <summary>Records where <paramref name="item"/> came from (it keeps this until <see cref="Forget"/>).</summary>
        internal static void Record(Item item, HomePlace place)
        {
            if (item != null && !item.Removed) { origins[item] = place; }
        }

        /// <summary>Clears the record: stored in its own place, moved by a player, used up, or removed.</summary>
        internal static void Forget(Item item)
        {
            if (item != null) { origins.Remove(item); }
        }

        /// <summary>The item's own record, if it has one (not its container's).</summary>
        internal static bool Recorded(Item item, out HomePlace place)
        {
            place = HomePlace.Away;
            return item != null && origins.TryGetValue(item, out place);
        }

        /// <summary>
        /// Where the item belongs: the record of the outermost item around it that has one (a tank in a worn mask, a
        /// medkit's contents take that record); with none, an item lying or stored somewhere belongs to that place, one
        /// carried by a crew member to the sub (logged once a round while there is a station: the record point may have
        /// missed that move; <paramref name="quiet"/> for the record point itself), and one a dweller carries to where the
        /// dweller is.
        /// </summary>
        internal static HomePlace Origin(Item item, bool quiet = false)
        {
            if (item == null) { return HomePlace.Away; }
            HomePlace? record = null;
            var top = item;
            for (var cur = item; cur != null; cur = cur.Container)
            {
                if (origins.TryGetValue(cur, out var p)) { record = p; }
                top = cur;
            }
            bool carried = top.ParentInventory?.Owner is Character carrier && carrier.IsOnPlayerTeam;
            if (record == null && carried && !quiet && !unrecordedSaid && Station != null && Config.IsAuthority)
            {
                unrecordedSaid = true;
                DebugConsole.NewMessage($"[CWP 收納] 原處：未記錄（{item.Name} 帶在 {(top.ParentInventory.Owner as Character)?.Name} 身上，當成船上的）", Color.Orange);
            }
            return ResolveOrigin(record, carried, PlaceOf(top.Submarine));
        }

        /// <summary>
        /// The origin rule on plain values: the outermost record wins; with none, carried by a crew member means the sub,
        /// otherwise where it lies (or where the dweller carrying it is).
        /// </summary>
        internal static HomePlace ResolveOrigin(HomePlace? outermostRecord, bool carriedByCrew, HomePlace lyingPlace) =>
            outermostRecord ?? (carriedByCrew ? HomePlace.Sub : lyingPlace);

        /// <summary>The outermost record of what the item sits in (not its own); null if none of them has one.</summary>
        internal static HomePlace? OuterRecord(Item item)
        {
            HomePlace? record = null;
            for (var cur = item?.Container; cur != null; cur = cur.Container)
            {
                if (origins.TryGetValue(cur, out var p)) { record = p; }
            }
            return record;
        }

        /// <summary>Every item with a record of its own and that record (a copy: the caller may change the records).</summary>
        internal static List<KeyValuePair<Item, HomePlace>> RecordList() => origins.ToList();

        /// <summary>
        /// Something of <paramref name="origin"/> may go into <paramref name="container"/>: not one of Home &amp; Harbor's machines
        /// nor in a pen, and not the other home place's (<see cref="MayStore(HomePlace, HomePlace)"/>). Without an own
        /// station every container is allowed, as before.
        /// </summary>
        internal static bool MayStore(HomePlace origin, Item container)
        {
            if (container == null) { return false; }
            if (Station == null) { return true; }
            if (IsHarborMachine(container) || IsPen((container.RootContainer ?? container).CurrentHull)) { return false; }
            return MayStore(origin, PlaceOf(container.Submarine));
        }

        /// <summary><see cref="MayStore(HomePlace, Item)"/> for this item, by its <see cref="Origin"/>.</summary>
        internal static bool MayStore(Item item, Item container) => Station == null || MayStore(Origin(item), container);

        /// <summary>
        /// A loose item may be tidied away where it lies (vanilla cleanup, the floor sweep): not food in a pen, and not
        /// something of the other home place (that goes back by the carry-back instead).
        /// </summary>
        internal static bool MayTidy(Item item) =>
            Station == null || item == null || (!IsPen(item.CurrentHull) && MayStore(Origin(item, quiet: true), PlaceOf(item.Submarine)));

        /// <summary><see cref="MayWear(HomePlace, HomePlace)"/> for this item and bot (by its <see cref="Origin"/>); without an own station, anything.</summary>
        internal static bool MayWear(Item item, Character c) =>
            Station == null || item == null || c == null || MayWear(Origin(item, quiet: true), PlaceOf(c.Submarine));

        /// <summary>A place in the crew's words (for the console and the radio).</summary>
        internal static string PlaceName(HomePlace place) => place == HomePlace.Sub ? "船上" : place == HomePlace.Station ? "哨站" : "外面";

        /// <summary>Drops the records of items that are gone (once a minute from <see cref="Refresh"/>).</summary>
        private static void PruneOrigins()
        {
            if (origins.Count == 0) { return; }
            foreach (var item in origins.Keys.Where(i => i.Removed).ToList()) { origins.Remove(item); }
        }
    }
}
