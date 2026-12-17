// 2.22.0 P4 (design §3.3, <CareFixes casualtymachine casualtysettle casualtymargin>). Called from Casualty.cs (the module's
// per-bot tick) and by P1's 醫療 adapter's Recover stage. AIObjectiveCombat.Mode is never written here (R15: Casualty.cs only).
using Barotrauma;
using Microsoft.Xna.Framework;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The casualty retreat as a tracked state machine (2.22.0): every managed bot that steps back has a run of
    /// <see cref="CasualtyMachine"/>; every transition is a "[CWP 狀態] 傷兵 …" journal line, and a run stuck past its
    /// state's timeout is seen by the I2 monitor. What it changes (with &lt;CareFixes casualtymachine&gt; on): a recovered bot
    /// goes back to work only after its vitality stayed at its wounded line plus casualtymargin for casualtysettle seconds,
    /// on both paths (vitality and Neurotrauma's signs; the signs' own 10-second settle is what it replaces); a bot that
    /// couldn't reach the caregiver in 60 s asks for help once; one at care for 180 s is written down; light duty is looked
    /// at again after 10 minutes. Off: 2.21.3 exactly (the old settle on the signs path only).
    /// </summary>
    internal static partial class Casualty
    {
        /// <summary>A bot this close to its caregiver counts as at care (AIObjectiveSeekCare stops at 120 px; a little slack).</summary>
        private const float CareReach = 200f;
        /// <summary>The machine is stepped at most this often per bot while nothing changes (seconds); the module's tick runs far more often.</summary>
        private const double MachineGap = 1.0;

        /// <summary>The tracker of every bot's run (built at the first round start, again when casualtysettle changed).</summary>
        private static Tracked<CasualtyState, CasualtyEvent> tracker;
        /// <summary>The settle time the tracker was built with.</summary>
        private static float trackerSettle = float.NaN;
        /// <summary>Who each live run is about (the Recover stage walks them), by entity id.</summary>
        private static readonly Dictionary<int, Character> runners = new Dictionary<int, Character>();
        /// <summary>When each run was last stepped by the tick (the throttle).</summary>
        private static readonly Dictionary<int, double> steppedAt = new Dictionary<int, double>();
        /// <summary>Stranded bots whose way to the caregiver really failed (they asked for help; the Recover stage records the carry need).</summary>
        private static readonly HashSet<int> blocked = new HashSet<int>();
        /// <summary>When each bot last went from settling back to work, and its vitality then (the flip check).</summary>
        private static readonly Dictionary<int, (double At, float Vitality)> settled = new Dictionary<int, (double, float)>();

        /// <summary>Bots that went back to work and stepped back again within the settle time with no new damage, this round.</summary>
        internal static int Flips { get; private set; }

        /// <summary>The last flip, for the self check ("Liza（3 秒前回去工作，生命 66% → 66%）").</summary>
        internal static string FlipSample { get; private set; } = "";

        /// <summary>The spec's problem (null: it holds); the spec is built for this when no round has started yet.</summary>
        internal static string MachineProblem => tracker != null ? tracker.Problem : CasualtyMachine.Build(Fixes.CasualtySettle.Value).Validate();

        /// <summary>How many bots have a live run this round (on duty after a casualty included).</summary>
        internal static int MachineRuns => runners.Count;

        /// <summary>The machine decides when a casualty is over: the switch on and the spec valid.</summary>
        private static bool MachineOn => Fixes.CasualtyMachine.On && Tracker().Problem == null;

        /// <summary>The tracker, built on first use.</summary>
        private static Tracked<CasualtyState, CasualtyEvent> Tracker()
        {
            if (tracker == null) { BuildTracker(Fixes.CasualtySettle.Value); }
            return tracker;
        }

        /// <summary>Builds the tracker for a settle time (registers it with MachineWatch); a spec that doesn't hold is one red line and the machine stays off.</summary>
        private static void BuildTracker(float settle)
        {
            tracker = new Tracked<CasualtyState, CasualtyEvent>(CasualtyMachine.Build(settle));
            trackerSettle = settle;
            if (tracker.Problem != null) { Log.Problem(LogArea.Medical, $"[CWP 傷兵] 狀態機不成立：{tracker.Problem} → 不用狀態機，照 2.21.3", Color.Red); }
        }

        /// <summary>Round start: the runs and records are forgotten; the tracker is rebuilt when casualtysettle changed since it was built.</summary>
        private static void ResetMachine()
        {
            runners.Clear();
            steppedAt.Clear();
            settled.Clear();
            blocked.Clear();
            Flips = 0;
            FlipSample = "";
            if (tracker == null || trackerSettle != Fixes.CasualtySettle.Value) { BuildTracker(Fixes.CasualtySettle.Value); }
            else { tracker.Reset(); }
        }

        /// <summary>Recovered for the machine: the 2.21.3 rule, and the vitality at the bot's own wounded line plus the margin (hysteresis).</summary>
        private static bool RecoveredFor(Character c, float vitality, Triage.Vitals signs) =>
            Recovered(vitality, c.Bleeding, Triage.Urgent(c), signs) && vitality >= WoundedAt(c) + Fixes.CasualtyMargin.Value;

        /// <summary>Steps this bot's run (no run: nothing changes).</summary>
        private static (CasualtyState State, bool Changed, bool TimedOut) Step(Character c, CasualtyEvent? ev, string why = null)
        {
            steppedAt[c.ID] = Timing.TotalTime;
            return tracker.Step(c.ID, ev, Timing.TotalTime, why);
        }

        /// <summary>The bot's run, begun (on duty) if it has none.</summary>
        private static MachineRun<CasualtyState> RunOf(Character c, string why)
        {
            if (!tracker.Has(c.ID))
            {
                tracker.Begin(c.ID, c.Name, Timing.TotalTime, why);
                runners[c.ID] = c;
            }
            tracker.TryGet(c.ID, out var run);
            return run;
        }

        /// <summary>
        /// A casualty starts (from the module's tick): the run steps out of duty or light duty with <paramref name="ev"/>. Back
        /// to work within the settle time and now stepping back without having lost vitality is a flip (the rules disagree).
        /// </summary>
        private static void MachineStart(Character c, CasualtyEvent ev, float vitality, string why)
        {
            SweepRuns();
            var run = RunOf(c, why);
            double now = Timing.TotalTime;
            if (run.State == CasualtyState.OnDuty && settled.TryGetValue(c.ID, out var back) && now - back.At < trackerSettle && vitality >= back.Vitality - 1f)
            {
                Flips++;
                FlipSample = $"{c.Name}（{now - back.At:0} 秒前回去工作，生命 {back.Vitality:0}% → {vitality:0}%）";
                Journal.Note("傷兵", $"{c.Name} 回去工作 {now - back.At:0} 秒又退下，生命沒有再掉（{back.Vitality:0}% → {vitality:0}%）：恢復和受傷的判斷互相矛盾（機制：傷兵狀態機）", always: true);
            }
            settled.Remove(c.ID);
            Step(c, ev, why);
        }

        /// <summary>
        /// While the bot is in the retreat (at most once a second unless it is settling or recovered): arrival at care,
        /// recovery (settling), getting worse, and the timeouts. True only at the moment settling ends: back to work now.
        /// </summary>
        private static bool MachineSettled(Character c, bool recovered, float vitality, Triage.Vitals signs)
        {
            double now = Timing.TotalTime;
            var run = RunOf(c, "已在後送中");
            if (run.State == CasualtyState.OnDuty) { run = new MachineRun<CasualtyState>(Step(c, CasualtyEvent.Wounded, "已在後送中").State, now); }
            if (run.State != CasualtyState.Settling && !recovered && steppedAt.TryGetValue(c.ID, out double at) && now - at < MachineGap) { return false; }
            if (recovered)
            {
                if (run.State != CasualtyState.Settling)
                {
                    Step(c, CasualtyEvent.Recovered, $"生命 {vitality:0}%、出血 {c.Bleeding:0}");
                    return false;
                }
                var done = Step(c, null);
                if (!done.Changed || done.State != CasualtyState.OnDuty) { return false; }
                settled[c.ID] = (now, vitality);
                return true;
            }
            if (run.State == CasualtyState.Settling)
            {
                Step(c, AtCare(c) ? CasualtyEvent.Worse : CasualtyEvent.Wounded, $"生命 {vitality:0}%、出血 {c.Bleeding:0}");
                return false;
            }
            if (run.State is CasualtyState.Retreating or CasualtyState.Stranded && AtCare(c)) { Step(c, CasualtyEvent.ReachedCare); }
            var t = Step(c, null);
            if (!t.Changed) { return false; }
            switch (t.State)
            {
                case CasualtyState.Stranded:
                    SayStranded(c);
                    break;
                case CasualtyState.Escalate:
                    Journal.Note("傷兵", $"{c.Name} 在 {Partner(c)?.Name ?? "自己"} 那邊 {CasualtyMachine.CareTimeout:0} 秒還沒好（生命 {vitality:0}%、出血 {c.Bleeding:0}" +
                        $"{(signs.Serious ? $"、{signs.Text}" : "")}；船上{(RescueGate.Treatable(c) ? "有" : "沒有")}能給的）→ 記下來，繼續等治療（機制：傷兵狀態機）", always: true);
                    break;
                case CasualtyState.OnDuty:
                    // Looked at again after being stranded or escalated: still hurt (else Recovered would have come first), so the retreat goes on.
                    Step(c, CasualtyEvent.Wounded, "重新評估：還沒好，繼續後送");
                    break;
            }
            return false;
        }

        /// <summary>The light-duty rule fired while the bot was in the retreat: its run goes to light duty (out of settling first).</summary>
        private static void MachineLight(Character c)
        {
            var run = RunOf(c, "已在後送中");
            if (run.State == CasualtyState.OnDuty) { Step(c, CasualtyEvent.Wounded, "已在後送中"); }
            else if (run.State == CasualtyState.Settling) { Step(c, AtCare(c) ? CasualtyEvent.Worse : CasualtyEvent.Wounded); }
            Step(c, CasualtyEvent.NothingToGive, "船上沒有能治的");
        }

        /// <summary>A bot on light duty whose run timed out: looked at again (true: it leaves light duty; the tick decides afresh).</summary>
        private static bool LightDutyReview(Character c)
        {
            if (tracker == null || !tracker.TryGet(c.ID, out var run) || run.State != CasualtyState.LightDuty) { return false; }
            if (steppedAt.TryGetValue(c.ID, out double at) && Timing.TotalTime - at < MachineGap) { return false; }
            var t = Step(c, null);
            if (!t.TimedOut || t.State != CasualtyState.OnDuty) { return false; }
            Journal.Note("傷兵", $"{c.Name} 做輕的工作 {CasualtyMachine.LightTimeout / 60f:0} 分鐘了 → 重新評估（還不對勁就再去醫官那邊看一次）（機制：傷兵狀態機）", always: true);
            return true;
        }

        /// <summary>Light duty is over because the signs cleared: its run is back on duty.</summary>
        private static void MachineResolved(Character c)
        {
            if (tracker != null && tracker.TryGet(c.ID, out var run) && run.State == CasualtyState.LightDuty) { Step(c, CasualtyEvent.Resolved, "不再不對勁"); }
        }

        /// <summary>The bot is out of the module's hands (dead, not managed, out cold): its run ends without a word.</summary>
        private static void MachineForget(Character c)
        {
            if (c == null || !runners.Remove(c.ID)) { return; }
            tracker?.End(c.ID);
            steppedAt.Remove(c.ID);
            settled.Remove(c.ID);
            blocked.Remove(c.ID);
        }

        /// <summary>
        /// Runs nobody can step end: bots gone from the round (removed or dead), and bots whose AI isn't running (out cold,
        /// paralysed or stunned: vanilla AICharacter.Update returns before the AI then, so the module's tick never sees them).
        /// A run nobody steps is I2's "stuck", and stepping it after waking would take a stale timeout (a false "can't get
        /// through"). The casualty itself is kept; on waking its run begins afresh (retreating, with a new clock).
        /// </summary>
        private static void SweepRuns()
        {
            List<Character> gone = null;
            foreach (var bot in runners.Values)
            {
                if (bot == null || bot.Removed || bot.IsDead || AiHalted(bot)) { (gone ??= new List<Character>()).Add(bot); }
            }
            if (gone == null) { return; }
            foreach (var bot in gone)
            {
                if (bot == null) { continue; }
                if (!bot.Removed && !bot.IsDead) { Journal.Note("傷兵", $"{bot.Name} 昏迷或動不了 → 狀態機先放下，醒來重新開始計時（機制：傷兵狀態機）"); }
                MachineForget(bot);
            }
        }

        /// <summary>The bot's AI doesn't run (vanilla AICharacter.Update: unconscious, incapacitated or stunned).</summary>
        private static bool AiHalted(Character c) => c.IsUnconscious || c.IsIncapacitated || c.CharacterHealth.Stun > 0f;

        /// <summary>
        /// At care: being treated, walking to a treatment bed, near its caregiver or the caregiver treating it; with nobody
        /// aboard who can treat it, its own first aid is all the care there is.
        /// </summary>
        private static bool AtCare(Character c)
        {
            if (c.SelectedBy != null || Surgery.Walking(c)) { return true; }
            var partner = Partner(c);
            if (partner == null) { return true; }
            if (Vector2.Distance(c.WorldPosition, partner.WorldPosition) < CareReach) { return true; }
            return partner.AIController is HumanAIController ai && MedicDuty.RescueTarget(ai) == c;
        }

        /// <summary>
        /// Stranded (not at care after the retreat's 60 s): only a bot whose way there really failed says once that it can't
        /// get through (the Recover stage records the carry need). One still on an open way (the caregiver is busy or on the
        /// move, the walk is long) keeps going without a word; the journal says so.
        /// </summary>
        private static void SayStranded(Character c)
        {
            var partner = Partner(c);
            if (!Blocked(c, partner))
            {
                blocked.Remove(c.ID);
                Journal.Note("傷兵", $"{c.Name} {CasualtyMachine.RetreatTimeout:0} 秒還沒到 {partner?.Name ?? "醫官"} 那邊，但路是通的（對方在忙或在走動）→ 繼續過去，不喊人（機制：傷兵狀態機）");
                return;
            }
            blocked.Add(c.ID);
            Journal.Note("傷兵", $"{c.Name} {CasualtyMachine.RetreatTimeout:0} 秒還到不了 {partner?.Name ?? "醫官"} 那邊（在 {Storage.HullName(c.CurrentHull)}）→ 喊人幫忙，記成搬運需求（機制：傷兵狀態機）", always: true);
            string line = partner != null
                ? Lines.Get("ship.casualty.stranded", "我過不去[medic]那邊，誰來幫我一下！", ("medic", partner.DisplayName))
                : Lines.Get("ship.casualty.stranded.anyone", "我過不去醫療艙那邊，誰來幫我一下！");
            Speech.Say(c, Talk.Help, Topic.Medic, line, $"cwpstranded{c.ID}", 120f, fresh: true);
        }

        /// <summary>
        /// The way to the caregiver failed: the bot is on its way (seeking care is its current objective) and vanilla's path
        /// there is unreachable, or the caregiver's room is one of the bot's unreachable hulls.
        /// </summary>
        private static bool Blocked(Character c, Character partner)
        {
            if (partner == null || c.AIController is not HumanAIController ai || ai.ObjectiveManager?.CurrentObjective is not AIObjectiveSeekCare) { return false; }
            return ai.PathSteering?.CurrentPath?.Unreachable == true || (partner.CurrentHull != null && ai.UnreachableHulls.Contains(partner.CurrentHull));
        }

        /// <summary>
        /// The 醫療 domain's Recover cell (2.22.0): the casualty machine. Each stranded casualty is a Carry need in the ledger
        /// (recorded; nobody takes needs as work before 2.22.2, and the care plan is 2.22.4).
        /// </summary>
        internal static Stage RecoverStage(RecoverContext c)
        {
            if (!Fixes.CasualtyMachine.On) { return Stage.Off("<CareFixes casualtymachine> 關"); }
            if (Tracker().Problem != null) { return Stage.NotCovered("傷兵狀態機的規格不成立（見紅字），照 2.21.3"); }
            SweepRuns();
            int raised = 0;
            foreach (var pair in runners)
            {
                var bot = pair.Value;
                if (bot == null || bot.Removed || bot.IsDead || !tracker.TryGet(pair.Key, out var run) || run.State != CasualtyState.Stranded || !blocked.Contains(pair.Key)) { continue; }
                var id = new StockId(StockKind.Life, pair.Key);
                string label = $"{bot.Name} 過不去醫官那邊";
                var driver = new Countdown(id, float.PositiveInfinity, WorkClass.Life, Basis.Estimated, label, bot.CurrentHull?.ID ?? 0);
                var carry = new[] { new Remedy(RemedyKind.Carry, pair.Key, 0f, CasualtyMachine.StuckTimeout) };
                c.Need(new Need(new NeedKey(id, (int)RemedyKind.Carry), driver, carry, float.PositiveInfinity, $"{label}：要人帶過去（2.22.4 的醫療計畫接手）"));
                raised++;
            }
            return Stage.Partial("傷兵狀態機在跑；過不去醫官那邊的只記成搬運需求，2.22.4 才有人接", raised);
        }
    }
}
