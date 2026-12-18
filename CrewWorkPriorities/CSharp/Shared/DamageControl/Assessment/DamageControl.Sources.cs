// 2.22.6.1 hotfix (package C, power-3, power-4, power-6): what kind of source or blocker the starved-load diagnosis names.
// A fuel generator is a power container whose definition has no recharge (vanilla's ethanol generator: <PowerContainer
// maxrechargespeed="0.0"> fed by the ethanol in its ItemContainer). Its runtime MaxRechargeSpeed can't tell: vanilla clamps the
// setter to at least 1 (Ref R28: PowerContainer.cs MaxRechargeSpeed @ v1.15.40.0), so the definition is read instead.
// A relay kept open by design is one whose set_state or toggle input is wired straight to a switch, lever or button
// (a Controller item; Ref R28: Signal/Connection.cs Wires, Wire.OtherConnection, Signal/RelayComponent.cs).
using Barotrauma;
using Barotrauma.Items.Components;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>The diagnosis' fuel generators and switched relays (2.22.6.1).</summary>
    internal static partial class DamageControl
    {
        /// <summary>Per prefab: its definition is a power container without recharge (a fuel generator).</summary>
        private static readonly Dictionary<ItemPrefab, bool> fuelGenPrefabs = new Dictionary<ItemPrefab, bool>();

        /// <summary>
        /// A fuel generator: a power container (and an item container for its fuel) whose definition's maxrechargespeed is 0
        /// or below. Cached per prefab; an unreadable definition is no fuel generator.
        /// </summary>
        internal static bool IsFuelGenerator(Item item)
        {
            if (item?.Prefab == null || item.GetComponent<PowerContainer>() == null || item.GetComponent<ItemContainer>() == null) { return false; }
            if (fuelGenPrefabs.TryGetValue(item.Prefab, out bool known)) { return known; }
            bool fuel = false;
            try
            {
                var element = item.Prefab.ConfigElement?.Element?.Elements().FirstOrDefault(e => e.Name.LocalName.Equals("PowerContainer", StringComparison.OrdinalIgnoreCase));
                var text = element?.Attributes().FirstOrDefault(a => a.Name.LocalName.Equals("maxrechargespeed", StringComparison.OrdinalIgnoreCase))?.Value;
                fuel = text != null && float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out float speed) && speed <= 0f;
            }
            catch (Exception e) { ModLog.Error($"DamageControl.IsFuelGenerator({item.Prefab.Identifier})", e); }
            fuelGenPrefabs[item.Prefab] = fuel;
            return fuel;
        }

        /// <summary>A down fuel generator in a line: "發電機沒燃料（酒精發電機，在 中央水準通道）" (沒在發電 when it still holds fuel).</summary>
        private static string FuelGeneratorWords(Item generator)
        {
            bool fuel = generator.GetComponents<ItemContainer>().Any(c => c.Inventory != null && c.Inventory.AllItems.Any(i => !i.Removed && i.Condition > 0f));
            return $"{(fuel ? "發電機沒在發電" : "發電機沒燃料")}（{generator.Name}，在 {Awareness.RoomName(generator.CurrentHull)}）";
        }

        /// <summary>
        /// The switch, lever or button wired straight to the relay's set_state or toggle input (null: none): a relay a player
        /// works by hand, open by design while that switch says so (power-4).
        /// </summary>
        private static Item SwitchOf(Item relay)
        {
            if (relay?.Connections == null) { return null; }
            foreach (var c in relay.Connections)
            {
                if (c == null || c.IsOutput || c.IsPower || (c.Name != "set_state" && c.Name != "toggle")) { continue; }
                foreach (var wire in c.Wires)
                {
                    var other = wire?.OtherConnection(c)?.Item;
                    if (other != null && !other.Removed && other != relay && other.GetComponent<Controller>() != null) { return other; }
                }
            }
            return null;
        }
    }
}
