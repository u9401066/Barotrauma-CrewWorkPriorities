using Barotrauma;
using System;

namespace CrewWorkPriorities
{
    /// <summary>The damage control settings.</summary>
    internal static partial class DamageControl
    {
        /// <summary>&lt;Crisis&gt;: when damage control escalates to a crisis.</summary>
        internal static class Settings
        {
            /// <summary>Crisis: the base fills up within this many seconds at the current inflow.</summary>
            public static float FloodEta = 60f;
            /// <summary>Crisis: this many breaches (or more) per bot that can weld.</summary>
            public static float BreachesPerHand = 3f;

            public static void Load(SectionReader r)
            {
                FloodEta = Math.Max(0f, r.Float("floodeta", 60f));
                BreachesPerHand = Math.Max(1f, r.Float("breachesperhand", 3f));
            }
        }
    }
}
