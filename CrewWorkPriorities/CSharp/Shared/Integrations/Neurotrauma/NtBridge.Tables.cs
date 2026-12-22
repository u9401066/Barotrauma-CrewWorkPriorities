// 2.22.10.2 K4 (SPEC-2.22.10.2 §2 K4.1; the scope proposal's WP-C items 1 and 3): Neurotrauma's own tables read by reflection
// so CWP keeps no second copy: its health-interface buttons (ButtonDefinitions.Entries: which item each button runs and which
// item it requires) and its tag registry (NTItems.NTTagItemsRegistry: code run for every item carrying a registered tag).
// Ref R155 (Neurotrauma CS 2.1.1): ButtonData's public fields Identifier, ItemIdentifier,
// RequiredItemIdentifier, SubButtons; NTItems.NTTagItemsRegistry (Dictionary<string, Action<ItemUpdateFunctionInfos>>, filled
// by RegisterTag, run by its ApplyTreatment patch for each tag of the item). Both are in its server and client assemblies.
using Barotrauma;
using System.Collections;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>NtBridge's part for Neurotrauma's button table and tag registry (2.22.10.2 K4).</summary>
    internal static partial class NtBridge
    {
        /// <summary>
        /// Every Neurotrauma button that runs an item, sub-buttons included (the organ scalpels): the item it runs and the
        /// item it requires ("surgerykit"). Empty without its assembly or when the table is gone.
        /// </summary>
        public static List<(string Item, string Required)> KitButtons()
        {
            var list = new List<(string, string)>();
            if (Static("ButtonDefinitions", "Entries") is IEnumerable entries) { AddButtons(entries, list, 0); }
            return list;
        }

        /// <summary>One level of buttons into <paramref name="list"/>, then their sub-buttons (at most three levels deep).</summary>
        private static void AddButtons(IEnumerable buttons, List<(string, string)> list, int depth)
        {
            foreach (var b in buttons)
            {
                if (b == null) { continue; }
                string item = Member(b, "ItemIdentifier")?.ToString();
                if (!string.IsNullOrEmpty(item)) { list.Add((item, Member(b, "RequiredItemIdentifier")?.ToString() ?? "")); }
                if (depth < 3 && Member(b, "SubButtons") is IEnumerable sub) { AddButtons(sub, list, depth + 1); }
            }
        }

        /// <summary>The tags Neurotrauma (or an add-on) runs code for on any item that carries them (NTTagItemsRegistry).</summary>
        public static List<string> CodedTags()
        {
            var tags = new List<string>();
            if (Dictionary("NTItems", "NTTagItemsRegistry") is IDictionary d)
            {
                foreach (var key in d.Keys) { if (key != null) { tags.Add(key.ToString()); } }
            }
            return tags;
        }

        /// <summary>
        /// The items Neurotrauma runs code for by tag (an item carrying a tag in <see cref="CodedTags"/>), added to
        /// <paramref name="into"/> unless there already. Neurotrauma 2.1.1 itself registers no tag; an add-on may.
        /// </summary>
        private static void AddTagCoded(List<string> into)
        {
            var tags = CodedTags();
            if (tags.Count == 0) { return; }
            var known = new HashSet<string>(into);
            foreach (var prefab in ItemPrefab.Prefabs)
            {
                foreach (var tag in tags)
                {
                    if (!prefab.Tags.Contains(tag.ToIdentifier())) { continue; }
                    if (known.Add(prefab.Identifier.Value)) { into.Add(prefab.Identifier.Value); }
                    break;
                }
            }
        }
    }
}
