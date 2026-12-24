using Barotrauma;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Read-only views of the storage map and plan for the smoke checks (Dev/DevTest.StorageSmoke.cs): which cabinets the
    /// map holds, a kind's main cabinet, and where gathering would take an item. They answer with the same code the bots
    /// use; they decide nothing themselves.
    /// </summary>
    internal static partial class Storage
    {
        /// <summary>Every cabinet and crate of the map (the sub's, and our station's while joined), the map brought up to date first.</summary>
        internal static List<Item> MapCabinets()
        {
            EnsureMap(GameClock.Now);
            return boxes.Values.Where(b => !b.Kit && !b.Item.Removed).Select(b => b.Item).ToList();
        }

        /// <summary>A cabinet's zone, place and whether it is a crate; false if it isn't on the map.</summary>
        internal static bool CabinetInfo(Item cabinet, out Zone zone, out HomePlace place, out bool crate)
        {
            zone = Zone.None;
            place = HomePlace.Away;
            crate = false;
            if (cabinet == null || !boxes.TryGetValue(cabinet, out var box)) { return false; }
            zone = box.Zone;
            place = box.Place;
            crate = box.Mobile;
            return true;
        }

        /// <summary>
        /// The main cabinet of a kind at a place (null: none takes it). With <paramref name="sample"/> the plan is worked out
        /// as a bot's first put-away of that kind would (choosing and tagging a main cabinet if there is none yet).
        /// </summary>
        internal static Item MainOf(HomePlace place, StoreKind kind, Item sample = null)
        {
            EnsureMap(GameClock.Now);
            if (sample != null) { return PlanFor(place, kind, sample).Main?.Item; }
            if (plans.TryGetValue((place, kind), out var plan) && plan.Main != null && !plan.Main.Item.Removed) { return plan.Main.Item; }
            return boxes.Values.FirstOrDefault(b => b.Place == place && !b.Mobile && b.Item.HasTag(HomeTag(kind)))?.Item;
        }

        /// <summary>How many cabinets at a place carry a kind's main-cabinet tag (one is right).</summary>
        internal static int MainTags(HomePlace place, StoreKind kind) => boxes.Values.Count(b => b.Place == place && b.Item.HasTag(HomeTag(kind)));

        /// <summary>The kind's main cabinet can hold this item at all (its rules and labels; room not needed).</summary>
        internal static bool MainTakes(Item cabinet, Item item) =>
            cabinet != null && item != null && boxes.TryGetValue(cabinet, out var box) && Takes(box, item, HomeZone(item.Prefab));

        /// <summary>
        /// Where gathering would move <paramref name="item"/> next, if it lay in <paramref name="at"/> (default: where it
        /// lies); null: it stays. The waits after a move are ignored (the decision itself is checked), the rest of what may
        /// be moved (a player's placing, treasures, issued weapons, turret ammo, spent tanks, an empty in the empties bin) is not.
        /// </summary>
        internal static Item GatherTarget(Item item, Character bot, Item at = null)
        {
            if (item == null || bot == null || NeedsRefill(item, out _)) { return null; }
            var where = at ?? item.Container;
            if (where == null || !boxes.TryGetValue(where, out var from)) { return null; }
            // Gathering leaves the empties bin's empties alone (FindGather's Empties.InBin, read here from where it would lie).
            if (where.HasTag(Empties.BinTag) && Empties.Classify(item) != EmptyKind.Keep) { return null; }
            if (item.Removed || item.Illegitimate || item.IgnoreByAI(bot) || placedByPlayer.ContainsKey(item) || item.HasTag(PlacedTag)) { return null; }
            if (Precious.HasHome(item) || Armory.IsIssued(item) || ItemCatalog.Of(item)?.TurretAmmo == true) { return null; }
            return GatherStep(item, bot, from)?.To.Item;
        }
    }
}
