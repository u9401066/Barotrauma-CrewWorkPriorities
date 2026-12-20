// contract 2.22.8 C0 (SPEC-2.22.8 §3.2, §3.4, §4.1, D-8.4, D-8.6). Owner after fan-out: K2 (DoorJob). Pick and Hold are
// complete in C0 (they are the spec's rules, nothing reads them before K2); the signatures are frozen. Pure: BCL and this
// mod's Domain types only, no game type, the time is a parameter.
using System;

namespace CrewWorkPriorities
{
    /// <summary>Who really moved a door (2.22.8 §3.4, DoorTouch): the reopen hold and the player-touch rule read it.</summary>
    internal enum DoorSource : byte
    {
        /// <summary>Nothing found upstream (the safe side: treated as a player's move, 45 s).</summary>
        Unknown = 0,
        /// <summary>A human player (a press, a switch or the door itself).</summary>
        Player,
        /// <summary>A bot, CWP's own write (DoorGate) or a bot's press.</summary>
        Bot,
        /// <summary>A motion sensor, a timer or another automation with no press behind it.</summary>
        Automation,
    }

    /// <summary>
    /// The door rules on plain values (2.22.8 §3.2, §3.4): which of a door's intents wins, and how long a door someone
    /// else moved is left alone, by who moved it.
    /// </summary>
    internal static class DoorRules
    {
        /// <summary>A door a bot or an automation moved may be moved back after this many seconds (2.22.3 DroppedCooldown, D-8.6).</summary>
        public const double BotHold = 5.0;
        /// <summary>A door a player (or nobody known) moved is left alone this long (2.22.3 ReopenCooldown, D-8.6).</summary>
        public const double PlayerHold = 45.0;
        /// <summary>No Job write at all on a door a player moved within this many seconds (PressureDoors' TouchSeconds, D-8.28).</summary>
        public const double TouchSeconds = 10.0;

        /// <summary>
        /// The player-touch rule's source (D-8.28 with D-8.6's safe side; recheck 2 r2b-1): a player, or nobody found upstream
        /// (a delayed or sender-dropping circuit behind a player's button) is treated as one.
        /// </summary>
        public static bool PlayerLike(DoorSource source) => source is DoorSource.Player or DoorSource.Unknown;

        /// <summary>
        /// The winning intent (§3.2): the highest layer (Life, then Ship, then Rest), then the most lives; a tie of layer and
        /// lives between an open and a close → Close (the safe side for water and fire, D-8.4, APPROX A-8.6); a tie of the same
        /// want → the earliest published. Empty intents are skipped; none left → an empty intent.
        /// </summary>
        public static DoorIntent Pick(ReadOnlySpan<DoorIntent> intents)
        {
            int best = -1;
            for (int i = 0; i < intents.Length; i++)
            {
                var c = intents[i];
                if (c.IsEmpty) { continue; }
                if (best < 0 || Beats(in c, in intents[best])) { best = i; }
            }
            return best < 0 ? default : intents[best];
        }

        /// <summary>Intent <paramref name="a"/> beats <paramref name="b"/> (the order of <see cref="Pick"/>).</summary>
        private static bool Beats(in DoorIntent a, in DoorIntent b)
        {
            if (a.Layer != b.Layer) { return a.Layer < b.Layer; }
            if (a.Lives != b.Lives) { return a.Lives > b.Lives; }
            if (a.Want != b.Want) { return a.Want == DoorWant.Close; }
            return a.At < b.At;
        }

        /// <summary>
        /// The 2.22.3 reopen rule by the real source (§3.4, D-8.6): true while a door that <paramref name="source"/> moved at
        /// <paramref name="since"/> is still to be left alone at <paramref name="now"/> (a bot or an automation: 5 s; a player or
        /// an unknown source: 45 s). NaN <paramref name="since"/> (never moved): false.
        /// </summary>
        public static bool Hold(DoorSource source, double since, double now)
        {
            if (double.IsNaN(since)) { return false; }
            double hold = source is DoorSource.Bot or DoorSource.Automation ? BotHold : PlayerHold;
            return now - since < hold;
        }
    }
}
