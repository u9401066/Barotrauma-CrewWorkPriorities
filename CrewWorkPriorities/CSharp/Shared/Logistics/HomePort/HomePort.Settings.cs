namespace CrewWorkPriorities
{
    /// <summary>The settings of looking after our own outpost's life support.</summary>
    internal static partial class HomePort
    {
        /// <summary>&lt;HomePort&gt;: keep the outpost's oxygen and fuel machines running, watch its air, warn before leaving.</summary>
        internal static class Settings
        {
            public static bool Enabled = true;
            /// <summary>An oxygen source in a machine is swapped below this (%). The DLC's dispenser gives full air only from 50.</summary>
            public static float Oxygen = 35f;
            /// <summary>Any other fuel (an ethanol generator's bottle) is swapped below this (%).</summary>
            public static float Fuel = 25f;
            /// <summary>A room with people in it below this much oxygen (%) is said on the radio once.</summary>
            public static float Air = 40f;
            /// <summary>A room with people in it, or next to one, below this (%): the oxygen swap becomes life-critical.</summary>
            public static float Critical = 50f;
            /// <summary>Life-critical too when, with people in the outpost, the oxygen source runs out within this many seconds.</summary>
            public static float Lead = 120f;
            /// <summary>The upkeep's work priority while nobody's air is at stake (a chore, like recharging).</summary>
            public static float Priority = 30f;
            /// <summary>Before leaving: fewer spare oxygen sources than this at the outpost goes into the readiness list.</summary>
            public static int SpareOxygen = 3;
            /// <summary>Before leaving: fewer spare fuel bottles than this at the outpost goes into the readiness list.</summary>
            public static int SpareFuel = 2;

            public static void Load(SectionReader r)
            {
                Enabled = r.Bool("enabled", true);
                Oxygen = r.Float("oxygen", 35f, 1f, 95f);
                Fuel = r.Float("fuel", 25f, 1f, 95f);
                Air = r.Float("air", 40f, 5f, 95f);
                Critical = r.Float("critical", 50f, 5f, 95f);
                Lead = r.Float("lead", 120f, 0f, 1200f);
                Priority = r.Priority("priority", 30f);
                SpareOxygen = r.Int("spareoxygen", 3, 0, 50);
                SpareFuel = r.Int("sparefuel", 2, 0, 50);
            }
        }
    }
}
