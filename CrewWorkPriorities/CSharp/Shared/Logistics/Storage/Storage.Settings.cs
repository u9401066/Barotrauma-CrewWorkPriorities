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
            /// <summary>Permit putting a suit or a turret ammunition box in a cargo rack, independently.</summary>
            public static bool SuitsOnCargo, AmmoOnCargo;
            /// <summary>Ask a player once at a safe stop if a delivery slot can be freed.</summary>
            public static bool CargoPrompt = true;
            public static bool Reshelve = true;
            public static float ReshelvePriority = 12f;
            /// <summary>A container in a room without zone joins the nearest zone device this close (pixels; set in metres).</summary>
            public static float Range = 600f;
            /// <summary>In peace, gather scattered stock toward its main cabinet (<see cref="HomeFor"/>).</summary>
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
                SuitsOnCargo = r.Bool("suitsoncargo", false);
                AmmoOnCargo = r.Bool("ammooncargo", false);
                CargoPrompt = r.Bool("cargoprompt", true);
                Reshelve = r.Bool("reshelve", true);
                ReshelvePriority = r.Priority("reshelvepriority", 12f);
                Range = r.Float("range", 6f, 0f, 30f) * 100f;
                Gather = r.Bool("gather", true);
                Moves = r.Int("moves", 2, 1, 4);
                IdleScan = r.Float("idlescan", 10f, 2f, 30f);
                RefillCheck = r.Bool("refillcheck", true);
                Workshop = r.Float("workshop", 5f, 0f, 15f) * 100f;
                r.RetireQuiet(Fixes.RetiredIn("Storage"));
                // The map and every plan are worked out again with the new settings (main cabinets stay: they are tags).
                mapUntil = double.NegativeInfinity;
            }
        }
    }
}
