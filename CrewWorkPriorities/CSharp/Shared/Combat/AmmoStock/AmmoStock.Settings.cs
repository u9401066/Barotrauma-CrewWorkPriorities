using Barotrauma;

namespace CrewWorkPriorities
{
    /// <summary>The ammunition stock settings.</summary>
    internal static partial class AmmoStock
    {
        /// <summary>&lt;AmmoStock&gt;: turret ammo stock in peace (merge leftovers, top up, recycle empty boxes, report shortages).</summary>
        internal static class Settings
        {
            public static bool Enabled = true;
            public static bool Merge = true;
            public static bool TopUp = true;
            /// <summary>"auto" (empty boxes first, new boxes from materials when none), "recycle" (empty boxes only), "off".</summary>
            public static string Make = "auto";
            /// <summary>Spare boxes kept per loader slot (full-box equivalents); making stops there.</summary>
            public static float Reserve = 1f;
            public static bool ScrapCrates = true;
            public static float Priority = 30f;

            public static void Load(SectionReader r)
            {
                Enabled = r.Bool("enabled", true);
                Merge = r.Bool("merge", true);
                TopUp = r.Bool("topup", true);
                Make = r.Choice("make", "auto", "auto", "recycle", "off");
                Reserve = r.Float("reserve", 1f, 0f, 10f);
                ScrapCrates = r.Bool("scrapcrates", true);
                Priority = r.Priority("priority", 30f);
            }
        }
    }
}
