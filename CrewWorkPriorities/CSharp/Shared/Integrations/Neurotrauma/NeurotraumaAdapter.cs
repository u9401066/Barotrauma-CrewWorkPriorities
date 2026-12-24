using Barotrauma;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Neurotrauma (Neurotrauma CS, workshop 3744761298, 2.1.1; 2.22.2 §24.3). Its bridge and contract stay in this folder
    /// (<see cref="NtBridge"/>, <see cref="NtContract"/>, <see cref="NeurotraumaCare"/>); its medical pack is data. What its own
    /// program brings (surgery, blood types, fractures, organs, consciousness: its row's gives) counts whenever that program is
    /// loaded; the switch turns off only the adapter's extras, its afflictions' concepts (<see cref="AfflictionAliases"/>), each only
    /// when the affliction is loaded.
    /// </summary>
    internal sealed class NeurotraumaAdapter : CodeAdapter
    {
        public NeurotraumaAdapter(ModRow row) : base(row) { }

        /// <summary>The concepts of its afflictions (ids read from its XML/Afflictions files, 2.1.1).</summary>
        private static readonly (string Affliction, string Concept)[] Concepts =
        {
            ("fracturedextremity", "fracture"), ("fracturedribs", "fracture"), ("fracturedneck", "fracture"),
            ("fracturedskull", "fracture"), ("dislocation", "fracture"),
            ("cardiacarrest", "arrest"), ("respiratoryarrest", "arrest"), ("fibrillation", "arrest"),
            ("arterialcut", "bleeding"), ("internalbleeding", "bleeding"),
            ("pneumothorax", "organ"), ("tamponade", "organ"), ("stroke", "organ"),
        };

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
