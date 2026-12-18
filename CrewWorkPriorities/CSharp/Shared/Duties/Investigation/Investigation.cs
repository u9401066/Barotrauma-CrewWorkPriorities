using Barotrauma;
using Microsoft.Xna.Framework;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 查看 (checking on a clue). Smoke smelled or a noise heard (<see cref="Awareness.Clues"/>) only says roughly where
    /// to look, and vanilla has nobody who goes. Here the nearest free crew member who knows of it goes and looks
    /// (<see cref="AIObjectiveInvestigate"/>): smoke is followed to where it's thicker. Seen, the cause is reported and
    /// handled like anything else the crew knows; nothing found is said too. One person per clue, and only someone
    /// whose current work matters less (smoke <see cref="Settings.Priority"/>, noises <see cref="Settings.Noise"/>).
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

        private sealed class Job
        {
            public Character Bot;
            public AIObjectiveInvestigate Objective;
            public double Started;
            /// <summary>2.21: its Errand lease expired (the bot hasn't been at it for the class's limit): given up like a late look.</summary>
            public bool Lapsed;
        }

        private const double UpdateInterval = 1.0;
        private static readonly Dictionary<Awareness.Clue, Job> jobs = new Dictionary<Awareness.Clue, Job>();
        /// <summary>Who already went and couldn't look, per clue.</summary>
        private static readonly Dictionary<Awareness.Clue, HashSet<Character>> tried = new Dictionary<Awareness.Clue, HashSet<Character>>();
        private static double nextUpdate;
        private static int sent, found, nothing, failed;

        public static void Reset()
        {
            jobs.Clear();
            tried.Clear();
            nextUpdate = 0;
            sent = found = nothing = failed = 0;
            ResetBoard();
        }

        public static void Update()
        {
            if (!Config.Enabled || !Config.IsAuthority || Submarine.MainSub == null) { return; }
            double now = Timing.TotalTime;
            if (now < nextUpdate) { return; }
            nextUpdate = now + UpdateInterval;
            Follow(now);
            foreach (var old in tried.Keys.Where(k => k.Resolved).ToList()) { tried.Remove(old); }
            // 2.22.5 (K4, <IncidentFixes survey>): the clue machine; with the board's jobs on the board sends (Investigation.Board).
            StepClues(now);
            if (!Settings.Enabled || !Awareness.Enabled || OnBoard) { return; }
            foreach (var clue in Awareness.Clues)
            {
                if (clue.Resolved || clue.Investigator != null || jobs.ContainsKey(clue)) { continue; }
                Start(clue, now);
            }
        }

        private static float PriorityOf(Awareness.Clue clue) => clue.Kind == Awareness.ClueKind.Smoke ? Settings.Priority : Settings.Noise;

        private static void Start(Awareness.Clue clue, double now)
        {
            float priority = PriorityOf(clue);
            var bot = PickBot(clue, priority);
            if (bot?.AIController is not HumanAIController ai) { return; }
            var objective = new AIObjectiveInvestigate(bot, ai.ObjectiveManager, clue, priority);
            ai.ObjectiveManager.AddObjective(objective);
            var job = new Job { Bot = bot, Objective = objective, Started = now };
            jobs[clue] = job;
            clue.Investigator = bot;
            // R35 legacy survey (Update returns before Start while the survey's board path decides: OnBoard)
            RosterSweep.Claim(bot, ErrandSource.Investigation, bot.ID, $"查看@{Awareness.RoomName(clue.Hull)}", "Investigation", WorkClass.Upkeep, clue.Hull, objective,
                held: () => jobs.TryGetValue(clue, out var j) && j == job, lapse: () => job.Lapsed = true);
            sent++;
            string room = Awareness.RoomName(clue.Hull);
            Log.Line($"[CWP 查看] {bot.Name} 去 {room} 看{Awareness.ClueName(clue.Kind)}（{clue.Knowers.Count} 人知道；其實是 {clue.Cause}）", Color.LightBlue);
            Speech.Say(bot, Talk.Report, Topic.Clue, $"我去{room}看看。", "cwpinvestigate", 20f, fresh: true);
        }

        /// <summary>Someone who knows of it, is free for it and can walk there; the nearest.</summary>
        private static Character PickBot(Awareness.Clue clue, float priority)
        {
            Character best = null;
            float bestDistance = float.MaxValue;
            var at = clue.Hull.WorldPosition;
            tried.TryGetValue(clue, out var gaveUp);
            foreach (var c in clue.Knowers)
            {
                if (gaveUp?.Contains(c) == true) { continue; }
                if (!c.IsBot || !Config.IsManagedBot(c) || c.AIController is not HumanAIController ai) { continue; }
                // 2.21: the common part through the roster, the clue's room as the site.
                bool legacy = WorldState.IsAvailable(c) && !Escort.HasActiveOrders(ai.ObjectiveManager) && !BuddyAid.IsHelping(c) && !SelfRescue.IsBreaching(c) &&
                    !OutsideRescue.IsRescuer(c) && !(ai.ObjectiveManager.CurrentObjective is AIObjective current && current is not AIObjectiveIdle && current.Priority >= priority);
                var need = FreeNeed.Legacy(priority, FreeClaims.Buddy | FreeClaims.Breach | FreeClaims.Rescuer, FreeFlags.MainSub, clue.Hull);
                if (!RosterSweep.Free(c, need, "Investigation.PickBot", legacy)) { continue; }
                if (!Loadout.OnOwnSub(c) || c.CurrentHull == null || Casualty.IsWounded(c)) { continue; }
                // Hurt itself (Neurotrauma's wounds don't show in vitality), or the medic: not for a noise.
                if (MedicalKnowledge.NeedsCare(c) || (c.IsMedic && clue.Kind != Awareness.ClueKind.Smoke)) { continue; }
                if (!Senses.SameSub(c.Submarine, clue.Sub)) { continue; }
                float d = Vector2.Distance(c.WorldPosition, at);
                if (d >= bestDistance) { continue; }
                best = c;
                bestDistance = d;
            }
            return best;
        }

        private static void Follow(double now)
        {
            if (jobs.Count == 0) { return; }
            foreach (var pair in jobs.ToList())
            {
                var clue = pair.Key;
                var job = pair.Value;
                var manager = (job.Bot.AIController as HumanAIController)?.ObjectiveManager;
                bool running = manager != null && !job.Objective.IsCompleted && !job.Objective.Abandon && manager.Objectives.Contains(job.Objective);
                bool late = now - job.Started > Settings.Timeout || job.Lapsed;
                if (running && !late && !clue.Resolved && !job.Bot.IsDead) { continue; }
                if (running) { job.Objective.Abandon = true; }
                jobs.Remove(clue);
                Conclude(clue, job.Bot, job.Objective, job.Lapsed && now - job.Started <= Settings.Timeout ? "一直在做別的，租約逾時" : late ? "太久" : null);
            }
        }

        /// <summary>
        /// What came of one look (the own pick's follow-up, and 2.22.5 a survey lease's end): found or seen by others,
        /// looked and nothing there (said), or not looked (someone else may go, not this one again; <paramref name="failWhy"/>
        /// before the objective's own outcome in the line).
        /// </summary>
        private static void Conclude(Awareness.Clue clue, Character bot, AIObjectiveInvestigate objective, string failWhy)
        {
            string outcome = objective?.Outcome;
            // 2.22.5 (K4): a clue the survey machine expired meanwhile was not found (never with survey off).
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
        /// 2.22.5 recheck 5 (r5b-1, WorkBoard.QuietLetter through App/Wiring): a survey job's dead letter (&lt;IncidentFixes
        /// survey&gt; on) is quiet: still a dead letter, but no D7 crisis signal for a q 0.3 survey nobody can take.
        /// </summary>
        internal static bool QuietLetter(WorkKey key) =>
            Fixes.IncidentSurvey.On && key.Kind == WorkKind.Job && key.Sub == (int)ErrandSource.Investigation;

        public static string Summary()
        {
            if (!Settings.Enabled) { return "查看：關閉"; }
            string running = jobs.Count > 0
                ? "｜進行中：" + string.Join("、", jobs.Select(p => $"{p.Value.Bot.Name} → {Awareness.RoomName(p.Value.Objective.Target)}（{Awareness.ClueName(p.Key.Kind)}）"))
                : "";
            string board = Fixes.IncidentSurvey.On ? $"｜線索 {ClueCount}、看過 {Looked}、過期 {Expired}{(OnBoard ? "（工作板派）" : "（自己挑人）")}" : "";
            return $"查看：派了 {sent} 次、找到 {found}、沒事 {nothing}、沒看成 {failed}{running}{board}";
        }
    }
}
