using Barotrauma;
using Microsoft.Xna.Framework;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The diagnosis line, and what a ward round's look at one crewmate comes to (<see cref="Rounds"/>, 2.20.5): the same
    /// assessment and the same line as for a patient the caregiver stands by, also for someone not ill enough for the
    /// crew's report. Organ damage below its serious strength, or anything nothing aboard treats, was never named to
    /// anyone before. What such a crewmate lacks is handed to the medic to make like the report's patients' medicine
    /// (<see cref="ExamMissing"/>).
    /// </summary>
    internal static partial class MedBrief
    {
        /// <summary>Whom a ward round found lacking a medicine, and when it last looked.</summary>
        private static Dictionary<Character, double> examLacking => Mine.examLacking;
        /// <summary>A round's finding is kept this long without another look (three rounds at the default pace).</summary>
        private const double ExamLackFor = 1800.0;

        /// <summary>A caregiver with a patient says what it found, once per patient and finding.</summary>
        private static void Diagnose(Character medic, List<Entry> patients, double now)
        {
            foreach (var e in patients)
            {
                var p = e.Patient;
                // The same sub, or both at home across the docking hatch (the range is in world space).
                bool near = p.Submarine == medic.Submarine || (HomeScope.IsHome(p.Submarine) && HomeScope.IsHome(medic.Submarine) && p.Submarine.IsConnectedTo(medic.Submarine));
                if (p == medic || !near || Vector2.DistanceSquared(p.WorldPosition, medic.WorldPosition) > ExamRange * ExamRange ||
                    (p.CurrentHull != medic.CurrentHull && !Awareness.SeesThroughWindows(medic, p))) { continue; }
                SayDiagnosis(medic, p, e, now, round: false, speak: true);
            }
            if (diagnosed.Count > 64) { foreach (var gone in diagnosed.Keys.Where(c => c.Removed || c.IsDead).ToList()) { diagnosed.Remove(gone); } }
        }

        /// <summary>
        /// Whether a diagnosis is news (pure): the first for this patient; later, not within two minutes of the last, and
        /// only when how bad it is or what is missing changed. On a ward round also when the afflictions themselves
        /// changed (review of 2.20.5: someone found with liver damage and, a round later, with kidney damage and internal
        /// bleeding on top, all treatable, had the same key and nothing was said). Standing by a patient that doesn't
        /// count: afflictions come and go under treatment. Checked by cwp:selftest.
        /// </summary>
        internal static bool News(bool known, bool sameState, bool sameConditions, double since, bool round) =>
            !known || (since >= DiagnoseAgain && (!sameState || (round && !sameConditions)));

        /// <summary>
        /// The diagnosis line itself, for a patient the caregiver stands by (<see cref="Diagnose"/>) or has just looked over
        /// on its round (<see cref="Examine"/>): once per patient and finding (<see cref="News"/>). Returns whether it was
        /// news; <paramref name="speak"/> false only notes it (the diagnosis line is switched off).
        /// </summary>
        private static bool SayDiagnosis(Character medic, Character p, Entry e, double now, bool round, bool speak)
        {
            string key = $"{(int)e.Level}{(e.Lacking ? "x" : "")}{string.Join(",", e.Missing.Select(m => m.Value))}";
            bool known = diagnosed.TryGetValue(p, out var last);
            if (!News(known, known && last.Key == key, known && last.Detail == e.Detail, known ? now - last.At : double.PositiveInfinity, round)) { return false; }
            diagnosed[p] = (key, e.Detail, now);
            if (!speak) { return true; }
            diagnoses++;
            string text = $"確診：{p.DisplayName} {e.Text}。";
            Log.Problem(LogArea.Medical, $"[CWP 醫療] {medic.Name} 確診 {p.Name}：{e.Text}", Color.Orange);
            Speech.Say(medic, Talk.Report, Topic.Medic, text.Length > LineLimit ? text.Substring(0, LineLimit - 1) + "…" : text, $"cwpdiag{p.ID}", 30f);
            return true;
        }

        /// <summary>
        /// The caregiver has just looked this crewmate over: what is worth naming, as the report words it, or null for
        /// someone healthy. A finding is said with the diagnosis line when it is news (<paramref name="news"/>: the round
        /// then tells the crew, and the player, that there is something new), and what nothing aboard treats with how to
        /// get it (once per item), as the crew's report does.
        /// </summary>
        internal static string Examine(Character medic, Character patient, out bool news)
        {
            news = false;
            if (medic == null || patient?.CharacterHealth == null || patient.IsDead) { return null; }
            // Assessed now, with what the exam has just made known (not an assessment kept from before it).
            briefs.Remove(patient);
            if (BriefOf(patient, medic) == null && !Triage.Serious(patient) && !Reportable(patient))
            {
                examLacking.Remove(patient);
                return null;
            }
            var entry = EntryOf(patient, medic);
            double now = GameClock.Now;
            news = SayDiagnosis(medic, patient, entry, now, round: true, speak: Settings.Enabled && Settings.Diagnose);
            if (!Settings.Enabled) { return entry.Text; }
            if (entry.Missing.Count == 0)
            {
                examLacking.Remove(patient);
                return entry.Text;
            }
            examLacking[patient] = now;
            SayMissing(medic, new List<Entry> { entry }, now, 2.5f);
            return entry.Text;
        }

        /// <summary>
        /// What the crewmates a ward round found lacking a medicine still lack, as the speaker assesses them now. They
        /// are mostly not ill enough for the report's list, so without this the medic never had their medicine among
        /// those to make, while the radio had just said it would make it when free (review of 2.20.5). Dropped once
        /// nothing is missing any more (made, bought), or no round has looked for <see cref="ExamLackFor"/> seconds;
        /// someone on the report's list is counted there.
        /// </summary>
        private static IEnumerable<Identifier> ExamMissing(Character medic, List<Entry> patients, double now)
        {
            var missing = new List<Identifier>();
            foreach (var (p, at) in examLacking.ToList())
            {
                if (p.Removed || p.IsDead || now - at > ExamLackFor)
                {
                    examLacking.Remove(p);
                    continue;
                }
                if (patients.Any(e => e.Patient == p)) { continue; }
                var entry = EntryOf(p, medic);
                if (entry.Missing.Count == 0) { examLacking.Remove(p); }
                else { missing.AddRange(entry.Missing); }
            }
            return missing;
        }
    }
}
