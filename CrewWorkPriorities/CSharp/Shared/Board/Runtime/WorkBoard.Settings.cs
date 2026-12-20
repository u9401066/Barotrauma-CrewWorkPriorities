// contract 2.21.0 (base commit, revision 2), filled by WP2 core-runtime: <Board> with the defaults of IMPL.md section 7
// (a missing element or attribute keeps them; mode="off" is 2.20.7).
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>The board's settings.</summary>
    internal static partial class WorkBoard
    {
        /// <summary>&lt;Board&gt;: the crew work board's mode, its kinds and its radio line.</summary>
        internal static class Settings
        {
            /// <summary>"on", "shadow" or "off" (off: vanilla for every board kind, 2.22.9 D1).</summary>
            public static BoardMode Mode = BoardMode.On;
            /// <summary>The kinds the board decides (kinds="…"; "suit" = suitup and stowsuit). Default (attribute absent): all of 2.21.0.</summary>
            public static readonly HashSet<WorkKind> Kinds = new HashSet<WorkKind>(WorkKinds.Granted);
            /// <summary>Kinds only computed and logged even when the mode is on (shadow="…").</summary>
            public static readonly HashSet<WorkKind> Shadow = new HashSet<WorkKind>();
            /// <summary>
            /// 2.20 claims (fire teams, duties, doors, errands) registered as leases with heartbeats. 2.22.9 (C0, SPEC-2.22.9 §3.1):
            /// always; &lt;Board claims&gt; is retired (noted once, never read) and K1 deletes the field with Listed()'s gate.
            /// </summary>
            public const bool Claims = true;
            /// <summary>The players' observed damage-control work (a welder, the reactor) counted by the dispatch (players="true"; WP3 reads it).</summary>
            public static bool Players = true;
            /// <summary>The backlog line on the radio ("人手不足！…"; backlog="true").</summary>
            public static bool Backlog = true;
            /// <summary>Seconds between two backlog lines at least (backloggap, 10..300).</summary>
            public static float BacklogGap = 30f;
            /// <summary>Crews of at most this many bots use the sequence search and park-and-resume (smallcrew, 1..16).</summary>
            public static int SmallCrew = 6;
            /// <summary>Exceptions in a row before the board goes to shadow for the round (strikes, 1..10).</summary>
            public static int Strikes = 3;
            /// <summary>Journal lines in the console: "changes" (grants, ends, declines, backlog), "all" (every tick's notes) or "off".</summary>
            public static string Log = "changes";

            /// <summary>Reads &lt;Board&gt; (missing element or attribute: the defaults above; unknown kind words are warnings).</summary>
            public static void Load(SectionReader r)
            {
                string mode = r.Choice("mode", "on", "on", "shadow", "off");
                Mode = mode == "off" ? BoardMode.Off : mode == "shadow" ? BoardMode.Shadow : BoardMode.On;
                ReadKinds(r, "kinds", Kinds, WorkKinds.Granted);
                ReadKinds(r, "shadow", Shadow, null);
                r.RetireQuiet(Fixes.RetiredIn("Board"));
                Players = r.Bool("players", true);
                // The dispatch reads the roster's switch; a reload during a legacy round is put back to 2.20.7 by
                // BoardKinds.SettingsReloaded, which keeps this file value for the next round.
                PlayerWatch.CountsInDamageControl = Players;
                Backlog = r.Bool("backlog", true);
                BacklogGap = r.Float("backloggap", 30f, 10f, 300f);
                SmallCrew = r.Int("smallcrew", 6, 1, 16);
                Strikes = r.Int("strikes", 3, 1, 10);
                Log = r.Choice("log", "changes", "changes", "all", "off");
            }

            /// <summary>Reads a list of kind words into <paramref name="into"/>; absent: <paramref name="defaults"/> (or empty).</summary>
            private static void ReadKinds(SectionReader r, string name, HashSet<WorkKind> into, WorkKind[] defaults)
            {
                string text = r.Text(name);
                into.Clear();
                if (text == null)
                {
                    if (defaults != null) { into.UnionWith(defaults); }
                    return;
                }
                var parsed = new List<WorkKind>();
                foreach (string word in text.Split(new[] { ',', ' ', ';' }, System.StringSplitOptions.RemoveEmptyEntries))
                {
                    if (!WorkKinds.TryParse(word, parsed)) { r.Warn($"Board：{name}=\"{word}\" 不是工作種類（可用 {GrantedWords()}）"); }
                }
                into.UnionWith(parsed);
            }

            /// <summary>2.22.2 review (consistency-10): the kind words &lt;Board kinds&gt; takes, from the granted kinds ("suit" for both suit kinds).</summary>
            private static string GrantedWords() => string.Join(", ", System.Linq.Enumerable.Distinct(System.Linq.Enumerable.Select(WorkKinds.Granted,
                k => k == WorkKind.SuitUp || k == WorkKind.StowSuit ? "suit" : WorkKinds.Id(k))));
        }
    }
}
