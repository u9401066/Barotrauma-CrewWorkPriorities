using Barotrauma;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The medical kit a sub should carry for the medical mods that are installed: every item medical.xml lists for
    /// them that works without surgery (a tourniquet, a cast, a needle, an AED…), plus O- blood with Neurotrauma, each
    /// with what it is for and how more is had (the fabricator, a store). The port checklist (Readiness) counts it; in a
    /// vanilla game it is empty (the checklist's own lines cover bandages and painkillers).
    /// </summary>
    internal static partial class MedicalKnowledge
    {
        /// <summary>How many of each kit item the checklist wants aboard.</summary>
        public static int KitCount = 2;

        internal sealed class KitItem
        {
            public Identifier Item;
            public string Name, For, How;
        }

        public static List<KitItem> Kit()
        {
            Build();
            var kit = new Dictionary<Identifier, List<string>>();
            foreach (var c in conditions.Values)
            {
                foreach (var r in c.Remedies)
                {
                    if (r.Source != Source.Table || r.Effect <= 0f || IsSurgical(r) || !ItemPrefab.Prefabs.ContainsKey(r.Item)) { continue; }
                    if (!kit.TryGetValue(r.Item, out var uses)) { kit[r.Item] = uses = new List<string>(); }
                    if (!uses.Contains(c.Prefab.Name.Value)) { uses.Add(c.Prefab.Name.Value); }
                }
            }
            if (NtBridge.Present && conditions.TryGetValue("bloodloss".ToIdentifier(), out var bloodloss))
            {
                var universal = "antibloodloss2".ToIdentifier();
                if (ItemPrefab.Prefabs.ContainsKey(universal) && !kit.ContainsKey(universal)) { kit[universal] = new List<string> { bloodloss.Prefab.Name.Value }; }
            }
            return kit.Select(p => new KitItem
            {
                Item = p.Key,
                Name = ItemPrefab.Prefabs[p.Key].Name.Value,
                For = string.Join("、", p.Value.Take(3)),
                How = HowToGet(ItemPrefab.Prefabs[p.Key]),
            }).OrderBy(k => k.Name).ToList();
        }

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
