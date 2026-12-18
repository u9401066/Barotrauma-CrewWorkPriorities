// contract 2.22.7 C0 (SPEC-2.22.7 §3.10). Owner after fan-out: K4. The three names moved here from Crew/HomeScope (K4 removes
// them there; until then both places hold them and the adapter is not registered, so nothing reads these).
using Barotrauma;

namespace CrewWorkPriorities
{
    /// <summary>2.22.7 (C0; K4): the names Home &amp; Harbor's adapter declares.</summary>
    internal sealed partial class HomeAndHarbor
    {
        /// <summary>The base type of every Home &amp; Harbor resource generator (workstations, pens, planters).</summary>
        private const string ResourceGenerator = "ResourceGeneratorBaseComponent";
        /// <summary>A pen's generator: the room it stands in is a pen.</summary>
        private const string CreatureGenerator = "CreatureResourceGeneratorComponent";
        /// <summary>The tag the vent pests carry in their character file (InfestableVentComponent spawns them).</summary>
        private static readonly Identifier OutpostPest = "outpostpest".ToIdentifier();

        /// <summary>Declares the two machine types and the pest tag.</summary>
        private static void DeclareHome(Facts facts)
        {
            facts.ResidentMachineType(ResourceGenerator);
            facts.PenType(CreatureGenerator);
            facts.PestTag(OutpostPest);
        }
    }
}
