using Barotrauma;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 2.21.1 醫療 hotfix: whom an item's own effects reach, for checking what it declares (MedicalKnowledge.Verify.cs).
    /// Read as vanilla applies a treatment (decompiled 1.15.34.1, ItemComponent.ApplyStatusEffects): an OnUse, OnSuccess,
    /// OnFailure or OnTreatment effect aimed at UseTarget, Limb, NearbyCharacters or AllLimbs reaches the patient; one
    /// aimed at Character without UseTarget is turned onto the user (AllLimbs isn't). 12-09: the UNSC Hemostatic Foam
    /// declares burns, bleeding and wounds but every effect of it is Character: the medic stopped its own bleeding while
    /// the patient's latex burns went on.
    /// </summary>
    internal static partial class Derivation
    {
        /// <summary>What an item's use does, by the keys (affliction identifiers or types) it lowers or adds.</summary>
        internal sealed class Reach
        {
            /// <summary>Lowered on the patient (ReduceAffliction identifier or type, or an &lt;Affliction&gt; below 0).</summary>
            public readonly HashSet<Identifier> PatientKeys = new HashSet<Identifier>();
            /// <summary>Lowered only on whoever uses it.</summary>
            public readonly HashSet<Identifier> UserKeys = new HashSet<Identifier>();
            /// <summary>Added to the patient (a drug's marker that does the work: stabilozine's stabilozineeffect).</summary>
            public readonly HashSet<Identifier> PatientAdds = new HashSet<Identifier>();
        }

        /// <summary>Per item prefab, for the session (cleared with the verdicts when the items change).</summary>
        private static readonly Dictionary<Identifier, Reach> reaches = new Dictionary<Identifier, Reach>();
        /// <summary>Per affliction prefab: what its own status effects lower (read from its definition).</summary>
        private static readonly Dictionary<Identifier, HashSet<Identifier>> afflictionReduces = new Dictionary<Identifier, HashSet<Identifier>>();

        /// <summary>Neurotrauma runs code for this item when it is applied (its XML doesn't say what it does).</summary>
        internal static bool Coded(Identifier item)
        {
            if (coded == null) { Refresh(); }
            return coded.Contains(item);
        }

        /// <summary>Whom the item's use reaches and what it lowers there (read once per item).</summary>
        internal static Reach ReachOf(ItemPrefab prefab)
        {
            if (coded == null) { Refresh(); }
            if (reaches.TryGetValue(prefab.Identifier, out var known)) { return known; }
            var reach = new Reach();
            foreach (var component in prefab.ConfigElement?.Element?.Elements() ?? Enumerable.Empty<XElement>())
            {
                foreach (var element in component.Elements().Where(e => Is(e, "StatusEffect")))
                {
                    if ((Attr(element, "type") ?? "").ToLowerInvariant() is not ("onuse" or "onsuccess" or "onfailure" or "ontreatment")) { continue; }
                    var targets = new HashSet<string>((Attr(element, "target") ?? Attr(element, "targettype") ?? "")
                        .Split(new[] { ',', ' ' }, StringSplitOptions.RemoveEmptyEntries).Select(t => t.Trim().ToLowerInvariant()));
                    bool patient = targets.Contains("usetarget") || targets.Contains("limb") || targets.Contains("nearbycharacters") || targets.Contains("alllimbs");
                    bool user = !patient && targets.Contains("character");
                    if (!patient && !user) { continue; }
                    foreach (var child in element.Elements())
                    {
                        if (Is(child, "ReduceAffliction"))
                        {
                            foreach (var key in Keys(child, "identifier").Concat(Keys(child, "type"))) { (patient ? reach.PatientKeys : reach.UserKeys).Add(key); }
                        }
                        else if (Is(child, "Affliction"))
                        {
                            float amount = Amount(child, "amount", "strength");
                            foreach (var key in Keys(child, "identifier"))
                            {
                                if (amount < 0f) { (patient ? reach.PatientKeys : reach.UserKeys).Add(key); }
                                else if (patient && amount > 0f) { reach.PatientAdds.Add(key); }
                            }
                        }
                    }
                }
            }
            return reaches[prefab.Identifier] = reach;
        }

        /// <summary>The identifiers or types an affliction's own status effects lower (stabilozineeffect: every poison).</summary>
        internal static HashSet<Identifier> AfflictionReduces(AfflictionPrefab prefab)
        {
            if (afflictionReduces.TryGetValue(prefab.Identifier, out var known)) { return known; }
            var keys = new HashSet<Identifier>();
            foreach (var r in prefab.configElement?.Element?.Descendants().Where(e => Is(e, "ReduceAffliction")) ?? Enumerable.Empty<XElement>())
            {
                keys.UnionWith(Keys(r, "identifier").Concat(Keys(r, "type")));
            }
            return afflictionReduces[prefab.Identifier] = keys;
        }

        /// <summary>A comma-separated attribute as identifiers (none when it isn't there).</summary>
        private static IEnumerable<Identifier> Keys(XElement e, string name) =>
            (Attr(e, name) ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(s => s.ToIdentifier());
    }
}
