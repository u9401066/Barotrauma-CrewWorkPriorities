namespace CrewWorkPriorities
{
    /// <summary>The settings of the machine upkeep at home.</summary>
    internal static partial class Refuel
    {
        /// <summary>
        /// &lt;Refuel&gt;: keep home's refuelable machines running (the station's, and the sub's when its air is at stake),
        /// warn about airless station rooms. Replaces 2.20.5's &lt;HomePort&gt; (read by <see cref="LegacySettings"/>).
        /// </summary>
        internal static class Settings
        {
            public static bool Enabled = true;
            /// <summary>The own station's machines are looked after (life tier: docked, or crew inside). Off with &lt;HomePort enabled="false"&gt;.</summary>
            public static bool Station = true;
            /// <summary>The sub's machines: off, only while the swap is life-critical (default), or all.</summary>
            public static SubRefuel Sub = SubRefuel.Critical;
            /// <summary>An oxygen source in a machine is swapped below this (%). The DLC's dispenser gives full air only from 50.</summary>
            public static float Oxygen = 35f;
            /// <summary>Any other fuel (an ethanol generator's bottle) is swapped below this (%).</summary>
            public static float Fuel = 25f;
            /// <summary>A room with people in it, or next to one, below this (%): the oxygen swap becomes life-critical.</summary>
            public static float Critical = 50f;
            /// <summary>Life-critical too when, with people in the place, the oxygen source runs out within this many seconds.</summary>
            public static float Lead = 120f;
            /// <summary>The upkeep's work priority while nobody's air is at stake (a chore, like recharging).</summary>
            public static float Priority = 30f;
            /// <summary>A station room with people in it below this much oxygen (%) is said on the radio once.</summary>
            public static float AirWarn = 40f;

            /// <summary>Reads &lt;Refuel&gt; (a missing attribute is its default; the legacy &lt;HomePort&gt; is read after it and fills in only what &lt;Refuel&gt; doesn't set).</summary>
            public static void Load(SectionReader r)
            {
                Enabled = r.Bool("enabled", true);
                Station = r.Bool("station", true);
                Sub = r.Choice("sub", "critical", "off", "critical", "all") switch
                {
                    "off" => SubRefuel.Off,
                    "all" => SubRefuel.All,
                    _ => SubRefuel.Critical
                };
                Oxygen = r.Float("oxygen", 35f, 1f, 95f);
                Fuel = r.Float("fuel", 25f, 1f, 95f);
                Critical = r.Float("critical", 50f, 5f, 95f);
                Lead = r.Float("lead", 120f, 0f, 1200f);
                Priority = r.Priority("priority", 30f);
                AirWarn = r.Float("airwarn", 40f, 5f, 95f);
            }
        }
    }
}
