namespace CrewWorkPriorities
{
    /// <summary>The home upkeep's settings.</summary>
    internal static partial class Upkeep
    {
        /// <summary>&lt;Upkeep&gt;: the overhaul while docked, the upkeep round, the station's restock.</summary>
        internal static class Settings
        {
            /// <summary>Off: none of the three (vanilla repairs only below its threshold, nobody walks a round, the station's spares aren't restocked).</summary>
            public static bool Enabled = true;
            /// <summary>Docked and quiet, home's devices below this (%) are brought to 100 by an idle skilled bot. 0: no overhaul.</summary>
            public static float Overhaul = 95f;
            /// <summary>The overhaul's priority: the lowest band of repairs, above idling, below every chore.</summary>
            public static float OverhaulPriority = 14f;
            /// <summary>At most this many bots overhaul at once.</summary>
            public static int OverhaulHands = 2;
            /// <summary>The upkeep round: one bot walks home's rooms now and then.</summary>
            public static bool Round = true;
            /// <summary>Seconds between the starts of two rounds (and from the start of the game round to the first).</summary>
            public static float Interval = 600f;
            /// <summary>The round's priority: below the ward round (43) and the watch (50), above tidying.</summary>
            public static float RoundPriority = 28f;
            /// <summary>The station's spares below their target are restocked from the sub's surplus while docked (Harbor.Spares.cs; read through <see cref="Restocks"/>).</summary>
            public static bool Restock = true;
            /// <summary>Of a fuel that is also a medical ingredient (ethanol), the sub keeps this many on top of its readiness list.</summary>
            public static int MedKeep = 4;

            public static void Load(SectionReader r)
            {
                Enabled = r.Bool("enabled", true);
                Overhaul = r.Float("overhaul", 95f, 0f, 99f);
                OverhaulPriority = r.Priority("overhaulpriority", 14f);
                OverhaulHands = r.Int("overhaulhands", 2, 1, 20);
                Round = r.Bool("round", true);
                Interval = r.Float("interval", 600f, 60f, 7200f);
                RoundPriority = r.Priority("roundpriority", 28f);
                Restock = r.Bool("restock", true);
                MedKeep = r.Int("medkeep", 4, 0, 50);
                r.RetireQuiet(Fixes.RetiredIn("Upkeep"));
            }
        }
    }
}
