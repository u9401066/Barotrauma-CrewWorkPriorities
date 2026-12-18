// contract 2.22.4 C0 (SPEC-2.22.4 §3.2, §4.3). Owner after fan-out: K2 (one Tracked&lt;BotState, BotEvent&gt; run per managed
// bot, the signals from MemberRow and the leases, Roster.WhyNot asking Blocks when <MachineFixes botmachine> is on, the shadow
// disagreements "[CWP 名冊] 狀態機與舊判斷不一致"). C0 is inert: every bot is Free and nothing is blocked.
using Barotrauma;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The bots' state machine (L3, 2.22.4 §3.2): the Down/Ordered/Reflex/Unfit part of "is this bot free", stepped once a
    /// second right after the roster's refresh (phase 5), never looser than the old checks (BotMachine.Blocks).
    /// </summary>
    internal static class BotStates
    {
        /// <summary>The bot's state (Free when it has no run).</summary>
        public static BotState Of(Character bot) => BotState.Free;

        /// <summary>
        /// The state blocks <paramref name="bot"/> for <paramref name="need"/> (its AllowOrdered flag, its Unfit claim), with the
        /// reason in Traditional Chinese. C0: never.
        /// </summary>
        public static bool Blocks(Character bot, in FreeNeed need, out string why)
        {
            why = null;
            return false;
        }

        /// <summary>Once a second after Roster.Refresh: begins, steps and ends the runs. C0: nothing.</summary>
        public static void Tick(double now)
        {
        }

        /// <summary>The round's disagreements between the machine and the old checks (the shadow count).</summary>
        public static int Disagreements { get; private set; }

        /// <summary>The module: its round reset.</summary>
        internal static Module Register() => new Module("船員狀態機")
        {
            Reset = Reset,
        };

        /// <summary>Round start: forgets the counts.</summary>
        private static void Reset() => Disagreements = 0;
    }
}
