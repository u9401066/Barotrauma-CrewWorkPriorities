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
        /// <summary>
        /// A player's console state, apart from opNotes (2.22.6.1 review): the reason last written to the console (its gist,
        /// <see cref="NoteGist"/>) and when, and the reason the operating pass gave last and when.
        /// </summary>
        private struct PlayerNote
        {
            public string Printed;
            public double PrintedAt;
            public string Seen;
            public double SeenAt;
        }

        /// <summary>Each player's console state (at most one line a minute each).</summary>
        private static readonly Dictionary<Character, PlayerNote> playerNotes = new Dictionary<Character, PlayerNote>();
        /// <summary>How often a player's "not operated on" reason may reach the console (seconds).</summary>
        private const double PlayerNoteEvery = 60.0;

        private static void ResetPlayerNotes() => playerNotes.Clear();

        /// <summary>The test harness: the last reason logged for not operating on this patient (null: none; moved here from Surgery.Operate.cs, its 400 lines).</summary>
        internal static string LastOpNote(Character p) => p != null && opNotes.TryGetValue(p, out var why) ? why : null;

        /// <summary>
        /// An awake player lying on (or by) a bed or table with a surgical need the crew can see waits there for surgery (a
        /// bot's wait is its walk job's; a player never has one).
        /// </summary>
        internal static bool PlayerWaits(Character p) =>
            Fixes.SurgeryPlayerGates.On && Patients.IsPlayerPatient(p) && !p.IsIncapacitated && OperablePlayer(p) && InZone(p) &&
            NeedOf(p, null, Examined(p), Settings.SurgeryMode != "off")?.Surgical == true;

        /// <summary>Logged per patient only when the reason changes (hotfix 2.22.6.1: a player's on the console, <see cref="PlayerOpNote"/>; moved here from Surgery.Operate.cs, its 400 lines).</summary>
        internal static void OpNote(Character p, string why)
        {
            if (p == null) { return; }
            // 2.22.6.1 review: a player's console line is decided on every refusal, before the dedupe below (a reason held
            // back by the minute would otherwise never reach the console while it stayed the same).
            bool console = PlayerOpNote(p, why);
            if (opNotes.TryGetValue(p, out var last) && last == why) { return; }
            if (opNotes.Count > 128) { opNotes.Clear(); }
            opNotes[p] = why;
            if (console) { return; }
            Log.Detail(LogArea.Medical, $"[CWP 手術] {p.Name} 不開刀：{why}", Color.LightBlue);
        }

        /// <summary>
        /// A player's reason goes to the console (Key, not Detail) when its gist differs from the one already there and that
        /// one is a minute old: "[CWP 手術] Player1 不開刀：在病床旁，但還沒有 safesurgery". Called on every refusal, before
        /// OpNote's dedupe (2.22.6.1 review), so a reason held back by the minute is written once the minute is up (the pass
        /// repeats it every 10 s), and a reason whose only change is a number (the in-place 「昏迷夠深（0.3，要 0.5）」) is
        /// not written again. True: written now; false: the caller writes its Detail line when the reason changed.
        /// </summary>
        private static bool PlayerOpNote(Character p, string why)
        {
            if (!Fixes.SurgeryPlayerGates.On || !Patients.IsPlayerPatient(p)) { return false; }
            double now = Timing.TotalTime;
            string gist = NoteGist(why);
            playerNotes.TryGetValue(p, out var note);
            note.Seen = gist;
            note.SeenAt = now;
            bool write = note.Printed != gist && (note.Printed == null || now - note.PrintedAt >= PlayerNoteEvery);
            if (write)
            {
                note.Printed = gist;
                note.PrintedAt = now;
            }
            if (!playerNotes.ContainsKey(p) && playerNotes.Count > 64) { playerNotes.Clear(); }
            playerNotes[p] = note;
            if (write) { Log.Key(LogArea.Medical, $"[CWP 手術] {p.Name} 不開刀：{why}", Color.LightBlue); }
            return write;
        }

        /// <summary>The reason without its digits: a changed number is the same reason for the console.</summary>
        private static string NoteGist(string why)
        {
            if (string.IsNullOrEmpty(why)) { return why ?? ""; }
            int i = 0;
            while (i < why.Length && !char.IsDigit(why[i])) { i++; }
            if (i == why.Length) { return why; }
            var b = new System.Text.StringBuilder(why.Length);
            foreach (char ch in why) { if (ch < '0' || ch > '9') { b.Append(ch); } }
            return b.ToString();
        }

        /// <summary>
        /// The live check (手術（玩家）：不開刀的原因有上主控台): a player whose latest reason (given in the last 20 s) is not
        /// the one on the console although the console's is over a minute and a quarter old; null: fine or nothing to say.
        /// </summary>
        internal static string PlayerNoteStale(Character p, double now)
        {
            if (p == null || !playerNotes.TryGetValue(p, out var note) || note.Seen == null) { return null; }
            if (now - note.SeenAt > 20.0 || note.Seen == note.Printed || now - note.PrintedAt < PlayerNoteEvery + 15.0) { return null; }
            return $"{p.Name}：「{note.Seen}」{now - note.SeenAt:0} 秒前給的，主控台還是 {now - note.PrintedAt:0} 秒前的「{note.Printed}」";
        }
    }
}
