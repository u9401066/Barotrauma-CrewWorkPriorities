// 2.22.6 K1 (SPEC-2.22.6 §3.1 "one block reason, one source", §9 care.nobody, §10.1 the [CWP 急救] lines): the plan's one
// reason, in the table's order of precedence (a player treating, held, unaware, the remedy missing, outside, the board's dead
// letter, the surgeon), each with its source word; the words of WhyNotTreat's codes (the 2.22.5 texts, so the owner path reads
// as before); the plan line on a change of the next step or the reason, at most once per 10 s per patient; the care.nobody line
// to a conscious player patient nobody can reach. A reason's words are built only when it changes.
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
        /// <summary>care.nobody: a Life plan without a holder this long (§9).</summary>
        private const double NobodyAfter = 10.0;
        /// <summary>care.nobody at most once a minute per patient (§9).</summary>
        private const float NobodyGap = 60f;
        /// <summary>The Missing block's remedies and words are read again after this long (they call Assess).</summary>
        private const double MissingEvery = 5.0;

        /// <summary>No caregiver and no medbay for a wounded bot to walk to (the SeekCare appraisal).</summary>
        internal const string NoCareWords = "沒有照護者也沒有醫務室";
        /// <summary>The surgeon has not planned the operation yet (§3.1).</summary>
        private const string SurgeryWaits = "等手術（Surgery 排程）";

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
            TreatBar.Station => "哨站的規則不讓去",
            TreatBar.NotCaregiver => "不是照護者",
            TreatBar.Passenger => "乘客規則",
            TreatBar.Gone => "病人不在了",
            TreatBar.Roster => "名冊不讓",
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

        /// <summary>A plan's reason without its source word (care.nobody's [why], §9).</summary>
        internal static string Bare(string why)
        {
            if (string.IsNullOrEmpty(why)) { return ""; }
            int cut = why.IndexOf('：');
            return cut >= 0 && cut + 1 < why.Length ? why.Substring(cut + 1) : why;
        }

        /// <summary>
        /// The key of the next step's work: the outside rescue's job for Retrieve, the Carry task for Carry, none for Operate
        /// (Surgery's own pick, §1.2), the Treat task otherwise (ToAir, CPR and transfusion are part of the Treat lease).
        /// </summary>
        private static WorkKey KeyOf(Plan plan)
        {
            int id = plan.Patient.ID;
            switch (plan.Next)
            {
                case CareStep.Retrieve: return new WorkKey(WorkKind.Job, id, (int)ErrandSource.OutsideRescue);
                case CareStep.Carry: return new WorkKey(WorkKind.Carry, id);
                case CareStep.Operate: return default;
                default: return new WorkKey(WorkKind.Treat, id);
            }
        }

        /// <summary>Who works on the next step now (null: nobody): the key's holder; for Retrieve also the 2.22.5 claim or rescuer; for Operate the surgeon's job.</summary>
        private static Character HolderOf(Plan plan, WorkKey key)
        {
            var p = plan.Patient;
            if (plan.Next == CareStep.Operate) { return Surgery.Operating(p) || Surgery.Carried(p) ? p : null; }
            if (Leases.Holder(key)?.Bot is Character holder && !holder.Removed) { return holder; }
            if (plan.Next == CareStep.Retrieve && Leases.Holder(new WorkKey(WorkKind.Errand, p.ID, (int)ErrandSource.OutsideRescue))?.Bot is Character rescuer && !rescuer.Removed)
            {
                return rescuer;
            }
            return null;
        }

        /// <summary>
        /// The plan's one reason now (§3.1): nothing while someone works on the next step; else the first of a player treating
        /// (the advisory task), the outside rescue's reason (Retrieve), the surgeon's (Operate), the remedy missing (every bot
        /// the board appraised was stopped by the rescue gate), the board's dead letter or the appraisals' first block.
        /// </summary>
        private static void Resolve(Plan plan, double now)
        {
            var p = plan.Patient;
            CareBlock block = CareBlock.None;
            string reason = null;
            var key = KeyOf(plan);
            if (plan.Advisory)
            {
                block = CareBlock.Player;
                reason = PlayerWatch.Treating(p) is Character player ? $"{player.Name} 在處理" : "玩家在處理";
            }
            else if (plan.Next == CareStep.Retrieve && Bare(OutsideRescue.PlanWhy(p)) is string outside && outside.Length > 0)
            {
                // 2.22.6 merge (K3's run machine, SPEC §3.6): a run waiting for cover is stated even while its rescuer holds the
                // job (the rescuer waits, nobody goes out yet); a run nobody could take, or the 30 s pause after a give-up.
                block = CareBlock.Outside;
                reason = outside;
            }
            else if (plan.Next != null && HolderOf(plan, key) == null)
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
                        if (MissingNow(plan, key, now, out string missing))
                        {
                            block = CareBlock.Missing;
                            reason = missing;
                        }
                        else
                        {
                            reason = BoardReason(plan, key);
                            block = BlockOf(reason);
                        }
                        break;
                }
            }
            plan.NoHolderSince = block == CareBlock.None || block == CareBlock.Player ? double.NaN : double.IsNaN(plan.NoHolderSince) ? now : plan.NoHolderSince;
            SetWhy(plan, block, reason, now);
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
            string kind = ReasonKind(plan.Why);
            reasons[kind] = reasons.TryGetValue(kind, out int n) ? n + 1 : 1;
            int best = 0;
            foreach (var pair in reasons)
            {
                if (pair.Value > best || (pair.Value == best && string.CompareOrdinal(pair.Key, TopReason) < 0)) { (best, TopReason) = (pair.Value, pair.Key); }
            }
        }

        /// <summary>A reason's kind for the round's tally: its words up to the first "（" after the source word.</summary>
        private static string ReasonKind(string why)
        {
            int cut = why.IndexOf('（');
            return cut > 0 ? why.Substring(0, cut) : why;
        }

        /// <summary>
        /// The source of a board reason (§3.1 order 2–3): the crew doesn't know of the patient (察覺), a rule holds the hands
        /// (規則: the station's rule, D10's Held states), else the board's own (工作板).
        /// </summary>
        private static CareBlock BlockOf(string reason)
        {
            if (string.Equals(reason, BarWords(TreatBar.Unaware), StringComparison.Ordinal)) { return CareBlock.Unaware; }
            if (string.Equals(reason, BarWords(TreatBar.Station), StringComparison.Ordinal)) { return CareBlock.Held; }
            return CareBlock.Board;
        }

        /// <summary>The outside rescue's reason (§3.1 order 5): its dead letter, else the 2.22.5 job's status, else nobody can go out.</summary>
        private static string OutsideReason(Character p, WorkKey key)
        {
            if (WorkBoard.DeadLetters.TryGetValue(key, out var d) && !string.IsNullOrEmpty(d.Reason)) { return d.Reason; }
            return OutsideRescue.Status(p) ?? "沒有能出艙的人";
        }

        /// <summary>
        /// The board's reason (§3.1 order 6): the dead letter's (counted once per Life plan), a block on the feed (the owner
        /// paths with rescueboard off), the appraisals' first block, nobody free, or queued behind more urgent work.
        /// </summary>
        private static string BoardReason(Plan plan, WorkKey key)
        {
            if (WorkBoard.DeadLetters.TryGetValue(key, out var d))
            {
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
                return "有人能去，排在更急的工作後面";
            }
            return "還沒有人接";
        }

        /// <summary>
        /// The remedy is missing (§3.1 order 4, rescueboard on): the board appraised someone, nobody could go and the rescue
        /// gate stopped at least one. Its words are RescueGate.Explain's for the first stopped bot, and for a Life plan the
        /// remedies none aboard (Assess's Missing, K4's LifeBlocks), both read at most every MissingEvery seconds.
        /// </summary>
        private static bool MissingNow(Plan plan, WorkKey key, double now, out string words)
        {
            words = null;
            if (!Fixes.CareRescueBoard.On || key.Kind != WorkKind.Treat || Patients.TallyOf(plan.Patient) is not Patients.TreatTally t) { return false; }
            if (t.Feasible > 0 || t.Gate == 0 || t.GateBot == null) { return false; }
            if (now - plan.MissingAt >= MissingEvery || plan.MissingWhy == null)
            {
                plan.MissingAt = now;
                plan.MissingWhy = RescueGate.Explain(t.GateBot, plan.Patient);
                plan.Missing.Clear();
                if (plan.Life)
                {
                    foreach (var finding in MedicalKnowledge.Assess(plan.Patient, t.GateBot))
                    {
                        foreach (var id in finding.Missing)
                        {
                            if (!plan.Missing.Contains(id)) { plan.Missing.Add(id); }
                        }
                    }
                }
            }
            words = plan.MissingWhy;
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
            bool changed = plan.Next != plan.SaidNext || !string.Equals(plan.Why, plan.SaidWhy, StringComparison.Ordinal);
            if (changed && !waiting && now - plan.SaidAt >= LineGap && plan.Next != null)
            {
                plan.SaidNext = plan.Next;
                plan.SaidWhy = plan.Why;
                plan.SaidAt = now;
                Log.Key(LogArea.Medical, PlanLine(plan), plan.Why == null ? Color.LightGreen : Color.Orange);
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

        /// <summary>
        /// care.nobody (§9): a conscious player patient whose Life plan has had no holder for NobodyAfter seconds is told why
        /// and what he can do (come to the medbay when a caregiver is free elsewhere, use the remedy he carries), by a
        /// caregiver or else any crewmate at home; a stated Life stake (never capped), once a minute per patient.
        /// </summary>
        private static void Nobody(Plan plan, double now)
        {
            var p = plan.Patient;
            if (!plan.Life || plan.Why == null || plan.Block == CareBlock.Player || double.IsNaN(plan.NoHolderSince) || now - plan.NoHolderSince < NobodyAfter) { return; }
            if (now - plan.NobodyAt < NobodyGap || Patients.KindOf(p) != PatientKind.Player || p.IsIncapacitated) { return; }
            var speaker = Casualty.Caregiver(p) ?? Crewmate(p);
            if (speaker == null) { return; }
            plan.NobodyAt = now;
            string item = CarriedRemedy(p);
            string advice = item != null ? Lines.Get("care.advice.self", "你身上有[item]，先自己用。", ("item", item))
                : Casualty.Caregiver(p) != null ? Lines.Get("care.advice.come", "能走的話往醫務室來。") : "";
            string text = Lines.Get("care.nobody", "[player]，現在沒人能過去治你（[why]），[advice]", ("player", p.Name), ("why", plan.Reason ?? ""), ("advice", advice));
            Speech.SayTo(speaker, p, Talk.Help, Topic.Medic, text, $"cwpcarenobody{p.ID}", $"cwpcarenobody{p.ID}", Speech.LifeWarning, NobodyGap);
        }

        /// <summary>A managed crewmate at home who can speak (not the patient, not down).</summary>
        private static Character Crewmate(Character p)
        {
            foreach (var c in Character.CharacterList)
            {
                if (c != p && !c.Removed && !c.IsDead && !c.IsIncapacitated && Config.IsManagedBot(c) && HomeScope.IsAtHome(c)) { return c; }
            }
            return null;
        }

        /// <summary>The name of a remedy for one of his own afflictions that the player carries (null: none); not a surgical one.</summary>
        private static string CarriedRemedy(Character p)
        {
            var health = p.CharacterHealth;
            var inventory = p.Inventory;
            if (health == null || inventory == null) { return null; }
            foreach (var a in health.GetAllAfflictions())
            {
                if (a?.Prefab == null || a.Prefab.IsBuff || a.Strength < MinStrength) { continue; }
                foreach (var r in MedicalKnowledge.RemediesFor(a.Identifier))
                {
                    if (MedicalKnowledge.IsSurgical(r) || r.Item.IsEmpty) { continue; }
                    if (inventory.FindItemByIdentifier(r.Item, recursive: true) is Item item) { return item.Name; }
                }
            }
            return null;
        }
    }
}
