// 2.22.6 K2 (SPEC-2.22.6 §3.13, P6, D-5.15): the medical concept tests read the adapters' affliction aliases
// (Foundation/Compatibility/Facts/AfflictionAliases). A concept's set is its literal identifiers plus every loaded affliction
// an adapter declared for that concept, minus the identifiers CWP already handles under another of its own rules; built once
// per round (the facts are declared by the Integrations module's round reset, before the first round tick) and then read
// without allocation. Neurotrauma declares the identifiers the literals list (NeurotraumaAdapter.Concepts), so every set
// equals its literals today: a body mod that declares, say, its own arrest is then recognised without a code change.
using Barotrauma;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>The medical concepts with the adapters' affliction aliases (2.22.6, SPEC-2.22.6 §3.13).</summary>
    internal static partial class MedicalKnowledge
    {
        /// <summary>The built sets by concept and literals (reset each round).</summary>
        private static readonly Dictionary<string, Identifier[]> conceptSets = new Dictionary<string, Identifier[]>();

        /// <summary>
        /// The identifiers that mean <paramref name="concept"/> for one rule: <paramref name="literals"/> first, then each
        /// loaded affliction an adapter declared as <paramref name="concept"/> that is neither a literal nor in
        /// <paramref name="handledElsewhere"/>. Built on first use in a round under <paramref name="rule"/>; no allocation after.
        /// </summary>
        internal static Identifier[] ConceptSet(string rule, string concept, Identifier[] literals, Identifier[] handledElsewhere)
        {
            if (conceptSets.TryGetValue(rule, out var built)) { return built; }
            var set = new List<Identifier>(literals);
            if (AfflictionAliases.Count > 0)
            {
                var wanted = concept.ToIdentifier();
                foreach (var prefab in AfflictionPrefab.Prefabs)
                {
                    var id = prefab.Identifier;
                    if (AfflictionAliases.ConceptOf(id) != wanted || set.Contains(id) || System.Array.IndexOf(handledElsewhere, id) >= 0) { continue; }
                    set.Add(id);
                }
            }
            built = set.ToArray();
            conceptSets[rule] = built;
            return built;
        }

        /// <summary>The strongest of the afflictions in <paramref name="ids"/> on <paramref name="c"/> (0: none). No allocation beyond the health's own enumeration.</summary>
        internal static float StrongestOf(Character c, Identifier[] ids)
        {
            float best = 0f;
            for (int i = 0; i < ids.Length; i++)
            {
                float s = Strongest(c, ids[i]);
                if (s > best) { best = s; }
            }
            return best;
        }

        /// <summary>A round starts: the sets are built again from this round's declarations.</summary>
        private static void ForgetConcepts() => conceptSets.Clear();
    }
}
