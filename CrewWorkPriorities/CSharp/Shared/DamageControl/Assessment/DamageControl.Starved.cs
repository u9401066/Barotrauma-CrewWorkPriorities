// contract 2.22.3 C0 (SPEC-2.22.3 §3.10), frozen; owner after C0: K4 (stub here). The starved-load diagnosis: for each
// important load of our ships that is on but under-volted, one cause, said on change, counted in the round line and the power
// domain's Detect text. Diagnosis only: no Need, no offer (2.22.8 acts on it). <ShipFixes starvedwhy>, <ShipFixes brokenlink>.
using Barotrauma;
using Barotrauma.Items.Components;

namespace CrewWorkPriorities
{
    /// <summary>Why an important load is starved (2.22.3 §3.10); None when it isn't.</summary>
    internal enum StarvedCause
    {
        /// <summary>Not starved (or not looked at).</summary>
        None = 0,
        /// <summary>沒電源: no source is physically reachable (unwired, or the wire is cut).</summary>
        NoSource,
        /// <summary>電源停了: the live grid's sources give about nothing (reactor off or out of fuel, batteries empty).</summary>
        SourceDown,
        /// <summary>過載: the grid's load is above its power.</summary>
        Overload,
        /// <summary>斷線: a broken junction box, relay or battery (or a tripped one) is the first blocker on the way to a source.</summary>
        BrokenLink,
        /// <summary>繼電器開著: an open relay is the first blocker.</summary>
        RelayOpen,
        /// <summary>不明: none of the above (modded power, for instance).</summary>
        Unknown,
    }

    /// <summary>The starved-load diagnosis of damage control (2.22.3 §3.10).</summary>
    internal static partial class DamageControl
    {
        /// <summary>Once a second from Refresh, after ScanPower: classifies the starved important loads (C0 stub: nothing).</summary>
        internal static void StarvedTick()
        {
        }

        /// <summary>The load is on but under-volted (Incidents.Rooms asks this after K4; C0 stub: false).</summary>
        internal static bool IsStarved(Powered powered) => false;

        /// <summary>The cause found for this item's load (None: not starved; C0 stub: None).</summary>
        internal static StarvedCause CauseOf(Item item) => StarvedCause.None;

        /// <summary>The round's line ("缺電：k 台（…）"); null when none (C0 stub: null).</summary>
        internal static string StarvedRoundLine() => null;
    }
}
