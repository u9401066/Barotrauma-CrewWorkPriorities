namespace CrewWorkPriorities
{
    /// <summary>The empties settings.</summary>
    internal static partial class Empties
    {
        /// <summary>&lt;Empties&gt;: spent tanks, cells, rods and fuel tanks refilled, recycled or binned as a routine.</summary>
        internal static class Settings
        {
            public static bool Enabled = true;
            /// <summary>"auto": spent things with a recycle recipe are recycled at the fabricator; "off": refilled and binned only.</summary>
            public static string Recycle = "auto";
            /// <summary>
            /// What goes to the deconstructor (2.21.0 g4): "safe" (default) only what passes the safe rules S1-S7 read from the
            /// content (used up by its own function, no other way out, something comes out on that machine, nothing special,
            /// never a player's, the start checked at the machine); "spent" 2.20.7's broad rule (0 % with deconstruct output and
            /// no recycle recipe); "off" nothing (2.20.7's default, the round-only legacy switch).
            /// </summary>
            public static string Scrap = "safe";
            /// <summary>The player's empties bin: a container tag, identifier or (part of) its name; empty: chosen automatically.</summary>
            public static string Bin = "";
            /// <summary>Seconds between two rounds of the routine (the first one soon after docking).</summary>
            public static float Interval = 600f;
            /// <summary>The trips' priority (between reshelving and tidying).</summary>
            public static float Priority = 16f;
            /// <summary>A tank or cell may be refilled on the other home place's shelf while its own place has no working one.</summary>
            public static bool Cross = true;
            /// <summary>Recycle batches started at once (the same spent kind, materials permitting).</summary>
            public static int Batch = 4;
            /// <summary>
            /// 2.21.0 g5: between rounds of the routine, every this many seconds one tank or cell lent to the other place's shelf
            /// that is full (or on a shelf that stopped) is brought back; 0: only the routine's round does it (2.20.7, the
            /// round-only legacy value).
            /// </summary>
            public static float BackEvery = 15f;

            public static void Load(SectionReader r)
            {
                Enabled = r.Bool("enabled", true);
                Recycle = r.Choice("recycle", "auto", "auto", "off");
                Scrap = r.Choice("scrap", "safe", "safe", "spent", "off");
                Bin = r.Text("bin") ?? "";
                Interval = r.Float("interval", 600f, 60f, 7200f);
                Priority = r.Priority("priority", 16f);
                Cross = r.Bool("cross", true);
                Batch = r.Int("batch", 4, 1, 8);
                float back = r.Float("backevery", 15f, 0f, 120f);
                BackEvery = back <= 0f ? 0f : System.Math.Max(5f, back);
                // The saved origin tags are the empties' records across rounds; the home scope writes them (it sees the undock).
                HomeScope.Settings.OriginTags = r.Bool("origintags", true);
            }
        }
    }
}
