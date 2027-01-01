using Barotrauma;
using System;
using System.Linq;
using System.Xml.Linq;

namespace CrewWorkPriorities
{
    /// <summary>Read portable tool capabilities once for both mining and personal equipment.</summary>
    internal static partial class ItemCatalog
    {
        private static void ReadTool(ItemFacts f, XElement root)
        {
            var tool = root.Elements().FirstOrDefault(e => Is(e, "RepairTool"));
            if (tool == null) { return; }
            bool EqualsText(string value, string name) => string.Equals(value?.Trim(), name, StringComparison.OrdinalIgnoreCase);
            float Number(XElement e, string key)
            {
                float n = Float(e, key, 0f);
                return float.IsFinite(n) ? n : 0f;
            }
            f.HullWork = Number(tool, "structurefixamount");
            f.BeamRange = Number(tool, "range");
            f.PortableTool = !f.Prefab.Tags.Contains("weapon".ToIdentifier()) &&
                root.Elements().Any(e => Is(e, "Holdable") && Ids(Attr(e, "slots")).Contains("any".ToIdentifier()));
            f.ToolInputs = tool.Elements().Where(e => (Is(e, "RequiredItems") || Is(e, "RequiredItem")) && EqualsText(Attr(e, "type"), "Contained"))
                .SelectMany(e => Ids(Attr(e, "items") ?? Attr(e, "identifier") ?? Attr(e, "identifiers"))).Distinct().ToArray();

            // RepairTool.Repair multiplies positive and negative work by different quality stats.
            string stat = f.HullWork > 0f ? "RepairToolStructureRepairMultiplier" : "RepairToolStructureDamageMultiplier";
            var quality = root.Elements().Where(e => Is(e, "Quality")).Elements()
                .FirstOrDefault(e => (Is(e, "QualityStat") || Is(e, "StatType") || Is(e, "StatValue")) && EqualsText(Attr(e, "stattype"), stat));
            f.HullQuality = quality == null ? 0f : Number(quality, "value");
            foreach (var e in tool.Elements().Where(e => Is(e, "StatusEffect")))
            {
                if (!EqualsText(Attr(e, "type"), "OnUse") || EqualsText(Attr(e, "setvalue"), "true") ||
                    (Attr(e, "target") ?? Attr(e, "targettype"))?.Contains("Contained", StringComparison.OrdinalIgnoreCase) != true) { continue; }
                f.SupplyDraw = Math.Max(f.SupplyDraw, -Number(e, "condition"));
            }
        }
    }
}
