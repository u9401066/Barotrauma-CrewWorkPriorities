// 2.22.7 (K4, SPEC-2.22.7 §3.10, H1): registered in Integrations' factory table in the same commit that sets
// integration.xml's owns and moves Crew/HomeScope onto HomeFacts (R26 never rises).
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Home &amp; Harbor Expansion (DLC 3714450; 2.22.7 §3.10): declares the station's own machinery and pests to
    /// <see cref="HomeFacts"/> by name, so no Home &amp; Harbor name is left in the home code. Without the DLC the facts are empty and
    /// every home query answers as if those types and tags didn't exist. With it, what things at the station are is known whatever the
    /// switch says: nobody rifles the dwellers' machines, and the balance of both sides (its own switches: &lt;Home&gt;, &lt;HomeFixes
    /// balance&gt;) doesn't carry off the crates, food and suits the station needs. The vents' nests and the dirt go with the switch.
    /// </summary>
    internal sealed partial class HomeAndHarbor : CodeAdapter
    {
        public HomeAndHarbor(ModRow row) : base(row) { }

        /// <summary>The resident machine and pen types, the pest tag and the desks, the device catalog, and what the station needs from the sub.</summary>
        public override void DeclareCore()
        {
            DeclareBase();
            DeclareCatalog();
            DeclareNeeds(); // 2.26.2: HomeAndHarbor.Needs.cs
        }

        /// <summary>The vents' nests and the dirt they come from.</summary>
        public override void Declare(Facts facts)
        {
            DeclareInfestation(); // 2.23.0 K3: HomeAndHarbor.Infestation.cs
            facts.Home++;
        }
    }
}
