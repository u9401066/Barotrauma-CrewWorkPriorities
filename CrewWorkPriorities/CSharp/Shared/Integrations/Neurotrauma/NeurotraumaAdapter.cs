using Barotrauma;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Neurotrauma (Neurotrauma CS, workshop 3744761298, 2.1.1; 2.22.2 §24.3). Its bridge and contract stay in this folder
    /// (<see cref="NtBridge"/>, <see cref="NtContract"/>, <see cref="NeurotraumaCare"/>); its medical packs are data. Declared
    /// here: what the medical content can do beyond vanilla (<see cref="Capabilities"/>), when the bridge found the mod's
    /// assembly, and its afflictions' concepts (<see cref="AfflictionAliases"/>), each only when the affliction is loaded.
    /// The medical code's NtBridge.Present branches are not rewritten to these questions in 2.22.2: turning the adapter off
    /// would then change decisions, which the switch-off acceptance forbids; the declarations are listed and ready.
    /// </summary>
    internal sealed class NeurotraumaAdapter : CodeAdapter
    {
        /// <summary>Wraps the data adapter.</summary>
        public NeurotraumaAdapter(DataAdapter data) : base(data) { }

        /// <summary>The concepts of its afflictions (ids read from its XML/Afflictions files, 2.1.1).</summary>
        private static readonly (string Affliction, string Concept)[] Concepts =
        {
            ("fracturedextremity", "fracture"), ("fracturedribs", "fracture"), ("fracturedneck", "fracture"),
            ("fracturedskull", "fracture"), ("dislocation", "fracture"),
            ("cardiacarrest", "arrest"), ("respiratoryarrest", "arrest"), ("fibrillation", "arrest"),
            ("arterialcut", "bleeding"), ("internalbleeding", "bleeding"),
            ("pneumothorax", "organ"), ("tamponade", "organ"), ("stroke", "organ"),
        };

        /// <summary>Capabilities (with its code loaded) and aliases.</summary>
        public override void Declare(Facts facts)
        {
            if (NtBridge.Present)
            {
                facts.Has(Capability.Surgery);
                facts.Has(Capability.BloodTypes);
                facts.Has(Capability.Fractures);
                facts.Has(Capability.Organs);
                facts.Has(Capability.Consciousness);
            }
            foreach (var (affliction, concept) in Concepts)
            {
                var id = affliction.ToIdentifier();
                if (AfflictionPrefab.Prefabs.ContainsKey(id)) { facts.Alias(id, concept.ToIdentifier()); }
            }
        }
    }
}
