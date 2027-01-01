using Barotrauma;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>Something a bot keeps on itself: carried (Carry) or worn (Wear), optionally kept loaded (fill).</summary>
    internal abstract class GearEntry
    {
        public Identifier[] Items = Array.Empty<Identifier>();
        public bool PreferValue;
        /// <summary>The signed work of the named reference tool. Zero keeps the profile's list or value policy.</summary>
        public float ReferenceWork { get; private set; }
        internal bool SelectTool(ItemPrefab first)
        {
            ReferenceWork = ItemCatalog.Of(first)?.HullWork ?? 0f;
            return ReferenceWork != 0f && FitsTool(first);
        }

        /// <summary>Only a pocket tool with the right function and a declared usable supply can stand in by tag.</summary>
        public bool FitsTool(ItemPrefab prefab)
        {
            if (ReferenceWork == 0f) { return true; }
            var f = ItemCatalog.Of(prefab);
            return f != null && f.HullWork * ReferenceWork > 0f && f.PortableTool && f.BeamRange > 0f &&
                (ReferenceWork > 0f || f.HullWork <= ItemFacts.HullCutting) && f.ToolInputs.Any(id => Fill.Contains(id));
        }
        /// <summary>Swap for a better one found aboard (the old one goes where the new one was).</summary>
        public bool Upgrade;
        public float Priority = 50f;
        public Cond When;
        /// <summary>Ids/tags to keep inside the item (fuel, batteries, oxygen).</summary>
        public Identifier[] Fill = Array.Empty<Identifier>();
        public float FillMin = 10f;
        /// <summary>
        /// Affliction ids/types: any item that treats them at least as well as the weakest listed item also counts
        /// (e.g. modded medicine), using the same suitability vanilla bots pick treatments by.
        /// </summary>
        public Identifier[] Treats = Array.Empty<Identifier>();
        private Dictionary<Identifier, float> equivalents;

        public abstract string Key { get; }

        /// <summary>The item does this entry's job; a banned one (medical.xml &lt;Ban&gt;) never does, listed or not.</summary>
        public bool Matches(Item item) =>
            item != null && !item.Removed && !ItemBans.Banned(item.Prefab) && (IsListed(item) || (Treats.Length > 0 && Equivalents.ContainsKey(item.Prefab.Identifier)));

        public bool IsListed(Item item) => Items.Any(id => item.Prefab.Identifier == id || item.HasTag(id)) && FitsTool(item.Prefab);

        /// <summary>Only an affliction given (treats="burn", no items): the item catalog picks the medicine.</summary>
        public bool ByTreatment => Items.Length == 0 && Treats.Length > 0;

        /// <summary>Ids/tags to search for when fetching: the listed ones first, then the equivalent treatments (best first).</summary>
        public Identifier[] SearchIds => Treats.Length == 0
            ? Items
            : Items.Concat(Equivalents.OrderByDescending(p => p.Value).Select(p => p.Key).Where(id => !Items.Contains(id))).ToArray();

        /// <summary>Equivalent treatments by prefab id, with their ranking value (suitability, addictive ones a bit less).</summary>
        public Dictionary<Identifier, float> Equivalents => equivalents ??= FindEquivalents();

        /// <summary>How well the item does this entry's job, for ranking (0: not an equivalent treatment).</summary>
        public float TreatmentRank(Item item) => item != null && Equivalents.TryGetValue(item.Prefab.Identifier, out float v) ? v : 0f;

        /// <summary>What the entry is in words: its first item's name, or the best medicine for the affliction.</summary>
        public string Label
        {
            get
            {
                if (Items.Length > 0) { return ItemPrefab.Prefabs.TryGet(Items[0], out ItemPrefab p) ? p.Name.Value : Items[0].Value; }
                var best = Equivalents.OrderByDescending(e => e.Value).Select(e => e.Key).FirstOrDefault();
                string name = !best.IsEmpty && ItemPrefab.Prefabs.TryGet(best, out ItemPrefab b) ? b.Name.Value : "藥品";
                return $"{name}等（治 {string.Join("/", Treats)}）";
            }
        }

        /// <summary>
        /// Any item treating the afflictions at least as well as the weakest listed one (modded medicine too), using the
        /// suitability vanilla bots pick treatments by; with no items listed, anything at least half as good as the best.
        /// </summary>
        private Dictionary<Identifier, float> FindEquivalents()
        {
            var result = new Dictionary<Identifier, float>();
            var list = ItemCatalog.Treatments(Treats);
            if (list.Count == 0) { return result; }
            var listed = list.Where(p => Items.Any(id => p.Prefab.Identifier == id || p.Prefab.Tags.Contains(id))).Select(p => p.Suitability).ToList();
            float min = listed.Count > 0 ? listed.Min() : Items.Length > 0 ? 1f : list.Max(p => p.Suitability) * 0.5f;
            foreach (var (prefab, suitability) in list)
            {
                // Never a banned item (medical.xml <Ban>): it would be searched for, and named when none is aboard.
                if (suitability >= min && !ItemBans.Banned(prefab)) { result[prefab.Identifier] = ItemCatalog.Rank(prefab, suitability); }
            }
            return result;
        }

        /// <summary>Two entries for the same thing: a shared item or tag, or (affliction-only) a shared affliction.</summary>
        public bool SameNeed(GearEntry other) =>
            Items.Intersect(other.Items).Any() || (ByTreatment && other.ByTreatment && Treats.Intersect(other.Treats).Any());

        public bool IsFill(Item item) =>
            item != null && !item.Removed && Fill.Any(id => item.Prefab.Identifier == id || item.HasTag(id));

        protected string WhenText => When == Cond.None ? "" : $"[{When}]";
        protected string FillText => Fill.Length == 0 ? "" : $" 補充={string.Join(",", Fill)}(<{FillMin:0}%)";
    }

    /// <summary>&lt;Carry&gt;: something a bot keeps in its pockets or bags, and how many.</summary>
    internal sealed class CarryEntry : GearEntry
    {
        public int Count = 1;

        public override string Key => Items.Length > 0 ? string.Join(",", Items.Select(i => i.Value)) : $"treats:{string.Join("+", Treats)}";

        public override string ToString() =>
            $"{Key} x{Count}{(Treats.Length > 0 ? $" (同效：{string.Join(",", Treats)})" : "")}{(PreferValue ? " (價值優先)" : "")}{(Upgrade ? " (自動換更好)" : "")} p={Priority:0}{WhenText}{FillText}";
    }

    /// <summary>&lt;Wear&gt;: something a bot wears in a given slot.</summary>
    internal sealed class WearEntry : GearEntry
    {
        public InvSlotType Slot;
        /// <summary>Swap out a non-matching item already in the slot (it goes to the backpack slots).</summary>
        public bool Replace;

        public override string Key => $"{Slot}{WhenText}";

        public bool FitsSlot(Item item) => item.AllowedSlots.Any(s => s.HasFlag(Slot));

        public override string ToString() =>
            $"{Slot.ToString().ToLowerInvariant()}={string.Join(",", Items)}{(Replace ? " (替換)" : "")}{(Upgrade ? " (自動換更好)" : "")} p={Priority:0}{WhenText}{FillText}";
    }
}
