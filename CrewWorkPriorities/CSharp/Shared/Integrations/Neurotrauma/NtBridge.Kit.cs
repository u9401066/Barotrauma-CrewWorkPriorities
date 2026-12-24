// contract 2.22.10.2 C0 (SPEC-2.22.10.2 §1.1, §2 C0 and K4.1; the scope proposal's WP-C): Neurotrauma's own data as the
// source of the surgical kit and the surgery tools, so CWP keeps no second copy. Signatures frozen at C0; owner after C0: K4,
// which fills KitTools (NT's ButtonDefinitions) and SurgeryTools (the "surgerytool" tag) and checks KitCarried against mod
// kits. K2 calls KitCarried (the surgeon's fetch), K3 asks Surgery.Keeps (which reads SurgeryTools) for the floor sweep.
// Ref R154 (Inventory.cs FindItemByIdentifier), Ref R155 (Neurotrauma CS 2.1.1), Ref R157 (Medkits Assorted's kit): ButtonDefinitions.Entries (every button's ItemIdentifier and
// RequiredItemIdentifier "surgerykit", the organ scalpels as SubButtons); the server's button handler asks
// Inventory.FindItemByIdentifier(RequiredItemIdentifier, true); its XML/Items tag "surgerytool" on the tools and implants.
using Barotrauma;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>NtBridge's part for the surgical kit and the surgery tools (2.22.10.2 C0 contract, filled by K4).</summary>
    internal static partial class NtBridge
    {
        /// <summary>Neurotrauma's surgical kit identifier: what its own code asks the inventory for (FindItemByIdentifier).</summary>
        private static readonly Identifier SurgeryKitId = "surgerykit".ToIdentifier();

        /// <summary>Neurotrauma's tag on every surgical tool and implant (its kit boxes take only these).</summary>
        private static readonly Identifier SurgeryToolTag = "surgerytool".ToIdentifier();

        /// <summary>The kit's tools as last read (<see cref="KitTools"/>).</summary>
        private static readonly HashSet<Identifier> buttonTools = new HashSet<Identifier>();
        /// <summary>The "surgerytool" items as last read (<see cref="SurgeryTools"/>).</summary>
        private static readonly HashSet<Identifier> taggedTools = new HashSet<Identifier>();
        /// <summary>The item catalog version the two sets were read at (-1: never).</summary>
        private static int toolsRead = -1;
        /// <summary>
        /// Items other than Neurotrauma's own kit that answered its kit call this session (a mod's kit that patches
        /// FindItemByIdentifier on a server): for cwp_medical and the NT contract check.
        /// </summary>
        private static readonly HashSet<Identifier> kitAnswers = new HashSet<Identifier>();

        /// <summary>
        /// The character carries a surgical kit the way Neurotrauma asks for one (Inventory.FindItemByIdentifier("surgerykit",
        /// recursive: true)), so a mod's kit that answers that call counts too. False without one. 2.22.10.2 K4: what
        /// answered in its place is remembered for the report (<see cref="KitAnswers"/>; a set add, no allocation).
        /// </summary>
        public static bool KitCarried(Character c)
        {
            var kit = c?.Inventory?.FindItemByIdentifier(SurgeryKitId, recursive: true);
            if (kit == null) { return false; }
            if (kit.Prefab.Identifier != SurgeryKitId && kitAnswers.Count < 64) { kitAnswers.Add(kit.Prefab.Identifier); }
            return true;
        }

        /// <summary>
        /// The tools a carried surgical kit stands in for: every Neurotrauma button (sub-buttons too) that requires the kit,
        /// by the item its code runs (advscalpel, advhemostat, advretractors, surgicaldrill, surgerysaw, tweezers,
        /// traumashears, the organ scalpels). Empty without Neurotrauma's assembly. Read again when the items change.
        /// </summary>
        public static IReadOnlyCollection<Identifier> KitTools
        {
            get
            {
                ReadTools();
                return buttonTools;
            }
        }

        /// <summary>The items tagged "surgerytool" (Neurotrauma's and any mod's that follow it). Read again when the items change.</summary>
        public static IReadOnlyCollection<Identifier> SurgeryTools
        {
            get
            {
                ReadTools();
                return taggedTools;
            }
        }

        /// <summary>The item carries Neurotrauma's "surgerytool" tag.</summary>
        public static bool IsSurgeryTool(Identifier item)
        {
            ReadTools();
            return taggedTools.Contains(item);
        }

        /// <summary>A bag made for these tools (a mod's surgical kit, filed under "Equipment"): all its main slots take is the tag.</summary>
        public static bool IsToolBag(ItemPrefab bag)
        {
            var slots = bag.ConfigElement?.GetChildElement("ItemContainer")?.GetChildElements("Containable").SelectMany(e => e.GetAttributeIdentifierArray("items", Array.Empty<Identifier>()));
            return slots != null && slots.Any() && slots.All(id => id == SurgeryToolTag);
        }

        /// <summary>Neurotrauma's kit item (what its buttons require).</summary>
        public static Identifier KitItem => SurgeryKitId;

        /// <summary>Items other than Neurotrauma's own kit seen answering its kit call (a mod's kit), for the report.</summary>
        public static IReadOnlyCollection<Identifier> KitAnswers => kitAnswers;

        /// <summary>
        /// Looks for a mod's kit in these characters' inventories (cwp_medical): what answers the kit call there in place of
        /// Neurotrauma's own kit is added to <see cref="KitAnswers"/>. Report-time only.
        /// </summary>
        public static void SeekKitAnswers(IEnumerable<Character> characters)
        {
            foreach (var c in characters) { KitCarried(c); }
        }

        /// <summary>
        /// Reads the kit's tools from Neurotrauma's buttons and the tagged tools from the item prefabs, once per item catalog
        /// version (a mod reload). Not on a per-tick path's first call: the table build, the reports and the checks read it first.
        /// </summary>
        private static void ReadTools()
        {
            if (toolsRead >= 0 && toolsRead == ItemCatalog.Version) { return; }
            ItemCatalog.Build();
            toolsRead = ItemCatalog.Version;
            buttonTools.Clear();
            taggedTools.Clear();
            foreach (var (item, required) in KitButtons())
            {
                var id = item.ToIdentifier();
                if (required == SurgeryKitId.Value && ItemPrefab.Prefabs.ContainsKey(id)) { buttonTools.Add(id); }
            }
            foreach (var prefab in ItemPrefab.Prefabs)
            {
                if (prefab.Tags.Contains(SurgeryToolTag)) { taggedTools.Add(prefab.Identifier); }
            }
        }
    }
}
