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
            /// <summary>
            /// An oxygen source in a machine is swapped below this (%). The DLC's dispenser gives full air only from 50
            /// (2.20.7: the default went from 35 to 50, the last third of a tank gave a third of the air).
            /// </summary>
            public static float Oxygen = 50f;
            /// <summary>
            /// Any other fuel (an ethanol generator's bottle) is swapped below this (%) while its burn isn't measured yet;
            /// with a measured burn it goes by <see cref="FuelLead"/> (2.20.7: default 5, was 25).
            /// </summary>
            public static float Fuel = 5f;
            /// <summary>
            /// 2.20.7: fuel nothing refills (ethanol) is swapped only when it would run out within this many seconds (about
            /// 9 % of a generator's bottle: time to fetch a bottle and walk over), so a bottle is burnt to the end, not taken out at a quarter. 0: the old rule,
            /// below <see cref="Fuel"/> only.
            /// </summary>
            public static float FuelLead = 90f;
            /// <summary>A room with people in it, or next to one, below this (%): the oxygen swap becomes life-critical.</summary>
            public static float Critical = 50f;
            /// <summary>Life-critical too when, with people in the place, the oxygen source runs out within this many seconds.</summary>
            public static float Lead = 120f;
            /// <summary>The upkeep's work priority while nobody's air is at stake (a chore, like recharging).</summary>
            public static float Priority = 30f;
            /// <summary>A station room with people in it below this much oxygen (%) is said on the radio once.</summary>
            public static float AirWarn = 40f;
            /// <summary>
            /// 2.20.7, leaving home: the station's oxygen machines are topped up to at least this (%) while docked and a
            /// bot is idle, and on the departure recall, so the saved station has air until the next visit. 0: off.
            /// </summary>
            public static float LeaveOxygen = 60f;
            /// <summary>The same for its other fuel (an ethanol generator), at least this (%). 0: off.</summary>
            public static float LeaveFuel = 50f;
            /// <summary>The top-up's priority while docked (only an idle bot takes it); the recall's is life-critical for the bots still in the station.</summary>
            public static float TopUpPriority = 16f;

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
                Oxygen = r.Float("oxygen", 50f, 1f, 95f);
                Fuel = r.Float("fuel", 5f, 1f, 95f);
                FuelLead = r.Float("fuellead", 90f, 0f, 1200f);
                Critical = r.Float("critical", 50f, 5f, 95f);
                Lead = r.Float("lead", 120f, 0f, 1200f);
                Priority = r.Priority("priority", 30f);
                AirWarn = r.Float("airwarn", 40f, 5f, 95f);
                LeaveOxygen = r.Float("leaveoxygen", 60f, 0f, 95f);
                LeaveFuel = r.Float("leavefuel", 50f, 0f, 95f);
                TopUpPriority = r.Priority("topuppriority", 16f);
            }
        }
    }
}
