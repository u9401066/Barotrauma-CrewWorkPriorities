// 2.22.6 K1 (SPEC-2.22.6 §3.1 "one block reason, one source", §9 care.nobody, §10.1 the [CWP 急救] lines): the plan's one
// reason, in the table's order of precedence (a player treating, held, unaware, the remedy missing, outside, the board's dead
// letter, the surgeon), each with its source word; the words of WhyNotTreat's codes (the 2.22.5 texts, so the owner path reads
// as before); the plan line on a change of the next step or the reason, at most once per 10 s per patient (Key for a Life plan,
// Detail otherwise: 2.22.6 review experience-5). The care.nobody line is in CarePlan.Words.cs. A reason's words are built only
// when its inputs change (2.22.6 review care-6: the treating player, the outside run's state; no string a second).
using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>The plan's one reason and its lines (2.22.6 §3.1, §9, §10.1).</summary>
    internal static partial class CarePlan
    {
        /// <summary>The plan line's limit per patient (§10.1).</summary>
        private const double LineGap = 10.0;
        /// <summary>A reason without a holder is said after this long (a fresh task waits for the next solve).</summary>
        private const double ReasonAfter = 3.0;
        /// <summary>The Missing block's remedies and words are read again after this long (they call Assess).</summary>
        private const double MissingEvery = 5.0;

        /// <summary>No caregiver and no medbay for a wounded bot to walk to (the SeekCare appraisal).</summary>
        internal const string NoCareWords = "沒有照護者也沒有醫務室";
        /// <summary>The surgeon has not planned the operation yet (§3.1).</summary>
        private const string SurgeryWaits = "等手術（Surgery 排程）";
        /// <summary>A player treats the patient and his name isn't known (§3.1 order 1).</summary>
        private const string PlayerTreats = "玩家在處理";
        /// <summary>Someone could go but the board gave them more urgent work (the board's reason; care.nobody says nothing then).</summary>
        private const string Queued = "有人能去，排在更急的工作後面";
        /// <summary>The 2.22.5 outside rescue (rescueboard off) has nothing to say and nobody is out (its own words are Status).</summary>
        private const string NoDiver = "沒有能出艙的人";

        /// <summary>
        /// The words of one of WhyNotTreat's codes (the one place they are written, §3.1; 2.22.5's texts). Roster has no words
        /// of its own (the roster's refusal is its own text).
        /// </summary>
        internal static string BarWords(TreatBar bar) => bar switch
        {
            TreatBar.Self => "自己",
            TreatBar.Unable => "不能行動",
            TreatBar.Wounded => "自己受重傷",
            TreatBar.OffDuty => "身體不適合值勤",
            TreatBar.NoRescue => "沒有急救的工作",
            TreatBar.Unaware => "不知道有人受傷",
            TreatBar.BackOff => "剛才拿了沒去",
            TreatBar.Gate => "身上和拿得到的地方沒有能用的",
            TreatBar.Watching => "傷口在觀察，先不用藥",
            TreatBar.Station => "哨站的規則不讓去",
            TreatBar.NotCaregiver => "不是照護者",
            TreatBar.Passenger => "乘客規則",
            TreatBar.Gone => "病人不在了",
            TreatBar.Roster => "名冊不讓",
            TreatBar.OutOfReach => "他在船外",
            _ => "",
        };

        /// <summary>The source word of a block (§3.1's table).</summary>
        internal static string SourceWord(CareBlock block) => block switch
        {
            CareBlock.Player => "玩家",
            CareBlock.Held => "規則",
            CareBlock.Unaware => "察覺",
            CareBlock.Missing => "缺藥",
            CareBlock.Outside => "出艙",
            CareBlock.Board => "工作板",
            CareBlock.Surgery => "手術",
            _ => "",
        };

        /// <summary>"&lt;source&gt;：&lt;reason&gt;": the one text per block (§3.1).</summary>
        internal static string Explain(CareBlock block, string reason) => block == CareBlock.None ? null : $"{SourceWord(block)}：{reason}";

        /// <summary>
        /// The key of the next step's work: the outside rescue's job for Retrieve, the Carry task for Carry, the surgery job for
        /// Operate (2.22.9 §3.8, D-9.10: the board's), the Treat task otherwise (ToAir, CPR and transfusion are part of the Treat lease).
        /// </summary>
        private static WorkKey KeyOf(Plan plan)
        {
            int id = plan.Patient.ID;
            switch (plan.Next)
            {
                case CareStep.Retrieve: return new WorkKey(WorkKind.Job, id, (int)ErrandSource.OutsideRescue);
                case CareStep.Carry: return new WorkKey(WorkKind.Carry, id);
                case CareStep.Operate: return SurgeryJobs.OperateKey(plan.Patient);
                default: return new WorkKey(WorkKind.Treat, id);
            }
        }

        /// <summary>
        /// Who works on the next step now (null: nobody): the key's holder; for Retrieve also the 2.22.5 claim or rescuer; for
        /// Operate the surgery or closing lease's holder (2.22.9), else the patient while carried to the bed.
        /// </summary>
        private static Character HolderOf(Plan plan, WorkKey key)
        {
            var p = plan.Patient;
            if (plan.Next == CareStep.Operate) { return SurgeryJobs.HolderOf(p) ?? (Surgery.Carried(p) ? p : null); }
            if (Leases.Holder(key)?.Bot is Character holder && !holder.Removed) { return holder; }
            if (plan.Next == CareStep.Retrieve && Leases.Holder(new WorkKey(WorkKind.Errand, p.ID, (int)ErrandSource.OutsideRescue))?.Bot is Character rescuer && !rescuer.Removed)
            {
                return rescuer;
            }
            return null;
        }

        /// <summary>
        /// The plan's one reason now (§3.1): nothing while someone works on the next step (the key's holder, or a managed bot
        /// treating the patient at their side through vanilla); else the first of a player treating (the advisory task, or a
        /// player at an urgent patient: 2.22.6 review care-1), the outside rescue's reason (Retrieve), the surgeon's (Operate),
        /// a rule or the crew not knowing (§3.1 orders 2–3, from the appraisals), the remedy missing (every bot the board
        /// appraised was stopped by the rescue gate), the board's dead letter or the appraisals' first block.
        /// </summary>
        private static void Resolve(Plan plan, double now)
        {
            var p = plan.Patient;
            CareBlock block = CareBlock.None;
            string reason = null;
            var key = KeyOf(plan);
            var player = PlayerWatch.Treating(p);
            if (plan.Advisory || player != null)
            {
                block = CareBlock.Player;
                reason = PlayerReason(plan, player);
            }
            else if (plan.Next == CareStep.Retrieve && OutsideWords(plan) is string outside)
            {
                // 2.22.6 merge (K3's run machine, SPEC §3.6): a run waiting for cover is stated even while its rescuer holds the
                // job (the rescuer waits, nobody goes out yet); a run nobody could take, or the 30 s pause after a give-up.
                block = CareBlock.Outside;
                reason = outside;
            }
            else if (plan.Next != null && HolderOf(plan, key) == null && !BotAtSide(p))
            {
                switch (plan.Next)
                {
                    case CareStep.Retrieve:
                        block = CareBlock.Outside;
                        reason = OutsideReason(p, key);
                        break;
                    case CareStep.Operate:
                        block = CareBlock.Surgery;
                        reason = Surgery.LastOpNote(p) ?? SurgeryWaits;
                        break;
                    default:
                        string board = BoardReason(plan, key), missing = null;
                        block = BlockOf(board);
                        if (block != CareBlock.Held && block != CareBlock.Unaware && MissingNow(plan, key, now, out missing))
                        {
                            block = CareBlock.Missing;
                            reason = missing;
                        }
                        else { reason = missing ?? board; } // 2.22.8 missingnow: the surgery's reason when nothing is missing
                        break;
                }
            }
            plan.NoHolderSince = block == CareBlock.None || block == CareBlock.Player ? double.NaN : double.IsNaN(plan.NoHolderSince) ? now : plan.NoHolderSince;
            SetWhy(plan, block, reason, now);
        }

        /// <summary>"&lt;player&gt; 在處理", built only when the treating player changes (care-6).</summary>
        private static string PlayerReason(Plan plan, Character player)
        {
            if (player == null)
            {
                plan.WhyPlayer = 0;
                return PlayerTreats;
            }
            if (plan.Block == CareBlock.Player && plan.WhyPlayer == player.ID && plan.Reason != null) { return plan.Reason; }
            plan.WhyPlayer = player.ID;
            return $"{player.Name} 在處理";
        }

        /// <summary>
        /// A managed bot treats the patient at their side without the lease (vanilla's proximity or safety net; HolderGrace
        /// gives it the lease at the next solve): a hand on the patient, not "nobody" (care-1). No allocation.
        /// </summary>
        private static bool BotAtSide(Character p)
        {
            var list = Character.CharacterList;
            float reach = Patients.HandoffRange * 2f;
            for (int i = 0; i < list.Count; i++)
            {
                var c = list[i];
                if (c == null || c == p || c.Removed || c.IsDead || c.IsIncapacitated || c.AIController is not HumanAIController ai || !Config.IsManagedBot(c)) { continue; }
                if (MedicDuty.RescueTarget(ai) != p) { continue; }
                if ((c.CurrentHull != null && c.CurrentHull == p.CurrentHull) || Vector2.DistanceSquared(c.WorldPosition, p.WorldPosition) <= reach * reach) { return true; }
            }
            return false;
        }

        /// <summary>
        /// The outside run's reason in the plan's words (§3.1 order 5; null: the run has none), composed here from
        /// OutsideRescue.PlanState's code and its parts (2.22.6 review spec-6: one place builds the text) and only when they
        /// changed (care-6).
        /// </summary>
        private static string OutsideWords(Plan plan)
        {
            var code = OutsideRescue.PlanState(plan.Patient, out string enemy, out float gap, out string detail);
            if (code == OutsideRescue.OutsideWhy.None) { return null; }
            int meters = (int)Math.Round(gap / 100f, MidpointRounding.AwayFromZero);
            if (plan.OutText != null && code == plan.OutWhy && meters == plan.OutMeters && string.Equals(enemy, plan.OutEnemy, StringComparison.Ordinal) &&
                string.Equals(detail, plan.OutDetail, StringComparison.Ordinal))
            {
                return plan.OutText;
            }
            plan.OutWhy = code;
            plan.OutEnemy = enemy;
            plan.OutMeters = meters;
            plan.OutDetail = detail;
            plan.OutText = code switch
            {
                OutsideRescue.OutsideWhy.Cover => enemy != null ? $"等掩護（{enemy} {meters} 公尺{detail}）" : "等掩護",
                OutsideRescue.OutsideWhy.Nobody => $"沒有人能去（{detail}）",
                _ => detail,
            };
            return plan.OutText;
        }

        /// <summary>The plan's block and its text, rebuilt only when either changed (the round's reasons count each change once).</summary>
        private static void SetWhy(Plan plan, CareBlock block, string reason, double now)
        {
            if (block == plan.Block && (block == CareBlock.None || string.Equals(plan.Reason, reason, StringComparison.Ordinal))) { return; }
            plan.Block = block;
            plan.Reason = block == CareBlock.None ? null : reason ?? "";
            plan.Why = Explain(block, plan.Reason);
            plan.Since = now;
            if (plan.Why == null) { return; }
            // 2.22.6 review (experience-5): each reason kind once per plan (the round's 最常見原因 counts patients, not flips).
            string kind = ReasonKind(plan.Why, block);
            if (!plan.CountedKinds.Add(kind)) { return; }
            reasons[kind] = reasons.TryGetValue(kind, out int n) ? n + 1 : 1;
            int best = 0;
            foreach (var pair in reasons)
            {
                if (pair.Value > best || (pair.Value == best && string.CompareOrdinal(pair.Key, TopReason) < 0)) { (best, TopReason) = (pair.Value, pair.Key); }
            }
        }

        /// <summary>
        /// A reason's kind for the round's tally: its words up to the first "（" after the source word; for a missing remedy the
        /// source word alone (its words carry the affliction's strength, which moves), for one that waits the affliction's name.
        /// </summary>
        private static string ReasonKind(string why, CareBlock block)
        {
            if (block == CareBlock.Missing) { return SourceWord(block); }
            int arrow = why.IndexOf(" → ", StringComparison.Ordinal), cut = why.IndexOf('（');
            return arrow > 0 ? RescueGate.NoteKey(why.Substring(0, arrow)).TrimEnd() : cut > 0 ? why.Substring(0, cut) : why;
        }

        /// <summary>
        /// The source of a board reason (§3.1 order 2–3): the crew doesn't know of the patient (察覺), a rule holds the hands
        /// (規則: the station's rule), else the board's own (工作板). A patient held in a stasis bag (Triage.Held) or unknown to
        /// the whole crew has no Treat offer and so no plan (Patients.TreatOffer): 規則 and 察覺 here are the appraisals' (the
        /// first bot's), as documented in ARCHITECTURE A58 (2.22.6 review spec-4).
        /// </summary>
        private static CareBlock BlockOf(string reason)
        {
            if (string.Equals(reason, BarWords(TreatBar.Unaware), StringComparison.Ordinal)) { return CareBlock.Unaware; }
            if (string.Equals(reason, BarWords(TreatBar.Station), StringComparison.Ordinal) || string.Equals(reason, BarWords(TreatBar.Watching), StringComparison.Ordinal)) { return CareBlock.Held; }
            return string.Equals(reason, BarWords(TreatBar.OutOfReach), StringComparison.Ordinal) ? CareBlock.Outside : CareBlock.Board;
        }

        /// <summary>
        /// The outside rescue's reason (§3.1 order 5) when its run has none: its dead letter, else its status, else nobody can go out.
        /// </summary>
        private static string OutsideReason(Character p, WorkKey key)
        {
            if (WorkBoard.DeadLetters.TryGetValue(key, out var d) && !string.IsNullOrEmpty(d.Reason)) { return d.Reason; }
            return OutsideRescue.Status(p) ?? NoDiver;
        }

        /// <summary>
        /// The board's reason (§3.1 order 6): the dead letter's (counted once per Life plan), a block on the feed (the owner
        /// paths with rescueboard off), the appraisals' first block, nobody free, or queued behind more urgent work.
        /// </summary>
        private static string BoardReason(Plan plan, WorkKey key)
        {
            plan.BoardWhy = WhyId.None;
            if (WorkBoard.DeadLetters.TryGetValue(key, out var d))
            {
                plan.BoardWhy = d.Why;
                if (plan.Life && !plan.CountedDead)
                {
                    plan.CountedDead = true;
                    DeadLetters++;
                }
                return string.IsNullOrEmpty(d.Reason) ? "沒有人有空" : d.Reason;
            }
            if (WorkFeed.TryGet(key, out var entry) && entry.State == FeedState.Blocked && !string.IsNullOrEmpty(entry.Why)) { return entry.Why; }
            if (key.Kind == WorkKind.Treat && Patients.TallyOf(plan.Patient) is Patients.TreatTally t)
            {
                if (t.Asked == 0) { return "沒有人有空"; }
                if (t.Feasible == 0) { return t.First ?? "沒有人能去"; }
                return Queued;
            }
            return "還沒有人接";
        }

        /// <summary>
        /// The remedy is missing (§3.1 order 4): the board appraised someone, nobody could go and the rescue
        /// gate stopped at least one. Its words are RescueGate.Explain's for the first stopped bot, and for a Life plan the
        /// remedies none aboard (Assess's Missing, K4's LifeBlocks) for the afflictions that take the life only (2.22.6 review
        /// neurotrauma-3, D4: Resuscitation.LifeAfflictions or the death forecast's cause, never a cast for a broken leg; 2.22.10.1
        /// review round 7: or the sign of a hold that wears off, Triage.WearingOff), both read at most every MissingEvery seconds.
        /// </summary>
        private static bool MissingNow(Plan plan, WorkKey key, double now, out string words)
        {
            words = null;
            if (key.Kind != WorkKind.Treat || Patients.TallyOf(plan.Patient) is not Patients.TreatTally t) { return false; }
            if (t.Feasible > 0 || t.Gate == 0 || t.GateBot == null) { return false; }
            if (now - plan.MissingAt >= MissingEvery || plan.MissingWhy == null)
            {
                plan.MissingAt = now;
                plan.MissingWhy = RescueGate.Explain(t.GateBot, plan.Patient, out plan.MissingAboard);
                plan.Missing.Clear();
                if (plan.Life)
                {
                    var life = Resuscitation.LifeAfflictions(plan.Patient);
                    // 2.22.10.1 review round 7 (medical-r7-2): and the sign a wearing-off hold holds (Triage.RenewingSign).
                    if (Triage.RenewingSign(plan.Patient) is { IsEmpty: false } held && !life.Contains(held)) { life.Add(held); }
                    string cause = Triage.Of(plan.Patient)?.Cause ?? "";
                    foreach (var finding in MedicalKnowledge.Assess(plan.Patient, t.GateBot))
                    {
                        var a = finding.Affliction;
                        if (a?.Prefab == null || (!life.Contains(a.Identifier) && (cause.Length == 0 || a.Prefab.Name.Value != cause))) { continue; }
                        foreach (var id in finding.Missing)
                        {
                            if (!plan.Missing.Contains(id)) { plan.Missing.Add(id); }
                        }
                    }
                }
            }
            words = plan.MissingWhy;
            // 2.22.8 missingnow (FIXPLAN-1218 8M-9): what it names is aboard and only waits, and no life-saver is missing: not 「缺藥」;
            // the surgery's own reason, else (2.26.0) those words: the board only knew "nothing usable" (12-22, ribs with their dressing on).
            if (Fixes.CareMissingNow.On && plan.MissingAboard && plan.Missing.Count == 0)
            {
                words = Surgery.LastOpNote(plan.Patient) ?? plan.MissingWhy;
                return false;
            }
            return true;
        }

        /// <summary>
        /// The plan's lines (§10.1): the [CWP 急救] plan line when the next step or the reason changed (a reason once nobody
        /// has held the work for ReasonAfter seconds; at most once per LineGap per patient), each deferred step's Detail line
        /// once, and care.nobody to a conscious player patient (§9).
        /// </summary>
        private static void Said(Plan plan, double now)
        {
            for (int i = 0; i < plan.Deferred.Count; i++)
            {
                var d = plan.Deferred[i];
                if (plan.DeferredSaid.Add(d.Affliction)) { SayDeferred(plan, d.Then, d.Surgical); }
            }
            bool waiting = plan.Why != null && plan.Block != CareBlock.Player && (double.IsNaN(plan.NoHolderSince) || now - plan.NoHolderSince < ReasonAfter);
            bool changed = plan.Next != plan.SaidNext || (!string.Equals(plan.Why, plan.SaidWhy, StringComparison.Ordinal) && RescueGate.NoteKey(plan.Why) != RescueGate.NoteKey(plan.SaidWhy));
            if (changed && !waiting && now - plan.SaidAt >= LineGap && plan.Next != null)
            {
                plan.SaidNext = plan.Next;
                plan.SaidWhy = plan.Why;
                plan.SaidAt = now;
                // 2.22.6 review (experience-5): Key for a Life plan only; a watched small wound's reason is a Detail line.
                if (plan.Life) { Log.Key(LogArea.Medical, PlanLine(plan), plan.Why == null ? Color.LightGreen : Color.Orange); }
                else { Log.Detail(LogArea.Medical, PlanLine(plan), plan.Why == null ? Color.LightGreen : Color.Orange); }
            }
            Nobody(plan, now);
        }

        /// <summary>"[CWP 急救] Lindy（生命 41%，約 90 秒後昏迷）→ 計畫：止血 → 輸血；Liza 去（1 條命，技能 0.9）" or "… 沒人治：缺藥：…（來源：計畫）".</summary>
        private static string PlanLine(Plan plan)
        {
            var p = plan.Patient;
            if (plan.Why != null)
            {
                return plan.Block == CareBlock.Player ? $"[CWP 急救] {p.Name}：{plan.Why}（來源：計畫）" : $"[CWP 急救] {p.Name} 沒人治：{plan.Why}（來源：計畫）";
            }
            var names = new List<string>(plan.Steps.Count);
            foreach (var row in plan.Steps) { names.Add(row.What); }
            string describe = Triage.Describe(p);
            string head = $"[CWP 急救] {p.Name}（生命 {AIObjectiveRescueAll.GetVitalityFactor(p):0}%{(describe != null ? $"，{describe}" : "")}）→ 計畫：{string.Join(" → ", names)}";
            var holder = HolderOf(plan, KeyOf(plan));
            if (holder == null || holder == p) { return head; }
            float lives = plan.Stake.Layer == Layer.Life ? plan.Stake.Lives * plan.Stake.Q : 0f;
            float chance = CareStakes.SkillChance(holder.GetSkillLevel(Tags.MedicalSkill), plan.Required, plan.NtRule, Weights.Default);
            return $"{head}；{holder.Name} 去（{lives:0.##} 條命，技能 {chance:0.0}）";
        }

        /// <summary>A deferred step's Detail line (§10.1): where its definitive treatment goes.</summary>
        private static void SayDeferred(Plan plan, string then, bool surgical)
        {
            string where = surgical ? $"→ {SurgeryWaits}"
                : plan.FollowUp || float.IsInfinity(plan.Clock) ? $"→ 等平靜（休息層 {Weights.Default.CareFollowUpPoints:0} 點）"
                : plan.Life ? $"→ 有時限 {plan.Clock:0} 秒（救命層）" : "→ 併入救治";
            Log.Detail(LogArea.Medical, $"[CWP 急救] {plan.Patient.Name} 的延後治療：{then} {where}", Color.LightBlue);
        }
    }
}
