using Barotrauma;
using System;

namespace CrewWorkPriorities
{
    /// <summary>The damage-control dispatch settings.</summary>
    internal static partial class Dispatch
    {
        /// <summary>&lt;Dispatch&gt;: who takes which damage-control job, and how many go for the reactor.</summary>
        internal static class Settings
        {
            /// <summary>
            /// Always true since 2.22.4 (D1): &lt;Dispatch enabled&gt; is retired (the 2.17.1 base-first path is deleted). C0 keeps
            /// the field so the old branches still compile; K4 deletes them, then the field.
            /// </summary>
            public static bool Enabled = true;
            /// <summary>At most this many touch the reactor during damage control (repairs, controls, fuel rods).</summary>
            public static int ReactorHands = 1;
            /// <summary>Hands for switching on the pumps while water comes in and there is power (0: nobody).</summary>
            public static int PumpHands = 1;
            /// <summary>A bot changes jobs only for one this many seconds sooner.</summary>
            public static float Margin = 10f;
            /// <summary>A job is kept at least this many seconds (unless the bot can't do it any more).</summary>
            public static float Hold = 10f;
            /// <summary>Clocks beyond this aren't urgent; those go in the fixed order (hull, fire, power, oxygen, the rest).</summary>
            public static float Horizon = 600f;
            /// <summary>Above 0: damage control also starts when the sub loses its buoyancy or depth, or its dry rooms fill, within this many seconds.</summary>
            public static float Activate = 0f;

            public static void Load(SectionReader r)
            {
                // 2.22.4 C0 (D1, SPEC-2.22.4 §8): the 2.17.1 base-first path is gone; the key is ignored with one warning.
                Enabled = true;
                r.Retire("enabled");
                ReactorHands = r.Int("reactorhands", 1, 1, 3);
                PumpHands = r.Int("pumphands", 1, 0, 2);
                Margin = r.Float("margin", 10f, 0f, 60f);
                Hold = r.Float("hold", 10f, 0f, 60f);
                Horizon = r.Float("horizon", 600f, 60f, 3600f);
                Activate = r.Float("activate", 0f, 0f, 600f);
            }
        }

        /// <summary>The clocks say damage control should start (only with <see cref="Settings.Activate"/> above 0).</summary>
        internal static bool Activates =>
            Settings.Enabled && Settings.Activate > 0f &&
            Math.Min(DamageControl.HullClock, DamageControl.FloodClock) < Settings.Activate;
    }
}
