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
            /// <summary>"off": nothing is deconstructed; "spent": a used-up thing with no recycle recipe but deconstruct output goes to the deconstructor.</summary>
            public static string Scrap = "off";
            /// <summary>The player's empties bin: a container tag, identifier or (part of) its name; empty: chosen automatically.</summary>
            public static string Bin = "";
            /// <summary>Seconds between two rounds of the routine (the first one soon after docking).</summary>
            public static float Interval = 600f;
            public static float Priority = 16f;
            /// <summary>A tank or cell may be refilled on the other home place's shelf while its own place has no working one.</summary>
            public static bool Cross = true;
            /// <summary>Recycle batches started at once (the same spent kind, materials permitting).</summary>
            public static int Batch = 4;

            public static void Load(SectionReader r)
            {
                Enabled = r.Bool("enabled", true);
                Recycle = r.Choice("recycle", "auto", "auto", "off");
                Scrap = r.Choice("scrap", "off", "off", "spent");
                Bin = r.Text("bin") ?? "";
                Interval = r.Float("interval", 600f, 60f, 7200f);
                Priority = r.Priority("priority", 16f);
                Cross = r.Bool("cross", true);
                Batch = r.Int("batch", 4, 1, 8);
            }
        }
    }
}
