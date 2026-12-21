using Barotrauma;
using Barotrauma.Items.Components;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Xml.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// medical.xml's beds: &lt;Station state ventilation&gt; names what a treatment station gives the people around it (with
    /// Neurotrauma: safe surgery and artificial ventilation), so stations are recognised by what they do; &lt;Bed&gt; rows say
    /// who is better off next to one (respiratory arrest, traumatic shock with a sedative), how far they may be dragged
    /// (maxeta) and what rules it out. Also what only surgery cures (<see cref="SurgicalNeeds"/>) and whether the crew can
    /// see an affliction at all (<see cref="Shows"/>). Used by <see cref="Surgery"/>.
    /// </summary>
    internal static partial class MedicalKnowledge
    {
        /// <summary>&lt;Station&gt;: the states a treatment station gives everyone near it.</summary>
        internal sealed class StationRow
        {
            public Identifier State, Ventilation;
            public string Note = "";
        }

        /// <summary>One &lt;Bed&gt; row: who is better off next to a station, and when.</summary>
        internal sealed class BedRow
        {
            /// <summary>The &lt;Surgery&gt; switch that enables it: "ventilate" or "shock".</summary>
            public string Kind = "";
            public Identifier Affliction;
            public float From = 1f;
            /// <summary>At least one has to hold (empty: no condition).</summary>
            public (Identifier Id, float Above)[] With = Array.Empty<(Identifier, float)>();
            /// <summary>None may hold.</summary>
            public (Identifier Id, float Above)[] Forbids = Array.Empty<(Identifier, float)>();
            /// <summary>"down", "awake" or "any".</summary>
            public string Who = "any";
            /// <summary>Seconds a drag may take (infinite: no limit).</summary>
            public float MaxEta = float.PositiveInfinity;
            public string Reason = "", Note = "";
        }

        private static StationRow stationRow;
        private static readonly List<BedRow> bedRows = new List<BedRow>();

        /// <summary>medical.xml's &lt;Station&gt; of an enabled pack; null without one (beds aren't used then).</summary>
        internal static StationRow Station
        {
            get
            {
                Build();
                return stationRow;
            }
        }

        internal static IReadOnlyList<BedRow> BedRows
        {
            get
            {
                Build();
                return bedRows;
            }
        }

        private static void ResetBeds()
        {
            stationRow = null;
            bedRows.Clear();
            ResetOperations();
        }

        /// <summary>&lt;Station state="…" ventilation="…" note /&gt;</summary>
        private static void StationElement(XElement e)
        {
            var state = ((string)e.Attribute("state") ?? "").Trim().ToIdentifier();
            var ventilation = ((string)e.Attribute("ventilation") ?? "").Trim().ToIdentifier();
            if (state.IsEmpty || !AfflictionPrefab.Prefabs.ContainsKey(state))
            {
                tableWarnings.Add($"medical.xml：<Station> 的 state「{state}」不是現有的病症");
                return;
            }
            if (!ventilation.IsEmpty && !AfflictionPrefab.Prefabs.ContainsKey(ventilation))
            {
                tableWarnings.Add($"medical.xml：<Station> 的 ventilation「{ventilation}」不是現有的病症");
                ventilation = Identifier.Empty;
            }
            stationRow = new StationRow { State = state, Ventilation = ventilation, Note = (string)e.Attribute("note") ?? "" };
        }

        /// <summary>&lt;Bed kind affliction from with forbids who maxeta reason note /&gt;</summary>
        private static void BedElement(XElement e)
        {
            string kind = ((string)e.Attribute("kind") ?? "").Trim().ToLowerInvariant();
            var affliction = ((string)e.Attribute("affliction") ?? "").Trim().ToIdentifier();
            if (kind != "ventilate" && kind != "shock")
            {
                tableWarnings.Add($"medical.xml：<Bed kind=\"{kind}\"> 不認得（ventilate 或 shock）");
                return;
            }
            if (affliction.IsEmpty || !AfflictionPrefab.Prefabs.ContainsKey(affliction))
            {
                tableWarnings.Add($"medical.xml：<Bed> 沒有病症 {affliction}（模組版本不同？）");
                return;
            }
            string who = ((string)e.Attribute("who") ?? "any").Trim().ToLowerInvariant();
            if (who != "down" && who != "awake" && who != "any")
            {
                tableWarnings.Add($"medical.xml：<Bed who=\"{who}\"> 不認得（down、awake 或 any），當成 any");
                who = "any";
            }
            bedRows.Add(new BedRow
            {
                Kind = kind,
                Affliction = affliction,
                From = Number(e, "from", 1f),
                With = Entries(e, "with"),
                Forbids = Entries(e, "forbids"),
                Who = who,
                MaxEta = Number(e, "maxeta", float.PositiveInfinity),
                Reason = (string)e.Attribute("reason") ?? affliction.Value,
                Note = (string)e.Attribute("note") ?? "",
            });
        }

        private static float Number(XElement e, string attribute, float fallback)
        {
            string text = ((string)e.Attribute(attribute))?.Trim();
            if (string.IsNullOrEmpty(text)) { return fallback; }
            if (float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out float value)) { return value; }
            tableWarnings.Add($"medical.xml：<{e.Name.LocalName}> 的 {attribute}=\"{text}\" 不是數字");
            return fallback;
        }

        /// <summary>"id" (strength above 0) or "id:n" (strength above n), comma-separated; a malformed one is reported.</summary>
        private static (Identifier, float)[] Entries(XElement e, string attribute)
        {
            var list = new List<(Identifier, float)>();
            foreach (var part in ((string)e.Attribute(attribute) ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                string[] bits = part.Split(':');
                float above = 0f;
                if (bits.Length > 2 || (bits.Length == 2 && !float.TryParse(bits[1], NumberStyles.Float, CultureInfo.InvariantCulture, out above)))
                {
                    tableWarnings.Add($"medical.xml：<{e.Name.LocalName}> 的 {attribute} 有看不懂的「{part}」（要 id 或 id:數字）");
                    continue;
                }
                list.Add((bits[0].Trim().ToIdentifier(), above));
            }
            return list.ToArray();
        }

        /// <summary>The strongest of this affliction anywhere on them (0 when there is none).</summary>
        internal static float Strongest(Character c, Identifier id)
        {
            float best = 0f;
            if (c?.CharacterHealth == null) { return best; }
            foreach (var a in c.CharacterHealth.GetAllAfflictions())
            {
                if (a.Identifier == id && a.Strength > best) { best = a.Strength; }
            }
            return best;
        }

        /// <summary>A "with"/"forbids" entry holds on them.</summary>
        internal static bool Holds((Identifier Id, float Above) entry, Character c) => Strongest(c, entry.Id) > entry.Above;

        /// <summary>The crew can see it: shown to others, or a scanner shows it and one is there (<paramref name="scans"/>).</summary>
        internal static bool Shows(Condition c, bool scans) => c != null && !(c.Hidden && !(scans && c.ScannerShows));

        /// <summary>
        /// The crew can see it at this strength: its icon shows to others, or a scanner shows it and one looked
        /// (<paramref name="scans"/>). Neurotrauma's broken ribs show from 90, or from 5 on a scanner.
        /// </summary>
        internal static bool Visible(Affliction a, bool scans) =>
            a != null && (a.Strength >= a.Prefab.ShowIconToOthersThreshold || (scans && a.Strength >= a.Prefab.ShowInHealthScannerThreshold));

        /// <summary>
        /// 2.22.10.1 (&lt;CareFixes wearoff&gt;): the crew knows of it: <see cref="Visible"/>, or held by a marker on the patient
        /// (Triage.HeldNow: the crew put the chest needle in for it, though a tamponade held at 7 shows on a scanner only from 10).
        /// </summary>
        internal static bool Known(Affliction a, bool scans, Character patient) => Visible(a, scans) || (a != null && Triage.HeldNow(patient, a.Identifier));

        /// <summary>The bed rows' afflictions and their with/forbids ids (for the self-test's "ids exist" check).</summary>
        private static IEnumerable<Identifier> BedIds() =>
            bedRows.SelectMany(r => new[] { r.Affliction }.Concat(r.With.Select(w => w.Id)).Concat(r.Forbids.Select(f => f.Id)));

        /// <summary>
        /// What on the patient only surgery cures, as far as the crew can know (<paramref name="scans"/>: a health scanner
        /// looked): the same filters as the "left over" report (strength, worth treating, not ignored, not a symptom) or
        /// an operation written for it at this strength (<see cref="WorthSurgery"/>), an entry that needs an opened
        /// patient helps, and nothing else that isn't only temporary (a bandage on ribs, the needle, a tourniquet) is there
        /// to get for <paramref name="viewer"/> (null: aboard) or on already and working (a cast: with the last one used
        /// up, a broken leg in its cast was "for surgery"). The surgical states themselves (an incision) aren't needs.
        /// Strongest first.
        /// </summary>
        internal static List<Affliction> SurgicalNeeds(Character patient, Character viewer, bool scans)
        {
            var list = new List<Affliction>();
            var health = patient?.CharacterHealth;
            if (health == null || patient.IsDead || !Active) { return list; }
            foreach (var a in health.GetAllAfflictions().Where(a => a.Strength > 0f && !a.Prefab.IsBuff).OrderByDescending(a => a.Strength))
            {
                if (SurgicalStates.Contains(a.Identifier.Value) || Of(a.Identifier) is not Condition c || Ignored(a.Identifier) || !c.Matters) { continue; }
                bool treated = a.Strength >= a.Prefab.TreatmentThreshold || a.Prefab.TreatmentThreshold > a.Prefab.MaxStrength;
                if (!Known(a, scans, patient) || !WorthSurgery(a.Strength, c.Danger, treated, Operated(a))) { continue; }
                var helping = Helping(c);
                // An entry that needs an opened patient and applies at this strength (the abdominal wash only above 20).
                if (!helping.Any(r => IsSurgical(r) && Enough(r, health))) { continue; }
                if (helping.Any(r => !IsSurgical(r) && !r.Temporary && Enough(r, health) && (Stocked(r.Item, viewer, patient) || StandingFor(r, health, a) == Fit.Given))) { continue; }
                list.Add(a);
            }
            // 2.22.10.1 (wearoff): the most urgent operation first (a tamponade's drain before the ribs), the strongest within a rank.
            return Fixes.CareWearOff.On ? list.OrderBy(a => OpOrder(a)).ToList() : list;
        }

        /// <summary>
        /// The pure rule of <see cref="SurgicalNeeds"/>: an affliction an operation is written for at this strength
        /// (<paramref name="operated"/>) always counts; anything else from 5 on, from 20 when it costs no vitality, and
        /// from where vanilla would treat it (<paramref name="treated"/>). Until 2.20.5 the last three applied to
        /// everything, and most of Neurotrauma costs no vitality: a pneumothorax the needle holds at 15 (its vanilla
        /// threshold is 30), a ruptured aorta (strength 1) and internal bleeding below 20 never were reasons to go to
        /// the bed, whatever their &lt;Operation from&gt; said. Checked by cwp:selftest.
        /// </summary>
        internal static bool WorthSurgery(float strength, float danger, bool treated, bool operated) =>
            operated || (strength >= 5f && (danger > 0f || strength >= 20f) && treated);

        /// <summary>The states an opened patient has (an incision, retracted skin, drilled bones, a clamp).</summary>
        internal static IReadOnlyList<string> SurgeryStates => SurgicalStates;

        /// <summary>
        /// Carries something that shows a patient's hidden afflictions, charged (<see cref="HealthScanner.Usable"/>: an empty
        /// battery shows nothing), as <see cref="Assess"/> checks.
        /// </summary>
        internal static bool HasScanner(Character c) => HealthScanner.Usable(c);
    }
}
