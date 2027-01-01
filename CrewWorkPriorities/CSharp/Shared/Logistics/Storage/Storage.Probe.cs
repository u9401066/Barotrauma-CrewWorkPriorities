using Barotrauma;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Read-only views of the storage map and plan for the smoke checks: which cabinets the map holds and a kind's main
    /// cabinet (where gathering would take an item: the test harness, tools/devtest). They answer with the same code the bots
    /// use; they decide nothing themselves.
    /// </summary>
    internal static partial class Storage
    {
        /// <summary>Every cabinet and crate of the map (the sub's, and our station's while joined), the map brought up to date first.</summary>
        internal static List<Item> MapCabinets()
        {
            EnsureMap(GameClock.Now);
            return boxes.Values.Where(b => !b.Kit && Stationary(b)).Select(b => b.Item).ToList();
        }

        /// <summary>A cabinet's zone, place and whether it is a crate; false if it isn't on the map.</summary>
        internal static bool CabinetInfo(Item cabinet, out Zone zone, out HomePlace place, out bool crate)
        {
            zone = Zone.None;
            place = HomePlace.Away;
            crate = false;
            if (cabinet == null || !boxes.TryGetValue(cabinet, out var box) || !Stationary(box)) { return false; }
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
    }
}
