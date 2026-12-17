// contract 2.22.2 C0 (SPEC-2.22.2-ADDENDUM §24.4). Owner after fan-out: K1.
using System;

namespace CrewWorkPriorities
{
    /// <summary>
    /// One in-memory fix of another mod's content (2.22.2 §24.4): only a clear defect against the mod's own declared
    /// intent, never balance; logged, switchable, listed by cwp_compat. "未修" entries (seen, deliberately not fixed) too.
    /// </summary>
    internal sealed class ContentFix
    {
        /// <summary>A stable id ("haloweapons.foam.selfonly").</summary>
        public string Id = "";
        /// <summary>Why, in Traditional Chinese (what the mod declares and what is wrong).</summary>
        public string Reason = "";
        /// <summary>The switch that turns it off (a Fixes switch's attribute under &lt;Integrations&gt;; "": the adapter's own).</summary>
        public string Switch = "";
        /// <summary>Applies the fix; true when something was changed. Null: a "未修" entry (listed, nothing applied).</summary>
        public Func<bool> Apply;
        /// <summary>How often it changed something since the start.</summary>
        public int Applied;
    }
}
