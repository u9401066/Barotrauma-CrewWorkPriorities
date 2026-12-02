using Barotrauma;
using System;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>The antibiotics settings.</summary>
    internal static partial class HuskMeds
    {
        /// <summary>The antibiotics attributes of &lt;Husks&gt;: a preventive dose each while husks are a threat, a dose a minute for the infected.</summary>
        internal static class Settings
        {
            public static bool Enabled = true;
            public static Identifier[] Items = { "antibiotics".ToIdentifier() };
            /// <summary>Preventive doses: "contact" (fighting a husk / one close by), "all" (everyone while husks are a threat), "off".</summary>
            public static string Prevent = "contact";
            /// <summary>No antibiotics for someone with this much organ damage already (each dose adds about 33).</summary>
            public static float MaxOrganDamage = 40f;

            public static void Load(SectionReader r)
            {
                Enabled = r.Bool("antibiotics", true);
                // "auto": whatever the item catalog finds granting husk resistance (vanilla antibiotics, modded ones too).
                string text = r.Text("antibioticitems");
                Identifier[] items;
                if (string.IsNullOrEmpty(text) || text.Equals("auto", StringComparison.OrdinalIgnoreCase))
                {
                    items = ItemCatalog.HuskPreventives().Select(p => p.Identifier).ToArray();
                    if (items.Length == 0) { items = new[] { "antibiotics".ToIdentifier() }; }
                }
                else
                {
                    items = Config.SplitIds(text).ToArray();
                    if (Enabled) { Config.WarnUnknownItems(items, "Husks", "Husks antibioticitems", r.Warnings); }
                }
                Items = items;
                Prevent = r.Choice("prevent", "contact", "contact", "all", "off");
                MaxOrganDamage = r.Float("maxorgandamage", 40f, 0f, 200f);
            }
        }
    }
}
