// 2.22.7 (K4, SPEC-2.22.7 §3.10, H1): registered in Integrations' factory table in the same commit that sets
// integration.xml's owns and moves Crew/HomeScope onto HomeFacts (R26 never rises).
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Home &amp; Harbor Expansion (DLC 3714450; 2.22.7 §3.10): detected by its DLC app id as 2.22.2 does (integration.xml), it
    /// declares the station's own machinery and pests to <see cref="HomeFacts"/> by name, so no Home &amp; Harbor name is left in
    /// the home code. Without the DLC the facts are empty and every home query answers as if those types and tags didn't
    /// exist. With it, the names are declared whatever &lt;Integrations homeandharbor&gt; says (2.22.6 knew them always; the
    /// switch decides only the load line's count, <see cref="DeclareBase"/>).
    /// </summary>
    internal sealed partial class HomeAndHarbor : CodeAdapter
    {
        /// <summary>
        /// Wraps the data adapter. Built by Integrations' load right after every fact was cleared, so the base names are
        /// declared here when the DLC is enabled (<see cref="DeclareBase"/>), before the switch is asked.
        /// </summary>
        public HomeAndHarbor(DataAdapter data) : base(data)
        {
            if (Data.Detect().Found)
            {
                DeclareBase();
                DeclareInfestation(); // 2.23.0 K3: the vents and the dirt rule (HomeAndHarbor.Infestation.cs)
                DeclareNeeds(); // 2.26.2: what the station needs from the sub (HomeAndHarbor.Needs.cs)
            }
        }

        /// <summary>The resident machine and pen types and the pest tag (HomeAndHarbor.Facts.cs).</summary>
        public override void Declare(Facts facts) => DeclareHome(facts);

        /// <summary>Nothing patched, nothing listed (the facts are reads only).</summary>
        public override IEnumerable<ContentFix> Fixes()
        {
            yield break;
        }
    }
}
