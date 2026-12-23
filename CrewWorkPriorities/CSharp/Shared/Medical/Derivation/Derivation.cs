using Barotrauma;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 自動判讀 (2.20.5): medical items of other mods are used also when their author declared nothing. Vanilla's rescue
    /// (and CWP's medical knowledge) only knows items with a SuitableTreatment or a medical.xml row; an item that heals by
    /// its status effects alone was invisible to every bot (233 medical-related items in 16 packages of the user's mods,
    /// only 30 declared). Here each item without either is read once per session (<see cref="Describe"/>) and judged
    /// (<see cref="Derive"/>): what it takes away on a successful use becomes a suitability on vanilla's own scale, what
    /// it adds a negative one, or it is refused with the reason. MedicalKnowledge puts the derived values on the same
    /// lists as declared ones (a fourth kind, ranked lowest), so the skill gate, the watch, the reserves and the
    /// efficacy learner all apply unchanged. The verdicts are announced once a round and listed by cwp_meditems.
    /// </summary>
    internal static partial class Derivation
    {
        internal static Module Register() => new Module("自動判讀")
        {
            Reset = Reset,
            Tick = (m, c) => Announce(),
        };

        /// <summary>The verdict per item, for the session: an item's definition doesn't change while it runs.</summary>
        private static readonly Dictionary<Identifier, Result> results = new Dictionary<Identifier, Result>();
        /// <summary>The items Neurotrauma runs code for when they are applied (its own and its add-ons').</summary>
        private static HashSet<Identifier> coded;
        /// <summary>What the cache was built from: the item catalog's version and how many items Neurotrauma codes.</summary>
        private static (int Catalog, int Coded) builtFrom = (-1, -1);

        /// <summary>A round starts: its verdicts are announced once more.</summary>
        private static void Reset() => announced = false;

        /// <summary>
        /// The verdict on this item from its own definition (medical.xml's corrections are applied by MedicalKnowledge).
        /// <see cref="Refresh"/> first, once for a whole pass over the items.
        /// </summary>
        internal static Result Of(ItemPrefab prefab)
        {
            if (coded == null) { Refresh(); }
            if (!results.TryGetValue(prefab.Identifier, out var result))
            {
                result = Derive(Describe(prefab, coded));
                results[prefab.Identifier] = result;
            }
            return result;
        }

        /// <summary>Starts over when the items changed (mods reloaded) or Neurotrauma's registry did (it fills it as it loads).</summary>
        internal static void Refresh()
        {
            ItemCatalog.Build();
            var nt = NtBridge.CodedItems(); // 2.22.10 (§3.10): empty without Neurotrauma's assembly
            var now = (ItemCatalog.Version, nt.Count);
            if (now == builtFrom && coded != null) { return; }
            builtFrom = now;
            results.Clear();
            reaches.Clear();
            coded = new HashSet<Identifier>(nt.Select(id => id.ToIdentifier()));
            humanKeys = HumanKeys();
        }

        private static readonly Identifier MedicalTag = "medical".ToIdentifier(), ChemTag = "chem".ToIdentifier(), SyringeTag = "syringe".ToIdentifier();

        /// <summary>
        /// Worth listing among the medical items: tagged medical, chem or syringe, in the Medical category, or usable in
        /// the health interface (a mod's food or holy water too).
        /// </summary>
        internal static bool LooksMedical(ItemPrefab prefab) =>
            prefab.UseInHealthInterface || IsMedicine(prefab);
    }
}
