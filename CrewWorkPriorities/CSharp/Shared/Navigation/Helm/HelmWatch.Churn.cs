// 2.22.2 (K2, SPEC-2.22.2-ADDENDUM §22). The helm's hand-overs counted: every change of helmsman, and whether the one
// before had to go (down, an order, unfit, or the ship's own need: the helm out of reach or a crisis). A change that wasn't
// forced within a minute of the last one is a red monitor line (the 12-17 round's four changes in 22 s); the round report
// says "掌舵：換手 N 次（不得已 a：…）".
using Barotrauma;
using System;

namespace CrewWorkPriorities
{
    /// <summary>The helm's hand-overs (2.22.2 §22).</summary>
    internal static partial class HelmWatch
    {
        /// <summary>Why the last helmsman went.</summary>
        private enum HandOver : byte
        {
            /// <summary>Not forced (the board gave the helm to another, the helm not needed any more).</summary>
            None,
            /// <summary>The helmsman went down (unconscious, dead, unable to act).</summary>
            Down,
            /// <summary>An order: to the helmsman, to another bot at the helm, or a player took the helm.</summary>
            Order,
            /// <summary>The helmsman is badly hurt (treated first).</summary>
            Unfit,
            /// <summary>The ship's own need: the helm out of reach, or a crisis that needs every hand.</summary>
            Other,
        }

        /// <summary>A change of helmsman not forced within this many seconds of the last change is a monitor line.</summary>
        private const double ChurnWindow = 60;

        /// <summary>The last helmsman made (0: none yet this round) and when the helmsman last changed.</summary>
        private static ref int lastHelmsman => ref Mine.lastHelmsman;
        private static ref double lastChange => ref Mine.lastChange;
        /// <summary>Why the current or last helmsman went (consumed by the next change).</summary>
        private static ref HandOver lastCause => ref Mine.lastCause;
        /// <summary>Changes this round, and the forced ones by cause.</summary>
        private static ref int changes => ref Mine.changes;
        private static ref int byDown => ref Mine.byDown;
        private static ref int byOrder => ref Mine.byOrder;
        private static ref int byUnfit => ref Mine.byUnfit;
        private static ref int byOther => ref Mine.byOther;
        /// <summary>Changes not forced within <see cref="ChurnWindow"/> of the one before (the monitor's count).</summary>
        internal static int QuickChanges { get => Mine.QuickChanges; private set => Mine.QuickChanges = value; }

        /// <summary>Notes why the helmsman is about to go (the first cause given before the next change counts).</summary>
        private static void Forced(HandOver cause)
        {
            if (helmsman != null && lastCause == HandOver.None) { lastCause = cause; }
        }

        /// <summary>A helmsman is made (<see cref="Man"/>): counts a change from the last one, with its cause; the monitor.</summary>
        private static void Changed(Character bot, double now)
        {
            if (bot == null) { return; }
            var cause = lastCause;
            lastCause = HandOver.None;
            int before = lastHelmsman;
            lastHelmsman = bot.ID;
            if (before == 0 || before == bot.ID) { return; }
            changes++;
            switch (cause)
            {
                case HandOver.Down: byDown++; break;
                case HandOver.Order: byOrder++; break;
                case HandOver.Unfit: byUnfit++; break;
                case HandOver.Other: byOther++; break;
            }
            double since = now - lastChange;
            lastChange = now;
            if (cause != HandOver.None || since >= ChurnWindow) { return; }
            QuickChanges++;
            Log.Problem(LogArea.Movement, $"[CWP 掌舵] 換手太快：{Journal.NameOf(before)} → {bot.Name}，距上次換手 {since:0} 秒，不是因為倒下、命令或不適");
        }

        /// <summary>The round's words: "掌舵：換手 N 次（不得已 a：倒下 x、命令 y、不適 z、船的需要 w）" ("" with no change).</summary>
        internal static string ChurnSummary()
        {
            if (changes == 0) { return ""; }
            int forced = byDown + byOrder + byUnfit + byOther;
            return $"掌舵：換手 {changes} 次（不得已 {forced}：倒下 {byDown}、命令 {byOrder}、不適 {byUnfit}、船的需要 {byOther}）{(QuickChanges > 0 ? $"｜一分鐘內沒理由換手 {QuickChanges} 次" : "")}";
        }

        /// <summary>Changes this round and the unforced ones within a minute (the live check).</summary>
        internal static (int Changes, int Quick) Churn => (changes, QuickChanges);

        /// <summary>Round start.</summary>
        private static void ResetChurn()
        {
            lastHelmsman = 0;
            lastChange = double.NegativeInfinity;
            lastCause = HandOver.None;
            changes = byDown = byOrder = byUnfit = byOther = 0;
            QuickChanges = 0;
        }
    }
}
