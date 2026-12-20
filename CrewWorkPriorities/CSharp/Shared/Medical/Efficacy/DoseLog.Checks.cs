// 2.22.8 K6 (FIXPLAN-1218 §3.3 8M-2): the live dose checks, on the 8M-1 line. Each prints one red line only when a rule is
// broken, quoting the dose, and is counted for the 醫藥 self-check (accessors below; the Dev group is the integrator's). The rules
// are the ones first aid itself uses to pick an item (medical.xml's rows read by MedicalKnowledge.StandOfDose, the opiate bar,
// the life-savers, the surgery rules), so a check fires only when something gave an item those rules would not have.
// (1), (7) and (8) are watched over time (DoseLog.Watch.cs, Surgery.Promise.cs); (2)-(6) here, at the dose.
using Barotrauma;
using Microsoft.Xna.Framework;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>The dose checks (8M-2): what was given against the rules, at the moment it was given.</summary>
    internal static partial class DoseLog
    {
        /// <summary>The checks, numbered as in FIXPLAN-1218 8M-2 (index 0 unused).</summary>
        private static readonly string[] CheckNames =
        {
            "", "說了開刀沒開", "危急時先給了非救命的", "鴉片類藥物禁忌", "重複給藥", "前置或順序", "輸血", "暫時處置太久", "心跳停止時首席醫官在做別的",
        };

        private static readonly int[] wrong = new int[CheckNames.Length];
        /// <summary>The last violation lines (for the self-check and cwp_med).</summary>
        private static readonly List<string> lastWrong = new List<string>();
        /// <summary>When a (check, patient, item) was last printed: repeats are counted, printed at most every <see cref="PrintEvery"/> s.</summary>
        private static readonly Dictionary<(int, Character, Identifier), double> printed = new Dictionary<(int, Character, Identifier), double>();
        private const double PrintEvery = 30.0;

        private static readonly Identifier Analgesia = "analgesia".ToIdentifier(), Unconsciousness = "unconsciousness".ToIdentifier(),
            CaviClean = "caviclean".ToIdentifier(), InfectedCavity = "infectedcavity".ToIdentifier(), Bleeding = "bleeding".ToIdentifier();

        /// <summary>Violations this round, all checks.</summary>
        internal static int Wrong { get; private set; }

        /// <summary>Violations of one check this round (1..8).</summary>
        internal static int WrongOf(int check) => check > 0 && check < wrong.Length ? wrong[check] : 0;

        /// <summary>The last few violation lines, newest last.</summary>
        internal static IReadOnlyList<string> LastWrong => lastWrong;

        /// <summary>"重複給藥 2、輸血 1" (empty: none), for the round line and the self-check.</summary>
        internal static string WrongText()
        {
            var parts = new List<string>();
            for (int i = 1; i < wrong.Length; i++) { if (wrong[i] > 0) { parts.Add($"({i}){CheckNames[i]} {wrong[i]}"); } }
            return string.Join("、", parts);
        }

        private static void ResetChecks()
        {
            System.Array.Clear(wrong, 0, wrong.Length);
            lastWrong.Clear();
            printed.Clear();
            Wrong = 0;
        }

        /// <summary>
        /// One violation of check <paramref name="check"/>: counted, and a red line with the dose quoted (<paramref name="quoted"/>:
        /// the 8M-1 line, or the patient's last one for a check with no dose of its own).
        /// </summary>
        internal static void Violation(int check, Character patient, Identifier item, string why, string quoted)
        {
            if (check <= 0 || check >= wrong.Length) { return; }
            wrong[check]++;
            Wrong++;
            string line = $"[CWP 給藥] 檢查({check}){CheckNames[check]}：{why} ← {quoted ?? "（這個病人沒有給藥紀錄）"}";
            if (lastWrong.Count >= 8) { lastWrong.RemoveAt(0); }
            lastWrong.Add(line);
            double now = Timing.TotalTime;
            var key = (check, patient, item);
            if (printed.TryGetValue(key, out double at) && now - at < PrintEvery && now >= at) { return; }
            if (printed.Count > 256) { printed.Clear(); }
            printed[key] = now;
            Log.Problem(LogArea.Medical, line, Color.Red);
        }

        /// <summary>The dose-time checks (2) to (6) on one logged dose.</summary>
        private static void CheckDose(Entry e, CharacterHealth health)
        {
            var p = e.Patient;
            // (3) An opiate where none may be given (FirstAidRules.OpiateBar: arrest, hypoxemia, an overdose); a surgery's
            // anaesthesia by the 2.22.7 overdose rule only (FirstAidRules.AnaesthesiaBar, review medical-1), only when the
            // operation's own hands gave it (recheck 4, r4a-2: a Treat medic on an incision left alone keeps the opiate bar).
            if (FirstAidRules.IsOpiate(e.Item) && (Surgery.OperatedBy(p, e.Bot) ? FirstAidRules.AnaesthesiaBar(health) : FirstAidRules.OpiateBar(health)) is string bar)
            {
                Violation(3, p, e.Item, $"病人{bar}", e.Line);
            }
            if (e.Bot != p) { LifeCheck(e); }
            var stand = MedicalKnowledge.StandOfDose(e.Item, e.For, health, e.Limb, e.Bot, out string what);
            bool blood = MedicalKnowledge.HasBloodTypes && MedicalKnowledge.IsBloodPackItem(e.Item);
            switch (stand)
            {
                // (4) Given again while its marker still works (afmannitol, afsaline, afthiamine, afantibiotics, a cast…).
                case MedicalKnowledge.DoseStand.Given: Violation(4, p, e.Item, $"{what} 還在", e.Line); break;
                // (5) What it requires is not there yet (the cast without a bandage), or what is there rules it out.
                case MedicalKnowledge.DoseStand.Step: Violation(5, p, e.Item, $"要先有 {what}", e.Line); break;
                case MedicalKnowledge.DoseStand.Forbidden: Violation(5, p, e.Item, $"不能和 {what} 一起", e.Line); break;
                // (6) for a blood pack, (5) otherwise: below the rows' threshold (blood loss under 40 without fibrillation or arrest).
                case MedicalKnowledge.DoseStand.Early:
                case MedicalKnowledge.DoseStand.Late:
                    Violation(blood ? 6 : 5, p, e.Item, $"{what}就給了", e.Line);
                    break;
            }
            if (blood) { BloodCheck(e); }
            SurgeryCheck(e, health);
        }

        /// <summary>
        /// (2) The life-savers' case (Resuscitation.LifeCase: an arrest; with lifefirst also acute signs or no life left), LifeFirst
        /// cut the rescuer's list to a life-saver within the last 2 s, yet something for another wound was given (bleeding control excepted).
        /// </summary>
        private static void LifeCheck(Entry e)
        {
            var p = e.Patient;
            // Recheck 2 (r2c-3): CWP's own non-rescue uses (blood test, blood draw, husk dose) aren't the rescuer's choice.
            // Recheck 4 (r4a-2): only the operation's own hands are exempt, not a Treat medic on the same patient.
            if (OwnUse > 0 || !Resuscitation.Settings.LifeFirst || Surgery.OperatedBy(p, e.Bot) || !Resuscitation.LifeCase(p)) { return; }
            var life = Resuscitation.LifeAfflictions(p);
            if (life.Count == 0 || (e.For != null && life.Contains(e.For.Identifier)) || Resuscitation.IsLifeSaver(e.Item, p)) { return; }
            foreach (var bleeder in Resuscitation.SaversFor(Bleeding)) { if (bleeder == e.Item) { return; } }
            // Review medical-2: only when LifeFirst really cut this rescuer's list to the savers just now (their rows held).
            if (Resuscitation.CutFor(p, e.Bot, 2.0) is not Identifier saver) { return; }
            string name = ItemPrefab.Prefabs.TryGet(saver, out var prefab) ? prefab.Name.Value : saver.Value;
            Violation(2, p, e.Item, $"{(e.Arrest ? Resuscitation.ArrestOf(p) : "危急")}，拿得到 {name} 卻先處理別的", e.Line);
        }

        /// <summary>
        /// (6) The blood doesn't fit the patient's known type, or the type is not known and the pack isn't O-. Only with
        /// &lt;Medical safeblood&gt; on (off: the host lets the bots give any pack; review medical-6).
        /// </summary>
        private static void BloodCheck(Entry e)
        {
            if (!MedicalKnowledge.Settings.SafeBlood || BloodTypes.Fit(e.Item, e.Patient) > 0f) { return; }
            string known = BloodTypes.Known(e.Patient);
            Violation(6, e.Patient, e.Item, known == null ? "血型沒驗過，給的卻不是 O-" : $"血型不合（病人 {BloodTypes.Display(known)}）", e.Line);
        }

        /// <summary>
        /// (5) The surgery's own order (medical.xml &lt;SurgeryRules&gt;, &lt;Open&gt; and &lt;Operation&gt;&lt;Do&gt;): no cut
        /// without analgesia (1) or unconsciousness (0.1); each opening step after the ones before it on that limb; an
        /// operation's later step only once the earlier state is ready (the drill at 99 before the implant); no suture while the
        /// cavity is being cleaned.
        /// </summary>
        private static void SurgeryCheck(Entry e, CharacterHealth health)
        {
            if (MedicalKnowledge.SurgeryRules is not MedicalKnowledge.SurgeryRulesRow rules) { return; }
            var open = rules.Open;
            for (int i = 0; i < open.Count; i++)
            {
                if (open[i].Item != e.Item) { continue; }
                if (i == 0 && !Surgery.NumbOk(MedicalKnowledge.StrengthAt(health, Analgesia, null), MedicalKnowledge.StrengthAt(health, Unconsciousness, null)))
                {
                    Violation(5, e.Patient, e.Item, $"{open[i].Label}前沒有止痛也沒有昏迷", e.Line);
                }
                for (int j = 0; j < i; j++)
                {
                    if (open[j].State.IsEmpty || MedicalKnowledge.StrengthAt(health, open[j].State, e.Limb) >= 1f) { continue; }
                    Violation(5, e.Patient, e.Item, $"還沒{open[j].Label}就{open[i].Label}", e.Line);
                    break;
                }
                return;
            }
            // Recheck 2 (r2c-1): an aborted or close-only operation sutures mid-wash by design (Surgery.Steps.Next: Move.Close).
            if (e.Item == rules.Close && !Surgery.ClosingOnPurpose(e.Patient) &&
                MedicalKnowledge.StrengthAt(health, CaviClean, e.Limb) > 0f && MedicalKnowledge.StrengthAt(health, InfectedCavity, e.Limb) > 0f)
            {
                Violation(5, e.Patient, e.Item, "腹腔還在清洗就縫合", e.Line);
                return;
            }
            foreach (var op in MedicalKnowledge.Operations)
            {
                if (!Applies(op, health, e.Limb)) { continue; }
                for (int k = 1; k < op.Steps.Count; k++)
                {
                    if (op.Steps[k].Item != e.Item) { continue; }
                    for (int j = 0; j < k; j++)
                    {
                        var before = op.Steps[j];
                        if (before.State.IsEmpty) { continue; }
                        float level = MedicalKnowledge.StrengthAt(health, before.State, e.Limb);
                        if (level >= rules.Ready) { continue; }
                        Violation(5, e.Patient, e.Item, $"{before.Label}還沒到 {rules.Ready:0}（{level:0}）就{op.Steps[k].Label}", e.Line);
                        return;
                    }
                }
            }
        }

        /// <summary>One of the operation's afflictions is on this limb (or on no limb).</summary>
        private static bool Applies(MedicalKnowledge.OperationRow op, CharacterHealth health, Limb limb)
        {
            foreach (var id in op.Afflictions) { if (MedicalKnowledge.StrengthAt(health, id, limb) > 0f) { return true; } }
            return false;
        }
    }
}
