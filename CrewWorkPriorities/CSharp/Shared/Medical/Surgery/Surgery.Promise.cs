// 2.22.8 K6 (FIXPLAN-1218 §3.3 8M-10, 8M-2 (1)): who promises a player the operation, and whether the promise is kept.
// Hotfix 2.22.6.1 (H1, <CareFixes surgerycall>) already holds the call back in a fight, at 0 % life and when no medic passes the
// surgeon's gate (CallTooEarly, checked: Surgery.Walk.cs). What remained: the nearest caregiver said "I'll operate" whether or not
// it was the one who would. Now, with surgerycall, the speaker is the surgeon the gate lets through (the nearest available
// caregiver passing SurgeonGate, as PickSurgeon's own walk over its candidates: APPROX A-8.K6b, the roster's free test is not
// asked here, so a tethered medic may still be the one named); if that medic can't speak, the nearest caregiver says it will
// come. 2.22.9 (§3.8, D-9.10): the speaker is the surgery job's lease holder, or before a grant the candidate the job's own
// appraisal ranks first (the gate and the walk: APPROX, the board's cell also weighs the roster, the clock and the stake). Triage.Urgent is not a reason to hold the call back: an urgent operation (a ruptured aorta, internal bleeding) is the
// cure itself. The check (1): a promise said, the player by a bed for 60 s, and neither an operation nor a reason since.
using Barotrauma;
using Microsoft.Xna.Framework;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>The surgery promise to a player (8M-10) and its check (8M-2 (1)).</summary>
    internal static partial class Surgery
    {
        /// <summary>One promise: when it was said, by whom, and since when the player has waited by a bed (NaN: not by one).</summary>
        private sealed class Promise
        {
            public double At, ZoneSince = double.NaN;
            public string Speaker, Line;
        }

        private static Dictionary<Character, Promise> promises => Mine.promises;
        /// <summary>Seconds a player may wait by the bed after the promise before the check speaks; a promise is forgotten after <see cref="PromiseKeep"/>.</summary>
        private const double PromiseWait = 60.0, PromiseKeep = 600.0;

        /// <summary>
        /// The surgeon who operates on <paramref name="p"/>: the surgery job's lease holder (SurgeryJobs.HolderOf); before a
        /// grant, of the managed caregivers who can work, the one with the shortest walk (the job's appraisal) that passes
        /// <see cref="SurgeonGate"/> for the operations planned; null: none (or bots don't operate).
        /// </summary>
        internal static Character SurgeonFor(Character p)
        {
            if (p == null) { return null; }
            if (Leases.Holder(SurgeryJobs.OperateKey(p))?.Bot is Character holder && !holder.Removed) { return holder; }
            if (!Settings.Operate || !SurgeryJobs.On || MedicalKnowledge.SurgeryRules is not MedicalKnowledge.SurgeryRulesRow rules) { return null; }
            if (!Capabilities.Has(Capability.Surgery)) { return null; }
            var plan = PlanFor(Findings(p, Examined(p)), MedicalKnowledge.Operations, SettingOn, Settings.Procedures);
            return plan.Empty ? null : NearestSurgeon(p, plan, rules, null, out _);
        }

        /// <summary>
        /// Of the managed caregivers who can work, the one with the shortest walk to <paramref name="p"/> that passes <see cref="SurgeonGate"/>
        /// for <paramref name="plan"/>, and <paramref name="also"/> for what it could then do (2.26.0; why not, null: fine). Null with the first refusal.
        /// </summary>
        private static Character NearestSurgeon(Character p, OpPlan plan, MedicalKnowledge.SurgeryRulesRow rules, System.Func<Character, OpPlan, string> also, out string why)
        {
            why = null;
            Character best = null;
            float bestSeconds = float.MaxValue;
            foreach (var m in Character.CharacterList)
            {
                if (m == p || !Config.IsManagedBot(m) || !WorldState.IsCaregiver(m) || !WorldState.IsAvailable(m)) { continue; }
                float s = HullChart.Seconds(m, p.CurrentHull);
                if (s >= bestSeconds) { continue; }
                if ((SurgeonGate(m, p, plan, rules, out var able) ?? also?.Invoke(m, able)) is string no)
                {
                    why ??= $"{m.Name}：{no}";
                    continue;
                }
                (best, bestSeconds) = (m, s);
            }
            return best;
        }

        /// <summary>
        /// 2.22.10 (§3.7, the 2.22.9 "left for later" <c>&lt;Bed reason&gt;</c> ids): the need in the speech language. Traditional
        /// Chinese says need.Why as written (the surgery's words, a medical.xml row's reason); any other language says
        /// care.need.surgery or care.need.bed with the affliction's game-localized name, or care.bed.need/care.need.rest without one. Never a
        /// zh-TW free text in another language (G5).
        /// </summary>
        internal static string NeedWords(Need need)
        {
            if (Lines.Language.IndexOf("Traditional", System.StringComparison.OrdinalIgnoreCase) >= 0 && !string.IsNullOrEmpty(need.Why)) { return need.Why; }
            if (need.WhyWhat == null) { return need.Surgical ? Lines.Get("care.bed.need", "需要開刀") : Lines.Get("care.need.rest", "需要躺床休息"); }
            return need.Surgical ? Lines.Get("care.need.surgery", need.Why, ("what", need.WhyWhat)) : Lines.Get("care.need.bed", need.Why, ("what", need.WhyWhat));
        }

        /// <summary>
        /// 8M-10: the surgery call's speaker and words. The surgeon itself says "lie down, I'll operate" when it can speak;
        /// otherwise the nearest caregiver (<paramref name="speaker"/>) says the surgeon will come (care.bed.surgeonwill).
        /// Null: no surgeon found (the caller's own words stand).
        /// </summary>
        private static string SurgeonCall(Character p, Need need, Station bed, ref Character speaker)
        {
            if (SurgeonFor(p) is not Character surgeon) { return null; }
            // 2.22.8 review (experience-2/3): both branches are localized lines. 2.22.9 (experience-2): the surgical need has a
            // line id (care.need.surgery, the affliction's game name in [what]); 2.22.10: a medical.xml row's too (NeedWords).
            string spoken = NeedWords(need);
            // 2.22.10.2 K2 (SPEC K2.6): by the bed or table in the same room, no need to lie down (Ref R164).
            if (Speech.CanSpeak(surgeon))
            {
                speaker = surgeon;
                return Lines.Get("care.bed.surgeonme", "[player]，你[reason]，到[room]的病床或手術台旁（同一間、約 1.8 公尺內，不用躺上去），我來開刀；開刀時別走開。",
                    ("player", p.DisplayName), ("reason", spoken), ("room", Room(bed.Hull)));
            }
            return Lines.Get("care.bed.surgeonwill", "[player]，你[reason]，到[room]的病床或手術台旁（同一間、約 1.8 公尺內，不用躺上去），[surgeon]會來開刀；開刀時別走開。",
                ("player", p.DisplayName), ("reason", spoken), ("room", Room(bed.Hull)), ("surgeon", surgeon.DisplayName));
        }

        /// <summary>A promise was said (the radio line went out): the check (1) follows it.</summary>
        private static void Promised(Character p, Character speaker, string line, double now)
        {
            if (promises.Count > 32) { promises.Clear(); }
            promises[p] = new Promise { At = now, Speaker = speaker?.Name ?? "?", Line = line };
        }

        /// <summary>
        /// The check (1), once a second: a promised player who has waited by a bed for <see cref="PromiseWait"/> s with no
        /// operation started and no reason given since the promise (the operating pass's reason, PlayerOpNote) is a violation.
        /// </summary>
        private static void WatchPromises(double now)
        {
            if (promises.Count == 0) { return; }
            List<Character> done = null;
            foreach (var (p, promise) in promises)
            {
                bool gone = p.Removed || p.IsDead || now - promise.At > PromiseKeep;
                bool answered = Operating(p) || (playerNotes.TryGetValue(p, out var note) && note.SeenAt > promise.At);
                if (gone || answered)
                {
                    (done ??= new List<Character>()).Add(p);
                    continue;
                }
                if (!InZone(p))
                {
                    promise.ZoneSince = double.NaN;
                    continue;
                }
                // Recheck 2 (r2c-2): the need went away before an operation started (internal bleeding clotted, someone else's
                // surgery) or someone else has an incision open on him: the promise has nothing left to keep.
                // Recheck 3 (r3a-1): the surgical findings themselves, read off the body (scans=true), not NeedOf's first row:
                // a shock or ventilate row coming first, or the scan going stale, isn't the need going away.
                if (Settings.SurgeryMode == "off" || MedicalKnowledge.SurgicalNeeds(p, null, true).Count == 0 || SurgeryStatesOn(p))
                {
                    (done ??= new List<Character>()).Add(p);
                    continue;
                }
                if (double.IsNaN(promise.ZoneSince)) { promise.ZoneSince = now; }
                if (now - promise.ZoneSince < PromiseWait) { continue; }
                (done ??= new List<Character>()).Add(p);
                DoseLog.Violation(1, p, Identifier.Empty,
                    $"{promise.Speaker} 說了「{promise.Line}」，{p.Name} 在病床旁 {now - promise.ZoneSince:0} 秒，沒開始也沒說原因", DoseLog.LastLineFor(p));
            }
            if (done == null) { return; }
            foreach (var p in done) { promises.Remove(p); }
        }
    }
}
