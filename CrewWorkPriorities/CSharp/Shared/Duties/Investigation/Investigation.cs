using Barotrauma;
using Microsoft.Xna.Framework;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 查看 (checking on a clue). Smoke smelled or a noise heard (<see cref="Awareness.Clues"/>) only says roughly where
    /// to look, and vanilla has nobody who goes. Each clue is a board job (Investigation.Board.cs): the board sends one
    /// free crew member who knows of it (<see cref="AIObjectiveInvestigate"/>): smoke is followed to where it's thicker.
    /// Seen, the cause is reported and handled like anything else the crew knows; nothing found is said too. 2.22.9 K3
    /// (D1): the own pick (PickBot, its claim) is deleted; with the board's jobs off nobody is sent, as in vanilla.
    /// </summary>
    internal static partial class Investigation
    {
        internal static Module Register() => new Module("查看")
        {
            Tick = (m, c) => Update(),
            Reset = Reset,
            Sections = new[] { new SettingsSection("Investigate", Settings.Load) }
        };

        /// <summary>&lt;Investigate&gt;: who goes to look, and how important it is.</summary>
        internal static class Settings
        {
            public static bool Enabled = true;
            /// <summary>Following smoke: below emergencies, above routine work.</summary>
            public static float Priority = 50f;
            /// <summary>Looking where an explosion or a hit on the hull was heard.</summary>
            public static float Noise = 40f;
            /// <summary>Given up after this many seconds.</summary>
            public static float Timeout = 90f;

            public static void Load(SectionReader r)
            {
                Enabled = r.Bool("enabled", true);
                Priority = r.Priority("priority", 50f);
                Noise = r.Priority("noise", 40f);
                Timeout = r.Float("timeout", 90f, 10f, 600f);
            }
        }

        /// <summary>Seconds between updates.</summary>
        private const double UpdateInterval = 1.0;
        /// <summary>Who already went and couldn't look, per clue.</summary>
        private static Dictionary<Awareness.Clue, HashSet<Character>> tried => Mine.tried;
        private static ref double nextUpdate => ref Mine.nextUpdate;
        private static ref int sent => ref Mine.sent;
        private static ref int found => ref Mine.found;
        private static ref int nothing => ref Mine.nothing;
        private static ref int failed => ref Mine.failed;

        public static void Reset()
        {
            tried.Clear();
            nextUpdate = 0;
            sent = found = nothing = failed = 0;
            ResetBoard();
        }

        /// <summary>Once a second: the clues' tries are forgotten once resolved, and the clue machine steps (the board sends).</summary>
        public static void Update()
        {
            if (!Config.Enabled || !Config.IsAuthority || Submarine.MainSub == null) { return; }
            double now = GameClock.Now;
            if (!Cadence.Due(ref nextUpdate, now, UpdateInterval)) { return; }
            foreach (var old in tried.Keys.Where(k => k.Resolved).ToList()) { tried.Remove(old); }
            // 2.22.5 (K4): the clue machine; the board's jobs send (Investigation.Board).
            StepClues(now);
        }

        /// <summary>The look's priority: smoke <see cref="Settings.Priority"/>, a noise <see cref="Settings.Noise"/>.</summary>
        private static float PriorityOf(Awareness.Clue clue) => clue.Kind == Awareness.ClueKind.Smoke ? Settings.Priority : Settings.Noise;

        /// <summary>
        /// What came of one look (a survey lease's end, Investigation.Board): found or seen by others,
        /// looked and nothing there (said), or not looked (someone else may go, not this one again; <paramref name="failWhy"/>
        /// before the objective's own outcome in the line).
        /// </summary>
        private static void Conclude(Awareness.Clue clue, Character bot, AIObjectiveInvestigate objective, string failWhy)
        {
            string outcome = objective?.Outcome;
            // 2.22.5 (K4): a clue the survey machine expired meanwhile was not found.
            if (clue.Resolved) { found += clue.Expired ? 0 : 1; }
            else if (objective?.Found == true)
            {
                found++;
                Awareness.Resolve(clue, outcome);
            }
            else if (objective?.Looked == true)
            {
                nothing++;
                Awareness.Resolve(clue, outcome);
                string where = Awareness.RoomName(objective.Target);
                Speech.Say(bot, Talk.Report, Topic.Clue, clue.Kind == Awareness.ClueKind.Smoke ? $"{where}沒看到火，煙可能是從別處飄過來的。" : $"{where}看過了，沒事。",
                    "cwpinvestigated", 20f);
            }
            else
            {
                // Couldn't get there, pulled away, too slow or dead: someone else may go, not this one again.
                failed++;
                clue.Investigator = null;
                if (!tried.TryGetValue(clue, out var gaveUp)) { tried[clue] = gaveUp = new HashSet<Character>(); }
                gaveUp.Add(bot);
                Log.Line($"[CWP 查看] {bot.Name} 沒看成 {Awareness.RoomName(clue.Hull)}（{failWhy ?? outcome ?? "被叫去做別的"}）", Color.Orange);
            }
        }

        /// <summary>
        /// 2.22.5 recheck 5 (r5b-1, WorkBoard.QuietLetter through App/Wiring): a survey job's dead letter is quiet: still a
        /// dead letter, but no D7 crisis signal for a q 0.3 survey nobody can take.
        /// </summary>
        internal static bool QuietLetter(WorkKey key) => key.Kind == WorkKind.Job && key.Sub == (int)ErrandSource.Investigation;

        /// <summary>The report's line: sends and outcomes, the looks running (by their survey leases), the clue machine's counts.</summary>
        public static string Summary()
        {
            if (!Settings.Enabled) { return "查看：關閉"; }
            string running = surveys.Count > 0
                ? "｜進行中：" + string.Join("、", surveys.Select(p => $"{p.Key.Bot?.Name ?? "?"} → {Awareness.RoomName(p.Value.Clue.Hull)}（{Awareness.ClueName(p.Value.Clue.Kind)}）"))
                : "";
            string board = $"｜線索 {ClueCount}、看過 {Looked}、過期 {Expired}{(OnBoard ? "（工作板派）" : "（工作板的差事關閉：交給原版，沒人去看）")}";
            return $"查看：派了 {sent} 次、找到 {found}、沒事 {nothing}、沒看成 {failed}{running}{board}";
        }
    }
}
