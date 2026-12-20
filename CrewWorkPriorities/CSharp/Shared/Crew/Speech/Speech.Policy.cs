// 2.22.10 K1 (SPEC-2.22.10 §3.6 "Speech limits", D7): the speech limits in one table. Before, the chatter and report gaps sat
// in Speech.cs (<Speech perbot crew chatter>), the per-bot and per-ship caps and the event hold in Speech.Events.cs
// (<RuntimeFixes botlines shiplines eventhold>), and the crisis rule in Speech.Crisis with a fallback to the 2.22.3 flags.
// Now Policy holds them all and the crisis is the ship mode's alone (Speech.ShipCrisis, App/Wiring.cs; Crew cannot name
// Board's ShipMode). 2.22.10 review (cleanup-3): when the ship mode has no answer (its tick faulted, ShipMode.Live false after
// 3 s) the radio does not read calm: App's ShipCrisis answers from the 2.22.3 flags instead (ShipSignalSource.FlagCrisis:
// in combat, boarded; or Unsettled: sinking, an enemy vessel incident, a dead letter). Same numbers, same defaults, same
// settings keys.
using System;

namespace CrewWorkPriorities
{
    /// <summary>The speech limits' table (2.22.10 §3.6).</summary>
    internal static partial class Speech
    {
        /// <summary>
        /// Every limit the radio follows (D7: chatter is free in calm and limited only in a crisis): the queue's gaps and waits,
        /// the crisis caps and the event hold, and the crisis itself. Read by Speech.cs (the queue) and Speech.Events.cs (the
        /// caps); written only by <see cref="Load"/> (the gaps) and Fixes (the caps).
        /// </summary>
        internal static class Policy
        {
            /// <summary>How long a report waits for its turn at most (seconds).</summary>
            public const double MaxWait = 30.0;
            /// <summary>How long chatter and "fresh" reports wait at most (seconds).</summary>
            public const double FreshWait = 8.0;
            /// <summary>The caps' window (seconds).</summary>
            public const double CapWindow = 60.0;

            /// <summary>&lt;Speech perbot&gt;: seconds between one bot's reports or chatter.</summary>
            public static float BotGap = 6f;
            /// <summary>&lt;Speech crew&gt;: seconds between anyone's reports or chatter.</summary>
            public static float CrewGap = 2f;
            /// <summary>&lt;Speech chatter&gt;: seconds between anyone's chatter.</summary>
            public static float ChatterGap = 30f;

            /// <summary>&lt;RuntimeFixes botlines&gt;: counted lines a minute per bot in a crisis.</summary>
            public static int BotCap => (int)Fixes.BotLines.Value;
            /// <summary>&lt;RuntimeFixes shiplines&gt;: counted lines a minute for the ship in a crisis.</summary>
            public static int ShipCap => (int)Fixes.ShipLines.Value;
            /// <summary>&lt;RuntimeFixes eventhold&gt;: seconds the first speaker owns an event (never negative).</summary>
            public static float EventHold => Math.Max(0f, Fixes.EventHold.Value);
            /// <summary>&lt;RuntimeFixes speechcaps&gt;: the event and cap limits apply at all.</summary>
            public static bool Caps => Fixes.SpeechCaps.On;

            /// <summary>
            /// D7: the radio is in a crisis now, by the ship mode (Combat, Flooding or Abandon, an enemy vessel incident, a Life
            /// or Ship dead letter: ShipModeRules.Crisis). No ship mode (its tick faulted): App answers from the 2.22.3 flags
            /// (combat, boarders, Unsettled), so a fault never silences the crisis limits; Unsettled alone when nothing is wired.
            /// </summary>
            public static bool InCrisis
            {
                get
                {
                    try { return ShipCrisis?.Invoke() ?? (Unsettled?.Invoke() ?? false); }
                    catch (Exception e) { ModLog.Error("Speech.Policy", e); return false; }
                }
            }

            /// <summary>The queue's longest wait for a line (a fresh report or chatter waits less).</summary>
            public static double WaitOf(Talk kind, bool fresh) => fresh || kind == Talk.Chatter ? FreshWait : MaxWait;
        }
    }
}
