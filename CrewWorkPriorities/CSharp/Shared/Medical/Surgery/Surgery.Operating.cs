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
        private const double VerifyDelay = 1.0, UseEvery = 1.0, WaitLimit = 30.0, DoseWait = 40.0, MaxOperation = 360.0, UnsafeFor = 3.0;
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
            v.NumbToStart = NumbOk(analgesia, unconscious, StartAnalgesia);
            v.Safe = SafeOk(v.Get(SafeSurgery, LimbType.None), unconscious);
            v.Deep = unconscious >= 0.5f;
            if (danger) { v.Danger = DangerOf(op, v); }
            return v;
        }

        private static string DangerOf(Op op, OpView v)
        {
            var p = op.Patient;
            double now = Timing.TotalTime;
            bool cut = op.Progress.Opened.Count > 0;
            if (!p.IsBot) { return "病人改由玩家操控"; }
            if (!Settings.Operate || !Active) { return "開刀功能關閉"; }
            var hull = p.CurrentHull;
            if (hull == null || !Teamwork.Safe(hull) || hull.WaterPercentage >= 10f) { return $"房間不安全（{(hull == null ? "不在船艙裡" : Danger(hull))}）"; }
            if (WorldState.Boarded) { return "被登艦"; }
            if (!cut && WorldState.InCombat) { return "戰鬥中"; }
            float shock = v.Get(Shock, LimbType.None);
            op.PeakShock = Math.Max(op.PeakShock, shock);
            if (shock >= Settings.ShockAbort) { return $"創傷性休克 {shock:0}"; }
            if (v.Get(CardiacArrest, LimbType.None) > 0.5f) { return "心跳停止"; }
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
                op.UnsafeSince = double.NaN;
                return null;
            }
            if (op.InPlace) { return "病人醒來了（撐開的部位沒有保護）"; }
            if (double.IsNaN(op.UnsafeSince)) { op.UnsafeSince = now; }
            return now - op.UnsafeSince > UnsafeFor ? "病人離開了病床範圍（撐開的部位沒有保護）" : null;
        }

        /// <summary>Carries a usable one (condition above 0).</summary>
        private static int Carried(Character m, Identifier id) => m?.Inventory?.FindAllItems(i => i.Prefab.Identifier == id && i.Condition > 0f, recursive: true).Count ?? 0;

        /// <summary>This tool comes from a surgical kit the medic carries (real consumables never do).</summary>
        internal static bool KitFor(Character m, Identifier item)
        {
            var rules = MedicalKnowledge.SurgeryRules;
            return rules != null && Settings.Kit && rules.KitTools.Contains(item) && Carried(m, rules.Kit) > 0 && NtBridge.HasKitTool(item.Value);
        }

        /// <summary>Close enough to work on the patient (the kit's own sight check is made when it is used).</summary>
        internal static bool Near(Character m, Character p) => Vector2.Distance(m.WorldPosition, p.WorldPosition) < 120f;

        /// <summary>
        /// Uses the item on the limb: a real one if carried (with <paramref name="loaded"/> put into it first when the step
        /// says so), else the kit's tool. False with why when it couldn't.
        /// </summary>
        internal static bool Apply(Op op, Identifier item, LimbType limbType, out string how, Identifier loaded = default)
        {
            var m = op.Hands;
            var p = op.Patient;
            var limb = p.AnimController?.GetLimb(limbType);
            if (limb == null || limb.IsSevered) { how = $"沒有{LimbName(limbType)}"; return false; }
            var physical = m.Inventory?.FindItem(i => i.Prefab.Identifier == item && i.Condition > 0f, recursive: true);
            if (physical != null)
            {
                if (!loaded.IsEmpty && !Load(m, physical, loaded, out how)) { return false; }
                physical.ApplyTreatment(m, p, limb);
                how = "";
                return true;
            }
            if (KitFor(m, item))
            {
                if (!m.CanInteractWith(p, 200f)) { how = "手術包要 2 公尺內看得到病人"; return false; }
                if (NtBridge.KitTool(item.Value, m, p, limb, out string why)) { how = "（手術包）"; return true; }
                how = why;
                return false;
            }
            how = $"沒有{ItemName(item)}";
            return false;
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
            DebugConsole.NewMessage($"[CWP 手術] {op.Hands?.Name ?? "?"} → {op.Patient.Name}（{LimbName(m.Limb)}）：{Label(m)}{what}" +
                $"（safesurgery {v.Get(SafeSurgery, LimbType.None):0}、止痛 {v.Get(Analgesia, LimbType.None):0}、昏迷 {v.Get(Unconsciousness, LimbType.None):0.0}；休克 {v.Get(Shock, LimbType.None):0}）", color);
        }

        /// <summary>One think of the operation: check the last use, then the next move. True when the operation is over for this objective.</summary>
        internal static bool Think(Op op, double now)
        {
            var rules = MedicalKnowledge.SurgeryRules;
            if (rules == null) { Stopped(op, "medical.xml 沒有開刀的資料"); return true; }
            var v = ViewOf(op);
            if (op.Pending is var pending && pending != null)
            {
                if (now - pending.Value.At < VerifyDelay) { return false; }
                Verify(op, v);
                if (op.Finished) { return true; }
                v = ViewOf(op);
            }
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
                    DebugConsole.NewMessage($"[CWP 手術] {op.Hands.Name} 放棄替 {op.Patient.Name} {move.Op.Name}：{how}", Color.Orange);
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
            int misses = op.Misses[key] = op.Misses.GetValueOrDefault(key) + 1;
            StepLog(op, move, $" ✗ 沒有作用（{before:0} → {after:0}，第 {misses} 次）", v, Color.Orange);
            if (move.Move == Move.Close)
            {
                if (misses >= MaxSutureTries) { Stopped(op, $"{Label(move)} {misses} 次都沒有縫起來"); }
                return;
            }
            if (misses < Settings.MaxAttempts) { return; }
            if (move.Op == null) { Abort(op, $"{Label(move)}沒有作用（{misses} 次）"); }
            else
            {
                op.Progress.Failed.Add(move.Op.Id);
                DebugConsole.NewMessage($"[CWP 手術] {op.Hands.Name} 放棄替 {op.Patient.Name} {move.Op.Name}：{Label(move)} {misses} 次沒有作用", Color.Orange);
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
            if (now - op.NumbSeen < 2.0) { return false; }
            var id = op.Doses < MaxDoses ? Painkiller(m, p, carriedOnly: true) : null;
            if (id == null)
            {
                string why = $"沒有能打的止痛藥（止痛 {analgesia:0}、鴉片類中毒 {overdose:0}／上限 {rules.OverdoseLimit:0}、已打 {op.Doses} 劑）";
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
            DebugConsole.NewMessage($"[CWP 手術] {m.Name} 先給 {p.Name} 打 {ItemName(id.Value)}（止痛 {analgesia:0}、鴉片類中毒 {overdose:0}，一劑最多 +{rules.Painkillers[id.Value]:0}／上限 {rules.OverdoseLimit:0}）",
                Color.LightBlue);
            return false;
        }

        private static void Abort(Op op, string why)
        {
            if (op.Progress.Aborting != null) { return; }
            op.Progress.Aborting = why;
            op.Pending = null;
            opAborted++;
            DebugConsole.NewMessage($"[CWP 手術] {op.Hands?.Name ?? "?"} 中止替 {op.Patient.Name} 開刀：{why} → 先把打開的部位縫起來（{string.Join("、", op.Progress.Opened.Where(l => !op.Progress.Closed.Contains(l)).Select(LimbName))}）", Color.Orange);
            if (op.Hands != null) { Speech.Say(op.Hands, Talk.Report, Topic.Medic, $"{op.Patient.DisplayName}的手術先停下來（{why}），我先把傷口縫起來。", $"cwpopabort{op.Patient.ID}", 60f, fresh: true); }
        }

        /// <summary>Over without finishing (nothing open: why not; something open: it waits for the close-up).</summary>
        private static void Stopped(Op op, string why)
        {
            bool open = OpenNow(op);
            if (op.Progress.Opened.Count == 0) { OpNote(op.Patient, why); }
            else if (open) { DebugConsole.NewMessage($"[CWP 手術] {op.Hands?.Name ?? "?"} 停下替 {op.Patient.Name} 開刀：{why}，還有打開的部位 → 等人縫合", Color.Red); }
            else { DebugConsole.NewMessage($"[CWP 手術] {op.Hands?.Name ?? "?"} 結束 {op.Patient.Name} 的手術：{why}（打開的部位都縫好了）", Color.LightBlue); }
            Finish(op, why);
        }

        private static void Completed(Op op, OpView v)
        {
            var results = op.Plan.Limbs.SelectMany(l => l.Ops.Select(o => $"{o.Name}{(op.Progress.Failed.Contains(o.Id) ? " 放棄" : Present(o, v, l.Limb, o.Steps.Where(s => s.Cures.Length > 0).Select(s => s.Until).DefaultIfEmpty(1f).Min()) ? " ✗ 還在" : " ✓")}")).ToList();
            double now = Timing.TotalTime;
            if (op.Progress.Aborting == null) { opDone++; }
            DebugConsole.NewMessage($"[CWP 手術] {op.Hands?.Name ?? "?"} 替 {op.Patient.Name} 開刀完成：{string.Join("、", results)}（從下刀 {(double.IsNaN(op.FirstCut) ? 0 : now - op.FirstCut):0} 秒，休克最高 {op.PeakShock:0}，止痛藥 {op.Doses} 劑）", Color.LightGreen);
            if (op.Hands != null) { Speech.Say(op.Hands, Talk.Report, Topic.Medic, $"{op.Patient.DisplayName}的手術做完了。", $"cwpopdone{op.Patient.ID}", 60f); }
            Finish(op, "完成");
        }

        /// <summary>
        /// What to get before going on (null: nothing): before the first cut everything the plan uses (the kit instead of
        /// a tool it has, the painkiller when needed); closing, the sutures; never anything once a limb is open otherwise.
        /// <c>More</c>: one is carried already, fetch another.
        /// </summary>
        internal static (Identifier Id, bool More)? ToFetch(Op op, Character m)
        {
            var rules = MedicalKnowledge.SurgeryRules;
            if (rules == null) { return null; }
            if (op.Progress.CloseOnly || op.Progress.Aborting != null)
            {
                var v = ViewOf(op, danger: false);
                var states = OpenStates(op.Plan, rules);
                int open = op.Progress.Opened.Count(l => IsOpen(v, l, states));
                int have = Carried(m, rules.Close);
                return have >= Math.Max(1, open) || open == 0 ? null : (rules.Close, have > 0);
            }
            if (op.Progress.Opened.Count > 0) { return null; }
            bool kit = KitFor(m, rules.Open[0].Item) || (Settings.Kit && Carried(m, rules.Kit) > 0);
            foreach (var (id, count) in ItemsFor(op.Plan, rules))
            {
                int have = Carried(m, id);
                if (have >= count || (have == 0 && kit && KitFor(m, id))) { continue; }
                // A tool the kit has, not to be found as itself: the kit.
                if (have == 0 && Settings.Kit && rules.KitTools.Contains(id) && !kit && !RescueGate.Reachable(id, m) && RescueGate.Reachable(rules.Kit, m)) { return (rules.Kit, false); }
                return (id, have > 0);
            }
            var p = op.Patient;
            if (!NumbOk(MedicalKnowledge.Strongest(p, Analgesia), MedicalKnowledge.Strongest(p, Unconsciousness), StartAnalgesia) && Painkiller(m, p, carriedOnly: true) == null &&
                Painkiller(m, p, carriedOnly: false) is Identifier pain)
            {
                return (pain, false);
            }
            return null;
        }

        /// <summary>An item couldn't be got: before the first cut the operation is off; closing, the close-up looks for someone else.</summary>
        internal static void FetchFailed(Op op, Identifier id, string why)
        {
            why ??= $"拿不到 {ItemName(id)}";
            if (op.Progress.Opened.Count == 0) { opCooldowns[op.Patient] = Timing.TotalTime + Settings.Cooldown; }
            Stopped(op, why);
        }

        /// <summary>The surgeon can't get to the patient.</summary>
        internal static void CantReach(Op op, string why) => Stopped(op, why ?? "走不到病人身邊");

        /// <summary>
        /// What the surgeon goes to get changed (null: nothing): logged with what it carries, and the fetch's time limit
        /// counts from here (kept in the Op: vanilla resets the objective).
        /// </summary>
        internal static void Fetching(Op op, Character m, Identifier? id, double now)
        {
            int have = id is Identifier carried ? Carried(m, carried) : 0;
            if (id == op.FetchId)
            {
                // One more of the same (a second suture) is a new fetch: its time counts from the last one brought.
                if (have > op.FetchHave) { (op.FetchHave, op.FetchSince) = (have, now); }
                return;
            }
            (op.FetchId, op.FetchSince, op.FetchHave) = (id, now, have);
            if (id is not Identifier item) { return; }
            DebugConsole.NewMessage($"[CWP 手術] {m.Name} {(op.Progress.Opened.Count > 0 ? "縫合前" : "開刀前")}去拿 {ItemName(item)}（身上 {Carried(m, item)} 個" +
                $"{(Settings.Kit && MedicalKnowledge.SurgeryRules?.KitTools.Contains(item) == true ? $"，手術包 {Carried(m, MedicalKnowledge.SurgeryRules.Kit)} 個" : "")}）", Color.LightBlue);
        }

        /// <summary>The fetch of this item has run longer than <paramref name="limit"/> seconds.</summary>
        internal static bool FetchOverdue(Op op, Identifier id, double now, double limit) => op.FetchId == id && now - op.FetchSince > limit;

        /// <summary>The surgeon walks over to the patient (said once per operation).</summary>
        internal static void Walking(Op op, Character m)
        {
            if (op.WalkSaid) { return; }
            op.WalkSaid = true;
            DebugConsole.NewMessage($"[CWP 手術] {m.Name} 走到 {op.Patient.Name} 身邊（{Vector2.Distance(m.WorldPosition, op.Patient.WorldPosition):0} px）", Color.LightBlue);
        }
    }
}
