// contract 2.22.8 C0 (SPEC-2.22.8 §3.8 P3, §4.3); body K3. Why a flooding pool's pumps move no water: the first reason found
// (no pump, off, set to pump in, no power with the starved cause, broken, disabled), a Detail line and part of the flood
// line ([CWP 破洞]), report only. C0: "" (no reason).
using Barotrauma;

namespace CrewWorkPriorities
{
    /// <summary>2.22.8 (K3): the pumps' reason.</summary>
    internal static partial class DamageControl
    {
        /// <summary>Why the pumps of <paramref name="hull"/>'s pool move no water, in a few Traditional Chinese words ("": none known). C0 stub: "".</summary>
        internal static string PumpWhy(Hull hull) => "";
    }
}
