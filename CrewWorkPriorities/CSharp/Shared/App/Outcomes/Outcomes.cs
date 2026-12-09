// contract 2.21.1 (base commit). Owner after fan-out: Q1 audit & observability. The base only connects the three calls (the
// round start and end hooks in CrewWorkPrioritiesPlugin, the 1 Hz tick after WorkBoard.Compute in Wiring); Q1 fills them
// in this folder (Outcomes.Round.cs, Outcomes.Clocks.cs, Outcomes.Losses.cs …).
namespace CrewWorkPriorities
{
    /// <summary>
    /// 結果監看 (2.21.1, P1): the round's opening line (version, sub, bots and players, every switch) and its closing report
    /// ("[CWP 回合]" lines and the ASCII "[CWP RESULT] v=… lc_fail=… lost=… exc=… perf_max=…"), the clock-without-a-holder
    /// monitor (1e) and the outcome audit (1f: losses, casualties, orders not followed, duplicated work). Read-only: it
    /// never changes what a bot does; every line names the mechanism that acted (<see cref="Audit.Mechanism"/>).
    /// </summary>
    internal static partial class Outcomes
    {
        /// <summary>The module: its round reset (Q1).</summary>
        internal static Module Register() => new Module("結果監看")
        {
            Reset = Reset,
        };

        /// <summary>Once a second, after the work board's tick (Wiring: WorldState.Refreshed): the monitors (1e, 1f). Base: nothing.</summary>
        public static void Tick() { }

        /// <summary>The round started (after every module's reset): the opening line. Base: nothing.</summary>
        public static void RoundStarted() { }

        /// <summary>The round ended (LuaCs "roundEnd", before the game clears the round): the closing report. Base: nothing.</summary>
        public static void RoundEnded() { }

        /// <summary>Round start: forgets the monitors' memory (Q1).</summary>
        private static void Reset() { }
    }
}
