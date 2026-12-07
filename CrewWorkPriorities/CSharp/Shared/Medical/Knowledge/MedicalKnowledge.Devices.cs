using Barotrauma;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Xml.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Reusable medical devices: never used up, so counted aboard whatever their condition (<see cref="CountAboard(Identifier)"/>,
    /// the port checklist, the medic's crafting). Neurotrauma uses its devices' condition as a cooldown or a pulse, not
    /// as what is left: an AED or a bag valve mask drops to 0 when used and is back at 100 a few seconds later, and an
    /// AutoPulse a patient wears (Neurotrauma puts it in the outer clothes slot; no bot takes it off) is at 0 for 3 s
    /// of every 3.3 s. Counting only those at 1% or more, the medic made another AutoPulse for each patient wearing one
    /// (2.18.0). Known from the item's XML: a status effect that puts its own condition back once it breaks (OnBroken,
    /// target This, Condition above 0); a stasis bag (removed when it breaks) or a syringe is not one.
    /// </summary>
    internal static partial class MedicalKnowledge
    {
        /// <summary>Items asked about so far: a device or not (cleared with the rest each round).</summary>
        private static readonly Dictionary<Identifier, bool> devices = new Dictionary<Identifier, bool>();

        /// <summary>A reusable device (<see cref="SelfRestoring"/>): counted aboard whatever its condition.</summary>
        internal static bool IsDevice(Identifier item)
        {
            Build();
            if (!devices.TryGetValue(item, out bool device))
            {
                device = ItemPrefab.Prefabs.TryGet(item, out var prefab) && prefab.ConfigElement?.Element is XElement root && SelfRestoring(root);
                devices[item] = device;
            }
            return device;
        }

        /// <summary>
        /// The item's XML puts its own condition back once it breaks (pure, self-tested): a status effect of type OnBroken
        /// with This among its targets and a Condition above 0, names in any case (the game reads them so).
        /// </summary>
        internal static bool SelfRestoring(XElement item) => item.Descendants().Any(e => Named(e, "StatusEffect") &&
            "onbroken".Equals(Attr(e, "type")?.Trim(), StringComparison.OrdinalIgnoreCase) &&
            (Attr(e, "target") ?? "").Split(',').Any(t => t.Trim().Equals("this", StringComparison.OrdinalIgnoreCase)) &&
            float.TryParse(Attr(e, "condition"), NumberStyles.Float, CultureInfo.InvariantCulture, out float gain) && gain > 0f);

        /// <summary>Counted aboard (pure, self-tested): a reusable device whatever its condition, anything else from 1%.</summary>
        internal static bool Counts(float conditionPercentage, bool device) => device || conditionPercentage >= 1f;

        /// <summary>
        /// Who wears one of these devices (an AutoPulse left on a patient who recovered): counted by
        /// <see cref="CountAboard(Identifier)"/>, but no bot takes it off them, so the port checklist names them. Not one in a hand.
        /// </summary>
        internal static List<Character> WornBy(Identifier item)
        {
            if (!IsDevice(item)) { return new List<Character>(); }
            return Item.ItemList.Where(i => !i.Removed && i.Prefab.Identifier == item && Ours(i) && i.ParentInventory?.Owner is Character c &&
                    c.HasEquippedItem(i, predicate: s => s != InvSlotType.LeftHand && s != InvSlotType.RightHand))
                .Select(i => (Character)i.ParentInventory.Owner).ToList();
        }

        /// <summary>
        /// The port checklist calls a kit item missing (pure, self-tested): none aboard, or every one worn by someone
        /// (<see cref="WornBy"/>).
        /// </summary>
        internal static bool KitMissing(int aboard, int worn, int need) => need > 0 && aboard - worn <= 0;
    }
}
