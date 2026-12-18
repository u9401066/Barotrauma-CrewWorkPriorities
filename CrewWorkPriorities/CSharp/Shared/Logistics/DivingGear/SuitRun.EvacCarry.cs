// contract 2.22.6 C0 (SPEC-2.22.6 §3.8, §4.3; ROADMAP §5.x, CHANGELOG 2.22.3 known issue). Owner after fan-out: K4 (DueNow at
// drag speed when the bot drags someone and can't run (Character.CanRunWhileDragging); Start keeps a Carry, or a Treat whose
// holder drags the patient now, when its route leaves the lethal room before the room's clock at drag speed; the evacuation's
// stake 1 + the carried patient; the line evac.carry). SuitRun.Evac.cs calls KeepsCarry only with <CareFixes evaccarry> on.
// C0: keeps nothing (2.22.5: every non-pinned lease is released as 撤離); the counters are 0 (DroppedInTime must stay 0).
using Barotrauma;

namespace CrewWorkPriorities
{
    /// <summary>The evacuation that keeps its casualty (2.22.6 §3.8, C9, &lt;CareFixes evaccarry&gt;).</summary>
    internal static partial class SuitRun
    {
        /// <summary>
        /// The evacuating <paramref name="bot"/> keeps <paramref name="lease"/> (a Carry, or a Treat whose holder drags the
        /// patient now): its route leaves the lethal room within <paramref name="lethal"/> seconds at drag speed.
        /// <paramref name="why"/>: the journal's words either way. C0: false (released as before).
        /// </summary>
        internal static bool KeepsCarry(Character bot, BoardLease lease, float lethal, out string why)
        {
            why = null;
            return false;
        }

        /// <summary>Carries kept through an evacuation this round (the 撤離 round line's c).</summary>
        internal static int CarriesKept { get; private set; }

        /// <summary>Carries released by an evacuation this round (the 撤離 round line's dp).</summary>
        internal static int CarriesDropped { get; private set; }

        /// <summary>Carries released although their route led out in time at drag speed (self-check 撤離 (a): must stay 0).</summary>
        internal static int DroppedInTime { get; private set; }
    }
}
