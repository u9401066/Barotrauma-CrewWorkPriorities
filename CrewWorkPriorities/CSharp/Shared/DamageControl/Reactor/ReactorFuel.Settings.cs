using Barotrauma;

namespace CrewWorkPriorities
{
    /// <summary>The reactor fuel settings.</summary>
    internal static partial class ReactorFuel
    {
        /// <summary>&lt;ReactorFuel&gt;: swap a worn fuel rod before it runs out, take out what's too much.</summary>
        internal static class Settings
        {
            public static bool Enabled = true;
            /// <summary>The weakest rod is swapped at this much left (%). At 10 % and below it can still be recycled.</summary>
            public static float Low = 10f;
            /// <summary>Or when, at the current burn rate, it would run out within this many seconds.</summary>
            public static float Lead = 75f;
            /// <summary>A rod aboard with at least this much left (%) is worth loading.</summary>
            public static float Fresh = 50f;
            /// <summary>Overheating with more fuel than the load needs: take the surplus rods out.</summary>
            public static bool Relieve = true;
            /// <summary>Automatic control keeps the heat steady when rods are added, taken out or burn out.</summary>
            public static bool Balance = true;

            public static void Load(SectionReader r)
            {
                Enabled = r.Bool("enabled", true);
                Low = r.Float("low", 10f, 1f, 50f);
                Lead = r.Float("lead", 75f, 0f, 600f);
                Fresh = r.Float("fresh", 50f, 10f, 100f);
                Relieve = r.Bool("relieve", true);
                Balance = r.Bool("balance", true);
            }
        }
    }
}
