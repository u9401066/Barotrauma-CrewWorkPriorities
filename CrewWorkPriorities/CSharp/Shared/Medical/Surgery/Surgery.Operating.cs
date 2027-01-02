using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Doing what the step machine says, for <see cref="AIObjectiveOperate"/>: what is on the patient (<see cref="ViewOf"/>,
    /// and what makes it stop: danger, an order, a worse patient, a limb exposed out of the safe conditions), using an item
    /// on the right limb (a real one carried, else the surgical kit's tool as its button does), checking a second later
    /// that it worked (Neurotrauma's tools silently do nothing when a condition fails), the painkiller first, waits with a
    /// limit, what to fetch before the first cut (never after it), and the log line of every step.
    /// </summary>
    internal static partial class Surgery
    {
        private const double VerifyDelay = 1.0, UseEvery = 1.0, WaitLimit = 30.0, DoseWait = 40.0, MaxOperation = 360.0;
        private const int MaxDoses = 2, MaxSutureTries = 3;

        /// <summary>The patient now, for the step machine (<paramref name="danger"/>: also why to stop).</summary>
        internal static OpView ViewOf(Op op, bool danger = true)
        {
            var v = new OpView { InPlace = op.InPlace };
            var h = op.Patient.CharacterHealth;
            if (h == null) { return v; }
            foreach (var a in h.GetAllAfflictions())
            {
                if (a.Strength <= 0f) { continue; }
                v.Set(a.Identifier, a.Prefab.LimbSpecific ? h.GetAfflictionLimb(a)?.type ?? LimbType.None : LimbType.None, a.Strength);
            }
            float analgesia = v.Get(Analgesia, LimbType.None), unconscious = v.Get(Unconsciousness, LimbType.None);
            v.Numb = NumbOk(analgesia, unconscious, 2f);
            // 2.22.10.2 K2 (<CareFixes propofol>): under Neurotrauma's anesthesia the bar is its own analgesia (StartBar).
            v.NumbToStart = NumbOk(analgesia, unconscious, StartBar(v.Get(Anesthesia, LimbType.None)));
            v.Safe = SafeOk(v.Get(SafeSurgery, LimbType.None), unconscious);
            v.Deep = unconscious >= 0.5f;
            if (danger) { v.Danger = DangerOf(op, v); }
            return v;
        }

        private static string DangerOf(Op op, OpView v)
        {
            var p = op.Patient;
            double now = GameClock.Now;
            bool cut = op.Progress.Opened.Count > 0;
            // 2.21.2: a player may be operated on while at the bed or down (OperablePlayer); walking away ends it (closed up first).
            if (!p.IsBot && !OperablePlayer(p)) { return "玩家離開了病床"; }
            if (!Settings.Operate || !Active) { return "開刀功能關閉"; }
            var hull = p.CurrentHull;
            if (hull == null || !Teamwork.Safe(hull) || hull.WaterPercentage >= 10f) { return $"房間不安全（{(hull == null ? "不在船艙裡" : Danger(hull))}）"; }
            if (WorldState.Boarded) { return "被登艦"; }
            if (!cut && WorldState.InCombat) { return "戰鬥中"; }
            float shock = v.Get(Shock, LimbType.None);
            op.PeakShock = Math.Max(op.PeakShock, shock);
            if (shock >= Settings.ShockAbort) { return $"創傷性休克 {shock:0}"; }
            // 2.22.10.2 K2 (<CareFixes cutinarrest>): an in-place operation on the arrest's cause goes on while someone does CPR.
            // Recheck 2 (r2a-3): only a cardiac arrest is tested here, as in 2.22.10.1; a respiratory arrest is gated at the start
            // (PatientGate) only. Stopping an open patient on one nobody covers (CWP's CPR waits for low oxygen, Resuscitation.NeedsCpr)
            // would stop the very drainage that ends it: left for 2.23 (decisionLog).
            if (v.Get(CardiacArrest, LimbType.None) > 0.5f && ArrestDanger(op, now) is string arrest) { return arrest; }
            var m = op.Hands;
            if (m != null && m == op.Surgeon)
            {
                var manager = (m.AIController as HumanAIController)?.ObjectiveManager;
                if (manager?.CurrentOrder != null && manager.CurrentOrder != op.OrderAtStart) { return "接到命令"; }
                if (Casualty.IsWounded(m)) { return "醫官自己受傷"; }
            }
            if (op.Interrupted && cut) { return op.Interruption ?? "被打斷"; }
            if (now - op.Started > MaxOperation) { return $"手術太久（{now - op.Started:0} 秒）"; }
            // A retracted or drilled limb out of the safe conditions: at once away from a bed (waking up), after 3 s by one (pushed out).
            var exposedStates = MedicalKnowledge.SurgeryRules?.Open.Where(s => s.Safe).Select(s => s.State)
                .Concat(op.Plan.Ops.SelectMany(o => o.Steps).Where(s => s.Safe && !s.State.IsEmpty).Select(s => s.State)).ToList();
            bool exposed = exposedStates != null && op.Progress.Opened.Any(l => exposedStates.Any(s => v.Get(s, l) > 0.1f));
            if (!exposed || v.Safe)
            {
                BackInBed(op);
                return null;
            }
            // By a bed: the grace and the pull back of <CareFixes bedrange> (Surgery.BedRange.cs).
            return op.InPlace ? "病人醒來了（撐開的部位沒有保護）" : OutOfBed(op, now);
        }

        /// <summary>Carries a usable one (condition above 0).</summary>
        private static int Carried(Character m, Identifier id) => m?.Inventory?.FindAllItems(i => i.Prefab.Identifier == id && i.Condition > 0f, recursive: true).Count ?? 0;

        /// <summary>
        /// This tool comes from a surgical kit the medic carries (real consumables never do). 2.22.10.2 K2: the kit the way
        /// Neurotrauma asks for one (NtBridge.KitCarried: its surgerykit, or a mod's kit that answers the same call).
        /// </summary>
        internal static bool KitFor(Character m, Identifier item)
        {
            var rules = MedicalKnowledge.SurgeryRules;
            return rules != null && Settings.Kit && rules.KitTools.Contains(item) && NtBridge.KitCarried(m) && NtBridge.HasKitTool(item.Value);
        }

        /// <summary>Close enough to work on the patient (the kit's own sight check is made when it is used).</summary>
        internal static bool Near(Character m, Character p) => Vector2.Distance(m.WorldPosition, p.WorldPosition) < 120f;

        /// <summary>
        /// Uses the item on the limb: a real one if carried or laid by the patient (2.23.1, Surgery.Laid.cs), with
        /// <paramref name="loaded"/> put into it first when the step says so, else the kit's tool. False with why when it couldn't.
        /// </summary>
        internal static bool Apply(Op op, Identifier item, LimbType limbType, out string how, Identifier loaded = default)
        {
            var m = op.Hands;
            var p = op.Patient;
            var limb = p.AnimController?.GetLimb(limbType);
            if (limb == null || limb.IsSevered) { how = $"沒有{LimbName(limbType)}"; return false; }
            var physical = m.Inventory?.FindItem(i => i.Prefab.Identifier == item && i.Condition > 0f, recursive: true) ?? LaidItem(op, item);
            if (physical != null)
            {
                if (!loaded.IsEmpty && !Load(m, physical, loaded, out how)) { return false; }
                physical.ApplyTreatment(m, p, limb);
                how = "";
                return true;
            }
            return UseKit(m, p, item, limb, out how);
        }

        /// <summary>The kit's tool on this limb, as the kit's button does it (<see cref="KitFor"/>); false with why. Nobody asks for sight of himself.</summary>
        private static bool UseKit(Character m, Character p, Identifier item, Limb limb, out string how)
        {
            how = $"沒有{ItemName(item)}";
            if (!KitFor(m, item)) { return false; }
            if (m != p && !m.CanInteractWith(p, 200f)) { how = "手術包要 2 公尺內看得到病人"; return false; }
            if (NtBridge.KitTool(item.Value, m, p, limb, out string why)) { how = "（手術包）"; return true; }
            how = why;
            return false;
        }

        /// <summary>This caregiver has the tool on it now: the item, or a kit that stands in for it (the ward round's shears, 2.26.0).</summary>
        internal static bool AtHand(Character m, Identifier item) => CarriedUsable(m, item) || KitFor(m, item);

        /// <summary>One use of a tool on a limb outside an operation: the item carried, else the kit's (2.26.0, the ward round's dressings).</summary>
        internal static bool UseTool(Character m, Character p, Identifier item, LimbType limbType, out string how)
        {
            how = "";
            if (p.AnimController?.GetLimb(limbType) is not Limb limb || limb.IsSevered) { how = $"沒有{LimbName(limbType)}"; return false; }
            if (m.Inventory?.FindItem(i => i.Prefab.Identifier == item && i.Condition > 0f, recursive: true) is not Item own) { return UseKit(m, p, item, limb, out how); }
            // Not a rescuer's choice of medicine: the dose checks leave it out, as the blood draw's.
            DoseLog.OwnUse++;
            try { own.ApplyTreatment(m, p, limb); }
            finally { DoseLog.OwnUse--; }
            return true;
        }

        /// <summary>
        /// The item holds what the step needs (Neurotrauma's sprayer reads its first slot): already in it, or one the medic
        /// carries is put in, what was in there before going back to the medic. False with why when there is none.
        /// </summary>
        private static bool Load(Character m, Item item, Identifier loaded, out string how)
        {
            how = "";
            var inside = item.OwnInventory;
            if (inside == null) { how = $"{item.Name}裝不了{ItemName(loaded)}"; return false; }
            var first = inside.GetItemAt(0);
            if (first != null && first.Prefab.Identifier == loaded && first.Condition > 0f) { return true; }
            var fill = m.Inventory?.FindItem(i => i.Prefab.Identifier == loaded && i.Condition > 0f && i.ParentInventory != inside, recursive: true);
            if (fill == null) { how = $"沒有{ItemName(loaded)}可以裝進{item.Name}"; return false; }
            if (first != null && !m.Inventory.TryPutItem(first, m, CharacterInventory.AnySlot)) { first.Drop(m); }
            if (inside.TryPutItem(fill, m)) { return true; }
            how = $"{ItemName(loaded)}裝不進{item.Name}";
            return false;
        }

        /// <summary>What a move changes, read off the view: the open states (closing), its state, or what it cures.</summary>
        private static float Measure(Op op, OpView v, StepMove m)
        {
            if (m.Move == Move.Close) { return OpenStates(op.Plan, MedicalKnowledge.SurgeryRules).Select(s => v.Get(s, m.Limb)).DefaultIfEmpty(0f).Max(); }
            if (m.Step == null) { return 0f; }
            return !m.Step.State.IsEmpty ? v.Get(m.Step.State, m.Limb) : m.Step.Cures.Select(c => v.Get(c, m.Limb)).DefaultIfEmpty(0f).Max();
        }

        private static string Label(StepMove m) => m.Move == Move.Close ? MedicalKnowledge.SurgeryRules?.CloseLabel ?? "縫合" : m.Step?.Label ?? m.Move.ToString();

        private static void StepLog(Op op, StepMove m, string what, OpView v, Color color)
        {
            Log.Line($"[CWP 手術] {op.Hands?.Name ?? "?"} → {op.Patient.Name}（{LimbName(m.Limb)}）：{Label(m)}{what}" +
                $"（safesurgery {v.Get(SafeSurgery, LimbType.None):0}、止痛 {v.Get(Analgesia, LimbType.None):0}、昏迷 {v.Get(Unconsciousness, LimbType.None):0.0}；休克 {v.Get(Shock, LimbType.None):0}）", color);
        }

        /// <summary>One think of the operation: check the last use, then the next move. True when the operation is over for this objective.</summary>
        internal static bool Think(Op op, double now)
        {
            if (HandoverBeforeCut(op, now)) { return true; }
            var rules = MedicalKnowledge.SurgeryRules;
            if (rules == null) { Stopped(op, "medical.xml 沒有開刀的資料"); return true; }
            var v = ViewOf(op);
            if (op.Pending is var pending && pending != null)
            {
                // R20 hold: a step is verified VerifyDelay after it was used
                if (now - pending.Value.At < VerifyDelay) { return false; }
                Verify(op, v);
                if (op.Finished) { return true; }
                v = ViewOf(op);
            }
            // 2.22.10.2 K2 (<CareFixes cutinarrest>): in arrest the needle goes in before the first cut.
            if (v.Danger == null && NeedleStep(op, now)) { return false; }
            return Execute(op, Next(op.Plan, rules, op.Progress, v), v, now);
        }

        private static bool Execute(Op op, StepMove move, OpView v, double now)
        {
            var rules = MedicalKnowledge.SurgeryRules;
            switch (move.Move)
            {
                case Move.Done:
                    Completed(op, v);
                    return true;
                case Move.Stop:
                    Stopped(op, move.Why);
                    return true;
                case Move.Abort:
                    Abort(op, move.Why);
                    return false;
                case Move.Numb:
                    return NumbStep(op, v, now);
                case Move.Wait:
                    if (!op.WaitSince.TryGetValue(move.Key, out double since)) { op.WaitSince[move.Key] = since = now; }
                    if (now - since > WaitLimit) { Abort(op, $"等{Label(move)}太久（{now - since:0} 秒）"); }
                    return false;
            }
            // Use or Close.
            // R20 instance: one operation's next use
            if (now < op.NextUse) { return false; }
            var item = move.Move == Move.Close ? rules.Close : move.Step.Item;
            float before = Measure(op, v, move);
            if (!Apply(op, item, move.Limb, out string how, move.Move == Move.Close ? default : move.Step.Loaded))
            {
                StepLog(op, move, $" ✗ {how}", v, Color.Orange);
                if (move.Move == Move.Close)
                {
                    Stopped(op, $"{how}，縫不了");
                    return true;
                }
                if (move.Op == null) { Abort(op, $"{Label(move)}：{how}"); }
                else
                {
                    op.Progress.Failed.Add(move.Op.Id);
                    Log.Problem(LogArea.Medical, $"[CWP 手術] {op.Hands.Name} 放棄替 {op.Patient.Name} {move.Op.Name}：{how}", Color.Orange);
                }
                return false;
            }
            if (move.Move == Move.Use && move.Step == rules.Open[0])
            {
                op.Progress.Opened.Add(move.Limb);
                if (double.IsNaN(op.FirstCut)) { op.FirstCut = now; }
            }
            op.Pending = (move, before, now);
            // An item that holds what it uses (Neurotrauma's sprayer) is at condition 0 for 2 s after every use.
            op.NextUse = now + (move.Step?.Loaded.IsEmpty == false ? 3.0 : UseEvery);
            StepLog(op, move, $" …{how}", v, Color.LightBlue);
            return false;
        }

        /// <summary>A second after a use: did it work? Too many misses abort (opening), give the operation up (its steps), or stop (closing).</summary>
        private static void Verify(Op op, OpView v)
        {
            var (move, before, _) = op.Pending.Value;
            op.Pending = null;
            float after = Measure(op, v, move);
            string key = move.Key;
            if (Worked(move, before, after, MedicalKnowledge.SurgeryRules))
            {
                op.Misses.Remove(key);
                op.WaitSince.Clear();
                if (move.Move == Move.Close) { op.Progress.Closed.Add(move.Limb); }
                else if (move.Step.Cures.Length > 0) { op.Progress.Uses[key] = op.Progress.Uses.GetValueOrDefault(key) + 1; }
                StepLog(op, move, $" ✓（{before:0} → {after:0}）", v, Color.LightGreen);
                return;
            }
            bool missedCut = UndoMissedCut(move, op.Plan, MedicalKnowledge.SurgeryRules, op.Progress, v);
            if (missedCut && op.Progress.Opened.Count == 0) { op.FirstCut = double.NaN; }
            int misses = op.Misses[key] = op.Misses.GetValueOrDefault(key) + 1;
            StepLog(op, move, $" ✗ 沒有作用（{before:0} → {after:0}，第 {misses} 次）", v, Color.Orange);
            if (move.Move == Move.Close)
            {
                if (misses >= MaxSutureTries) { Stopped(op, $"{Label(move)} {misses} 次都沒有縫起來"); }
                return;
            }
            if (missedCut && HandoverBeforeCut(op, GameClock.Now)) { return; }
            if (misses < Settings.MaxAttempts) { return; }
            if (missedCut && !op.Open) { Incomplete(op, $"{Label(move)}沒有作用（{misses} 次）"); return; }
            if (move.Op == null) { Abort(op, $"{Label(move)}沒有作用（{misses} 次）"); }
            else
            {
                op.Progress.Failed.Add(move.Op.Id);
                Log.Problem(LogArea.Medical, $"[CWP 手術] {op.Hands.Name} 放棄替 {op.Patient.Name} {move.Op.Name}：{Label(move)} {misses} 次沒有作用", Color.Orange);
            }
        }

        /// <summary>The painkiller before cutting, or a top-up: one the medic carries and may give; waits for it to work.</summary>
        private static bool NumbStep(Op op, OpView v, double now)
        {
            var rules = MedicalKnowledge.SurgeryRules;
            var m = op.Hands;
            var p = op.Patient;
            if (!double.IsNaN(op.DoseAt) && now - op.DoseAt < DoseWait) { return false; }
            float analgesia = v.Get(Analgesia, LimbType.None), overdose = v.Get(Overdose, LimbType.None);
            // Someone else's dose may still be working its way in (analgesia or the overdose rising): look twice, 2 s apart.
            if (double.IsNaN(op.NumbSeen) || now - op.NumbSeen > 10.0 || analgesia > op.NumbAnalgesia + 0.2f || overdose > op.NumbOverdose + 0.2f)
            {
                (op.NumbSeen, op.NumbAnalgesia, op.NumbOverdose) = (now, analgesia, overdose);
                return false;
            }
            // R20 hold: numbness must have been seen 2 s before a dose
            if (now - op.NumbSeen < 2.0) { return false; }
            var id = op.Doses < MaxDoses ? Painkiller(m, p, carriedOnly: true) : null;
            if (id == null)
            {
                string bar = FirstAidRules.AnaesthesiaBar(p.CharacterHealth);
                string why = $"沒有能打的止痛藥（止痛 {analgesia:0}、鴉片類中毒 {overdose:0}／上限 {rules.OverdoseLimit:0}、已打 {op.Doses} 劑{(bar == null ? "" : $"；{bar}")}）";
                if (op.Open) { Abort(op, $"止痛退了，{why}"); return false; }
                Stopped(op, why);
                return true;
            }
            var item = m.Inventory.FindItem(i => i.Prefab.Identifier == id.Value && i.Condition > 0f, recursive: true);
            var torso = p.AnimController?.GetLimb(LimbType.Torso);
            if (item == null || torso == null) { return false; }
            item.ApplyTreatment(m, p, torso);
            op.DoseAt = now;
            op.Doses++;
            op.NumbSeen = double.NaN;
            // 2.22.10.2 K2: an anaesthetic (propofol) has no overdose row (DoseWords).
            Log.Line($"[CWP 手術] {m.Name} 先給 {p.Name} 打 {ItemName(id.Value)}（止痛 {analgesia:0}、鴉片類中毒 {overdose:0}，{DoseWords(id.Value, rules)}）",
                Color.LightBlue);
            return false;
        }

        private static void Abort(Op op, string why)
        {
            if (op.Progress.Aborting != null) { return; }
            op.Progress.Aborting = why;
            op.Pending = null;
            StartClosing(op);
            opAborted++;
            AuditAbort(op, why);
            Log.Line($"[CWP 手術] {op.Hands?.Name ?? "?"} 中止替 {op.Patient.Name} 開刀：{why} → 先把打開的部位縫起來（{string.Join("、", op.Progress.Opened.Where(l => !op.Progress.Closed.Contains(l)).Select(LimbName))}）", Color.Orange);
            if (op.Hands != null) { Speech.Say(op.Hands, Talk.Report, Topic.Medic, $"{op.Patient.DisplayName}的手術先停下來（{why}），我先把傷口縫起來。", $"cwpopabort{op.Patient.ID}", 60f, fresh: true); }
        }

        /// <summary>Over without finishing (nothing open: why not; something open: it waits for the close-up).</summary>
        private static void Stopped(Op op, string why)
        {
            bool open = OpenNow(op);
            if (op.Progress.Opened.Count == 0) { OpNote(op.Patient, why); }
            else if (open) { Log.Line($"[CWP 手術] {op.Hands?.Name ?? "?"} 停下替 {op.Patient.Name} 開刀：{why}，還有打開的部位 → 等人縫合", Color.Red); }
            else { Log.Line($"[CWP 手術] {op.Hands?.Name ?? "?"} 結束 {op.Patient.Name} 的手術：{why}（打開的部位都縫好了）", Color.LightBlue); }
            Finish(op, why);
        }

        private static void Incomplete(Op op, string why)
        {
            opAborted++;
            AuditAbort(op, why);
            Log.Problem(LogArea.Medical, $"[CWP 手術] {op.Patient.Name} 手術未完成：{why}", Color.Orange);
            if (op.Hands != null)
            {
                Speech.Say(op.Hands, Talk.Alert, Topic.Medic, Lines.Get("care.surgery.incomplete", "[patient]的手術已經結束，傷勢還沒解除，需要再評估。", ("patient", op.Patient.DisplayName)), $"cwpopabort{op.Patient.ID}", 60f);
            }
            Stopped(op, why);
        }

        private static void Completed(Op op, OpView v)
        {
            if (!SurgeryResults(op.Plan, op.Progress, v, out var results)) { Incomplete(op, string.Join("、", results)); return; }
            double now = GameClock.Now;
            if (op.Progress.Aborting == null) { opDone++; }
            Log.Line($"[CWP 手術] {op.Hands?.Name ?? "?"} 替 {op.Patient.Name} 開刀完成：{string.Join("、", results)}（從下刀 {(double.IsNaN(op.FirstCut) ? 0 : now - op.FirstCut):0} 秒，休克最高 {op.PeakShock:0}，止痛藥 {op.Doses} 劑）", Color.LightGreen);
            if (op.Hands != null) { Speech.Say(op.Hands, Talk.Report, Topic.Medic, $"{op.Patient.DisplayName}的手術做完了。", $"cwpopdone{op.Patient.ID}", 60f); }
            Finish(op, "完成");
        }

        /// <summary>An item couldn't be got: before the first cut the operation is off; closing, the close-up looks for someone else.</summary>
        internal static void FetchFailed(Op op, Identifier id, string why)
        {
            why ??= $"拿不到 {ItemName(id)}";
            // 2.22.10.2 review (correctness-3, medical-3): the arrest needle is optional: its failed fetch goes on without it.
            if (op.Progress.Opened.Count == 0 && NeedleFailed(op, id, why)) { return; }
            if (op.Progress.Opened.Count == 0) { opCooldowns[op.Patient] = GameClock.Now + Settings.Cooldown; }
            Stopped(op, why);
        }

        /// <summary>The surgeon can't get to the patient.</summary>
        internal static void CantReach(Op op, string why) => Stopped(op, why ?? "走不到病人身邊");

        /// <summary>The surgeon walks over to the patient (said once per operation).</summary>
        internal static void Walking(Op op, Character m)
        {
            if (op.WalkSaid) { return; }
            op.WalkSaid = true;
            Log.Detail(LogArea.Medical, $"[CWP 手術] {m.Name} 走到 {op.Patient.Name} 身邊（{Vector2.Distance(m.WorldPosition, op.Patient.WorldPosition):0} px）", Color.LightBlue);
        }
    }
}
