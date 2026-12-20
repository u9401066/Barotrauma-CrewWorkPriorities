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
            /// <summary>At most this many touch the reactor during damage control (repairs, controls, fuel rods).</summary>
            public static int ReactorHands = 1;
            /// <summary>Hands for switching on the pumps while water comes in and there is power (0: nobody).</summary>
            public static int PumpHands = 1;
            /// <summary>A job is kept at least this many seconds (unless the bot can't do it any more).</summary>
            public static float Hold = 10f;
            /// <summary>Clocks beyond this aren't urgent; those go in the fixed order (hull, fire, power, oxygen, the rest).</summary>
            public static float Horizon = 600f;
            /// <summary>Above 0: damage control also starts when the sub loses its buoyancy or depth, or its dry rooms fill, within this many seconds.</summary>
            public static float Activate = 0f;

            public static void Load(SectionReader r)
            {
                // 2.22.10 C0 (D-10.23, SPEC-2.22.10 §8.3): enabled (retired in 2.22.4 with the 2.17.1 path) left the retire list;
                // an old file that still sets it gets the generic unknown-attribute warning.
                ReactorHands = r.Int("reactorhands", 1, 1, 3);
                PumpHands = r.Int("pumphands", 1, 0, 2);
                // 2.22.9 review (settings-3, governance-11, experience-8): margin fed only the deleted P1/P2 pick (D-9.1); retired
                // with one warning instead of a visible setting that does nothing.
                r.RetireWith("margin", "設定 Dispatch.margin 已退休（2.22.9 刪除了用它的舊損管派工，沒有作用，可以從設定檔刪掉）");
                Hold = r.Float("hold", 10f, 0f, 60f);
                Horizon = r.Float("horizon", 600f, 60f, 3600f);
                Activate = r.Float("activate", 0f, 0f, 600f);
            }
        }

        /// <summary>The clocks say damage control should start (only with <see cref="Settings.Activate"/> above 0).</summary>
        internal static bool Activates =>
            Settings.Activate > 0f &&
            Math.Min(DamageControl.HullClock, DamageControl.FloodClock) < Settings.Activate;
    }
}
