using Barotrauma;

namespace CrewWorkPriorities
{
    /// <summary>The husk settings.</summary>
    internal static partial class Husks
    {
        /// <summary>
        /// &lt;Husks&gt;: no melee, finish the downed from range, radio warnings, infection reports, calyxanide crafting
        /// (the antibiotics attributes of the same element: <see cref="HuskMeds.Settings"/>).
        /// </summary>
        internal static class Settings
        {
            public static bool Enabled = true;
            public static bool MeleeGuard = true;
            public static bool Finish = true;
            public static bool Announce = true;
            public static bool Craft = true;
            public static int Stock = 1;
            public static float StockPriority = 40f;

            public static void Load(SectionReader r)
            {
                Enabled = r.Bool("enabled", true);
                MeleeGuard = r.Bool("meleeguard", true);
                Finish = r.Bool("finish", true);
                Announce = r.Bool("announce", true);
                Craft = r.Bool("craft", true);
                Stock = r.Int("stock", 1, 0, 10);
                StockPriority = r.Priority("stockpriority", 40f);
                HuskMeds.Settings.Load(r);
            }
        }
    }
}
