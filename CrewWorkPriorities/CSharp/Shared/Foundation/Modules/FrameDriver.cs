// contract 2.22.4 C0 (SPEC-2.22.4 §3.6, §4.3). Owner after fan-out: K1 (the phase clock, the spread jobs under the frame cap,
// Alive, the lazy fallback count). Called from the plugin's existing LuaCs "think" hook (no Harmony patch; Ref R7, R36).
// C0 is inert: Frame does nothing and Alive is false, so WorldState.Refresh keeps the 2.22.3 lazy chain.
namespace CrewWorkPriorities
{
    /// <summary>
    /// The frame driver (2.22.4 §3.6): once per engine frame (the "think" hook), runs at most one of the eight
    /// <see cref="Phases"/> of the second (phase k at k/8 s), then the <see cref="Spread"/> jobs while the frame's CWP time is
    /// under &lt;RuntimeFixes framecap&gt;.
    /// </summary>
    internal static class FrameDriver
    {
        /// <summary>One engine frame (the think hook, authority only). C0: nothing.</summary>
        public static void Frame()
        {
        }

        /// <summary>A frame ran within the last 2 s (while true and &lt;RuntimeFixes slicer&gt; is on, WorldState.Refresh returns at once).</summary>
        public static bool Alive => false;

        /// <summary>This round's runs of the old lazy chain while the slicer was on (the driver was not alive).</summary>
        public static int LazyRuns { get; private set; }

        /// <summary>Round start: forgets the counts (K1 connects it to a module reset).</summary>
        internal static void Reset() => LazyRuns = 0;
    }
}
