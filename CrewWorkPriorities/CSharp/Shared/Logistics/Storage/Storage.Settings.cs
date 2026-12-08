using Barotrauma;

namespace CrewWorkPriorities
{
    /// <summary>The storage settings.</summary>
    internal static partial class Storage
    {
        /// <summary>&lt;Storage&gt;: zoned storage, the main cabinet of each kind, moving misplaced items back and gathering stock.</summary>
        internal static class Settings
        {
            public static bool Enabled = true;
            public static bool Reshelve = true;
            public static float ReshelvePriority = 12f;
            /// <summary>A container in a room without zone joins the nearest zone device this close (pixels; set in metres).</summary>
            public static float Range = 600f;
            /// <summary>
            /// 2.20.7: one main cabinet per kind and place (<see cref="HomeFor"/>); false: 2.20.6's choice by label × zone ×
            /// kind × distance from the bot, tidying and the floor sweep through vanilla's cleanup, no gathering.
            /// </summary>
            public static bool Homes = true;
            /// <summary>In peace, gather scattered stock toward its main cabinet (needs <see cref="Homes"/>).</summary>
            public static bool Gather = true;
            /// <summary>Moves (reshelving, refills, gathering) under way at once, crew-wide.</summary>
            public static int Moves = 2;
            /// <summary>Seconds between looks for something to move when the asking bot is idle (otherwise 30).</summary>
            public static float IdleScan = 10f;
            /// <summary>Only a shelf or dock that really tops up counts as one (power, and an oxygen supply for a vent shelf).</summary>
            public static bool RefillCheck = true;
            /// <summary>Cabinets this close to a fabricator or deconstructor are the workshop's (pixels; set in metres; 0: off).</summary>
            public static float Workshop = 500f;

            public static void Load(SectionReader r)
            {
                Enabled = r.Bool("enabled", true);
                Reshelve = r.Bool("reshelve", true);
                ReshelvePriority = r.Priority("reshelvepriority", 12f);
                Range = r.Float("range", 6f, 0f, 30f) * 100f;
                Homes = r.Bool("homes", true);
                Gather = r.Bool("gather", true);
                Moves = r.Int("moves", 2, 1, 4);
                IdleScan = r.Float("idlescan", 10f, 2f, 30f);
                RefillCheck = r.Bool("refillcheck", true);
                Workshop = r.Float("workshop", 5f, 0f, 15f) * 100f;
                // The map and every plan are worked out again with the new settings (main cabinets stay: they are tags).
                mapUntil = double.NegativeInfinity;
            }
        }
    }
}
