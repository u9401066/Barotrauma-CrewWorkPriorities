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
    /// target This, Condition above 0); a stasis bag (removed when it breaks) or a syringe is not one. 2.20.7: what is
    /// reusable at all (<see cref="IsReusable"/>), whatever restores its condition: also what runs on a battery.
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

        /// <summary>Items asked about so far: reusable or not (cleared with the rest each round), and medical.xml's &lt;Treat reusable&gt; overrides.</summary>
        private static readonly Dictionary<Identifier, bool> reusable = new Dictionary<Identifier, bool>();
        private static readonly Dictionary<Identifier, bool> reusableRows = new Dictionary<Identifier, bool>();

        /// <summary>
        /// Not used up by a treatment (2.20.7), so never kept back from a patient for the crew (Passengers.Rationed,
        /// Watch's reserve of last doses) and made at most to its need (MedicalCrafting): medical.xml's &lt;Treat reusable&gt;
        /// when it says so, else a device that restores itself (<see cref="IsDevice"/>) or one that runs on a battery and
        /// is neither removed nor spent when used (<see cref="Powered"/>: Neurotrauma's manual defibrillator, kept "for the
        /// crew" from a passenger in cardiac trouble in play). An AutoPulse is reusable (it restores itself); a stasis bag is
        /// not (it is removed when it breaks).
        /// </summary>
        internal static bool IsReusable(Identifier item)
        {
            Build();
            if (reusableRows.TryGetValue(item, out bool row)) { return row; }
            if (!reusable.TryGetValue(item, out bool value))
            {
                value = IsDevice(item) || (ItemPrefab.Prefabs.TryGet(item, out var prefab) && prefab.ConfigElement?.Element is XElement root && Powered(root));
                reusable[item] = value;
            }
            return value;
        }

        /// <summary>medical.xml's &lt;Treat reusable&gt; for this item, or null when it says nothing (the XML decides).</summary>
        internal static bool? ReusableOverride(Identifier item)
        {
            Build();
            return reusableRows.TryGetValue(item, out bool row) ? row : null;
        }

        /// <summary>Where <see cref="IsReusable"/> comes from, for the smoke check and cwp_medical: "medical.xml", "自己回滿", "用電池" or null (used up).</summary>
        internal static string ReusableWhy(Identifier item)
        {
            Build();
            if (reusableRows.TryGetValue(item, out bool row)) { return row ? "medical.xml" : null; }
            if (IsDevice(item)) { return "自己回滿"; }
            return IsReusable(item) ? "用電池" : null;
        }

        /// <summary>
        /// The item's XML runs on a battery or holds its own power (an ItemContainer or a Contained requirement that takes a
        /// battery, or a PowerContainer component) and nothing of it is used up: no status effect removes it, none takes
        /// its own condition when it is used (OnUse, OnSecondaryUse, OnSuccess, OnFailure, OnImpact), names in any case.
        /// </summary>
        internal static bool Powered(XElement item) => HoldsPower(item) && !RemovedOrSpent(item);

        private static bool HoldsPower(XElement item) => item.Descendants().Any(e =>
            Named(e, "PowerContainer") ||
            (Named(e, "Containable") && Battery(Attr(e, "items") ?? Attr(e, "identifiers") ?? Attr(e, "identifier"))) ||
            (Named(e, "RequiredItems") && "contained".Equals(Attr(e, "type")?.Trim(), StringComparison.OrdinalIgnoreCase) &&
                Battery(Attr(e, "items") ?? Attr(e, "identifiers") ?? Attr(e, "identifier"))));

        private static bool Battery(string ids) =>
            ids != null && ids.Split(',').Any(t => t.Trim().Contains("battery", StringComparison.OrdinalIgnoreCase));

        private static readonly string[] UseTypes = { "onuse", "onsecondaryuse", "onsuccess", "onfailure", "onimpact" };

        /// <summary>A status effect on the item itself removes it (a syringe once empty, a stasis bag once broken), or takes its condition when used.</summary>
        internal static bool RemovedOrSpent(XElement item) => item.Descendants().Where(e => Named(e, "StatusEffect")).Any(e =>
            (Attr(e, "target") ?? "").Split(',').Any(t => t.Trim().Equals("this", StringComparison.OrdinalIgnoreCase)) &&
            (e.Elements().Any(c => Named(c, "Remove")) ||
             (UseTypes.Contains((Attr(e, "type") ?? "").Trim().ToLowerInvariant()) &&
              float.TryParse(Attr(e, "condition"), NumberStyles.Float, CultureInfo.InvariantCulture, out float change) && change < 0f)));

        /// <summary>From medical.xml: &lt;Treat reusable="true|false"&gt; for these items (the last one read wins).</summary>
        private static void ReusableRow(XElement e, IEnumerable<Identifier> items)
        {
            if ((string)e.Attribute("reusable") is not string text) { return; }
            if (!bool.TryParse(text.Trim(), out bool value))
            {
                tableWarnings.Add($"medical.xml：reusable=\"{text}\" 看不懂（true 或 false）（{(string)e.Attribute("item")}）");
                return;
            }
            foreach (var item in items) { reusableRows[item] = value; }
        }

        /// <summary>Counted aboard (pure, self-tested): a reusable device whatever its condition, anything else from 1%.</summary>
        internal static bool Counts(float conditionPercentage, bool device) => device || conditionPercentage >= 1f;

        /// <summary>
        /// Who wears one of these devices (an AutoPulse left on a patient who recovered): counted by
        /// <see cref="CountAboard(Identifier)"/>, but no bot takes it off them, so the port checklist names them. Not one in a hand.
        /// </summary>
        internal static List<Character> WornBy(Identifier item)
        {
            if (!IsDevice(item)) { return new List<Character>(); }
            return MedStock.Of(item).Where(i => !i.Removed && i.Prefab.Identifier == item && Ours(i) && i.ParentInventory?.Owner is Character c &&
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
