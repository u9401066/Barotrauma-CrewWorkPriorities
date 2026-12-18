// contract 2.22.7 C0 (SPEC-2.22.7 §3.10, H1, §4.3). Owner after fan-out: K4. NOT registered in C0: K4 adds it to
// Integrations' factory table, sets integration.xml owns and moves Crew/HomeScope onto HomeFacts in one commit (R26 never rises).
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Home &amp; Harbor Expansion (DLC 3714450; 2.22.7 §3.10): detected by its DLC app id as 2.22.2 does (integration.xml), it
    /// declares the station's own machinery and pests to <see cref="HomeFacts"/> by name, so no Home &amp; Harbor name is left in
    /// the home code. Without it (DLC absent or &lt;Integrations homeandharbor&gt; off) the facts are empty and every home query
    /// answers as if those types and tags didn't exist.
    /// </summary>
    internal sealed partial class HomeAndHarbor : CodeAdapter
    {
        /// <summary>Wraps the data adapter.</summary>
        public HomeAndHarbor(DataAdapter data) : base(data) { }

        /// <summary>The resident machine and pen types and the pest tag (HomeAndHarbor.Facts.cs).</summary>
        public override void Declare(Facts facts) => DeclareHome(facts);

        /// <summary>Nothing patched, nothing listed (the facts are reads only).</summary>
        public override IEnumerable<ContentFix> Fixes()
        {
            yield break;
        }
    }
}
