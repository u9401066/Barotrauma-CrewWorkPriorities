using Barotrauma;
using Microsoft.Xna.Framework;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Hotfix 2.22.6.1 (H1, &lt;CareFixes playergates&gt;): the operating pass for a player. 2.21.2's &lt;Surgery players&gt; was
    /// never reached (12-18: "lie on the bed, I'll operate" said 15 times, not one "[CWP 手術]" line): the pass skipped every
    /// player (Candidate), waited only for a bot's walk job, and NotOperable refused every player before the exception. Here:
    /// an awake player lying on a bed or table waits there like a bot that walked in, and his reason for not being operated
    /// on reaches the console at most once a minute.
    /// </summary>
    internal static partial class Surgery
    {
        /// <summary>When a player's reason last went to the console (at most once a minute each).</summary>
        private static readonly Dictionary<Character, double> playerNoteAt = new Dictionary<Character, double>();
        /// <summary>How often a player's "not operated on" reason may reach the console (seconds).</summary>
        private const double PlayerNoteEvery = 60.0;

        private static void ResetPlayerNotes() => playerNoteAt.Clear();

        /// <summary>The test harness: the last reason logged for not operating on this patient (null: none; moved here from Surgery.Operate.cs, its 400 lines).</summary>
        internal static string LastOpNote(Character p) => p != null && opNotes.TryGetValue(p, out var why) ? why : null;

        /// <summary>
        /// An awake player lying on (or by) a bed or table with a surgical need the crew can see waits there for surgery (a
        /// bot's wait is its walk job's; a player never has one).
        /// </summary>
        internal static bool PlayerWaits(Character p) =>
            Fixes.SurgeryPlayerGates.On && Patients.IsPlayerPatient(p) && !p.IsIncapacitated && OperablePlayer(p) && InZone(p) &&
            NeedOf(p, null, Examined(p), Settings.SurgeryMode != "off")?.Surgical == true;

        /// <summary>
        /// A player's new reason goes to the console (Key, not Detail) when the last one there is a minute old: "[CWP 手術]
        /// Player1 不開刀：在病床旁，但還沒有 safesurgery". True: written; false: the caller writes its Detail line.
        /// </summary>
        private static bool PlayerOpNote(Character p, string why)
        {
            if (!Fixes.SurgeryPlayerGates.On || !Patients.IsPlayerPatient(p)) { return false; }
            double now = Timing.TotalTime;
            if (playerNoteAt.TryGetValue(p, out double at) && now - at < PlayerNoteEvery) { return false; }
            if (playerNoteAt.Count > 64) { playerNoteAt.Clear(); }
            playerNoteAt[p] = now;
            Log.Key(LogArea.Medical, $"[CWP 手術] {p.Name} 不開刀：{why}", Color.LightBlue);
            return true;
        }
    }
}
