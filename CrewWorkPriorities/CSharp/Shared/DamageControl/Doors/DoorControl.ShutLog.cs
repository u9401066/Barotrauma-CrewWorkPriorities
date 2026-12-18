// contract 2.22.5 C0 (SPEC-2.22.5 §3.3 R3, §4.3). Owner after fan-out: K2 (the bodies: the log written by Shut and MarkShut,
// cleared when the door opens or the round resets; Release; RestoreBlock's conditions 1-6). A new part so DoorControl.Fire.cs
// (392 lines) only gains one call line. Frozen surface: every member's name and signature. C0 body: neutral (no entry, and
// RestoreBlock never allows a restore).
using Barotrauma.Items.Components;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>The doors the crew shut, remembered for recovery (2.22.5 R3: only a door CWP shut is ever opened again).</summary>
    internal static partial class DoorControl
    {
        /// <summary>Why the crew shut a door.</summary>
        internal enum ShutReason : byte
        {
            /// <summary>The flood rule (DoorControl.Shut, water).</summary>
            Flood,
            /// <summary>The pressure doors (MarkShut, PressureDoors).</summary>
            Pressure,
            /// <summary>The fire rule (DoorControl.Shut, fire).</summary>
            Fire,
        }

        /// <summary>One logged shut: the door, when, why, and the dry side's hull id (0: unknown).</summary>
        internal readonly struct ShutEntry
        {
            /// <summary>The door.</summary>
            public readonly Door Door;
            /// <summary>Game seconds of the shut.</summary>
            public readonly double Time;
            /// <summary>Why it was shut.</summary>
            public readonly ShutReason Reason;
            /// <summary>The dry side's hull id (0: unknown).</summary>
            public readonly int DryHull;

            /// <summary>Builds an entry.</summary>
            public ShutEntry(Door door, double time, ShutReason reason, int dryHull)
            {
                Door = door;
                Time = time;
                Reason = reason;
                DryHull = dryHull;
            }
        }

        /// <summary>Adds the logged shuts of doors on <paramref name="hullId"/> (either side) to <paramref name="into"/>.</summary>
        internal static void LoggedOn(int hullId, List<ShutEntry> into)
        {
        }

        /// <summary>
        /// Lets go of a door before recovery opens it (removes it from shut, shutBy, shutPath, shutSide and pressureShut, so
        /// ReopenedShutDoor does not shut it again) and drops its log entry; <paramref name="why"/> is the journal's reason.
        /// </summary>
        internal static void Release(Door door, string why)
        {
        }

        /// <summary>
        /// Why <paramref name="door"/>, shut at <paramref name="shutAt"/>, may not be opened again now (§3.3 conditions 1-6:
        /// broken or stuck, water or fire on a side, still wanted shut, a sea door or airlock, a player touched it since, a
        /// player at or near it); null: it may.
        /// </summary>
        internal static string RestoreBlock(Door door, double shutAt, double now) => "C0";
    }
}
