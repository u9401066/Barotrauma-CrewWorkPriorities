// contract 2.22.8 C0 (SPEC-2.22.8 §3.3, §4.3); body K2. The one door writer: every CWP press of a door or its button and every
// TrySetState outside Dev/ goes through here (lint A4: TrySetState only in DoorGate*.cs and Dev/). K2 adds the refusals (a
// Job write against DoorIntents.Winner or inside the player-touch window) and makes Doorways.Press private to the gate.
// C0: a behaviour-equal pass-through that records each write for the I7 monitor (Board/Domains/DeviceWrites).
// Ref R101: FakeFishGames/Barotrauma v1.15.40.0 (0d8280eb), Barotrauma/BarotraumaShared/SharedSource/Items/Components/Door.cs
// TrySetState :886 (the direct write the gate wraps) - API use.
using Barotrauma;
using Barotrauma.Items.Components;

namespace CrewWorkPriorities
{
    /// <summary>2.22.8 (§3.3): who writes a door, which decides whether the gate lets it through and whether I7 counts it.</summary>
    internal enum DoorWriter
    {
        /// <summary>A DoorJob lease's executor (refused against the winner or a player's touch, K2).</summary>
        Job,
        /// <summary>Someone caught in a hatch (Doorways.Closing): always passes, it saves a life now.</summary>
        Reflex,
        /// <summary>A bot passing through (Escort's leave-sub, Travel, closing behind, courtesy): passes, not an I7 writer.</summary>
        Traversal,
        /// <summary>BattleDoors' remote close and open.</summary>
        Battle,
        /// <summary>A 2.22.7 path behind a switch that is off (DoorControl's ClaimBook jobs, BuddyAid's own objective).</summary>
        Legacy,
    }

    /// <summary>2.22.8 (K2): the only CWP code that changes a door.</summary>
    internal static class DoorGate
    {
        /// <summary>
        /// Presses <paramref name="button"/> (a door or a button that works one) for <paramref name="bot"/> as
        /// <paramref name="writer"/>; true when the press happened. C0: Doorways.Press, recorded.
        /// </summary>
        internal static bool Press(Item button, Character bot, DoorWriter writer)
        {
            if (!Doorways.Press(button, bot)) { return false; }
            var door = Doorways.DoorFor(button);
            if (door?.Item != null) { DeviceWrites.Record(door.Item, ShipWrites.Doors, Words(writer), bot, writer != DoorWriter.Traversal, Timing.TotalTime); }
            return true;
        }

        /// <summary>Sets <paramref name="door"/> open or shut directly (no walker) as <paramref name="writer"/>, for <paramref name="why"/>. C0: TrySetState, recorded.</summary>
        internal static void Set(Door door, bool open, DoorWriter writer, string why)
        {
            if (door?.Item == null) { return; }
            door.TrySetState(open, false, true);
            DeviceWrites.Record(door.Item, ShipWrites.Doors, Words(writer), null, writer != DoorWriter.Traversal, Timing.TotalTime);
        }

        /// <summary>A writer in a word for the I7 line.</summary>
        private static string Words(DoorWriter writer) => writer switch
        {
            DoorWriter.Job => "門的工作",
            DoorWriter.Reflex => "脫身",
            DoorWriter.Traversal => "通過",
            DoorWriter.Battle => "戰鬥門",
            _ => "舊路",
        };
    }
}
