using Barotrauma;
using Barotrauma.Items.Components;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>Tanks and cells to top up, and the shelves and docks that really top them up.</summary>
    internal static partial class Storage
    {
        private static readonly Identifier OxygenRefillerTag = "oxygentankrefiller".ToIdentifier();
        private static readonly Identifier BatteryRechargerTag = "batterycellrecharger".ToIdentifier();
        private static readonly Identifier RefillableOxygenTag = "refillableoxygensource".ToIdentifier();
        private static readonly Identifier MobileBatteryTag = "mobilebattery".ToIdentifier();
        /// <summary>A tank or cell below this (%) goes to a shelf or dock that tops it up.</summary>
        internal const float RefillBelow = 95f;
        /// <summary>A trip of its own to a shelf/dock only below this (put away anyway: below <see cref="RefillBelow"/>).</summary>
        internal const float RefillTripBelow = 80f;
        /// <summary>A supplying vent's room needs at least this much oxygen to give (vanilla: the fixed draw for one frame).</summary>
        private const float SupplyOxygen = 1f;

        /// <summary>An oxygen tank the tank shelves / oxygen generator refill, or a battery cell the charging docks charge.</summary>
        internal static bool IsRefillable(Item item, out bool battery)
        {
            battery = false;
            if (item == null) { return false; }
            if (item.HasTag(RefillableOxygenTag)) { return true; }
            battery = item.HasTag(MobileBatteryTag);
            return battery;
        }

        /// <summary>Tagged as a tank shelf, oxygen generator or charging dock of this kind (any mod using vanilla's tags), working or not.</summary>
        internal static bool IsRefillerKind(Item container, bool battery) =>
            container != null && !container.NonInteractable && container.HasTag(battery ? BatteryRechargerTag : OxygenRefillerTag);

        /// <summary>
        /// A tank shelf, oxygen generator or charging dock of this kind that really tops up (<see cref="RefillerWorks"/>,
        /// unless &lt;Storage refillcheck="false"&gt;): a dead shelf is a shelf, not a refiller (2.20.5: Home &amp; Harbor's
        /// small tank shelf had no link to an oxygen generator, and spent tanks were parked on it for good).
        /// </summary>
        internal static bool IsRefiller(Item container, bool battery) =>
            IsRefillerKind(container, battery) && (!Settings.RefillCheck || RefillerWorks(container));

        /// <summary>
        /// Whether this refill shelf, oxygen generator or charging dock tops up what is put in it right now, by the way the
        /// game does it (Content/Items/Containers/containers.xml, OxygenGenerator, Vent): an oxygen generator while it
        /// generates; a vent shelf (Home &amp; Harbor's small shelf, the suit locker) while it is powered and oxygen flows to
        /// it, from a linked oxygen generator that runs or a linked intake vent whose room has air (or the game shows oxygen
        /// flowing into it now); the old tank shelf and a charging dock while powered; a wall battery while it holds charge. A mod
        /// refiller none of these explain is trusted by its tag. Public for later phases (the empties service).
        /// </summary>
        internal static bool RefillerWorks(Item shelf)
        {
            if (shelf == null || shelf.Removed || shelf.NonInteractable || shelf.Condition <= 0f || shelf.CurrentHull == null) { return false; }
            bool oxygen = shelf.HasTag(OxygenRefillerTag), battery = shelf.HasTag(BatteryRechargerTag);
            if (!oxygen && !battery) { return false; }
            if (shelf.GetComponent<OxygenGenerator>() is OxygenGenerator generator) { return generator.CurrFlow > 0.1f; }
            if (shelf.GetComponent<PowerContainer>() is PowerContainer cell) { return cell.Charge > 0f; }
            var powered = shelf.GetComponent<Powered>();
            bool power = powered == null || powered.PowerConsumption <= 0f || powered.Voltage > (battery ? 0.01f : 0.1f);
            if (shelf.GetComponent<Vent>() is Vent vent) { return power && !shelf.InWater && (FlowSeenAt(vent) || Supplied(shelf)); }
            return power;
        }

        /// <summary>2.26.2: what a shelf that doesn't top up lacks, in words: power, oxygen (one fed by a vent), or both.</summary>
        internal static string RefillerLacks(Item shelf)
        {
            bool dry = shelf.GetComponent<Vent>() is Vent vent && !FlowSeenAt(vent) && !Supplied(shelf);
            bool dark = shelf.GetComponent<Powered>() is Powered p && p.PowerConsumption > 0f && p.Voltage <= 0.1f;
            return dark && dry ? "要接電，也要連到製氧機或進氣口" : dry ? "要連到製氧機或進氣口" : dark ? "要接電" : "壞了或泡水";
        }

        /// <summary>Oxygen flows into this vent now (what the game itself computed this frame; only meaningful while it is powered).</summary>
        internal static bool FlowSeenAt(Vent vent) => vent != null && vent.TotalOxygenFlow > 0f;

        /// <summary>
        /// A linked supplier that gives oxygen now, by the wiring: an oxygen generator that runs, or a vent that passes air on
        /// (an intake vent) from a room with air. What the smoke check compares with the flow the game reports.
        /// </summary>
        internal static bool Supplied(Item shelf)
        {
            foreach (var linked in shelf.linkedTo.OfType<Item>())
            {
                if (linked.Removed || linked.CurrentHull == null) { continue; }
                if (linked.GetComponent<OxygenGenerator>() is OxygenGenerator generator && generator.CurrFlow > 0.1f) { return true; }
                if (linked.GetComponent<Vent>() is Vent source && source.MaxOxygenFlowToOtherVents > 0f && linked.CurrentHull.Oxygen > SupplyOxygen) { return true; }
            }
            return false;
        }

        /// <summary>Wants topping up: a refillable below <see cref="RefillBelow"/>.</summary>
        internal static bool NeedsRefill(Item item, out bool battery) => IsRefillable(item, out battery) && item.ConditionPercentage < RefillBelow;

        /// <summary>
        /// A spent tank or cell belongs where it gets refilled (the shelf or dock, ×8), not back into a cabinet or into
        /// a stored suit or lamp (×0.25), where the next one to grab it gets an empty one. (2.20.6's scoring: &lt;Storage homes="false"&gt;.)
        /// </summary>
        private static float RefillFactor(Item container, Item item)
        {
            if (!NeedsRefill(item, out bool battery)) { return 1f; }
            var root = container.RootContainer ?? container;
            if (IsRefiller(container, battery)) { return 8f; }
            return root != container || container.GetComponent<Wearable>() != null || container.GetComponent<Pickable>() != null ? 0.25f : 1f;
        }
    }
}
