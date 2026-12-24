// contract 2.22.7 C0 (SPEC-2.22.7 §3.10, H1). Complete in C0; owner after fan-out: K4 (the Home & Harbor adapter declares the
// names, Crew/HomeScope reads the queries in the same commit that removes its literals, R26). Empty: every query is false, the
// same answers as without the mod (its types and tags then exist nowhere).
using Barotrauma;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>
    /// What another mod adds to a home station (2.22.7 §3.10): the component types of the dwellers' own machines (workstations,
    /// pens, planters, which fill and empty themselves), the pens' generator type, and the tags of the station's vent pests.
    /// Declared by an adapter by name (CWP references no other mod's assembly); the queries are cached per prefab.
    /// </summary>
    internal static class HomeFacts
    {
        /// <summary>The declared resident-machine component type names (a component of the type or derived from it).</summary>
        private static readonly HashSet<string> machineTypes = new HashSet<string>(StringComparer.Ordinal);
        /// <summary>The declared pen generator type names (the room it stands in is a pen).</summary>
        private static readonly HashSet<string> penTypes = new HashSet<string>(StringComparer.Ordinal);
        /// <summary>The declared pest tags (a character file's Tags).</summary>
        private static readonly HashSet<Identifier> pestTags = new HashSet<Identifier>();
        /// <summary>Each item prefab's kind once worked out: 0 none, 1 a resident machine, 2 a pen's generator.</summary>
        private static readonly Dictionary<ItemPrefab, byte> itemKinds = new Dictionary<ItemPrefab, byte>();
        /// <summary>Each character prefab's pest answer once worked out.</summary>
        private static readonly Dictionary<CharacterPrefab, bool> pests = new Dictionary<CharacterPrefab, bool>();

        /// <summary>Declares a resident-machine component type (by its class name).</summary>
        internal static void ResidentMachineType(string componentTypeName)
        {
            if (string.IsNullOrEmpty(componentTypeName)) { return; }
            machineTypes.Add(componentTypeName);
            itemKinds.Clear();
        }

        /// <summary>Declares a pen generator component type (by its class name); a pen generator is a resident machine too.</summary>
        internal static void PenType(string componentTypeName)
        {
            if (string.IsNullOrEmpty(componentTypeName)) { return; }
            penTypes.Add(componentTypeName);
            itemKinds.Clear();
        }

        /// <summary>2.26.2: the declared attribute (of a resident machine's element) that keeps whoever works there at the desk.</summary>
        private static string deskAttribute;
        /// <summary>Each item prefab's desk answer once worked out.</summary>
        private static readonly Dictionary<ItemPrefab, bool> desks = new Dictionary<ItemPrefab, bool>();

        /// <summary>2.26.2: declares the attribute that makes a resident machine a desk job (above 0: he stays within that distance).</summary>
        internal static void DeskAttribute(string attribute)
        {
            deskAttribute = attribute;
            desks.Clear();
        }

        /// <summary>2.26.2: a resident machine whose worker stays at it (a shop counter, the manager's desk), read from its definition; cached per prefab.</summary>
        public static bool IsDeskJob(Item item) => Declares(item, deskAttribute, desks,
            value => float.TryParse(value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float reach) && reach > 0f);

        /// <summary>2.26.2: the declared attribute (of a resident machine's element) and its value that make it the desk of the station's manager.</summary>
        private static string managerAttribute, managerValue;
        /// <summary>Each item prefab's manager answer once worked out.</summary>
        private static readonly Dictionary<ItemPrefab, bool> managerDesks = new Dictionary<ItemPrefab, bool>();

        /// <summary>2.26.2: declares how a resident machine's definition says that whoever works there manages the station.</summary>
        internal static void ManagerDesk(string attribute, string value)
        {
            (managerAttribute, managerValue) = (attribute, value);
            managerDesks.Clear();
        }

        /// <summary>2.26.2: the desk of the station's manager, read from its definition; cached per prefab.</summary>
        public static bool IsManagerDesk(Item item) =>
            Declares(item, managerAttribute, managerDesks, value => string.Equals(value, managerValue, StringComparison.OrdinalIgnoreCase));

        /// <summary>One of a resident machine's elements has the attribute with a value that will do; remembered per prefab in <paramref name="known"/>.</summary>
        private static bool Declares(Item item, string attribute, Dictionary<ItemPrefab, bool> known, Func<string, bool> ok)
        {
            if (string.IsNullOrEmpty(attribute) || !IsResidentMachine(item)) { return false; }
            if (known.TryGetValue(item.Prefab, out bool yes)) { return yes; }
            var root = item.Prefab.ConfigElement?.Element;
            if (root != null)
            {
                foreach (var element in root.Elements())
                {
                    foreach (var a in element.Attributes()) { yes |= string.Equals(a.Name.LocalName, attribute, StringComparison.OrdinalIgnoreCase) && ok(a.Value); }
                }
            }
            return known[item.Prefab] = yes;
        }

        /// <summary>Declares a pest tag (a character file's Tags).</summary>
        internal static void PestTag(Identifier tag)
        {
            if (tag.IsEmpty) { return; }
            pestTags.Add(tag);
            pests.Clear();
        }

        /// <summary>How many resident-machine types are declared.</summary>
        public static int MachineTypeCount => machineTypes.Count;

        /// <summary>How many pen types are declared.</summary>
        public static int PenTypeCount => penTypes.Count;

        /// <summary>How many pest tags are declared.</summary>
        public static int PestTagCount => pestTags.Count;

        /// <summary>All declarations together (2 machine types and 1 pest tag with Home &amp; Harbor's adapter, §10.3 (e)).</summary>
        public static int Count => machineTypes.Count + penTypes.Count + pestTags.Count;

        /// <summary>
        /// The item is a resident machine or a pen's generator (one of its components is of a declared type or derives from one);
        /// cached per prefab. The spec's IsResidentMachine(ItemPrefab): an item, because the components exist only on items.
        /// </summary>
        public static bool IsResidentMachine(Item item) => Kind(item) != 0;

        /// <summary>The item is a pen's generator (the room it stands in is a pen); cached per prefab.</summary>
        public static bool IsPen(Item item) => Kind(item) == 2;

        /// <summary>The character is a declared pest, by its character file's Tags; cached per prefab.</summary>
        public static bool IsPest(Character c)
        {
            if (pestTags.Count == 0) { return false; }
            var prefab = c?.Prefab;
            if (prefab == null) { return false; }
            if (pests.TryGetValue(prefab, out bool pest)) { return pest; }
            pest = false;
            var tags = prefab.ConfigElement?.GetAttributeIdentifierArray("Tags", Array.Empty<Identifier>());
            if (tags != null)
            {
                foreach (var tag in tags)
                {
                    if (pestTags.Contains(tag)) { pest = true; break; }
                }
            }
            pests[prefab] = pest;
            return pest;
        }

        /// <summary>
        /// The kind of a component type chain given by name (a type and its base types, most derived first): 2 a pen type, 1 a
        /// resident machine type, 0 neither. For the dev checks, which can't build Home &amp; Harbor's types.
        /// </summary>
        public static byte KindOfChain(IReadOnlyList<string> typeNames)
        {
            if (typeNames == null) { return 0; }
            byte kind = 0;
            for (int i = 0; i < typeNames.Count; i++)
            {
                if (penTypes.Contains(typeNames[i])) { return 2; }
                if (machineTypes.Contains(typeNames[i])) { kind = 1; }
            }
            return kind;
        }

        /// <summary>The prefab's kind (0 when nothing is declared, without caching).</summary>
        private static byte Kind(Item item)
        {
            if (machineTypes.Count == 0 && penTypes.Count == 0) { return 0; }
            if (item?.Prefab == null) { return 0; }
            if (itemKinds.TryGetValue(item.Prefab, out byte kind)) { return kind; }
            kind = 0;
            foreach (var component in item.Components)
            {
                for (var t = component.GetType(); t != null; t = t.BaseType)
                {
                    if (penTypes.Contains(t.Name)) { kind = 2; break; }
                    if (machineTypes.Contains(t.Name)) { kind = 1; }
                }
                if (kind == 2) { break; }
            }
            itemKinds[item.Prefab] = kind;
            return kind;
        }

        /// <summary>Forgets every declaration and every cached answer.</summary>
        internal static void Clear()
        {
            machineTypes.Clear();
            penTypes.Clear();
            pestTags.Clear();
            itemKinds.Clear();
            pests.Clear();
            deskAttribute = managerAttribute = managerValue = null;
            desks.Clear();
            managerDesks.Clear();
        }
    }
}
