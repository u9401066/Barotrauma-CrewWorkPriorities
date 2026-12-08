namespace CrewWorkPriorities
{
    /// <summary>The home scope's settings.</summary>
    internal static partial class HomeScope
    {
        /// <summary>&lt;Home&gt;: our own station as part of home while joined, how many may help there, and its reserves.</summary>
        internal static class Settings
        {
            /// <summary>
            /// Off: the general tier is the crew sub only (<see cref="IsHome"/> is <see cref="WorldState.IsCrewSub"/>). The life
            /// tier (the station's machines and air, dragging to air) and the ownership rules stay on.
            /// </summary>
            public static bool Enabled = true;
            /// <summary>At most this many bots on the station's ordinary work while the sub has ordinary work of its own.</summary>
            public static int StationHands = 2;
            /// <summary>At least this many available managed bots stay aboard the sub while others help in the station.</summary>
            public static int SubWatch = 2;
            /// <summary>The station keeps counting for life support this many seconds after the last crew member left it.</summary>
            public static float Linger = 10f;
            /// <summary>A player at the sub's helm this many seconds while joined recalls the crew to the sub.</summary>
            public static float RecallDwell = 8f;
            /// <summary>Spare oxygen sources the station keeps for itself: the sub only takes above this, and only when it must.</summary>
            public static int ReserveOxygen = 3;
            /// <summary>Spare fuel bottles the station keeps for itself.</summary>
            public static int ReserveFuel = 2;

            public static void Load(SectionReader r)
            {
                Enabled = r.Bool("enabled", true);
                StationHands = r.Int("stationhands", 2, 0, 50);
                SubWatch = r.Int("subwatch", 2, 0, 50);
                Linger = r.Float("linger", 10f, 0f, 600f);
                RecallDwell = r.Float("recalldwell", 8f, 1f, 120f);
                ReserveOxygen = r.Int("reserveoxygen", 3, 0, 50);
                ReserveFuel = r.Int("reservefuel", 2, 0, 50);
            }
        }
    }
}
