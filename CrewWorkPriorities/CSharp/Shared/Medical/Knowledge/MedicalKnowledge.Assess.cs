using Barotrauma;
using Barotrauma.Items.Components;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// A medic looking a patient over before treating (a passenger): each problem worth naming, the item this medic
    /// would use on it and how many are aboard, or why nothing aboard helps (another step first, a missing item,
    /// surgery, or no known treatment at all). Asked like vanilla asks, with this medic's filters. What only a health
    /// scanner shows (Neurotrauma's organ damage) only with one on the medic.
    /// </summary>
    internal static partial class MedicalKnowledge
    {
        internal sealed class Finding
        {
            public Affliction Affliction;
            public string Name;
            /// <summary>What this medic would use now (default when nothing aboard helps).</summary>
            public Identifier Item;
            public int Aboard;
            /// <summary>Why nothing aboard helps (null: <see cref="Item"/> is the plan).</summary>
            public string Problem;
        }

        internal static List<Finding> Assess(Character patient, Character medic, float minStrength = 5f)
        {
            var list = new List<Finding>();
            var health = patient?.CharacterHealth;
            if (health == null || medic == null) { return list; }
            var usable = new Dictionary<Identifier, float>();
            var present = health.GetAllAfflictions().Where(x => x.Strength > 0f).Select(x => x.Identifier).ToHashSet();
            bool scanner = medic.Inventory?.FindItem(i => i.GetComponent<StatusHUD>() != null, recursive: true) != null;
            foreach (var a in health.GetAllAfflictions().Where(a => a.Strength >= minStrength && !a.Prefab.IsBuff).OrderByDescending(a => a.Strength))
            {
                if (Of(a.Identifier) is not Condition c || !c.Matters || (c.Hidden && !(scanner && c.ScannerShows)) || (c.Danger <= 0f && a.Strength < 20f)) { continue; }
                // Harmless and nothing treats it (a blood type, a mod's marker): not a problem.
                if (c.Danger <= 0f && !c.Remedies.Any(r => r.Effect > 0f)) { continue; }
                var finding = new Finding { Affliction = a, Name = a.Prefab.Name.Value };
                health.GetSuitableTreatments(usable, medic, health.GetAfflictionLimb(a), ignoreHiddenAfflictions: false, checkTreatmentThreshold: true, checkTreatmentSuggestionThreshold: false);
                var item = usable.Where(p => p.Value > 0f && Treats(p.Key, a) && CountAboard(p.Key) > 0).OrderByDescending(p => p.Value).Select(p => p.Key).FirstOrDefault();
                if (!item.IsEmpty)
                {
                    finding.Item = item;
                    finding.Aboard = CountAboard(item);
                }
                else
                {
                    var helping = c.Remedies.Where(r => r.Effect > 0f).ToList();
                    var first = helping.FirstOrDefault(r => !IsSurgical(r) && Aboard(r.Item) && Split(r.Requires).Any(id => !present.Contains(id)));
                    var missing = helping.Where(r => !IsSurgical(r) && !Aboard(r.Item)).Select(r => ItemPrefab.Prefabs.TryGet(r.Item, out var p) ? p.Name.Value : r.Item.Value).Distinct().Take(2).ToList();
                    finding.Problem = helping.Count == 0 ? "船上沒有治法"
                        : first != null ? $"要先有{string.Join("、", Split(first.Requires).Where(id => !present.Contains(id)).Select(Name))}"
                        : missing.Count > 0 ? $"缺{string.Join("、", missing)}"
                        : helping.Any(IsSurgical) ? "要開刀" : "現在用不上";
                }
                list.Add(finding);
            }
            return list;
        }

        /// <summary>How many usable ones are aboard our sub or on one of us (bags too).</summary>
        internal static int CountAboard(Identifier item) =>
            Item.ItemList.Count(i => !i.Removed && i.Prefab.Identifier == item && i.ConditionPercentage >= 1f &&
                (WorldState.IsCrewSub(i.Submarine) || (i.GetRootInventoryOwner() is Character owner && owner.IsOnPlayerTeam)));

        /// <summary>
        /// What aboard can pause a patient (medical.xml &lt;Hold item="…"&gt;, e.g. Neurotrauma's stasis bag), as a hint
        /// for the report; empty when there's none.
        /// </summary>
        internal static string HoldOption()
        {
            Build();
            foreach (var hold in holds)
            {
                foreach (var id in hold.Items)
                {
                    int n = CountAboard(id);
                    if (n > 0) { return $"船上有{(ItemPrefab.Prefabs.TryGet(id, out var p) ? p.Name.Value : id.Value)}×{n}，撐不住時可以讓病情暫停。"; }
                }
            }
            return "";
        }
    }
}
