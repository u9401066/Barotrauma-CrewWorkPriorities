// 2.22.9 K2 (SPEC-2.22.9 §3.8, D-6.16, D-9.10): Surgery's side of the surgeon and the closer on the work board. The 2-s
// operating pass (Surgery.Operate.cs) no longer picks: a patient that passes its gates is wanted here, and SurgeryJobs
// publishes the want as a BoardJob; the board's grant starts the operation with the granted medic (StartGranted) and a
// close-up with the granted closer (CloseGranted). The closer's gate is PickCloser's old test (a caregiver first, then the
// nearest, as a cost term in SurgeryJobs).
// Ref R133: FakeFishGames/Barotrauma v1.15.40.0 Characters/AI/Objectives/AIObjectiveRescueAll.cs IsValidTarget (idea only:
// vanilla's medic loop treats whoever CWP's own jobs leave; nothing copied).
using Barotrauma;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>Surgery's wants on the board and the grant's start (2.22.9 §3.8).</summary>
    internal static partial class Surgery
    {
        /// <summary>One operation the operating pass wants on the board.</summary>
        internal sealed class OpWant
        {
            /// <summary>The patient.</summary>
            public Character Patient;
            /// <summary>What to do (the plan before a surgeon's own restriction).</summary>
            public OpPlan Plan;
            /// <summary>In place (unconscious where no bed can be used), else by a bed.</summary>
            public bool InPlace;
            /// <summary>The job's class: Life when the plan is urgent or the patient has a death clock (SurgeryNeed's expression).</summary>
            public bool Life;
            /// <summary>2.22.10.2 K2 (&lt;CareFixes urgentonly&gt;): the plan was cut to its urgent operations.</summary>
            public bool UrgentOnly;
            /// <summary>When the pass last wanted it.</summary>
            public double At;
        }

        /// <summary>A want older than this is not published (the pass runs every 2 s).</summary>
        internal const double WantFresh = 5.0;
        /// <summary>A want is forgotten this long after the pass last wanted it.</summary>
        private const double WantForget = 30.0;

        /// <summary>The wants by patient.</summary>
        private static readonly Dictionary<Character, OpWant> wants = new Dictionary<Character, OpWant>();
        /// <summary>Wants to forget (reused).</summary>
        private static readonly List<Character> wantsGone = new List<Character>();

        /// <summary>The wants (SurgeryJobs publishes the fresh ones; a struct enumerator, no allocation).</summary>
        internal static Dictionary<Character, OpWant>.ValueCollection WantList => wants.Values;

        /// <summary>The operations under way or left open (SurgeryJobs publishes their jobs; a struct enumerator).</summary>
        internal static Dictionary<Character, Op>.ValueCollection OpList => ops.Values;

        /// <summary>The fresh want for this patient (null: none, stale, or an operation already under way).</summary>
        internal static OpWant WantOf(Character p, double now) =>
            p != null && wants.TryGetValue(p, out var w) && now - w.At <= WantFresh && !ops.ContainsKey(p) ? w : null;

        /// <summary>The operating pass wants this operation now (the board decides who).</summary>
        private static void Want(Character p, OpPlan plan, bool inPlace, double now)
        {
            if (!wants.TryGetValue(p, out var w)) { wants[p] = w = new OpWant { Patient = p }; }
            w.Plan = plan;
            w.InPlace = inPlace;
            w.Life = plan.Urgent || Dying(p);
            w.At = now;
        }

        /// <summary>Forgets wants of patients gone, operated on, or not wanted for <see cref="WantForget"/> s.</summary>
        private static void PruneWants(double now)
        {
            if (wants.Count == 0) { return; }
            wantsGone.Clear();
            foreach (var pair in wants)
            {
                var p = pair.Key;
                if (p.Removed || p.IsDead || ops.ContainsKey(p) || now - pair.Value.At > WantForget) { wantsGone.Add(p); }
            }
            foreach (var p in wantsGone) { wants.Remove(p); }
            wantsGone.Clear();
        }

        /// <summary>
        /// The board granted <paramref name="m"/> the operation on <paramref name="p"/>: the surgeon's gate again (what it can
        /// do), then the start. Null: not now (<paramref name="why"/>: the want gone, or the gate changed since the appraisal).
        /// </summary>
        internal static Op StartGranted(Character p, Character m, double now, out string why)
        {
            var rules = MedicalKnowledge.SurgeryRules;
            var w = WantOf(p, now);
            if (rules == null || w == null || m?.AIController is not HumanAIController)
            {
                why = "不需要了";
                return null;
            }
            why = PatientGate(p, w.Plan, out bool inPlace);
            // 2.23.0 K5 (<Consent mode>): his word may have run out or been taken back since the pass wanted it.
            why ??= ConsentGate(p, w.Plan, now, ask: false);
            if (why != null) { return null; }
            why = SurgeonGate(m, p, w.Plan, rules, out var restricted);
            if (why != null) { return null; }
            wants.Remove(p);
            Start(p, m, restricted, inPlace, now);
            if (OpOf(p) is Op started) { started.UrgentOnly = w.UrgentOnly; }
            return OpOf(p);
        }

        /// <summary>
        /// Why <paramref name="c"/> can't close <paramref name="p"/> (null: it can): PickCloser's old gate (managed, no order,
        /// not hurt, both hands, not on another operation, the closing skill and a suture within reach).
        /// </summary>
        internal static string CloserGate(Character c, Character p, MedicalKnowledge.SurgeryRulesRow rules)
        {
            if (c == p || !Config.IsManagedBot(c) || c.AIController is not HumanAIController ai) { return "不是能縫合的船員"; }
            if (ai.ObjectiveManager.CurrentOrder != null) { return "有玩家命令"; }
            if (Casualty.IsWounded(c) || c.IsIncapacitated) { return "自己受傷"; }
            if (!WorldState.HasHands(c, both: true)) { return "手不能用"; }
            foreach (var o in ops.Values)
            {
                if (o.Hands == c && !o.Finished) { return "正在替別人開刀"; }
            }
            if (NtBridge.SurgerySkill(c) < System.Math.Max(rules.CloseSkill, Settings.SkillOpen)) { return "技能不足"; }
            // 2.22.10.2 K2: an open patient is a life at stake: the supply source counts both sides of the dock (bringacross).
            return SupplySource.Count(rules.Close, SupplyAsk.Surgery(c, p, null, life: true)) > 0 ? null : $"拿不到{ItemName(rules.Close)}";
        }

        /// <summary>
        /// The board granted <paramref name="closer"/> the closing of <paramref name="op"/> (PickCloser's old start): the
        /// operation becomes a close-up, the closer's objective is made and added. Null: not now (the gate changed).
        /// </summary>
        internal static AIObjectiveOperate CloseGranted(Op op, Character closer, double now, out string why)
        {
            var rules = MedicalKnowledge.SurgeryRules;
            var p = op?.Patient;
            why = p == null || rules == null || !ops.TryGetValue(p, out var live) || live != op ? "不需要了" : CloserGate(closer, p, rules);
            if (why != null) { return null; }
            var manager = ((HumanAIController)closer.AIController).ObjectiveManager;
            string left = op.By != null ? $"{op.By.Name} 開的，沒有縫" : op.Hands == null ? "原本的醫官不在" : $"{op.Hands.Name} 不在（{(op.Hands.IsIncapacitated ? "倒下" : "被叫走")}）";
            op.Progress.Aborting ??= left;
            op.Progress.CloseOnly = true;
            op.Finished = false;
            op.Closer = closer;
            op.Pending = null;
            op.NotPresentSince = op.CloseSince = double.NaN;
            op.LastActed = double.NaN;
            (op.FetchId, op.FetchSince, op.FetchStarted, op.FetchHave, op.WalkSaid) = (null, double.NaN, double.NaN, 0, false);
            // 2.22.10.2 review (correctness-2, supply-3): the closer fetches with the ask its gate counted with (its access, a life at
            // stake: over the dock with bringacross), and its own re-picks; the first surgeon's pick is let go.
            ReleasePick(op);
            (op.GaveUp, op.Repicks, op.WaitSaid) = (null, 0, Identifier.Empty);
            op.CarriedBefore.Clear();
            StartClosing(op);
            op.Ask = SupplyAsk.Surgery(closer, p, null, life: true).WithKey(SurgeryJobs.OperateKey(p));
            op.Objective = new AIObjectiveOperate(closer, manager, op);
            // V1 grant: the closer the board granted (2.22.9)
            manager.AddObjective(op.Objective);
            opClosedUp++;
            Log.Problem(LogArea.Medical, $"[CWP 手術] {p.Name} 開刀開到一半（{left}）→ {closer.Name} 去縫合", Microsoft.Xna.Framework.Color.Orange);
            return op.Objective;
        }

        /// <summary>
        /// Nobody can close <paramref name="op"/> (its closing job had no grant): the old radio call for help, at most every 60
        /// s, by the nearest managed bot. Returns the reason (for the self-check's dead letter).
        /// </summary>
        internal static string NoCloser(Op op, double now)
        {
            var rules = MedicalKnowledge.SurgeryRules;
            var p = op.Patient;
            string why = rules == null ? "沒有手術規則" : $"要醫療 {System.Math.Max(rules.CloseSkill, Settings.SkillOpen):0} 和{ItemName(rules.Close)}";
            if (rules == null || now - op.HelpSaid < 60.0) { return why; }
            op.HelpSaid = now;
            Log.Problem(LogArea.Medical, $"[CWP 手術] {p.Name} 開刀開到一半，沒有人能縫合（{why}）→ 用無線電求助", Microsoft.Xna.Framework.Color.Red);
            if (NearestBot(p) is Character speaker)
            {
                Speech.Say(speaker, Talk.Help, Topic.Medic, $"{p.DisplayName}開刀開到一半沒人縫，需要有人帶{ItemName(rules.Close)}過去！", $"cwpophelp{p.ID}", 60f);
            }
            return why;
        }

        /// <summary>
        /// Nobody can operate on <paramref name="p"/> (the job offered with no grant): the reason as the operating pass's note
        /// (CarePlan's Operate reason, a player's console line) and an outsider's radio line, as PickSurgeon's refusal did.
        /// </summary>
        internal static void NoSurgeon(Character p, string why)
        {
            if (p == null || why == null) { return; }
            TellNoOperation(p, wants.TryGetValue(p, out var w) ? w.Plan : null, why);
            OpNote(p, why);
        }

        /// <summary>The nearest managed bot that can speak, not the patient (null: none).</summary>
        internal static Character NearestBot(Character p)
        {
            Character best = null;
            float bestDistance = float.MaxValue;
            foreach (var c in Character.CharacterList)
            {
                if (c == p || !Config.IsManagedBot(c) || c.IsIncapacitated) { continue; }
                float d = Microsoft.Xna.Framework.Vector2.DistanceSquared(c.WorldPosition, p.WorldPosition);
                if (d < bestDistance) { (best, bestDistance) = (c, d); }
            }
            return best;
        }

        /// <summary>
        /// 2.22.9 recheck 3 (r3b-1), recheck 4 (r4a-1): someone is at work on <paramref name="p"/>'s operation now, by the
        /// same presence test as the operating pass's watch (<see cref="Present"/>). An incision left with no hands, or whose
        /// surgeon was taken away (outranked by an escape or a fight), is not: the patient's Treat offer, its plan's Treat step
        /// and the CPR call stay (never a second casualty). The surgery and closing leases are held by the operation's own hands
        /// (StartGranted, CloseGranted), so a live or parked lease alone no longer counts.
        /// </summary>
        internal static bool AtWork(Character p) =>
            p != null && ops.Count != 0 && ops.TryGetValue(p, out var op) && Present(op, Timing.TotalTime);

        /// <summary>
        /// The operation's hands are at work on it: up, before the end, the operation on its list and either its current
        /// objective or acted within 2 s (Act doesn't run while a sub-objective fetches or walks, so not by LastActed alone).
        /// </summary>
        internal static bool Present(Op op, double now)
        {
            var hands = op.Hands;
            if (op.Finished || !Up(hands) || hands.AIController is not HumanAIController ai) { return false; }
            var manager = ai.ObjectiveManager;
            return manager.Objectives.Contains(op.Objective) &&
                (manager.CurrentObjective == op.Objective || (!double.IsNaN(op.LastActed) && now - op.LastActed < 2.0));
        }

        /// <summary>
        /// 2.22.9 recheck 4 (r4a-2): <paramref name="bot"/> is the hands of <paramref name="p"/>'s operation (its surgeon, or its
        /// closer once one took over): the dose self-checks exempt only the operation's own doses, not a Treat medic's.
        /// Recheck 5 (r5a-3): and only while those hands are at work on it (<see cref="Present"/>; the operation's own doses
        /// come from its Act, so they stay exempt): a former surgeon granted Treat on an incision left open is checked.
        /// </summary>
        internal static bool OperatedBy(Character p, Character bot) =>
            p != null && bot != null && ops.Count != 0 && ops.TryGetValue(p, out var op) && op.Hands == bot && Present(op, Timing.TotalTime);

        /// <summary>A bot that can work: there, alive and not down.</summary>
        private static bool Up(Character c) => c != null && !c.Removed && !c.IsDead && !c.IsIncapacitated;

        /// <summary>Round start: the wants forgotten.</summary>
        private static void ResetWants() => wants.Clear();
    }
}
