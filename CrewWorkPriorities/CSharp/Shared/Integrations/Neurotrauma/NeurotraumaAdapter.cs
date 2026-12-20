using Barotrauma;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Neurotrauma (Neurotrauma CS, workshop 3744761298, 2.1.1; 2.22.2 §24.3). Its bridge and contract stay in this folder
    /// (<see cref="NtBridge"/>, <see cref="NtContract"/>, <see cref="NeurotraumaCare"/>); its medical packs are data.
    /// 2.22.10 (SPEC-2.22.10 §3.10, D-10.11): its core capabilities (<see cref="CoreCapabilities"/>: surgery, blood types,
    /// fractures, organs, consciousness) are declared whenever the bridge finds the mod's assembly, whatever
    /// &lt;Integrations neurotrauma&gt; says, and the medical code asks <see cref="Capabilities"/> for them; the switch turns
    /// off only the adapter's extras (its afflictions' concepts, <see cref="AfflictionAliases"/>, each only when the
    /// affliction is loaded).
    /// </summary>
    internal sealed class NeurotraumaAdapter : CodeAdapter
    {
        /// <summary>Wraps the data adapter.</summary>
        public NeurotraumaAdapter(DataAdapter data) : base(data) { }

        /// <summary>
        /// 2.22.10 (SPEC-2.22.10 §3.10, D-10.11): the core capabilities Neurotrauma's assembly brings, declared by
        /// <see cref="DeclareCore"/> whenever the assembly is loaded, independent of &lt;Integrations neurotrauma&gt;. The
        /// medical call sites that asked "Neurotrauma's code, or this capability" ask the capability alone (lint R37).
        /// </summary>
        internal static readonly Capability[] CoreCapabilities =
        {
            Capability.Surgery, Capability.BloodTypes, Capability.Fractures, Capability.Organs, Capability.Consciousness,
        };

        /// <summary>The concepts of its afflictions (ids read from its XML/Afflictions files, 2.1.1).</summary>
        private static readonly (string Affliction, string Concept)[] Concepts =
        {
            ("fracturedextremity", "fracture"), ("fracturedribs", "fracture"), ("fracturedneck", "fracture"),
            ("fracturedskull", "fracture"), ("dislocation", "fracture"),
            ("cardiacarrest", "arrest"), ("respiratoryarrest", "arrest"), ("fibrillation", "arrest"),
            ("arterialcut", "bleeding"), ("internalbleeding", "bleeding"),
            ("pneumothorax", "organ"), ("tamponade", "organ"), ("stroke", "organ"),
        };

        /// <summary>The core capabilities, with its code loaded (every load, whatever the switch; 2.22.10).</summary>
        public override void DeclareCore(Facts facts)
        {
            if (!NtBridge.Present) { return; }
            foreach (var capability in CoreCapabilities) { facts.Has(capability); }
        }

        /// <summary>The extras the switch turns off: its afflictions' concepts (aliases).</summary>
        public override void Declare(Facts facts)
        {
            foreach (var (affliction, concept) in Concepts)
            {
                var id = affliction.ToIdentifier();
                if (AfflictionPrefab.Prefabs.ContainsKey(id)) { facts.Alias(id, concept.ToIdentifier()); }
            }
        }
    }
}
