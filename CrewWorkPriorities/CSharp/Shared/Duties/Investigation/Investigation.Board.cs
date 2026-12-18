// 2.22.5 K4 (SPEC-2.22.5 §3.4 R4, §4.3; contract C0). With <IncidentFixes survey> on, every clue (Awareness.Clues) runs the
// clue machine (ClueMachine: Unseen → Offered → Seen, or Expired after <IncidentFixes cluehorizon>), stepped here once a
// second by the investigation's tick (Awareness is Crew and can't hold a Board tracker). With the board's jobs on, each
// unresolved clue is one BoardJobs job (Sub = ErrandSource.Investigation 22, Target = the clue's number) carried out by the
// existing AIObjectiveInvestigate; the investigation's own pick (PickBot, RosterSweep.Claim) is skipped. Layer (§3.4):
// Ship for a knock or a blast next to an open breach (S = aboard × SurveyShare, q = SurveyQ, clock SurveyClock: APPROX A-5.4;
// 2.22.5 review survey-3: the zh-TW summary's stricter reading, so a monster ramming a dry hull stays Rest work); else Rest (points = the investigation's own priority, plus recovery's points while its Survey item for the
// clue's room is pending). Off: the 2.22.4 path exactly (own pick, the 120 s drop in Awareness.Clues).
using Barotrauma;
using Microsoft.Xna.Framework;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>查看 on the work board (2.22.5 R4): clues as board jobs instead of the investigation's own pick.</summary>
    internal static partial class Investigation
    {
        /// <summary>The report group and the machine's journal tag.</summary>
        private const string SurveyGroup = "查看";
        /// <summary>A bot found able to go this recently means a clue that expires was only waiting for a free hand (都在忙).</summary>
        private const double FeasibleRecent = 5.0;

        /// <summary>The crew-list label of a survey (vanilla's "inspectnoises" order, as App/ObjectiveLabels names AIObjectiveInvestigate).</summary>
        private static readonly Identifier InspectLabel = "inspectnoises".ToIdentifier();

        /// <summary>One survey grant: its clue, the objective it runs and when it began.</summary>
        private sealed class Survey
        {
            /// <summary>The clue looked at.</summary>
            public Awareness.Clue Clue;
            /// <summary>The objective the actuator made for it (null until made).</summary>
            public AIObjectiveInvestigate Objective;
            /// <summary>When it was granted (the investigation's timeout counts from here).</summary>
            public double Started;
        }

        /// <summary>Clues this round (the round line's N).</summary>
        internal static int ClueCount { get; private set; }
        /// <summary>Clues looked at this round (看過).</summary>
        internal static int Looked { get; private set; }
        /// <summary>Clues that expired this round (過期; RESULT clue_expired).</summary>
        internal static int Expired { get; private set; }
        /// <summary>Rooms recovery's upkeep round visited first this round (事故後先巡; counted by the round's visits).</summary>
        internal static int SurveyedFirst => Upkeep.FirstVisited;

        /// <summary>The clue machine's tracker (built on first use; rebuilt when cluehorizon changes).</summary>
        private static Tracked<ClueState, ClueEvent> clueRuns;
        /// <summary>The horizon <see cref="clueRuns"/> was built with.</summary>
        private static float clueHorizon = float.NaN;
        /// <summary>The live runs' keys (the clue numbers) in order, and their clues.</summary>
        private static readonly List<int> runKeys = new List<int>();
        /// <summary>The clue of each live run.</summary>
        private static readonly Dictionary<int, Awareness.Clue> runClues = new Dictionary<int, Awareness.Clue>();
        /// <summary>Runs to end after this second's steps (reused).</summary>
        private static readonly List<int> endedRuns = new List<int>();
        /// <summary>Per clue number: the last reason a bot couldn't take the survey.</summary>
        private static readonly Dictionary<int, string> lastBlock = new Dictionary<int, string>();
        /// <summary>Per clue number: when a bot was last found able to go.</summary>
        private static readonly Dictionary<int, double> lastFeasible = new Dictionary<int, double>();
        /// <summary>When a clue in each room was last looked at (Seen): recovery's Survey item (<see cref="SeenIn"/>).</summary>
        private static readonly Dictionary<Hull, double> seenAt = new Dictionary<Hull, double>();
        /// <summary>The survey each live board lease carries out.</summary>
        private static readonly Dictionary<BoardLease, Survey> surveys = new Dictionary<BoardLease, Survey>();

        /// <summary>The survey goes through the board now: the switch, and the board's jobs on (off: the investigation's own pick).</summary>
        internal static bool OnBoard => Fixes.IncidentSurvey.On && BoardJobs.On;

        /// <summary>The machine tracker; a changed cluehorizon rebuilds it at once, the runs carried over (their clocks start again).</summary>
        private static Tracked<ClueState, ClueEvent> ClueRuns(double now)
        {
            float horizon = Fixes.ClueHorizon.Value;
            if (clueRuns != null && clueHorizon == horizon) { return clueRuns; }
            var old = clueRuns;
            clueRuns = new Tracked<ClueState, ClueEvent>(ClueMachine.Spec(horizon), SurveyGroup);
            clueHorizon = horizon;
            if (old == null) { return clueRuns; }
            // Each run keeps its state; the old tracker (still registered with MachineWatch) is emptied so it reports nothing.
            foreach (int key in runKeys)
            {
                if (old.TryGet(key, out var run)) { clueRuns.Set(key, run.State, now, Who(runClues[key]), "查看期限改了"); }
            }
            old.Reset();
            return clueRuns;
        }

        /// <summary>A clue as the machine's journal names it: "煙味@廚房".</summary>
        private static string Who(Awareness.Clue clue) => $"{Awareness.ClueName(clue.Kind)}@{Awareness.RoomName(clue.Hull)}";

        /// <summary>
        /// Once a second (the investigation's tick, survey on): a run begins for every new clue; a looked-at clue is Seen,
        /// one that faded by itself ends quietly; a clue with someone sent is Offered, one whose survey was dropped is
        /// Withdrawn; past the horizon it is Expired (resolved as 過期 with the reason, one Detail line). Off: runs end.
        /// </summary>
        private static void StepClues(double now)
        {
            if (!Fixes.IncidentSurvey.On)
            {
                if (runKeys.Count > 0) { EndRuns(); }
                return;
            }
            var machine = ClueRuns(now);
            foreach (var clue in Awareness.Clues)
            {
                if (clue.Resolved || runClues.ContainsKey(clue.Id)) { continue; }
                machine.Begin(clue.Id, Who(clue), now, $"其實是 {clue.Cause}");
                runClues[clue.Id] = clue;
                runKeys.Add(clue.Id);
                ClueCount++;
            }
            endedRuns.Clear();
            foreach (int key in runKeys)
            {
                var clue = runClues[key];
                if (clue.Resolved)
                {
                    if (StepResolved(machine, key, clue, now)) { endedRuns.Add(key); }
                    continue;
                }
                ClueEvent? ev = null;
                if (clue.Investigator != null) { ev = ClueEvent.Offer; }
                else if (machine.TryGet(key, out var run) && run.State == ClueState.Offered) { ev = ClueEvent.Withdraw; }
                var (state, _, _) = machine.Step(key, ev, now, clue.Investigator != null ? $"派 {clue.Investigator.Name}" : null);
                if (state != ClueState.Expired) { continue; }
                string why = ExpiryWhy(clue, now);
                Awareness.Expire(clue, why);
                CountExpired(clue, why, now);
                endedRuns.Add(key);
            }
            foreach (int key in endedRuns) { EndRun(key); }
            endedRuns.Clear();
        }

        /// <summary>A resolved clue's run: Seen when someone looked (true once it got there; Offered's dwell may hold it a second), expired or faded: ends.</summary>
        private static bool StepResolved(Tracked<ClueState, ClueEvent> machine, int key, Awareness.Clue clue, double now)
        {
            if (clue.Expired)
            {
                // The backstop in Awareness.Clues (nothing stepped the machine in time): counted the same.
                CountExpired(clue, clue.Outcome ?? "", now);
                return true;
            }
            if (clue.Faded) { return true; }
            var (state, _, _) = machine.Step(key, ClueEvent.Seen, now, clue.Outcome);
            if (state != ClueState.Seen) { return false; }
            Looked++;
            if (clue.Hull != null) { seenAt[clue.Hull] = now; }
            return true;
        }

        /// <summary>One expired clue: counted, and the Detail line "[CWP 查看] 線索 X 過期（N 秒沒人去看：理由）".</summary>
        private static void CountExpired(Awareness.Clue clue, string why, double now)
        {
            Expired++;
            Log.Detail(LogArea.Movement, $"[CWP 查看] 線索 {Who(clue)} 過期（{now - clue.First:0} 秒沒人去看：{why}）", Color.Orange);
        }

        /// <summary>Why nobody looked: a bot could go lately (都在忙), else the last reason none could, else nobody who knows.</summary>
        private static string ExpiryWhy(Awareness.Clue clue, double now)
        {
            if (lastFeasible.TryGetValue(clue.Id, out double at) && now - at <= FeasibleRecent) { return "都在忙"; }
            if (lastBlock.TryGetValue(clue.Id, out string block) && !string.IsNullOrEmpty(block)) { return block; }
            return clue.Knowers.Count == 0 ? "知道的人都不在了" : "都在忙";
        }

        /// <summary>Ends one run and forgets what was kept for it.</summary>
        private static void EndRun(int key)
        {
            clueRuns?.End(key);
            runClues.Remove(key);
            surveyJobs.Remove(key);
            runKeys.Remove(key);
            lastBlock.Remove(key);
            lastFeasible.Remove(key);
        }

        /// <summary>Every run ends (survey switched off, or the round over).</summary>
        private static void EndRuns()
        {
            clueRuns?.Reset();
            surveyJobs.Clear();
            runKeys.Clear();
            runClues.Clear();
            lastBlock.Clear();
            lastFeasible.Clear();
        }

        /// <summary>The job's key: the clue's number under ErrandSource.Investigation (the live check reads it too).</summary>
        internal static WorkKey KeyOf(Awareness.Clue clue) => new WorkKey(WorkKind.Job, clue.Id, (int)ErrandSource.Investigation);

        /// <summary>
        /// Once a second (BoardJobs.Sources, phase 6): one survey job per unresolved clue with a machine run that the
        /// investigation's own pick isn't already following. Ship layer by §3.4, else Rest.
        /// </summary>
        internal static void Publish(double now)
        {
            if (!OnBoard || !Settings.Enabled || !Awareness.Enabled || !Config.IsAuthority || Submarine.MainSub == null) { return; }
            var clues = Awareness.Clues;
            for (int i = 0; i < clues.Count; i++)
            {
                var clue = clues[i];
                if (clue.Resolved || clue.Hull == null || jobs.ContainsKey(clue) || !runClues.ContainsKey(clue.Id)) { continue; }
                if (!surveyJobs.TryGetValue(clue.Id, out var sj))
                {
                    sj = NewSurveyJob(clue);
                    surveyJobs[clue.Id] = sj;
                }
                sj.Ship = ShipLayer(clue, out sj.Breach);
                var cls = sj.Ship ? WorkClass.Ship : WorkClass.Upkeep;
                var weights = Weights.Default;
                sj.Lives = sj.Ship ? HazardMap.Aboard() * weights.SurveyShare : 0f;
                float bonus = RecoveryBook.Pending(RecoveryItemKind.Survey, clue.Hull.ID) ? RecoveryBook.Points(RecoveryItemKind.Survey) : 0f;
                sj.Stake = sj.Ship
                    ? new Stake(Layer.Ship, sj.Lives, weights.SurveyQ, weights.DefaultWork)
                    : new Stake(Layer.Rest, 0f, 0f, weights.DefaultWork, points: PriorityOf(clue) + bonus);
                sj.Job.Offer = new WorkOffer(sj.Key, sj.Label, "Investigation", LeaseRules.ClassValue(cls),
                    clock: sj.Ship ? weights.SurveyClock : float.PositiveInfinity, siteHull: clue.Hull.ID, cls: cls, ttl: 3f, stake: sj.Stake);
                BoardJobs.Publish(sj.Job);
            }
        }

        /// <summary>One clue's job on the board, built once (its callbacks read the layer and stake refreshed each second).</summary>
        private sealed class SurveyJob
        {
            /// <summary>The clue.</summary>
            public Awareness.Clue Clue;
            /// <summary>The job's key.</summary>
            public WorkKey Key;
            /// <summary>The offer's label ("查看：煙味@廚房").</summary>
            public string Label;
            /// <summary>The job published each second.</summary>
            public BoardJob Job;
            /// <summary>Ship layer now (§3.4), and whether for an open breach next to it.</summary>
            public bool Ship, Breach;
            /// <summary>The Ship stake's lives now (0 in Rest).</summary>
            public float Lives;
            /// <summary>The stake now.</summary>
            public Stake Stake;
        }

        /// <summary>The survey job of each clue with a live run, by clue number (built once; dropped with the run).</summary>
        private static readonly Dictionary<int, SurveyJob> surveyJobs = new Dictionary<int, SurveyJob>();

        /// <summary>Builds a clue's job and its callbacks once (Publish only refreshes the offer: no allocation per second after).</summary>
        private static SurveyJob NewSurveyJob(Awareness.Clue clue)
        {
            var sj = new SurveyJob { Clue = clue, Key = KeyOf(clue), Label = $"查看：{Who(clue)}" };
            sj.Job = new BoardJob
            {
                Appraise = (bot, o) => Appraise(bot, clue, sj.Ship, sj.Lives),
                Act = lease => Act(lease, clue, sj.Ship, sj.Breach, sj.Stake),
                Wanted = () => OnBoard && Settings.Enabled && !clue.Resolved && runClues.ContainsKey(clue.Id) && !jobs.ContainsKey(clue),
                Ended = (lease, end, why) => Ended(lease, clue, why),
                Group = SurveyGroup,
            };
            return sj;
        }

        /// <summary>
        /// §3.4 as the approved zh-TW summary reads it (2.22.5 review survey-3): a knock or a blast while a breach incident is
        /// open in its room or a room joined to it by a gap (likely a second leak); smoke, and any clue with no breach near, is Rest.
        /// </summary>
        private static bool ShipLayer(Awareness.Clue clue, out bool breach)
        {
            breach = BreachOpen(clue.Hull);
            if (!breach)
            {
                foreach (var gap in clue.Hull.ConnectedGaps)
                {
                    if (gap == null) { continue; }
                    foreach (var linked in gap.linkedTo)
                    {
                        if (linked is Hull next && next != clue.Hull && BreachOpen(next)) { breach = true; break; }
                    }
                    if (breach) { break; }
                }
            }
            return breach && clue.Kind != Awareness.ClueKind.Smoke;
        }

        /// <summary>A breach incident of this room is Detected, Unstaffed, Assigned or Working (2.22.4 IncidentBook, keyed by hull).</summary>
        private static bool BreachOpen(Hull hull) =>
            IncidentBook.State(IncidentKind.Breach, hull.ID) is IncidentState s &&
            (s == IncidentState.Detected || s == IncidentState.Unstaffed || s == IncidentState.Assigned || s == IncidentState.Working);

        /// <summary>
        /// One bot's appraisal: the 2.22.4 pick's filters (knows of it, didn't already fail at it, managed, aboard its own sub,
        /// not hurt, the medic not for a noise), the chart's walk (running for a Ship survey) and the route's risk within the
        /// class cap (risk on). The last reason and the last feasible time are kept for the expiry line.
        /// </summary>
        private static Appraisal Appraise(Character bot, Awareness.Clue clue, bool ship, float lives)
        {
            string why = Unfit(bot, clue);
            if (why == null)
            {
                float seconds = HullChart.Seconds(bot, clue.Hull, ship, out bool exact);
                if (float.IsNaN(seconds) || float.IsInfinity(seconds)) { why = "走不到"; }
                else
                {
                    var parts = default(RiskParts);
                    float risk = 0f;
                    if (Fixes.Risk.On)
                    {
                        parts = HazardMap.Appraise(bot, clue.Hull.ID, Weights.Default.DefaultWork, running: ship, fireWork: false, out string block);
                        risk = Risk.Combine(parts);
                        if (block != null) { why = block; }
                        else if (!Risk.WithinCap(ship ? WorkClass.Ship : WorkClass.Upkeep, risk, lives, Weights.Default, out string capped)) { why = capped ?? "太危險"; }
                    }
                    if (why == null)
                    {
                        lastFeasible[clue.Id] = Timing.TotalTime;
                        return new Appraisal(seconds, exact, risk, parts, 0f, 0f);
                    }
                }
            }
            lastBlock[clue.Id] = why;
            return Appraisal.Blocked(why);
        }

        /// <summary>Why this bot can't look at this clue (null: it can): the 2.22.4 PickBot's own filters.</summary>
        private static string Unfit(Character bot, Awareness.Clue clue)
        {
            if (clue.Resolved) { return "看過了"; }
            if (!clue.Knowers.Contains(bot)) { return "不知道這條線索"; }
            if (tried.TryGetValue(clue, out var gaveUp) && gaveUp.Contains(bot)) { return "去過了沒看成"; }
            if (!bot.IsBot || !Config.IsManagedBot(bot) || bot.AIController is not HumanAIController) { return "不歸 CWP 管"; }
            if (!Loadout.OnOwnSub(bot) || bot.CurrentHull == null) { return "不在自己船上"; }
            if (Casualty.IsWounded(bot) || MedicalKnowledge.NeedsCare(bot)) { return "自己要治療"; }
            if (bot.IsMedic && clue.Kind != Awareness.ClueKind.Smoke) { return "醫護不去看聲響"; }
            return Senses.SameSub(bot.Submarine, clue.Sub) ? null : "不在同一艘船";
        }

        /// <summary>
        /// A grant: the clue's investigator is set (the machine's Offer next second), the Detail line and the survey.go line
        /// (Rest: chatter, calm only; Ship: a Ship line for the event), and the existing AIObjectiveInvestigate through the
        /// actuator: done when the clue is resolved or the objective finishes, revoked after the investigation's timeout.
        /// </summary>
        private static Actuation Act(BoardLease lease, Awareness.Clue clue, bool ship, bool breach, Stake stake)
        {
            var bot = lease.Bot;
            if (bot?.AIController is not HumanAIController || clue.Resolved || !OnBoard) { return null; }
            float priority = PriorityOf(clue);
            var survey = new Survey { Clue = clue, Started = Timing.TotalTime };
            surveys[lease] = survey;
            clue.Investigator = bot;
            sent++;
            string room = Awareness.RoomName(clue.Hull);
            Log.Detail(LogArea.Movement, $"[CWP 查看] 線索 {Who(clue)} → 派 {bot.Name} 查看（{(ship ? "船務層" : "一般")}{(breach ? "，破洞中" : "")}；{clue.Knowers.Count} 人知道；其實是 {clue.Cause}）",
                Color.LightBlue);
            string text = Lines.Get("survey.go", "我去[room]看看剛才的[clue]。", ("room", room), ("clue", Awareness.ClueWord(clue.Kind)));
            if (ship) { Speech.Say(bot, Talk.Report, Topic.Clue, text, "cwpinvestigate", $"clue:{clue.Id}", stake, 20f, fresh: true); }
            else { Speech.Say(bot, Talk.Chatter, Topic.Clue, text, "cwpinvestigate", 20f, fresh: true); }
            return new Actuation
            {
                Label = InspectLabel,
                Make = (l, m) => survey.Objective = new AIObjectiveInvestigate(l.Bot, m, clue, priority),
                Done = l => clue.Resolved,
                Abort = l => Timing.TotalTime - survey.Started > Settings.Timeout ? "太久" : null,
            };
        }

        /// <summary>The survey's lease ended: what came of it, as the 2.22.4 follow-up says it (<see cref="Conclude"/>).</summary>
        private static void Ended(BoardLease lease, Awareness.Clue clue, string why)
        {
            if (lease == null || !surveys.TryGetValue(lease, out var survey))
            {
                if (lease?.Bot != null && clue.Investigator == lease.Bot) { clue.Investigator = null; }
                return;
            }
            surveys.Remove(lease);
            if (lease.Bot == null) { return; }
            string failWhy = survey.Objective?.Outcome == null && !string.IsNullOrEmpty(why) ? why : null;
            Conclude(clue, lease.Bot, survey.Objective, failWhy);
        }

        /// <summary>A clue in <paramref name="hull"/> was looked at (Seen) after <paramref name="since"/> (recovery's Survey item).</summary>
        internal static bool SeenIn(Hull hull, double since) => hull != null && seenAt.TryGetValue(hull, out double at) && at >= since;

        /// <summary>For the live check: each live run (clue number, its clue, state, since) and whether the board publishes now.</summary>
        internal static void Runs(List<(int Key, Awareness.Clue Clue, ClueState State, double Since)> into, out bool onBoard)
        {
            onBoard = OnBoard;
            foreach (int key in runKeys)
            {
                if (clueRuns != null && clueRuns.TryGet(key, out var run)) { into.Add((key, runClues[key], run.State, run.Since)); }
            }
        }

        /// <summary>Round start: forgets the counts, the runs and the surveys.</summary>
        internal static void ResetBoard()
        {
            ClueCount = 0;
            Looked = 0;
            Expired = 0;
            EndRuns();
            seenAt.Clear();
            surveys.Clear();
        }
    }
}
