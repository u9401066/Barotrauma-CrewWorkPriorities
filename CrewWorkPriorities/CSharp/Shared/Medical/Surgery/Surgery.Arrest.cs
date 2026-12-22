// 2.22.10.2 K2 (SPEC-2.22.10.2 §2 K2.4, <CareFixes cutinarrest>; narrowed per CHALLENGE-1 §2.2 and CHALLENGE-2's table): a heart
// stopped by a tamponade (or breathing stopped by a pneumothorax) restarts only once the cause is drained, so CPR alone loses
// the patient. In cardiac or respiratory arrest an urgent operation goes on only if ALL hold: someone other than the surgeon is
// doing CPR (seen within 1.5 s) or an AutoPulse runs; the plan treats the cause (an urgent row for a sign a needle holds:
// Triage.Rows HeldBy, not Stops); it is in place (no bed pull: its SelectCharacter would fight the CPR hold, Surgery.BedRange.cs);
// a needle at hand or nearby goes in BEFORE the incision (Neurotrauma forbids it once the torso is retracted: medical.xml
// forbids="retractedskin"). DangerOf lets such an operation continue; the traumatic-shock abort stays. Otherwise unchanged:
// arrestfirst sends the best medic to CPR. Ref R162 (vanilla's CPR: the rescuer selects the patient and plays the CPR animation).
using Barotrauma;
using Microsoft.Xna.Framework;

namespace CrewWorkPriorities
{
    /// <summary>cutinarrest: the life-critical cut while someone else keeps the heart going (2.22.10.2 K2).</summary>
    internal static partial class Surgery
    {
        /// <summary>CPR seen this recently still covers the arrest (s; the CPR watch's CprWithin 1.5).</summary>
        private const double CoverGrace = 1.5;
        private static readonly Identifier AutoPulse = "cpr_buff_auto".ToIdentifier();

        /// <summary>
        /// Who keeps <paramref name="p"/>'s heart going now: "AutoPulse", or the name of someone other than <paramref name="surgeon"/>
        /// holding them with vanilla's CPR animation (a bot or a player: every life is equal; players are never assigned, only
        /// counted; the spec's "another bot" widened on purpose, decisionLog G46: a player who stops ends the cover after
        /// <see cref="CoverGrace"/> exactly as a bot pulled away does); null: nobody. No allocation.
        /// </summary>
        internal static string CprCover(Character p, Character surgeon)
        {
            if (p?.CharacterHealth == null) { return null; }
            if (MedicalKnowledge.Strongest(p, AutoPulse) > 0f) { return "AutoPulse"; }
            foreach (var c in Character.CharacterList)
            {
                if (c == p || c == surgeon || c.Removed || c.IsDead || c.IsIncapacitated) { continue; }
                if (c.SelectedCharacter == p && c.AnimController?.Anim == AnimController.Animation.CPR) { return c.Name; }
            }
            return null;
        }

        /// <summary>
        /// <paramref name="m"/> is the one doing CPR on <paramref name="p"/> in an arrest and nobody else (nor an AutoPulse) is: with
        /// cutinarrest on it keeps doing it (its gate refuses the operation; another medic cuts).
        /// </summary>
        private static bool CprOnlyBy(Character p, Character m) =>
            Fixes.CareCutInArrest.On && m != null && m.SelectedCharacter == p && m.AnimController?.Anim == AnimController.Animation.CPR &&
            Resuscitation.UncoveredArrest(p) != null && CprCover(p, m) == null;

        /// <summary>
        /// The strength from which an affliction counts as the cause of an arrest: a sign a needle holds below its critical strength
        /// (Triage.Rows: HeldBy set, not Stops) at its serious strength or more (APPROX A-10.12); +infinity: not such a sign.
        /// </summary>
        private static float NeedleSignFrom(Identifier affliction)
        {
            foreach (var s in Triage.Rows)
            {
                if (!s.Stops && s.HeldBy.Length > 0 && affliction == s.Id) { return System.Math.Max(s.Serious, float.Epsilon); }
            }
            return float.PositiveInfinity;
        }

        /// <summary>
        /// The arrest's presumed cause this plan treats: an urgent operation not given up whose affliction is a needle-held sign on
        /// the patient now at its serious strength or more (the tamponade's or the pneumothorax's drainage); empty: none. APPROX
        /// A-10.12 (2.22.10.2 review medical-6): a presumption, not a diagnosis. Neurotrauma gives a tamponade no arrest threshold of
        /// its own (it lowers the blood pressure by strength/2), so a serious one beside blood loss is still named the cause; the
        /// cut needs someone at CPR all the same, and the F3 line says "推定".
        /// </summary>
        internal static Identifier ArrestCause(Character p, OpPlan plan, OpProgress progress = null)
        {
            if (p == null || plan == null) { return Identifier.Empty; }
            foreach (var lp in plan.Limbs)
            {
                foreach (var row in lp.Ops)
                {
                    if (!row.Urgent || (progress != null && progress.Failed.Contains(row.Id))) { continue; }
                    foreach (var a in row.Afflictions)
                    {
                        if (MedicalKnowledge.Strongest(p, a) >= NeedleSignFrom(a)) { return a; }
                    }
                }
            }
            return Identifier.Empty;
        }

        /// <summary>
        /// The patient's gate in an arrest (<see cref="PatientGate(Character, OpPlan, out bool)"/>): who covers it when cutinarrest
        /// lets this plan go on (the switch on, the plan treats the cause, someone or an AutoPulse at CPR); null: CPR first.
        /// </summary>
        private static string ArrestCover(Character p, OpPlan plan, Character surgeon)
        {
            if (!Fixes.CareCutInArrest.On || ArrestCause(p, plan).IsEmpty) { return null; }
            return CprCover(p, surgeon);
        }

        /// <summary>
        /// DangerOf's arrest test for a running operation: null when cutinarrest lets it go on (in place, the cause still treated,
        /// covered now or within <see cref="CoverGrace"/>; the Key line once per operation), else why it stops.
        /// </summary>
        private static string ArrestDanger(Op op, double now)
        {
            // 2.22.10.2 review (experience-9): the arrest as it is. Recheck 2 (r2a-3): DangerOf asks only in a cardiac arrest, so this
            // is "心跳停止" there; the breathing line is said from the start (Surgery.Operate.cs, SayCutInArrest).
            string arrest = Resuscitation.UncoveredArrest(op.Patient) ?? "心跳停止";
            if (!Fixes.CareCutInArrest.On || !op.InPlace || ArrestCause(op.Patient, op.Plan, op.Progress).IsEmpty) { return arrest; }
            if (CprCover(op.Patient, op.Hands) is string by)
            {
                (op.CoverBy, op.CoverAt) = (by, now);
                SayCutInArrest(op, arrest);
                return null;
            }
            if (!double.IsNaN(op.CoverAt) && now - op.CoverAt <= CoverGrace) { return null; }
            return $"{arrest}（沒有人在做 CPR）";
        }

        /// <summary>The cut-in-arrest lines, once per operation: the Key line and the surgeon's word to whoever does CPR.</summary>
        private static void SayCutInArrest(Op op, string arrest)
        {
            if (op.ArrestSaid || op.CoverBy == null) { return; }
            op.ArrestSaid = true;
            var m = op.Hands;
            var cause = ArrestCause(op.Patient, op.Plan, op.Progress);
            string causeText = cause.IsEmpty ? "" : $"；推定原因 {AfflictionName(cause)} {MedicalKnowledge.Strongest(op.Patient, cause):0}（近似）";
            Log.Key(LogArea.Medical, $"[CWP 手術] {m?.Name ?? "?"} 替 {op.Patient.Name} {arrest}中開刀（{op.CoverBy} 在做 CPR）：{op.Plan.Names}{causeText}；<CareFixes cutinarrest>", Color.Orange);
            if (m == null) { return; }
            // 2.22.10.2 review (experience-9): a respiratory arrest has its own line (the heart still beats).
            string text = arrest == "呼吸停止"
                ? Lines.Get("surgery.cutinarrest.breath", "繼續 CPR，別停！我現在就替[patient]引流，這是讓呼吸回來的唯一辦法。", ("patient", op.Patient.DisplayName))
                : Lines.Get("surgery.cutinarrest", "繼續 CPR，別停！我現在就替[patient]引流，這是讓心跳回來的唯一辦法。", ("patient", op.Patient.DisplayName));
            Speech.Say(m, Talk.Report, Topic.Medic, text, $"cwpcutinarrest{op.Patient.ID}", 60f);
        }

        /// <summary>
        /// cutinarrest: the temporary remedy to put in before the first cut of an operation in arrest (the needle for the cause:
        /// medical.xml's Table row that holds there now, MedicalKnowledge.OwnEffect on the torso, and the medic may use it);
        /// empty: none needed (not in arrest, already in, cut already, or none written).
        /// </summary>
        private static Identifier NeedleOf(Op op, Character m)
        {
            if (!Fixes.CareCutInArrest.On || op.NeedleDone || !op.InPlace || op.Progress.Opened.Count > 0 || op.Progress.CloseOnly) { return Identifier.Empty; }
            var p = op.Patient;
            if (Resuscitation.UncoveredArrest(p) == null) { return Identifier.Empty; }
            var cause = ArrestCause(p, op.Plan, op.Progress);
            var health = p.CharacterHealth;
            var torso = p.AnimController?.GetLimb(LimbType.Torso);
            if (cause.IsEmpty || health == null || torso == null || !AfflictionPrefab.Prefabs.TryGet(cause, out var prefab)) { return Identifier.Empty; }
            foreach (var r in MedicalKnowledge.RemediesFor(cause))
            {
                if (!r.Temporary || r.Source != MedicalKnowledge.Source.Table || MedicalKnowledge.IsSurgical(r)) { continue; }
                if (MedicalKnowledge.OwnEffect(prefab, r.Item, health, torso) > 0f && MedicalKnowledge.Skilled(r, m, health)) { return r.Item; }
            }
            return Identifier.Empty;
        }

        /// <summary>
        /// One think of an operation in arrest before its first cut: the needle the medic carries goes into the torso (true: this
        /// think is used). Fetching it is ToFetch's; with none to be had the operation goes on without it (<see cref="Op.NeedleDone"/>).
        /// </summary>
        private static bool NeedleStep(Op op, double now)
        {
            var m = op.Hands;
            var id = NeedleOf(op, m);
            if (id.IsEmpty) { return false; }
            var item = m.Inventory?.FindItem(i => i.Prefab.Identifier == id && i.Condition > 0f, recursive: true);
            var torso = op.Patient.AnimController?.GetLimb(LimbType.Torso);
            if (item == null || torso == null) { return false; }
            item.ApplyTreatment(m, op.Patient, torso);
            op.NeedleDone = true;
            op.NextUse = now + UseEvery;
            Log.Key(LogArea.Medical, $"[CWP 手術] {m.Name} 開刀前先替 {op.Patient.Name} 插 {ItemName(id)}（心跳停止中；撐開後 Neurotrauma 就不准插針）", Color.LightBlue);
            return true;
        }

        /// <summary>No needle can be had for an operation in arrest: it goes on without one (said once; <paramref name="why"/>: the failed fetch).</summary>
        private static void NoNeedle(Op op, Identifier id, string why = null)
        {
            if (op.NeedleDone) { return; }
            op.NeedleDone = true;
            Log.Detail(LogArea.Medical, $"[CWP 手術] {op.Hands?.Name ?? "?"} {(why != null ? $"{why}，" : $"找不到能用的 {ItemName(id)}，")}不先插針，直接替 {op.Patient.Name} 開刀", Color.Orange);
        }

        /// <summary>
        /// 2.22.10.2 review (correctness-3, medical-3): a failed fetch of the arrest needle (overdue at its own limit, abandoned, not
        /// picked) is not the operation's failure: the fetch is cleared and the operation goes on without the needle. False: not the needle.
        /// </summary>
        private static bool NeedleFailed(Op op, Identifier id, string why)
        {
            if (op.NeedleDone || op.Needle.IsEmpty || id != op.Needle) { return false; }
            ReleasePick(op);
            (op.GaveUp, op.Repicks) = (null, 0);
            (op.FetchId, op.FetchSince, op.FetchStarted, op.FetchHave) = (null, double.NaN, double.NaN, 0);
            NoNeedle(op, id, why);
            return true;
        }
    }
}
