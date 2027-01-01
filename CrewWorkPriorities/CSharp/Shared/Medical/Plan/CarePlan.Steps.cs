// 2.22.6 K1 (SPEC-2.22.6 §3.1 the steps table, §3.2 the skill): the plan's present steps, each read from the module that owns
// it (OutsideRescue's range, BuddyAid's drag to air, Resuscitation's CPR rule, MedicalKnowledge's care and blood rules, the
// Carry offer on the feed, Surgery's jobs, medical.xml's temporary remedies). The slow facts (the deferred steps, the next
// remedy's skill, transfusion) are read again only when the patient's afflictions change (MedStock.Fingerprint) or every
// FactsEvery seconds; what medical.xml says about one affliction is read once a round (the remedies don't change in a round).
// Ref R65: Neurotrauma 2.1.1 NTC.GetSkillRequirementMet (decompiled nt211.cs:6093-6102: NT_vanillaSkillCheck picks the
// vanilla-like rule, else Chance(skill / required)) decides NtRule; derived, no code copied.
using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>The plan's steps and slow facts (2.22.6 §3.1, §3.2).</summary>
    internal static partial class CarePlan
    {
        /// <summary>Seconds the slow facts are kept while the patient's afflictions look the same.</summary>
        private const double FactsEvery = 5.0;
        /// <summary>Afflictions weaker than this aren't steps (MedicalKnowledge.Assess's own floor).</summary>
        private const float MinStrength = 5f;

        /// <summary>What medical.xml says about one affliction for the plan (read once a round).</summary>
        private sealed class Facts
        {
            /// <summary>The temporary remedy's then ("開刀後縫合"; null: none).</summary>
            public string Then;
            /// <summary>
            /// 2.22.10.2 K2 (the 2.22.10.1 leftover): the then of the first temporary remedy that has one, with or without a given=
            /// marker (the needlerenew rows have none), for a sign a marker holds now (Triage.HeldNow); null: none.
            /// </summary>
            public string HeldThen;
            /// <summary>What shows the temporary remedy is on (Remedy.Given, split).</summary>
            public Identifier[] Given = Array.Empty<Identifier>();
            /// <summary>The marker counts on the whole patient (Remedy.GivenAnywhere).</summary>
            public bool Anywhere;
            /// <summary>Something that treats it needs an opened patient (MedicalKnowledge.IsSurgical): its then is the surgeon's.</summary>
            public bool Surgical;
            /// <summary>The best non-surgical remedy's medical skill (0: none).</summary>
            public float Required;
            /// <summary>That remedy is one of Neurotrauma's coded items (its own skill roll).</summary>
            public bool NtItem;
        }

        /// <summary>The facts by affliction id (this round).</summary>
        private static Dictionary<Identifier, Facts> facts => Mine.facts;
        /// <summary>NT_vanillaSkillCheck read once a round (-1 not yet, 0 off, 1 on).</summary>
        private static ref int ntVanilla => ref Mine.ntVanilla;

        /// <summary>The plan from this second's Treat task: class, clock, stake, the slow facts, the steps and the next one.</summary>
        private static void Build(Plan plan, in WorkOffer offer, double now)
        {
            plan.FollowUp = false;
            plan.Life = offer.Class == WorkClass.Life;
            if (!plan.Life) { plan.LifeSince = double.NaN; }
            else if (double.IsNaN(plan.LifeSince)) { plan.LifeSince = now; }
            // Advisory also covers escorts, surgery, watch and water. Attribute it to a player only on evidence of player care.
            plan.Advisory = offer.Advisory && Patients.PlayerHolds(plan.Patient, out _);
            plan.Clock = offer.Clock;
            plan.Stake = offer.Stake.Explicit ? offer.Stake : Stakes.Default(offer, 0);
            SlowFacts(plan, now);
            Steps(plan, offer.Clock, true);
        }

        /// <summary>The slow facts again when the afflictions changed or they are FactsEvery seconds old.</summary>
        private static void SlowFacts(Plan plan, double now)
        {
            long print = MedStock.Fingerprint(plan.Patient);
            if (print == plan.Print && now - plan.FactsAt < FactsEvery) { return; }
            plan.Print = print;
            plan.FactsAt = now;
            ReadFacts(plan);
            VisitResult(plan);
        }

        /// <summary>
        /// The deferred steps (a temporary remedy with a then whose marker is on, the same limb unless it counts anywhere), the
        /// next remedy's skill (the strongest affliction's best non-surgical remedy, APPROX A44) and transfusion.
        /// </summary>
        private static void ReadFacts(Plan plan)
        {
            var p = plan.Patient;
            plan.Deferred.Clear();
            plan.VisitConditionActive = false;
            plan.Required = 0f;
            plan.NtRule = false;
            plan.Blood = false;
            var health = p?.CharacterHealth;
            if (health == null) { return; }
            float strongest = 0f;
            foreach (var a in health.GetAllAfflictions())
            {
                if (a?.Prefab == null || a.Prefab.IsBuff || a.Strength < MinStrength) { continue; }
                // A temporary marker may have worn off while the underlying problem is still present.
                if (plan.Visit is { } target && a.Identifier == target.Affliction &&
                    (health.GetAfflictionLimb(a)?.type ?? LimbType.None) == target.Limb) { plan.VisitConditionActive = true; }
                var f = FactsOf(a.Identifier);
                if (f.Required > 0f && a.Strength > strongest)
                {
                    strongest = a.Strength;
                    plan.Required = f.Required;
                    plan.NtRule = f.NtItem && !NtVanillaCheck(); // NtItem is only set with Neurotrauma's registry (2.22.10, §3.10)
                }
                if (f.Then != null && GivenOn(health, a, f))
                {
                    plan.Deferred.Add((a.Identifier, f.Then, f.Surgical, health.GetAfflictionLimb(a)?.type ?? LimbType.None));
                }
            }
            HeldSteps(plan, health);
            plan.Blood = MedicalKnowledge.NeedsBlood(p);
        }

        /// <summary>What medical.xml says about one affliction (read once a round, best remedy first).</summary>
        private static Facts FactsOf(Identifier affliction)
        {
            if (facts.TryGetValue(affliction, out var known)) { return known; }
            var f = new Facts();
            bool first = true;
            foreach (var r in MedicalKnowledge.RemediesFor(affliction))
            {
                bool surgical = MedicalKnowledge.IsSurgical(r);
                f.Surgical |= surgical;
                if (f.HeldThen == null && r.Temporary && !string.IsNullOrEmpty(r.Then)) { f.HeldThen = r.Then; }
                if (f.Then == null && r.Temporary && !string.IsNullOrEmpty(r.Then) && !string.IsNullOrEmpty(r.Given))
                {
                    f.Then = r.Then;
                    f.Given = Split(r.Given);
                    f.Anywhere = r.GivenAnywhere;
                }
                if (surgical || !first) { continue; }
                first = false;
                f.Required = MedicalSkill(r.Skill);
                f.NtItem = f.Required > 0f && NtBridge.ItemMod(r.Item.Value) != null; // null without its assembly (2.22.10, §3.10)
            }
            facts[affliction] = f;
            return f;
        }

        /// <summary>
        /// 2.22.10.2 K2 (the 2.22.10.1 leftover: CarePlan's operate step for a held sign): a sign a marker holds now (a needle in the
        /// chest, Triage.HeldNow; false with &lt;CareFixes wearoff&gt; off) is a deferred step whatever its strength (Neurotrauma
        /// holds a tamponade at about 5, below <see cref="MinStrength"/>) and whether or not its row names the marker (the
        /// needlerenew rows don't): its then is the surgeon's when the cure is surgical, so the plan shows the Operate step. No LINQ.
        /// </summary>
        private static void HeldSteps(Plan plan, CharacterHealth health)
        {
            var p = plan.Patient;
            foreach (var a in health.GetAllAfflictions())
            {
                if (a?.Prefab == null || a.Prefab.IsBuff || a.Strength <= 0f || !Triage.HeldNow(p, a.Identifier)) { continue; }
                var f = FactsOf(a.Identifier);
                if (f.HeldThen == null || Deferred(plan, a.Identifier)) { continue; }
                plan.Deferred.Add((a.Identifier, f.HeldThen, f.Surgical, health.GetAfflictionLimb(a)?.type ?? LimbType.None));
            }
        }

        /// <summary>The affliction has a deferred step already.</summary>
        private static bool Deferred(Plan plan, Identifier affliction)
        {
            for (int i = 0; i < plan.Deferred.Count; i++)
            {
                if (plan.Deferred[i].Affliction == affliction) { return true; }
            }
            return false;
        }

        /// <summary>"medical:40" → 40 (another skill, or none: 0).</summary>
        private static float MedicalSkill(string skill)
        {
            if (string.IsNullOrEmpty(skill)) { return 0f; }
            int colon = skill.IndexOf(':');
            if (colon <= 0 || !skill.StartsWith("medical", StringComparison.OrdinalIgnoreCase)) { return 0f; }
            return float.TryParse(skill.Substring(colon + 1), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float level) && level > 0f ? level : 0f;
        }

        /// <summary>Comma-separated ids as identifiers.</summary>
        private static Identifier[] Split(string ids)
        {
            var parts = ids.Split(',');
            var list = new List<Identifier>(parts.Length);
            foreach (var part in parts)
            {
                string id = part.Trim();
                if (id.Length > 0) { list.Add(id.ToIdentifier()); }
            }
            return list.ToArray();
        }

        /// <summary>
        /// The temporary remedy is on: one of its markers is on the patient, on the affliction's limb unless it counts anywhere
        /// or the affliction has no limb (APPROX: the marker's limb, as Triage.HeldEverywhere reads a tourniquet).
        /// </summary>
        private static bool GivenOn(CharacterHealth health, Affliction a, Facts f)
        {
            var limb = f.Anywhere ? null : health.GetAfflictionLimb(a);
            foreach (var b in health.GetAllAfflictions())
            {
                if (b == null || b.Strength <= 0f || Array.IndexOf(f.Given, b.Identifier) < 0) { continue; }
                if (limb == null || health.GetAfflictionLimb(b) == limb) { return true; }
            }
            return false;
        }

        /// <summary>Neurotrauma's NT_vanillaSkillCheck (read once a round; false when it can't be read).</summary>
        private static bool NtVanillaCheck()
        {
            if (ntVanilla < 0)
            {
                object value = null;
                try { value = NtBridge.Setting("NT_vanillaSkillCheck"); }
                catch (Exception e) { ModLog.Error("CarePlan.NtVanillaCheck", e); }
                ntVanilla = value is bool b ? (b ? 1 : 0) : string.Equals(value?.ToString(), "true", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
            }
            return ntVanilla == 1;
        }

        /// <summary>
        /// The present steps in the §3.1 table's order (Retrieve and ToAir first, Operate before Deferred: the enum's order),
        /// and the next one (the first). <paramref name="treatOffer"/>: the patient has a Treat task (a Treat step stands for it
        /// when no other step is present).
        /// </summary>
        private static void Steps(Plan plan, float clock, bool treatOffer)
        {
            var p = plan.Patient;
            var steps = plan.Steps;
            steps.Clear();
            var main = Submarine.MainSub;
            float range = OutsideRescue.Settings.Range;
            if (p.CurrentHull == null && p.IsIncapacitated && main != null && Vector2.DistanceSquared(p.WorldPosition, main.WorldPosition) <= range * range)
            {
                steps.Add(new CareStepRow(CareStep.Retrieve, "從船外帶回", clock));
            }
            if (BuddyAid.NeedsDragToAir(p)) { steps.Add(new CareStepRow(CareStep.ToAir, "拖到有空氣的地方", clock)); }
            if (Resuscitation.NeedsCpr(p)) { steps.Add(new CareStepRow(CareStep.Cpr, "心肺復甦", clock)); }
            // 2.22.9 (§3.8): while an operation is under way the step is Operate; the Treat offer is withdrawn (advisory, Patients.BoardOffer).
            // Recheck 3 (r3b-1): only while someone is at work on it (2.22.10.2 C0: Surgery.HandsOn); an incision left alone keeps its Treat step.
            if (treatOffer && !Surgery.HandsOn(p) && (MedicalKnowledge.NeedsCare(p) || steps.Count == 0)) { steps.Add(new CareStepRow(CareStep.Treat, "治療", clock)); }
            if (WorkFeed.TryGet(new WorkKey(WorkKind.Carry, p.ID), out var carry) && carry.IsLive)
            {
                steps.Add(new CareStepRow(CareStep.Carry, carry.Offer.Label, clock));
                NoteCarrySource(p.ID, carry.Offer.Source);
            }
            else if (Surgery.Carried(p)) { steps.Add(new CareStepRow(CareStep.Carry, "抬到病床", clock)); }
            if (Surgery.Operating(p) || Surgery.Carried(p) || Surgery.Parked(p) || AnySurgical(plan)) { steps.Add(new CareStepRow(CareStep.Operate, "手術", float.PositiveInfinity)); }
            if (plan.Blood) { steps.Add(new CareStepRow(CareStep.Transfuse, "輸血", clock)); }
            for (int i = 0; i < plan.Deferred.Count; i++)
            {
                var d = plan.Deferred[i];
                if (!d.Surgical) { steps.Add(new CareStepRow(CareStep.Deferred, d.Then, treatOffer ? clock : float.PositiveInfinity, true, d.Then)); }
            }
            plan.Next = steps.Count > 0 ? steps[0].Step : (CareStep?)null;
        }

        /// <summary>A deferred step is the surgeon's (an Operate step, §3.1: shown on the plan and left to Surgery).</summary>
        private static bool AnySurgical(Plan plan)
        {
            for (int i = 0; i < plan.Deferred.Count; i++)
            {
                if (plan.Deferred[i].Surgical) { return true; }
            }
            return false;
        }

        /// <summary>
        /// For the Treat appraisal (§3.2): the next step's remedy skill and whether Neurotrauma's own rule rolls it (no plan, or
        /// careplan off: none, P = 1).
        /// </summary>
        internal static float SkillOf(Character patient, out bool ntRule)
        {
            var plan = Of(patient);
            ntRule = plan?.NtRule ?? false;
            return plan?.Required ?? 0f;
        }
    }
}
