// contract 2.22.8 C0 (SPEC-2.22.8 §3.1 F3, §3.9 W1, §4.3); body K1. The foam grenade as a second method of the FireTeam and
// Seal offers: the appraisals ask whether this bot can foam the target and how long it takes, and keep the faster method
// (K4 calls the Gap form for Seal, merging before K1; K1 fills both). C0: never (the errand 11 runs as in 2.22.7).
using Barotrauma;

namespace CrewWorkPriorities
{
    /// <summary>2.22.8 (K1): foam as a method of another offer.</summary>
    internal static partial class FoamGrenades
    {
        /// <summary>
        /// The bot can seal <paramref name="breach"/> with a foam grenade (crisis, one in reach, the foam rules) in
        /// <paramref name="seconds"/> (fetch, walk, arm). C0 stub: false.
        /// </summary>
        internal static bool Method(Character bot, Gap breach, out float seconds)
        {
            seconds = float.PositiveInfinity;
            return false;
        }

        /// <summary>The bot can smother the fire in <paramref name="hull"/> with a foam grenade in <paramref name="seconds"/>. C0 stub: false.</summary>
        internal static bool Method(Character bot, Hull hull, out float seconds)
        {
            seconds = float.PositiveInfinity;
            return false;
        }
    }
}
