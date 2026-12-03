namespace CrewWorkPriorities
{
    /// <summary>Whether the reactor's controls do anything (a run-up they don't help is left to the blast).</summary>
    internal static partial class Meltdown
    {
        /// <summary>Someone (or the automatic control) at the controls this long without the fission or the temperature coming down: it doesn't work.</summary>
        internal const double StallTime = 3.0;
        private const float StallRate = 0.5f;

        /// <summary>
        /// Who runs the reactor (a bot operating it, or the automatic control) and whether that gets the fission rate or
        /// the temperature down by <see cref="StallRate"/> a second over <see cref="StallTime"/>. A player at the controls
        /// isn't judged: reading the panel or trying the turbine first says nothing about the controls (2.18.0 review: a
        /// player looking at it for 3 s left a reactor that could be saved to the blast). Someone else taking over starts
        /// a new look; it only stops counting as stalled once something brings them down again. Checked by cwp:selftest.
        /// </summary>
        internal sealed class StallWatch
        {
            private object by;
            private double markAt = double.NaN;
            private float markFission, markTemperature;

            /// <summary>Whoever ran it for <see cref="StallTime"/> got nothing down.</summary>
            public bool Stalled { get; private set; }

            /// <summary>The look that ended last (for the log): its length, and the fission rate and temperature it started with.</summary>
            public float Span { get; private set; }
            public float FromFission { get; private set; }
            public float FromTemperature { get; private set; }

            /// <summary>
            /// Every half second: <paramref name="runner"/> is who runs it now (equal for the same one; null for nobody or
            /// a player). True when <see cref="Stalled"/> just changed.
            /// </summary>
            public bool Observe(object runner, float fission, float temperature, double now)
            {
                if (!Equals(runner, by))
                {
                    by = runner;
                    markAt = double.NaN;
                }
                if (runner == null) { return false; }
                bool changed = false;
                if (!double.IsNaN(markAt) && now - markAt >= StallTime)
                {
                    Span = (float)(now - markAt);
                    FromFission = markFission;
                    FromTemperature = markTemperature;
                    bool stuck = markFission - fission < StallRate * Span && markTemperature - temperature < StallRate * Span;
                    changed = stuck != Stalled;
                    Stalled = stuck;
                    markAt = double.NaN;
                }
                if (double.IsNaN(markAt))
                {
                    markAt = now;
                    markFission = fission;
                    markTemperature = temperature;
                }
                return changed;
            }
        }
    }
}
