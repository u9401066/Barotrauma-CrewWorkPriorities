using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Who operates on whom (phase 2, &lt;Surgery operate&gt;). Every 2 s: a patient down by a bed, waiting there for
    /// surgery, or really unconscious where no bed can be used, whose plan (<see cref="PlanFor"/>) isn't empty, is wanted
    /// on the work board (2.22.9 §3.8, D-6.16: SurgeryJobs publishes the job; the board grants a medic who passes every
    /// gate: skill, tools and sutures, a painkiller when needed, no order, not hurt); every reason not to is logged in
    /// Chinese when it changes. Every second each operation is watched: a patient left open (the surgeon called away,
    /// down, gone) gets a closing job on the board, or the crew is asked on the radio. One surgeon per patient.
    /// </summary>
    internal static partial class Surgery
    {
        /// <summary>One operation (kept while anything it opened is still open).</summary>
        internal sealed class Op
        {
            public Character Patient, Surgeon, Closer;
            public OpPlan Plan;
            public readonly OpProgress Progress = new OpProgress();
            public AIObjectiveOperate Objective;
            public bool InPlace, Finished, Interrupted;
            public double Started, LastActed = double.NaN, FirstCut = double.NaN, DoseAt = double.NaN, NextUse;
            public double NotPresentSince = double.NaN, HelpSaid = double.NegativeInfinity, UnsafeSince = double.NaN;
            /// <summary>2.22.9 (§3.8): since when the closing job is wanted on the board (NaN: not wanted; someone's hands are on it).</summary>
            public double CloseSince = double.NaN;
            /// <summary>When analgesia and overdose were last looked at before a dose, and what they were (a dose in flight shows as a rise).</summary>
            public double NumbSeen = double.NaN;
            public float NumbAnalgesia, NumbOverdose;
            public AIObjective OrderAtStart;
            public string Result, Interruption;
            public (StepMove Move, float Before, double At)? Pending;
            public readonly Dictionary<string, double> WaitSince = new Dictionary<string, double>();
            public readonly Dictionary<string, int> Misses = new Dictionary<string, int>();
            /// <summary>What the surgeon is getting now and since when (null: nothing); the walk to the patient was logged.</summary>
            public Identifier? FetchId;
            public double FetchSince = double.NaN, FetchStarted = double.NaN; // FetchStarted (2.21.1): the first fetch of a run, kept when the item changes
            public int FetchHave;
            public bool WalkSaid;
            public int Doses;
            public float PeakShock;
            /// <summary>Anything this operation opened is still open (by its own record: cheap, for priorities).</summary>
            public bool Open => Progress.Opened.Any(l => !Progress.Closed.Contains(l));
            public Character Hands => Closer ?? Surgeon;
        }

        private static readonly Dictionary<Character, Op> ops = new Dictionary<Character, Op>();
        /// <summary>No new operation for this patient before then (a refusal, a failure).</summary>
        private static readonly Dictionary<Character, double> opCooldowns = new Dictionary<Character, double>();
        private static readonly Dictionary<Character, string> opNotes = new Dictionary<Character, string>();
        private static int opStarted, opDone, opAborted, opClosedUp;
        private static double nextOperate;
        /// <summary>2.22.9 review (experience-3): the round's "surgery handed to vanilla" line was written (once per round).</summary>
        private static bool offBoardSaid;
        private static readonly Identifier Unconsciousness = "unconsciousness".ToIdentifier(), Analgesia = "analgesia".ToIdentifier(),
            SafeSurgery = "safesurgery".ToIdentifier(), Shock = "traumaticshock".ToIdentifier(), Overdose = "opiateoverdose".ToIdentifier(),
            CardiacArrest = "cardiacarrest".ToIdentifier();

        /// <summary>Before the first cut, for an urgent operation (the operation is the cure: a ruptured aorta), and while open.</summary>
        internal static float PrepPriority => Math.Min(Config.TopPriority + 0.85f, AIObjectiveManager.LowestOrderPriority - 0.05f);
        internal const float UrgentPriority = AIObjectiveManager.EmergencyObjectivePriority - 2f;
        internal const float OpenPriority = AIObjectiveManager.EmergencyObjectivePriority - 1f;

        private static void ResetOps()
        {
            ops.Clear();
            opCooldowns.Clear();
            opNotes.Clear();
            ResetPlayerNotes();
            toldNoOp.Clear();
            promises.Clear();
            ResetStationCare();
            handoffs.Clear();
            bedPulls.Clear();
            ResetWants();
            SurgeryJobs.Reset();
            opStarted = opDone = opAborted = opClosedUp = 0;
            nextOperate = 0;
            offBoardSaid = false;
        }

        /// <summary>Someone is being operated on (or left open) by our bots: nobody drags them, nobody else operates.</summary>
        internal static bool Operating(Character p) => p != null && ops.ContainsKey(p);

        internal static Op OpOf(Character p) => p != null && ops.TryGetValue(p, out var op) ? op : null;

        /// <summary>
        /// Our bots' operation on <paramref name="p"/> is closing on purpose (aborted, or close-only): its suture closes an open
        /// limb before the cavity's cures are done, by design (medical.xml: redo the wash later). Recheck 2 (r2c-1).
        /// </summary>
        internal static bool ClosingOnPurpose(Character p) => OpOf(p)?.Progress is { } pr && (pr.Aborting != null || pr.CloseOnly);

        /// <summary>The bot's hands are on an operation now (its surgeon, before it is finished): it holds no lease for it.</summary>
        internal static bool Operates(Character c)
        {
            if (c == null || ops.Count == 0) { return false; }
            foreach (var op in ops.Values) { if (op.Hands == c && !op.Finished) { return true; } }
            return false;
        }

        /// <summary>The test harness: forget refusals now.</summary>
        internal static void OperateNow()
        {
            opCooldowns.Clear();
            opNotes.Clear();
            nextOperate = 0;
        }

        private static void Operations(double now, bool start)
        {
            foreach (var op in ops.Values.ToList()) { Watch(op, now); }
            SayHandoffs(now);
            // 2.22.9 review (board-1): an incision left open while the board's jobs are off still gets the radio call.
            SurgeryJobs.OffBoard(now);
            // 2.22.9 (D1): the operations are wanted on the board only; with the board's jobs off bots don't operate (vanilla).
            if (!start || !Settings.Operate || MedicalKnowledge.SurgeryRules == null || now < nextOperate) { return; }
            if (!SurgeryJobs.On)
            {
                OffBoardNote(now);
                return;
            }
            nextOperate = now + 2.0;
            PruneWants(now);
            foreach (var p in Character.CharacterList.ToList())
            {
                // 2.20.7: a passenger or dweller under full care too (Surgery.Outsiders.cs); anyone else down is noted, not skipped silently.
                if (ops.ContainsKey(p) || p.CurrentHull == null || !Candidate(p)) { continue; }
                if (opCooldowns.TryGetValue(p, out double until) && now < until) { continue; }
                // Down (where they are decides: PatientGate), or awake and waiting by a bed for surgery (not anyone walking past).
                bool waiting = (JobOf(p) is Job j && j.How == How.Walk && j.Stage == Stage.Waiting && j.Need?.Surgical == true) || PlayerWaits(p);
                if (!p.IsIncapacitated && !waiting) { continue; }
                TryStart(p, now);
            }
        }

        /// <summary>
        /// 2.22.9 review (experience-3): once a round, while the board's jobs are not on, the first downed patient CWP would
        /// otherwise consider for surgery is named in one F3 line, so a host sees why no bot operates (off means vanilla, and
        /// vanilla bots do no Neurotrauma surgery). Every 2 s at most (the operating pass's pace).
        /// </summary>
        private static void OffBoardNote(double now)
        {
            nextOperate = now + 2.0;
            if (offBoardSaid) { return; }
            foreach (var p in Character.CharacterList)
            {
                if (ops.ContainsKey(p) || p.CurrentHull == null || !p.IsIncapacitated || !Candidate(p)) { continue; }
                offBoardSaid = true;
                Log.Key(LogArea.Medical, $"[CWP 手術] 開刀交給原版（工作板的工作沒開：關、影子模式或本回合交給原版）：{p.Name} 倒下了，bot 不會替他排開刀", Color.Orange);
                return;
            }
        }

        /// <summary>
        /// What is on the patient that the crew can know (a scanner for what only it shows). 2.22.10.1 review round 6
        /// (medical-r6-3): a held sign the lapse latch counts is reported at the strength it counts from (Triage.HeldFrom),
        /// as the surgery call (LapseNeed) already does, so the drain promised isn't dropped on Neurotrauma's low step.
        /// </summary>
        internal static List<Finding> Findings(Character p, bool scans)
        {
            var list = new List<Finding>();
            var h = p.CharacterHealth;
            foreach (var a in h.GetAllAfflictions())
            {
                if (a.Strength <= 0f || !MedicalKnowledge.Known(a, scans, p)) { continue; }
                var limb = a.Prefab.LimbSpecific ? h.GetAfflictionLimb(a)?.type ?? LimbType.None : LimbType.None;
                list.Add(new Finding(a.Identifier, Math.Max(a.Strength, Triage.HeldFrom(p, a.Identifier)), limb));
            }
            return list;
        }

        private static bool SettingOn(string key) => NtBridge.Setting(key) is bool on && on;

        /// <summary>Why this patient isn't operated on now (null: they may be), and whether it would be in place.</summary>
        internal static string PatientGate(Character p, out bool inPlace)
        {
            inPlace = false;
            if (!Capabilities.Has(Capability.Surgery)) { return "沒有 Neurotrauma（或其他手術模組）"; }
            if (NotOperable(p) is string notOperable) { return notOperable; }
            // 2.20.7: CPR and the life-savers first in a cardiac arrest (DangerOf stops it at once) or a respiratory one nothing ventilates.
            if (Settings.ArrestFirst && Resuscitation.UncoveredArrest(p) is string arrest) { return $"{arrest}，先急救"; }
            if (!MayMove(p) && !OperablePlayer(p)) { return Patients.IsPlayerPatient(p) ? "是玩家（要躺上或站到病床、手術台旁，或已經倒下）" : "停滯袋、船外或不是船員"; }
            if (p.SelectedBy is Character holder && !holder.IsBot) { return $"{holder.Name} 正在處理"; }
            if (JobOf(p) is Job moving && moving.Stage == Stage.Moving) { return "正在送去病床"; }
            if (SurgeryStatesOn(p) && !ops.ContainsKey(p)) { return "身上已有開著的切口（不是 bot 開的），不碰"; }
            var hull = p.CurrentHull;
            if (hull == null || !Teamwork.Safe(hull) || hull.WaterPercentage >= 10f) { return $"房間不安全（{(hull == null ? "不在船艙裡" : Danger(hull))}）"; }
            if (WorldState.Boarded) { return "被登艦"; }
            if (WorldState.InCombat) { return "戰鬥中"; }
            float unconscious = MedicalKnowledge.Strongest(p, Unconsciousness);
            if (InZone(p) && MedicalKnowledge.Strongest(p, SafeSurgery) >= 30f) { return null; }
            bool unmovablePlayer = Fixes.SurgeryPlayerGates.On && Patients.IsPlayerPatient(p); // Hotfix 2.22.6.1 (H1): never moved or laid on the bed: in place
            if (unconscious >= 0.1f && Settings.InPlace == "unconscious" && (unmovablePlayer || BedFor(p, null, out _) == null))
            {
                inPlace = true;
                return unconscious >= 0.5f ? null : unmovablePlayer ? $"玩家不搬動，就地開刀要昏迷夠深（{unconscious:0.0}，要 0.5）" : $"不在病床旁，昏迷 {unconscious:0.0} 不夠深（要 0.5）";
            }
            if (InZone(p)) { return "在病床旁，但還沒有 safesurgery"; }
            return unconscious >= 0.1f ? "先送到病床旁（有可用的病床）" : "不在病床旁（清醒的人只在病床旁開刀）";
        }

        /// <summary>The patient's gates; passed, the operation is wanted on the board (<see cref="Want"/>). False: refused for now.</summary>
        private static bool TryStart(Character p, double now)
        {
            // First what to do (nothing: nothing to say), then whether it can be done here and now.
            var plan = PlanFor(Findings(p, Examined(p)), MedicalKnowledge.Operations, SettingOn, Settings.Procedures);
            if (plan.Empty)
            {
                if (plan.Skipped.Count > 0) { Refuse(p, string.Join("；", plan.Skipped), now, 30.0); }
                return false;
            }
            string why = PatientGate(p, out bool inPlace);
            if (why != null)
            {
                TellNoOperation(p, plan, why);
                return Refuse(p, why, now, 10.0);
            }
            double death = Triage.Of(p).Death;
            if (death < 45.0 && !plan.Urgent) { return Refuse(p, $"傷勢預測約 {death:0} 秒，先急救", now, 10.0); }
            // 2.22.9 (§3.8, D-6.16): who operates is the board's grant (SurgeryJobs); PickSurgeon and surgeryroster are deleted.
            Want(p, plan, inPlace, now);
            return true;
        }

        private static bool Refuse(Character p, string why, double now, double wait)
        {
            OpNote(p, why);
            opCooldowns[p] = now + wait;
            return false;
        }

        /// <summary>Why this medic can't operate on this patient now (null: it can; <paramref name="restricted"/> is what it can do).</summary>
        internal static string SurgeonGate(Character m, Character p, OpPlan plan, MedicalKnowledge.SurgeryRulesRow rules, out OpPlan restricted)
        {
            restricted = null;
            var manager = (m.AIController as HumanAIController)?.ObjectiveManager;
            if (manager == null) { return "不是 AI"; }
            if (manager.CurrentOrder != null) { return "有玩家命令"; }
            if (Casualty.IsWounded(m) || m.IsIncapacitated) { return "自己受傷"; }
            if (!WorldState.HasHands(m, both: true)) { return "手不能用"; }
            if (Operates(m)) { return "正在替別人開刀"; }
            // 2.22.10.1 (bringacross): a tool or suture on the other side of the dock counts: the surgeon fetches that very item (AIObjectiveOperate).
            bool kit = Settings.Kit && !rules.Kit.IsEmpty && RescueGate.ReachableOrAcross(rules.Kit, m);
            bool Has(Identifier i) => RescueGate.ReachableOrAcross(i, m) || (kit && rules.KitTools.Contains(i) && NtBridge.HasKitTool(i.Value));
            float skill = NtBridge.SurgerySkill(m);
            restricted = Restrict(plan, rules, skill, Has, Settings.SkillOpen, Settings.SkillDeep);
            if (restricted.Empty) { return restricted.Skipped.LastOrDefault() ?? "做不了"; }
            int sutures = RescueGate.ReachableOrAcrossCount(rules.Close, m);
            if (sutures < restricted.Limbs.Count) { return $"{ItemName(rules.Close)}只有 {sutures} 條／要 {restricted.Limbs.Count} 條"; }
            if (!NumbOk(MedicalKnowledge.Strongest(p, Analgesia), MedicalKnowledge.Strongest(p, Unconsciousness), StartAnalgesia) && Painkiller(m, p, carriedOnly: false) == null)
            {
                string bar = FirstAidRules.AnaesthesiaBar(p.CharacterHealth);
                return $"病人沒有止痛，也沒有能打的止痛藥（醫療 {m.GetSkillLevel("medical".ToIdentifier()):0}、鴉片類中毒 {MedicalKnowledge.Strongest(p, Overdose):0}／上限 {rules.OverdoseLimit:0}{(bar == null ? "" : $"；{bar}")}）";
            }
            return null;
        }

        /// <summary>Analgesia to open a limb with (the operation then lasts while it wears off: about 0.3 a second).</summary>
        internal const float StartAnalgesia = 8f;

        /// <summary>
        /// A painkiller this medic may give the patient now: medical.xml's &lt;SurgeryRules painkillers&gt;, the least
        /// overdose first, one the medic passes the check of for sure, not ruled out by an opiate overdose (FirstAidRules.AnaesthesiaBar), and whose
        /// dose keeps the overdose within &lt;SurgeryRules overdose&gt;. Carried (or reachable aboard).
        /// </summary>
        internal static Identifier? Painkiller(Character m, Character p, bool carriedOnly)
        {
            var rules = MedicalKnowledge.SurgeryRules;
            if (rules == null || p?.CharacterHealth == null) { return null; }
            float overdose = MedicalKnowledge.Strongest(p, Overdose);
            var makers = MedicalKnowledge.ProducersOf(Analgesia);
            foreach (var (id, dose) in rules.Painkillers.OrderBy(x => x.Value))
            {
                // Review medical-1: anaesthesia keeps the 2.22.7 overdose rule only (opiateguard's hypoxemia bar would stop the cure).
                if (!DoseOk(overdose, dose, rules.OverdoseLimit) || (FirstAidRules.IsOpiate(id) && FirstAidRules.AnaesthesiaBar(p.CharacterHealth) != null)) { continue; }
                var maker = makers.FirstOrDefault(r => r.Item == id);
                if (maker == null || !MedicalKnowledge.Sure(maker, m)) { continue; }
                bool carried = m.Inventory?.FindItem(i => i.Prefab.Identifier == id && i.Condition > 0f, recursive: true) != null;
                if (carried || (!carriedOnly && RescueGate.ReachableOrAcross(id, m))) { return id; }
            }
            return null;
        }

        private static void Start(Character p, Character m, OpPlan plan, bool inPlace, double now)
        {
            var manager = ((HumanAIController)m.AIController).ObjectiveManager;
            var op = new Op { Patient = p, Surgeon = m, Plan = plan, InPlace = inPlace, Started = now, OrderAtStart = manager.CurrentOrder };
            op.Objective = new AIObjectiveOperate(m, manager, op);
            ops[p] = op;
            // V1 grant: the surgeon the board granted (Surgery.Board StartGranted, 2.22.9)
            manager.AddObjective(op.Objective);
            opStarted++;
            opNotes.Remove(p);
            playerNotes.Remove(p);
            ForgetNoOperation(p);
            var rules = MedicalKnowledge.SurgeryRules;
            // Review round 4 (correct-r4-5): counted as the gate before counts them (over the dock too with bringacross on).
            bool kit = Settings.Kit && RescueGate.ReachableOrAcross(rules.Kit, m);
            // 2.22.9 (§9): the start's radio line is care.surgery.go, said by SurgeryJobs for the granted surgeon.
            Log.Line($"[CWP 手術] {m.Name} 替 {p.Name} 開刀：{plan.Names}（醫療 {NtBridge.SurgerySkill(m):0}；{(kit ? "手術包" : "實體器械")}；" +
                $"{ItemName(rules.Close)} {RescueGate.ReachableOrAcrossCount(rules.Close, m)} 條；{(inPlace ? $"就地（昏迷 {MedicalKnowledge.Strongest(p, Unconsciousness):0.0}）" : "在病床旁")}" +
                $"{(plan.Skipped.Count > 0 ? $"；不做：{string.Join("、", plan.Skipped)}" : "")}）", Color.LightGreen);
        }

        /// <summary>Every second: a dead patient ends it; one left open without anyone closing gets someone (or the radio).</summary>
        private static void Watch(Op op, double now)
        {
            var p = op.Patient;
            if (p.Removed || p.IsDead)
            {
                Finish(op, p.IsDead ? "病人死亡" : "病人不見了");
                ops.Remove(p);
                return;
            }
            bool open = OpenNow(op);
            if (op.Finished && !open)
            {
                ops.Remove(p);
                return;
            }
            var hands = op.Hands;
            var manager = (hands?.AIController as HumanAIController)?.ObjectiveManager;
            // Its objective is the one it works on (Present; Surgery.AtWork uses the same test, recheck 4 r4a-1).
            bool present = Present(op, now);
            if (!open && !op.Finished && !present)
            {
                // Before anything was opened: its objective gone (cleared, the surgeon gone), an order since, or never
                // getting to it (outranked for long): given up, nothing to close.
                string gone = manager == null || !manager.Objectives.Contains(op.Objective) ? "醫官不在了"
                    : manager.CurrentOrder != null && manager.CurrentOrder != op.OrderAtStart ? "醫官接到命令"
                    : now - op.Started > 120.0 && (double.IsNaN(op.LastActed) || now - op.LastActed > 30.0) ? "醫官一直在忙別的" : null;
                if (gone != null)
                {
                    Log.Line($"[CWP 手術] {op.Surgeon?.Name ?? "?"} 沒有替 {p.Name} 開刀：{gone}（還沒下刀）", Color.Orange);
                    Finish(op, gone);
                    opCooldowns[p] = now + 30.0;
                    return;
                }
            }
            if (!open || present)
            {
                op.NotPresentSince = op.CloseSince = double.NaN;
                return;
            }
            if (double.IsNaN(op.NotPresentSince)) { op.NotPresentSince = now; }
            if (!Settings.CloseUp || now - op.NotPresentSince < Settings.CloseUpDelay) { return; }
            // 2.22.9 (§3.8): the closing is a board job (SurgeryJobs); PickCloser is deleted.
            if (double.IsNaN(op.CloseSince) && MedicalKnowledge.SurgeryRules != null && !(p.SelectedBy is Character holder && !holder.IsBot)) { op.CloseSince = now; }
        }

        /// <summary>The patient is open on a limb this operation opened (by the afflictions now).</summary>
        internal static bool OpenNow(Op op)
        {
            if (op.Progress.Opened.Count == 0) { return false; }
            var v = ViewOf(op, danger: false);
            var states = OpenStates(op.Plan, MedicalKnowledge.SurgeryRules);
            return op.Progress.Opened.Any(l => IsOpen(v, l, states));
        }

        /// <summary>The operation is over for its surgeon (what is still open is the close-up's job).</summary>
        internal static void Finish(Op op, string result)
        {
            if (op.Finished) { return; }
            op.Finished = true;
            op.Result = result;
            op.Pending = null;
            // 2.21.1 (C-09): a surgeon pulling the patient back to the bed lets go (its objective no longer runs PullStep).
            EndPull(op);
            // Not again right away (a stop before the first cut would otherwise start over every 2 s).
            if (result != "完成" || op.Progress.Aborting != null || op.Progress.Failed.Count > 0) { opCooldowns[op.Patient] = Timing.TotalTime + Settings.Cooldown; }
        }

        private static string OpSummary()
        {
            if (!Settings.Operate && ops.Count == 0) { return "｜開刀：關閉（<Surgery operate>）"; }
            var now = ops.Values.Where(o => !o.Finished || o.Open).Select(o => $"{o.Hands?.Name ?? "沒有人"} 替 {o.Patient.Name} {(o.Progress.CloseOnly || o.Progress.Aborting != null ? "縫合" : string.Join("、", o.Plan.Ops.Select(x => x.Name).Distinct()))}").ToList();
            return $"｜開刀 {opStarted} 次（完成 {opDone}、中止 {opAborted}、接手縫合 {opClosedUp}）{(now.Count > 0 ? $"｜正在：{string.Join("、", now)}" : "")}";
        }

        /// <summary>For cwp_medical: the operations bots may do.</summary>
        internal static IEnumerable<string> OpsReport()
        {
            var rules = MedicalKnowledge.SurgeryRules;
            if (rules == null) { yield return "  開刀：medical.xml 沒有 <SurgeryRules>/<Open>，bot 不開刀"; yield break; }
            yield return $"  開刀（<Surgery operate={(Settings.Operate ? "true" : "false")}>）：{string.Join(" → ", rules.Open.Select(s => s.Label))} → 術式 → {rules.CloseLabel}；" +
                $"醫療 {Settings.SkillOpen:0}（鑽骨、植入 {Settings.SkillDeep:0}）；止痛藥 {string.Join("、", rules.Painkillers.Select(x => $"{ItemName(x.Key)}（中毒 +{x.Value:0}）"))}，中毒上限 {rules.OverdoseLimit:0}";
            foreach (var o in MedicalKnowledge.Operations)
            {
                bool allowed = Settings.Procedures == null || Settings.Procedures.Contains(o.Id);
                yield return $"  <Operation {o.Id}> {o.Name}：{string.Join(",", o.Afflictions)} ≥{o.From:0}（{o.Limb}）{(o.Steps.Count > 0 ? $" → {string.Join(" → ", o.Steps.Select(s => s.Label))}" : "，撐開後縫合")}" +
                    $"{(o.Urgent ? "，急" : "")}{(o.Unless.Length > 0 ? $"，{o.Unless} 開著時不做" : "")}{(allowed ? "" : "，沒開放")}";
            }
        }
    }
}
