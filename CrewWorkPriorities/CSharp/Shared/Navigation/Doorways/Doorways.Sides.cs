// contract 2.22.8 C0 (SPEC-2.22.8 §3.5, APPROX A-8.9, §4.3); body K2. A door's sides: App/Wiring sets HullChart.DoorSide to
// OpenableFrom, so the chart's portals become one-way where a door's buttons are only on one side. C0: both sides (true), the
// 2.22.7 chart. DoorFor exposes the button-to-door lookup for DoorGate's records.
using Barotrauma;
using Barotrauma.Items.Components;

namespace CrewWorkPriorities
{
    /// <summary>2.22.8 (K2): from which side a door can be opened.</summary>
    internal static partial class Doorways
    {
        /// <summary>
        /// A walker in <paramref name="side"/> can open and pass <paramref name="door"/>: it is open, a button of it is in that
        /// hull or a neighbour on the same side, or it has no buttons. C0 stub: true (K2: true with doorboard off).
        /// </summary>
        internal static bool OpenableFrom(Door door, Hull side) => true;

        /// <summary>The door <paramref name="item"/> is, or the one its button works (null: neither).</summary>
        internal static Door DoorFor(Item item) => item == null ? null : DoorOf(item);
    }
}
