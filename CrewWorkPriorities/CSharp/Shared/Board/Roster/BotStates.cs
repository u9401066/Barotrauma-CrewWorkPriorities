// contract 2.22.4 C0 (SPEC-2.22.4 §3.2, §4.3). Owner after fan-out: K2. 2.22.4 K2: one Tracked<BotState, BotEvent> run per
// managed bot, begun when the roster first sees it and ended when it dies or leaves; stepped once a second right after
// Roster.Refresh (phase 5) from the same sources the roster's rows read (Roster.Ordered/Unfit/InReflex, the leases, where it
// is). Roster.WhyNot asks Blocks for the Down/Ordered/Unfit/Reflex part when <MachineFixes botmachine> is on: the signals
// now first, in the 2.21.0 order and words, then the state (never looser than the old checks, stricter only by a dwell and
// the one-second tick). The shadow comparison "[CWP 名冊] 狀態機與舊判斷不一致" runs in both settings (BotStates.Tick.cs).
using Barotrauma;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The bots' state machine (L3, 2.22.4 §3.2): the Down/Ordered/Reflex/Unfit part of "is this bot free", stepped once a
    /// second right after the roster's refresh (phase 5), never looser than the old checks (BotMachine.Blocks).
    /// </summary>
    internal static partial class BotStates
    {
        /// <summary>A run not stepped for this long is not trusted (the board stopped ticking): the bot counts as Free for the state part.</summary>
        private const double FreshFor = 2.5;

        /// <summary>The 2.21.0 words of the signal checks (Roster.WhyNot's own, kept so the journals read as before).</summary>
        private const string OrderedNow = "玩家命令", UnfitNow = "受傷或不適合值勤", ReflexNow = "正在逃生";
        /// <summary>The words of a block by the state alone (its dwell after the signal ended, or the tick's second).</summary>
        private const string DownHeld = "剛倒地起來", ReflexHeld = "剛逃生完，還在等候", OrderedHeld = "剛照完玩家命令，還在等候", UnfitHeld = "還在休養";

        /// <summary>
        /// 2.22.6.1 (R1, selfcheck-5): the words are a state's dwell (after the signal ended), which the old checks can't see,
        /// so the roster's comparison with them explains the difference as the state machine's wait.
        /// </summary>
        internal static bool IsDwellWords(string why) => why == DownHeld || why == ReflexHeld || why == OrderedHeld || why == UnfitHeld;

        /// <summary>One bot's last tick: its signals, when, and whether its verdict disagreed with the old checks then.</summary>
        private struct Seen
        {
            /// <summary>The signals read at the tick.</summary>
            public BotSignals Signals;
            /// <summary>Game seconds of the tick.</summary>
            public double At;
            /// <summary>The machine and the old checks disagreed at that tick.</summary>
            public bool Disagreeing;
        }

        /// <summary>The tracked runs (built on first use: registers with MachineWatch once; its horizons are counted, not alarmed).</summary>
        private static Tracked<BotState, BotEvent> machine;
        /// <summary>Each tracked bot's last tick, by entity id.</summary>
        private static readonly Dictionary<int, Seen> seen = new Dictionary<int, Seen>();

        /// <summary>The tracked machine (the live check and the round line read it).</summary>
        internal static Tracked<BotState, BotEvent> Machine => machine ??= new Tracked<BotState, BotEvent>(BotMachine.Spec(), Journal.Roster)
        {
            Alarms = false,
            Check = Invariant,
        };

        /// <summary>The bot's state (Free when it has no run, or its run wasn't stepped in the last 2.5 s).</summary>
        public static BotState Of(Character bot)
        {
            if (bot == null || machine == null || !seen.TryGetValue(bot.ID, out var last) || Timing.TotalTime - last.At > FreshFor) { return BotState.Free; }
            return machine.TryGet(bot.ID, out var run) ? run.State : BotState.Free;
        }

        /// <summary>The bot has a run (the live check: every managed bot of a fresh roster has one).</summary>
        internal static bool Has(Character bot) => bot != null && machine != null && machine.Has(bot.ID);

        /// <summary>The signals the bot's last tick read and when (false: none this round).</summary>
        internal static bool LastTick(Character bot, out BotSignals signals, out double at)
        {
            if (bot != null && seen.TryGetValue(bot.ID, out var last))
            {
                signals = last.Signals;
                at = last.At;
                return true;
            }
            signals = default;
            at = double.NegativeInfinity;
            return false;
        }

        /// <summary>
        /// The state blocks <paramref name="bot"/> for <paramref name="need"/> (its AllowOrdered flag, its Unfit and Escape
        /// claims), with the reason in Traditional Chinese. The signals now come first, in Roster.WhyNot's 2.21.0 order and
        /// words (a player's order, unfit, escaping), so the answer is never looser than the old checks; then the state: Down
        /// always (the second after a bot gets up), Reflex for an Escape need, PlayerOrdered unless the need allows ordered
        /// bots, OffDuty for an Unfit need (BotMachine.Blocks). No allocation.
        /// </summary>
        public static bool Blocks(Character bot, in FreeNeed need, out string why)
        {
            why = null;
            if (bot == null) { return false; }
            bool allowOrdered = (need.Flags & FreeFlags.AllowOrdered) != 0;
            bool unfitClaim = (need.Claims & FreeClaims.Unfit) != 0;
            bool escapeClaim = (need.Claims & FreeClaims.Escape) != 0;
            var manager = (bot.AIController as HumanAIController)?.ObjectiveManager;
            if (!allowOrdered && manager != null && Roster.Ordered(manager)) { why = OrderedNow; return true; }
            if (unfitClaim && Roster.Unfit(bot)) { why = UnfitNow; return true; }
            if (escapeClaim && Roster.InReflex(bot)) { why = ReflexNow; return true; }
            return StateBlocks(Of(bot), allowOrdered, unfitClaim, escapeClaim, out why);
        }

        /// <summary>The state part of <see cref="Blocks"/>: a Reflex state blocks only an Escape need (as the old reflex check did).</summary>
        private static bool StateBlocks(BotState state, bool allowOrdered, bool unfitClaim, bool escapeClaim, out string why)
        {
            why = null;
            if (state == BotState.Reflex && !escapeClaim) { return false; }
            if (!BotMachine.Blocks(state, default, allowOrdered, !unfitClaim, out _)) { return false; }
            why = state switch
            {
                BotState.Down => DownHeld,
                BotState.Reflex => ReflexHeld,
                BotState.PlayerOrdered => OrderedHeld,
                _ => UnfitHeld,
            };
            return true;
        }

        /// <summary>
        /// The invariants at a change (§3.8): → Working needs a live lease of the bot; → Free by an event needs no player order
        /// now (a Reflex or OffDuty timeout goes to Free and is derived again in the same tick, so it is not held to it).
        /// </summary>
        private static string Invariant(int key, BotState from, BotState to)
        {
            if (to != BotState.Working && to != BotState.Free) { return null; }
            var bot = key > 0 && key <= ushort.MaxValue ? Entity.FindEntityByID((ushort)key) as Character : null;
            if (bot == null || bot.Removed) { return null; }
            if (to == BotState.Working) { return Leases.CurrentOf(bot) == null && Leases.TetherOf(bot) == null ? $"船員 {bot.Name} → 工作中，但沒有租約" : null; }
            if (Machine.TimingOut) { return null; }
            var manager = (bot.AIController as HumanAIController)?.ObjectiveManager;
            return manager != null && Roster.Ordered(manager) ? $"船員 {bot.Name} → 有空，但玩家命令還在" : null;
        }

        /// <summary>The module: its round reset.</summary>
        internal static Module Register() => new Module("船員狀態機")
        {
            Reset = Reset,
        };

        /// <summary>Round start: forgets the runs' extras and the counts (the runs themselves are forgotten by MachineWatch.ResetAll).</summary>
        private static void Reset()
        {
            if (machine != null)
            {
                foreach (var key in seen.Keys) { machine.End(key); }
            }
            seen.Clear();
            ResetCounts();
        }
    }
}
