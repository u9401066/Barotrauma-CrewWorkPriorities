using Barotrauma;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The limits medical.xml can put on an entry (2.20.0), from a session where a crewman died of Neurotrauma's abdominal
    /// infection: only up to a strength (upto="20": antibiotics clear the infection only while it is 20 or less), not with a
    /// strength above or below a value (forbids="hypoxemia:30,bloodpressure&lt;70": mannitol does nothing then and still hurts
    /// the heart and kidneys), only by a caregiver (medic="true": mannitol given at medical 30), treatment below vanilla's
    /// treatment threshold when the entry's from says so (from="1": an infection is cured while small; vanilla waits for 10),
    /// and what is past saving aboard (&lt;Chronic from="99"&gt;: an organ at 100, gangrene from 15: "only a transplant or
    /// an amputation" instead of "nobody knows how to treat it"). 2.20.5: not with an item too worn to work
    /// (mincondition="25": Neurotrauma's ice pack).
    /// </summary>
    internal static partial class MedicalKnowledge
    {
        /// <summary>medical.xml &lt;Chronic from="…"&gt;: past saving aboard only from this strength on.</summary>
        private static readonly List<(Identifier Affliction, float From, string Note)> chronicFrom = new List<(Identifier, float, string)>();

        /// <summary>
        /// One forbids entry: "id" (there at all), "id:n" (stronger than n) or "id&lt;n" (weaker than n; not there counts as
        /// 0). <paramref name="strength"/> gives an id's strength (0 when absent). A malformed one never holds.
        /// </summary>
        internal static bool ForbidHolds(string part, Func<Identifier, float> strength)
        {
            part = part.Trim();
            int below = part.IndexOf('<'), above = part.IndexOf(':');
            if (below > 0)
            {
                return float.TryParse(part.Substring(below + 1), NumberStyles.Float, CultureInfo.InvariantCulture, out float limit) &&
                    strength(part.Substring(0, below).Trim().ToIdentifier()) < limit;
            }
            if (above > 0)
            {
                return float.TryParse(part.Substring(above + 1), NumberStyles.Float, CultureInfo.InvariantCulture, out float limit) &&
                    strength(part.Substring(0, above).Trim().ToIdentifier()) > limit;
            }
            return part.Length > 0 && strength(part.ToIdentifier()) > 0f;
        }

        /// <summary>The affliction ids a forbids list names (without their limits).</summary>
        internal static IEnumerable<Identifier> ForbidIds(string list) =>
            list.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(p => p.Split('<', ':')[0].Trim()).Where(p => p.Length > 0).Select(p => p.ToIdentifier());

        /// <summary>A forbids entry of the remedy holds on what is there (<paramref name="on"/>: that limb and what is on no limb).</summary>
        private static bool ForbiddenThere(Remedy r, List<Affliction> on) =>
            r.Forbids.Length > 0 && r.Forbids.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Any(p => ForbidHolds(p, id => on.Where(a => a.Identifier == id).Select(a => a.Strength).DefaultIfEmpty(0f).Max()));

        /// <summary>The forbids entries that hold (names and the limit), for the reports.</summary>
        private static string ForbiddenNames(Remedy r, CharacterHealth health)
        {
            var hits = r.Forbids.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Where(p => ForbidHolds(p, id => Strength(health, id)))
                .Select(p =>
                {
                    var id = ForbidIds(p).First();
                    return p.Contains('<') ? $"{Name(id)} 低於 {p.Split('<')[1]}" : p.Contains(':') ? $"{Name(id)} 超過 {p.Split(':')[1]}" : Name(id);
                }).ToList();
            return string.Join("、", hits);
        }

        /// <summary>medical.xml mincondition: the condition below which an item does nothing, whatever it is used for.</summary>
        private static readonly Dictionary<Identifier, float> leastCondition = new Dictionary<Identifier, float>();

        /// <summary>
        /// The pure rule: an item below the condition its entry asks for does nothing (Neurotrauma's ice pack below 25 puts
        /// no ice on and isn't used up, so a bot applied a melted one every two seconds). Checked by cwp:selftest.
        /// </summary>
        internal static bool TooWorn(float condition, float least) => least > 0f && condition < least;

        /// <summary>
        /// The one vanilla's rescuer would take (the first it finds on itself, else on a patient who is down) is too worn
        /// to do anything: not used now. With none carried it is still fetched.
        /// </summary>
        private static bool Worn(Identifier item, Character user, Character patient)
        {
            if (!leastCondition.TryGetValue(item, out float least) || user == null) { return false; }
            var found = AIObjectiveRescue.FindMedicalItem(user.Inventory, item) ??
                (patient != null && patient.IsIncapacitated ? AIObjectiveRescue.FindMedicalItem(patient.Inventory, item) : null);
            return found != null && TooWorn(found.Condition, least);
        }

        /// <summary>Too much of it for the entry (upto: antibiotics don't clear an infection above 20).</summary>
        private static bool TooLate(Remedy r, CharacterHealth health) => r.UpTo > 0f && Strength(health, r.For) > r.UpTo;

        /// <summary>
        /// The upper limit to report for a treatment with several strength ranges. Passing one range does not rule
        /// out a later one. Keep separate procedures (a different limb or prerequisite) separate. Eligibility and the
        /// given marker are still tested on each original row, including either side of a gap.
        /// </summary>
        internal static Remedy ExpiredLimit(List<Remedy> rows, Remedy first, float strength)
        {
            if (first.UpTo <= 0f || strength <= first.UpTo) { return null; }
            var last = first;
            foreach (var r in rows)
            {
                if (r.For != first.For || r.Item != first.Item || r.Source != first.Source || r.Effect <= 0f ||
                    r.Limb != first.Limb || r.Requires != first.Requires || r.Forbids != first.Forbids ||
                    r.IfAny != first.IfAny || r.Given != first.Given || r.GivenAnywhere != first.GivenAnywhere) { continue; }
                if (r.UpTo <= 0f || strength <= r.UpTo) { return null; }
                if (r.UpTo > last.UpTo) { last = r; }
            }
            return last;
        }

        /// <summary>The user may use the entry: medic="true" entries only by a caregiver (the medic, or the acting medic). No user: yes.</summary>
        internal static bool MedicMay(Remedy r, Character user) => user == null || MedicMay(r, WorldState.IsCaregiver(user));

        /// <summary>The rule of <see cref="MedicMay(Remedy, Character)"/> (pure).</summary>
        internal static bool MedicMay(Remedy r, bool caregiver) => !r.MedicOnly || caregiver;

        /// <summary>
        /// A table entry treats this affliction below vanilla's treatment threshold (its from is lower, and the strength has
        /// reached it): vanilla's rescuer never offers anything then, so CWP adds it (an abdominal infection at 5).
        /// </summary>
        private static bool Early(Condition k, Affliction a, CharacterHealth health = null) =>
            a.Strength < a.Prefab.TreatmentThreshold && k.Remedies.Any(r => r.Source != Source.Declared && r.Effect > 0f && r.From > 0f && a.Strength >= FromOn(r, health));

        /// <summary>The lowest from of an entry for it that starts below 10 (10: none), on this patient (<see cref="FromOn"/>).</summary>
        private static float EarliestFrom(Condition k, CharacterHealth health = null) =>
            k.Remedies.Where(r => r.Source != Source.Declared && r.Effect > 0f && r.From > 0f).Select(r => FromOn(r, health)).DefaultIfEmpty(10f).Min();

        /// <summary>From this strength on anybody would treat it (<see cref="NeedsCare(Character)"/>): 10, or earlier where an entry's from says so.</summary>
        private static float CareFrom(Condition k, CharacterHealth health) => Math.Min(10f, EarliestFrom(k, health));

        /// <summary>The same for an affliction on a patient (2.26.0: what the watch asks before it calls one "not healing").</summary>
        internal static float CareFrom(Affliction a, CharacterHealth health) => Of(a.Identifier) is Condition k ? CareFrom(k, health) : 10f;

        /// <summary>
        /// 2.22.10.1 review round 6 (medical-r6-1): Neurotrauma doesn't hold a sign still under the chest needle, it swings it
        /// by about this much around the hold point (a tamponade 5.0/7.0 or 4.3/6.3 every 4 s, a pneumothorax 14-16).
        /// Triage's lapse latch keeps a held sign counted down to this far below its threshold.
        /// </summary>
        internal const float RenewSwing = 2f;

        /// <summary>
        /// 2.22.10.1 review round 6 (medical-r6-1): the strength an entry starts from on this patient: its from, or
        /// <see cref="RenewSwing"/> lower for a renewal (a temporary entry whose forbids names a hold marker with a limit,
        /// "needlec:30", while that marker is on the patient: the hold is in and the row renews it), so the renewal isn't
        /// offered only on Neurotrauma's high step. A first needle still waits for the row's own from. No health: the from.
        /// Review round 7 (correct-r7-1, medical-r7-1): only with &lt;CareFixes needlerenew&gt; and &lt;CareFixes wearoff&gt;
        /// on (off: 2.22.10's from, D1).
        /// </summary>
        private static float FromOn(Remedy r, CharacterHealth health) =>
            r.From > RenewSwing && health != null && Fixes.CareNeedleRenew.On && Fixes.CareWearOff.On && Renews(r, health) ? r.From - RenewSwing : r.From;

        /// <summary>
        /// The entry renews a hold that is in now (<see cref="FromOn"/>). Review round 7 (correct-r7-1, medical-r7-1): only a
        /// forbids pair whose id is a hold marker (<see cref="Triage.IsHoldMarker"/>: needlec); before, any marker counted, so
        /// Neurotrauma's saline and Ringer's (bloodpressure:110, always above 0 on the living) started at blood loss 28 and
        /// morphine and opium (anesthesia:10 after any painkiller) at traumatic shock 28, with every switch off.
        /// </summary>
        private static bool Renews(Remedy r, CharacterHealth health) =>
            r.Temporary && r.Forbids.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Where(p => p.IndexOf(':') > 0).Select(p => p.Substring(0, p.IndexOf(':')).Trim().ToIdentifier())
                .Any(id => Triage.IsHoldMarker(id) && Strength(health, id) > 0f);

        /// <summary>
        /// Review round 8 (medical-r8-1), from <see cref="Adjust"/>: Neurotrauma's needle declares needlec −100 ("prevent bot
        /// overusing"), which vanilla puts on the hold marker's list, so while the old needle is in vanilla scores it −100 ×
        /// needlec (about −2500 at 25), whatever the sign adds; every path that asks (vanilla's GiveTreatment, Lookup, the rescue
        /// gate, the CPR runner, Assess) then dropped it and the renewal never came before the needle was out. For a renewal row
        /// that may be used now (<see cref="Renews"/>; <see cref="Holds"/>: the marker below its forbids limit, no opened chest;
        /// <see cref="Skilled"/>) that penalty is taken off, once per item, and the row's early score (<paramref name="early"/>:
        /// the items Adjust's early loop added) is added when nothing else made it positive. Only with &lt;CareFixes
        /// needlerenew&gt; and &lt;CareFixes wearoff&gt; on (off: 2.22.10, D1); above the limit the penalty stays (no overuse).
        /// </summary>
        private static void LiftRenewals(CharacterHealth health, Dictionary<Identifier, float> suitability, List<Affliction> on, Limb limb, Character user,
            HashSet<Affliction> watched, HashSet<Identifier> early)
        {
            if (!Fixes.CareNeedleRenew.On || !Fixes.CareWearOff.On) { return; }
            HashSet<Identifier> lifted = null;
            foreach (var a in on)
            {
                if (a.Prefab.IsBuff || Of(a.Identifier) is not Condition c || watched?.Contains(a) == true) { continue; }
                foreach (var r in c.Remedies)
                {
                    // Only what vanilla scored (a banned item is off the list already): the marker's penalty is on it.
                    if (r.Source == Source.Declared || r.Effect <= 0f || !suitability.ContainsKey(r.Item) || Efficacy.Useless(r.Item, a.Identifier) ||
                        !Renews(r, health) || !Holds(r, health, on, limb) || !Skilled(r, user, health)) { continue; }
                    if ((lifted ??= new HashSet<Identifier>()).Add(r.Item))
                    {
                        foreach (var m in ForbidIds(r.Forbids).Where(Triage.IsHoldMarker).Distinct())
                        {
                            if (AfflictionPrefab.Prefabs.TryGet(m, out var marker) && marker.TreatmentSuitabilities.TryGetValue(r.Item, out float pen) && pen < 0f)
                            {
                                suitability[r.Item] -= pen * Strength(health, m);
                            }
                        }
                    }
                    if (early?.Contains(r.Item) != true && suitability[r.Item] <= 0f) { suitability[r.Item] += r.Effect * a.Strength / 100f; }
                }
            }
        }

        /// <summary>
        /// What to say about it instead of a treatment (medical.xml &lt;Chronic&gt;; one with from only at that strength:
        /// an organ at 100, gangrene from 15), or null.
        /// </summary>
        internal static string Chronic(Affliction a)
        {
            if (a == null) { return null; }
            if (Chronic(a.Identifier) is string note) { return note; }
            // The highest from it has reached (gangrene: below 15 it recedes, from 15 only an amputation).
            string best = null;
            float reached = 0f;
            foreach (var (id, from, text) in chronicFrom)
            {
                if (id == a.Identifier && a.Strength >= from && from >= reached) { (best, reached) = (text, from); }
            }
            return best;
        }

        /// <summary>
        /// 2.21.3: medical.xml's &lt;Chronic&gt; speaks for it wherever it matters: one without from, or one whose from is at or
        /// below the strength from which it costs vitality (its icon's threshold when no loaded effect costs any; at least 1).
        /// Gangrene: from 1 (it recedes by itself below 15) and from 15 (only an amputation, which bots never do); before,
        /// only a &lt;Chronic&gt; without from counted, so the self-test and cwp_medical called gangrene "no known treatment".
        /// </summary>
        internal static bool ChronicCovers(AfflictionPrefab p)
        {
            Build();
            if (p == null) { return false; }
            if (chronic.ContainsKey(p.Identifier)) { return true; }
            float harm = p.Effects.Where(e => e.MaxVitalityDecrease > 0f).Select(e => e.MinStrength).DefaultIfEmpty(p.ShowIconThreshold).Min();
            return chronicFrom.Any(e => e.Affliction == p.Identifier && e.From <= Math.Max(1f, harm));
        }

        /// <summary>&lt;Chronic affliction="…" from="…" note="…" /&gt;</summary>
        private static void ChronicElement(System.Xml.Linq.XElement e)
        {
            string note = (string)e.Attribute("note") ?? "船上治不了";
            float from = float.TryParse((string)e.Attribute("from"), NumberStyles.Float, CultureInfo.InvariantCulture, out float f) ? f : 0f;
            foreach (var id in Afflictions(e))
            {
                if (from > 0f) { chronicFrom.Add((id, from, note)); }
                else { chronic[id] = note; }
            }
        }
    }
}
