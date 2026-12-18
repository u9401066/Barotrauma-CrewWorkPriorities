// contract 2.22.8 C0 (SPEC-2.22.8 §3.4, §4.3); body K2. Who really moved a door: the existing Item.TryInteract prefix records
// presses (Pressed), the existing Door.SetState prefix classifies a change (Saw: a gate write this frame, lastUser this frame,
// else the wired inputs upstream, depth 6 and 32 items, no allocation). The reopen rule and the player-touch rule read Last.
// C0: nothing is recorded; Last answers Unknown.
using Barotrauma;
using Barotrauma.Items.Components;

namespace CrewWorkPriorities
{
    /// <summary>2.22.8 (K2): the last state change of each door and its real source.</summary>
    internal static class DoorTouch
    {
        /// <summary>The last change of <paramref name="door"/>: its source and when (NaN: none seen). C0 stub: Unknown, NaN.</summary>
        internal static bool Last(Door door, out DoorSource source, out double at)
        {
            source = DoorSource.Unknown;
            at = double.NaN;
            return false;
        }

        /// <summary>A press or interact on <paramref name="item"/> by <paramref name="user"/> (the TryInteract prefix). C0 stub: not kept.</summary>
        internal static void Pressed(Item item, Character user, double now)
        {
        }

        /// <summary>The SetState prefix saw <paramref name="door"/> change to <paramref name="open"/> (hot path: no allocation). C0 stub: not kept.</summary>
        internal static void Saw(Door door, bool open, double now)
        {
        }
    }
}
