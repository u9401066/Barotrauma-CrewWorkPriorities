// 2.22.6.1 hotfix (package C, canisters-2): the empties smoke's reading of the loaded refilling containers, split from
// DevTest.EmptiesSmoke.cs for length, and the check that a refill limited by the contained item's tag (vanilla's shelves:
// HasTag="refillableoxygensource") makes no single-use oxygen source "refillable".
using Barotrauma;
using Barotrauma.Items.Components;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>The empties smoke's refilling containers (2.20.7 g4; 2.22.6.1 the tag condition).</summary>
    internal static partial class DevTest
    {
        /// <summary>Containers loaded this round (one of each kind) whose effects raise a contained item's condition, and which listed prefab they take.</summary>
        private static List<string> RefilledByLoaded(HashSet<ItemPrefab> list)
        {
            var found = new List<string>();
            if (list.Count == 0) { return found; }
            var seen = new HashSet<ItemPrefab>();
            foreach (var item in Item.ItemList)
            {
                if (item.Removed || !seen.Add(item.Prefab)) { continue; }
                foreach (var ic in item.GetComponents<ItemContainer>())
                {
                    var related = (ic.ContainableItems ?? new List<RelatedItem>()).Concat(ic.AllSubContainableItems ?? new List<RelatedItem>()).ToList();
                    bool Raises(StatusEffect e) => e.HasTargetType(StatusEffect.TargetType.Contained) && e.IncreasesItemCondition();
                    bool whole = ic.statusEffectLists?.Values.Any(l => l.Any(Raises)) == true;
                    foreach (var p in list)
                    {
                        if (related.Any(r => r.MatchesItem(p) && (whole || r.StatusEffects.Any(e => Raises(e) && TagAllows(e, p))))) { found.Add($"{p.Name.Value} ← {item.Prefab.Name.Value}（{item.Prefab.Identifier}）"); }
                    }
                }
            }
            return found;
        }

        /// <summary>
        /// 2.22.6.1 (canisters-2, &lt;ShipFixes refilltag&gt;): the effect may act on the prefab as far as its HasTag conditions
        /// go, read from vanilla's parsed effect (not the XML the rule reads): binding when its comparison is And or it has one
        /// condition, each plain HasTag about the contained item names tags the prefab has. Off: every effect may.
        /// </summary>
        private static bool TagAllows(StatusEffect effect, ItemPrefab prefab)
        {
            if (!Fixes.RefillTag.On) { return true; }
            var conditions = effect.propertyConditionals;
            if (conditions == null || conditions.Count == 0) { return true; }
            var tags = conditions.Where(c => c.Type == PropertyConditional.ConditionType.HasTag && !c.TargetContainer &&
                c.ComparisonOperator == PropertyConditional.ComparisonOperatorType.Equals).ToList();
            if (tags.Count == 0 || !(effect.conditionalLogicalOperator == PropertyConditional.LogicalOperatorType.And || conditions.Count == 1)) { return true; }
            return tags.All(c => c.AttributeValueAsTags.All(t => prefab.Tags.Contains(t)));
        }

        /// <summary>
        /// 2.22.6.1 (canisters-2) "安全拆解：只有標成可充的才算可充": with &lt;ShipFixes refilltag&gt; on, the vanilla anchors keep
        /// their way out at 0 % (oxygentank refilled, oxygenitetank recycled), and no oxygen source without the
        /// refillableoxygensource tag is kept as "有容器能把它充回來" unless a container loaded this round (vanilla's parsed
        /// effects, <see cref="TagAllows"/>) really refills it (a single-use oxygen cell at 0 % is scrap, not refillable).
        /// </summary>
        private static void RefillTagSmoke()
        {
            if (!Fixes.RefillTag.On) { return; }
            var bad = new List<string>();
            void Want(string id, EmptyKind kind, string words)
            {
                if (!ItemPrefab.Prefabs.TryGet(id.ToIdentifier(), out ItemPrefab p)) { return; }
                var verdict = Empties.Verdict(p, 0f, out string why, "safe");
                if (verdict != kind) { bad.Add($"{p.Name.Value}（{id}）0% 是 {verdict}（{why}），要{words}"); }
            }
            Want("oxygentank", EmptyKind.Refill, "充氣");
            Want("oxygenitetank", EmptyKind.Recycle, "回收");
            var oxygen = "oxygensource".ToIdentifier();
            var refillable = "refillableoxygensource".ToIdentifier();
            int single = 0;
            foreach (var p in ItemPrefab.Prefabs.Where(p => p.Tags.Contains(oxygen) && !p.Tags.Contains(refillable)))
            {
                single++;
                Empties.Verdict(p, 0f, out string why, "safe");
                if (why.Contains("充回來") && RefilledByLoaded(new HashSet<ItemPrefab> { p }).Count == 0) { bad.Add($"{p.Name.Value}（{p.Identifier}）說「{why}」，這回合沒有容器會充它"); }
            }
            Check($"安全拆解：只有標成可充的才算可充（{single} 種一次性氧氣源）", bad.Count == 0, Few(bad));
        }
    }
}
