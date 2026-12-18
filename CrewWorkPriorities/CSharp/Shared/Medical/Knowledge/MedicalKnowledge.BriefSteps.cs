// 2.22.6 K2 (SPEC-2.22.6 §3.12, P5; closes APPROX A28): the medic's assessment of one patient in sub-steps, for the medical
// report's spread look (MedBrief.Slices.cs). Each step is one affliction: Assess's per-finding work (AssessOne, which asks
// vanilla at most once) and BriefOf's per-finding text (Describe), then a yield. F28: a yield never falls inside a
// MedicalKnowledge.Lookup (its lookingUp++ and lookingUp-- are in one synchronous call inside AssessOne); a yield inside
// would leave lookingUp above 0 across frames, and vanilla's rescuer would then score items for the wrong patient.
// APPROX A49: the afflictions are listed at the first step and the patient may change over the next frames; each step
// re-checks the patient and the affliction's strength, and the caller keeps a brief whose patient changed meanwhile for this
// look only (never cached).
using Barotrauma;
using System.Collections;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>The medic's assessment of one patient in sub-steps, for the spread look (2.22.6, SPEC-2.22.6 §3.12).</summary>
    internal static partial class MedicalKnowledge
    {
        /// <summary>
        /// <see cref="BriefOf"/> in steps, one affliction per step, into <paramref name="into"/> (a fresh one): its text is
        /// null when nothing is worth saying, and <see cref="BriefInfo.Done"/> is set when it ran to its end (a patient or
        /// medic gone meanwhile ends it early, not done).
        /// </summary>
        internal static IEnumerator BriefSteps(Character patient, Character medic, BriefInfo into)
        {
            if (!Active || patient?.CharacterHealth == null || medic == null || patient.IsDead)
            {
                into.Done = true;
                yield break;
            }
            var health = patient.CharacterHealth;
            var signs = Triage.VitalsOf(patient);
            bool scanned = Scanned(patient, medic);
            bool scans = scanned || signs.Serious;
            var afflictions = AssessOrder(health, BriefMinStrength);
            var usable = new Dictionary<Identifier, float>();
            var parts = new List<string>();
            var key = new List<string>();
            foreach (var a in afflictions)
            {
                yield return null;
                if (patient.Removed || patient.IsDead || medic.Removed || patient.CharacterHealth != health) { yield break; }
                // Weaker by now than the look takes in (healed since the list was made): left out, as a fresh look would.
                if (a.Strength < BriefMinStrength) { continue; }
                if (AssessOne(a, patient, medic, health, usable, scans) is Finding f) { Describe(f, patient, signs, scanned, into, parts, key); }
            }
            yield return null;
            if (patient.Removed || patient.IsDead) { yield break; }
            if (!Compose(patient, into, parts, key)) { into.Text = null; }
            into.Done = true;
        }

        /// <summary>The weakest affliction a brief looks at (<see cref="BriefOf"/> asks <see cref="Assess"/> for this).</summary>
        private const float BriefMinStrength = 5f;
    }
}
