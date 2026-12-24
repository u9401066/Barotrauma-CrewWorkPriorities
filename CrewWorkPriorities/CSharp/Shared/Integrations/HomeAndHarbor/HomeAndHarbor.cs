// 2.22.7 (K4, SPEC-2.22.7 §3.10, H1): registered in Integrations' factory table in the same commit that sets
// integration.xml's owns and moves Crew/HomeScope onto HomeFacts (R26 never rises).
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Home &amp; Harbor Expansion (DLC 3714450; 2.22.7 §3.10): declares the station's own machinery and pests to
    /// <see cref="HomeFacts"/> by name, so no Home &amp; Harbor name is left in the home code. Without the DLC the facts are empty and
    /// every home query answers as if those types and tags didn't exist. With it, what is the dwellers' own is known whatever the
    /// switch says (nobody rifles their machines); what the crew does for the station beyond that goes with the switch.
    /// </summary>
    internal sealed partial class HomeAndHarbor : CodeAdapter
    {
        public HomeAndHarbor(ModRow row) : base(row) { }

        /// <summary>The resident machine and pen types, the pest tag and the desks (HomeAndHarbor.Facts.cs).</summary>
        public override void DeclareCore() => DeclareBase();

        /// <summary>The device catalog, the vents' nests and dirt, and what the station needs from the sub.</summary>
        public override void Declare(Facts facts)
        {
            DeclareCatalog();
            DeclareInfestation(); // 2.23.0 K3: HomeAndHarbor.Infestation.cs
            DeclareNeeds(); // 2.26.2: HomeAndHarbor.Needs.cs
            facts.Home += 3;
        }
    }
}
