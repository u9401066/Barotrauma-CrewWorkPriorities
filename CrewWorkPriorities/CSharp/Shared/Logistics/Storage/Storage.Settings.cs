using Barotrauma;

namespace CrewWorkPriorities
{
    /// <summary>The storage settings.</summary>
    internal static partial class Storage
    {
        /// <summary>&lt;Storage&gt;: zoned storage and moving misplaced items back.</summary>
        internal static class Settings
        {
            public static bool Enabled = true;
            public static bool Reshelve = true;
            public static float ReshelvePriority = 12f;
            /// <summary>A container in a room without zone joins the nearest zone device this close (pixels; set in metres).</summary>
            public static float Range = 600f;

            public static void Load(SectionReader r)
            {
                Enabled = r.Bool("enabled", true);
                Reshelve = r.Bool("reshelve", true);
                ReshelvePriority = r.Priority("reshelvepriority", 12f);
                Range = r.Float("range", 6f, 0f, 30f) * 100f;
            }
        }
    }
}
