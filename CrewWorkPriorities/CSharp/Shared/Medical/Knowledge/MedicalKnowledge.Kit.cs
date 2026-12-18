using Barotrauma;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The medical kit a sub should carry for the medical mods that are installed: every item medical.xml lists for
    /// them that works without surgery (a tourniquet, a cast, a needle, an AED…), plus O- blood with Neurotrauma, each
    /// with what it is for, how many are wanted aboard and how more is had (the fabricator, a store). How many: what
    /// medical.xml says for it (kit="4": saline), else &lt;Medical kit&gt;; with Neurotrauma the blood bank's own items
    /// follow the crew (<see cref="BloodBank.KitNeeds"/>: empty packs for its stock, a cartridge per crewmate without a
    /// donor card, the O- reserve). The port checklist (Readiness) counts it and the medic makes what is short
    /// (MedicalCrafting); in a vanilla game it is empty (the checklist's own lines cover bandages and painkillers, so an
    /// entry with kit="false", the bandage under a cast, isn't in it either).
    /// </summary>
    internal static partial class MedicalKnowledge
    {
        /// <summary>How many of each kit item the checklist wants aboard, unless medical.xml or the blood bank says.</summary>
        public static int KitCount = 2;

        internal sealed class KitItem
        {
            public Identifier Item;
            public string Name, For, How;
            /// <summary>How many are wanted aboard.</summary>
            public int Need;
        }

        public static List<KitItem> Kit()
        {
            Build();
            var kit = new Dictionary<Identifier, List<string>>();
            var needs = new Dictionary<Identifier, int>();
            void Use(Identifier item, string purpose)
            {
                if (!kit.TryGetValue(item, out var uses)) { kit[item] = uses = new List<string>(); }
                if (!uses.Contains(purpose)) { uses.Add(purpose); }
            }
            foreach (var c in conditions.Values)
            {
                foreach (var r in c.Remedies)
                {
                    if (r.Source != Source.Table || r.Effect <= 0f || !r.Kit || IsSurgical(r) || !ItemPrefab.Prefabs.ContainsKey(r.Item)) { continue; }
                    Use(r.Item, c.Prefab.Name.Value);
                    if (r.KitNeed > 0) { needs[r.Item] = Math.Max(needs.GetValueOrDefault(r.Item), r.KitNeed); }
                }
            }
            // 2.22.6 K2 (SPEC-2.22.6 §3.13): the universal pack is the BloodTypes capability's.
            if (Capabilities.Has(Capability.BloodTypes) && conditions.TryGetValue(BloodLoss, out var bloodloss))
            {
                var universal = BloodTypes.PackFor("o_negative");
                if (ItemPrefab.Prefabs.ContainsKey(universal) && !kit.ContainsKey(universal) && !ItemBans.Banned(universal)) { Use(universal, bloodloss.Prefab.Name.Value); }
            }
            // The blood bank's items: as many as its stock and the crew need (they replace medical.xml's and <Medical kit>).
            foreach (var (item, need, purpose) in BloodBank.KitNeeds())
            {
                if (!ItemPrefab.Prefabs.ContainsKey(item) || ItemBans.Banned(item)) { continue; }
                Use(item, purpose);
                needs[item] = need;
            }
            return kit.Select(p => new KitItem
            {
                Item = p.Key,
                Name = ItemPrefab.Prefabs[p.Key].Name.Value,
                For = string.Join("、", p.Value.Take(3)),
                How = HowToGet(ItemPrefab.Prefabs[p.Key]),
                Need = needs.TryGetValue(p.Key, out int n) ? n : KitCount,
            }).OrderBy(k => k.Name).ToList();
        }

        /// <summary>
        /// 2.20.7: an item aboard that does this kit item's job (null: none): medical.xml gives it the same afflictions to
        /// treat, and it is as reusable (the manual defibrillator for the AED: the port checklist said "AED 0/1" with one on
        /// the medic's belt, which the crew then never thought of). The first one aboard, with how many.
        /// </summary>
        internal static (Identifier Item, string Name, int Aboard)? StandIn(Identifier kitItem)
        {
            Build();
            var does = Treats(kitItem);
            if (does.Count == 0) { return null; }
            bool reusable = IsReusable(kitItem);
            foreach (var other in conditions[does.First()].Remedies.Select(r => r.Item).Where(i => i != kitItem).Distinct())
            {
                if (!ItemPrefab.Prefabs.TryGet(other, out var prefab) || ItemBans.Banned(other) || IsReusable(other) != reusable || !Treats(other).SetEquals(does)) { continue; }
                int aboard = CountAboard(other);
                if (aboard > 0) { return (other, prefab.Name.Value, aboard); }
            }
            return null;
        }

        /// <summary>The afflictions medical.xml gives this item to treat (its own rows, not by surgery, not ruled out).</summary>
        private static HashSet<Identifier> Treats(Identifier item) => conditions.Values
            .Where(c => c.Remedies.Any(r => r.Item == item && r.Source == Source.Table && r.Effect > 0f && r.From < 999f && !IsSurgical(r)))
            .Select(c => c.Prefab.Identifier).ToHashSet();

        /// <summary>"製造機可做（材料…）", "要買", or "只能找到".</summary>
        private static string HowToGet(ItemPrefab prefab)
        {
            var recipe = prefab.FabricationRecipes.Values.FirstOrDefault();
            if (recipe != null)
            {
                var parts = recipe.RequiredItems.Select(r => $"{r.FirstMatchingPrefab?.Name.Value ?? "?"}×{r.Amount}").Take(4);
                return $"製造機可做（{string.Join("、", parts)}）";
            }
            return prefab.DefaultPrice != null ? "要買" : "只能找到";
        }
    }
}
