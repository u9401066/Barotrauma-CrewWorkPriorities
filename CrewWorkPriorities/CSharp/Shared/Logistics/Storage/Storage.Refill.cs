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
        /// <summary>Containers.xml and oxygengenerator.xml use a strict local voltage gate for filling tanks.</summary>
        internal static bool RefillPower(float consumption, float voltage, bool battery = false) =>
            consumption <= 0f || voltage > (battery ? 0.01f : 0.1f);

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
        /// game does it (Content/Items/Containers/containers.xml, OxygenGenerator, Vent): a vanilla generator's own slots
        /// while powered; a vent shelf (Home &amp; Harbor's small shelf, the suit locker) while it is powered and oxygen flows to
        /// it, from a linked oxygen generator that runs or a linked intake vent whose room has air (or the game shows oxygen
        /// flowing into it now); the old tank shelf and a charging dock while powered; a wall battery while it holds charge. A mod
        /// refiller none of these explain is trusted by its tag. Public for later phases (the empties service).
        /// </summary>
        internal static bool RefillerWorks(Item shelf)
        {
            if (shelf == null || shelf.Removed || shelf.NonInteractable || shelf.Condition <= 0f || shelf.CurrentHull == null) { return false; }
            bool oxygen = shelf.HasTag(OxygenRefillerTag), battery = shelf.HasTag(BatteryRechargerTag);
            if (!oxygen && !battery) { return false; }
            if (shelf.GetComponent<OxygenGenerator>() is OxygenGenerator generator)
            {
                // Only inspect the slot rule when a powered slot might still work without vent output.
                return generator.CurrFlow > 0.1f || (RefillPower(generator.PowerConsumption, generator.Voltage) &&
                    LocalTankFilling(shelf.Prefab.ConfigElement?.Element));
            }
            if (shelf.GetComponent<PowerContainer>() is PowerContainer cell) { return cell.Charge > 0f; }
            var powered = shelf.GetComponent<Powered>();
            bool power = powered == null || RefillPower(powered.PowerConsumption, powered.Voltage, battery);
            if (shelf.GetComponent<Vent>() is Vent vent) { return power && !shelf.InWater && SupplyAt(shelf, vent).CanFill; }
            return power;
        }

        /// <summary>Only recognise an explicit local tank refill rule. Unknown generators still require output.</summary>
        internal static bool LocalTankFilling(System.Xml.Linq.XElement prefab)
        {
            if (prefab == null) { return false; }
            foreach (var effect in prefab.Descendants())
            {
                if (!WeaponReader.Is(effect, "StatusEffect") || !string.Equals(WeaponReader.Attr(effect, "type"),
                    "OnContaining", System.StringComparison.OrdinalIgnoreCase) ||
                    !(WeaponReader.Float(effect, "Condition", 0f) > 0f)) { continue; }
                var gates = WeaponReader.Children(effect, "Conditional");
                if (gates.Any(e => WeaponReader.Attr(e, "Voltage") == "gt 0.1" &&
                    WeaponReader.Attr(e, "targetcontainer") == "true" &&
                    WeaponReader.Attr(e, "targetitemcomponent") == "OxygenGenerator") &&
                    gates.Any(e => WeaponReader.Attr(e, "HasTag") == "refillableoxygensource")) { return true; }
            }
            return false;
        }

        /// <summary>2.26.2: what a shelf that doesn't top up lacks, in words: power, oxygen (one fed by a vent), or both.</summary>
        internal static string RefillerLacks(Item shelf)
        {
            bool dark = shelf.GetComponent<Powered>() is Powered p && !RefillPower(p.PowerConsumption, p.Voltage, shelf.HasTag(BatteryRechargerTag));
            bool dry = false;
            if (shelf.GetComponent<Vent>() is Vent vent)
            {
                var supply = SupplyAt(shelf, vent);
                if (vent.OxygenFlowBlockedTime > 0f) { return "氧氣流受阻"; }
                if (supply.LowVoltage && !supply.CanFill) { return dark ? "充氣架和製氧機電壓不足" : "製氧機電壓不足"; }
                dry = !supply.CanFill;
            }
            return dark && dry ? "要接電，也要連到製氧機或進氣口" : dry ? "要連到製氧機或進氣口" : dark ? "要接電" : "壞了或泡水";
        }

        /// <summary>Oxygen flows into this vent now (what the game itself computed this frame; only meaningful while it is powered).</summary>
        internal static bool FlowSeenAt(Vent vent) => vent != null && vent.TotalOxygenFlow > 0f;

        /// <summary>
        /// OxygenGenerator.Update stops writing when it loses power. Vent.Update still applies OnActive before it
        /// decays that generator channel by 1000 per second. Only a known brownout with no other incoming flow
        /// explains a positive reading after the source stops. The residue cannot sustain a trip to refill here.
        /// </summary>
        internal readonly struct RefillSupply
        {
            internal readonly bool Wired, LowVoltage, Flowing, Residual, CanFill;
            internal bool Agrees => Wired == Flowing || Residual;

            internal RefillSupply(bool wired, bool lowVoltage, float generatorFlow, float totalFlow, bool blocked)
            {
                Wired = wired;
                LowVoltage = lowVoltage && !wired;
                Flowing = totalFlow > 0f;
                Residual = LowVoltage && generatorFlow > 0f && totalFlow == generatorFlow;
                CanFill = !blocked && (wired || (Flowing && !Residual));
            }
        }

        /// <summary>Use each generator's actual power requirement and the fixed draw of this particular intake.</summary>
        internal static RefillSupply SupplyAt(Item shelf, Vent vent)
        {
            bool wired = false, low = false;
            foreach (var linked in shelf.linkedTo.OfType<Item>())
            {
                if (linked.Removed || linked.CurrentHull == null) { continue; }
                if (linked.GetComponent<OxygenGenerator>() is OxygenGenerator generator)
                {
                    // CurrFlow > 0.1 is vanilla's wear threshold, not its vent supply threshold.
                    if (generator.CurrFlow > 0f) { wired = true; break; }
                    if (linked.Condition > 0f && generator.PowerConsumption > 0f && !generator.HasPower &&
                        linked.linkedTo.Contains(shelf)) { low = true; }
                }
                if (linked.GetComponent<Vent>() is not Vent source || source.MaxOxygenFlowToOtherVents <= 0f) { continue; }
                if (vent.FixedOxygenConsumptionFromOtherVents > 0f
                    ? linked.CurrentHull.Oxygen > vent.FixedOxygenConsumptionFromOtherVents * (float)Timing.Step
                    : vent.ShouldOxygenFlowToHull && linked.CurrentHull.OxygenPercentage > shelf.CurrentHull.OxygenPercentage)
                {
                    wired = true;
                    break;
                }
            }
            return new RefillSupply(wired, low, vent.OxygenFlow, vent.TotalOxygenFlow, vent.OxygenFlowBlockedTime > 0f);
        }

        /// <summary>Wants topping up: a refillable below <see cref="RefillBelow"/>.</summary>
        internal static bool NeedsRefill(Item item, out bool battery) => IsRefillable(item, out battery) && item.ConditionPercentage < RefillBelow;
    }
}
