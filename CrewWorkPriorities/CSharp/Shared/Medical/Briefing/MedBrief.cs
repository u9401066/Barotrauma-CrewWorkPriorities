using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 醫療回報 (the crew's medical report, 2.20.1). Play 12-07: most of the crew had Neurotrauma's radiation sickness
    /// (no icon, full vitality), kept passing out, and the captain heard nothing but vanilla's "I need X to treat Y" once
    /// and 187 console lines of "nothing usable". Now:
    /// - 確診: the first time a caregiver is with a patient (or what is wrong or what it would take changes), it says what
    ///   the patient has and what it will use, or what is missing;
    /// - 醫療回報: the caregiver (anyone who can talk without one) radios the whole crew's state when it changes
    ///   materially (a new serious patient, someone getting worse, a drug running out or arriving), at most every
    ///   <see cref="Settings.Gap"/> seconds, and again every <see cref="Settings.Interval"/> while someone is serious;
    /// - what nothing aboard treats is said once per missing item, with how to get it (2.20.5: the medic's plan to make
    ///   it from what is aboard; else the fabricator's recipe and what of it is aboard, a store), and handed to the medic
    ///   to make (<see cref="MissingNow"/>: the report's patients, and whoever a ward round found lacking something);
    /// - cwp_medreport prints the whole list and has it said now (and what Efficacy learnt, other mods' medical items);
    /// - with serious patients and nothing to give any of them, the caregiver stays by the treatment bed (without one,
    ///   by the worst patient) instead of wandering (<see cref="AIObjectiveStandBy"/>), until something can be given.
    /// What a patient has comes from <see cref="MedicalKnowledge.BriefOf"/> (the medic's own assessment).
    /// </summary>
    internal static partial class MedBrief
    {
        internal static Module Register() => new Module("醫療回報") { Tick = (m, c) => Update(), Reset = Reset, Sections = new[] { new SettingsSection("MedReport", Settings.Load) } };

        /// <summary>&lt;MedReport&gt;: what the medic says about the crew's health.</summary>
        internal static class Settings
        {
            public static bool Enabled = true;
            /// <summary>The diagnosis said when a caregiver first looks at a patient.</summary>
            public static bool Diagnose = true;
            /// <summary>Seconds between two crew reports while someone is serious (0: only when something changes).</summary>
            public static float Interval = 180f;
            /// <summary>The least time between two crew reports.</summary>
            public static float Gap = 45f;
            /// <summary>With nothing to give, the caregiver stays by the bed or the worst patient.</summary>
            public static bool Standby = true;
            /// <summary>2.20.7: a passenger's or dweller's death is reported too, with the care of their last minute (false: only the crew's).</summary>
            public static bool Outsiders = true;

            public static void Load(SectionReader r)
            {
                Enabled = r.Bool("enabled", true);
                Diagnose = r.Bool("diagnose", true);
                Interval = r.Float("interval", 180f, 0f, 1800f);
                Gap = r.Float("gap", 45f, 10f, 600f);
                Standby = r.Bool("standby", true);
                Outsiders = r.Bool("outsiders", true);
            }
        }

        private const double Step = 2.0;
        /// <summary>A caregiver this close to a patient (same sub) has looked at them.</summary>
        private const float ExamRange = 300f;
        private const double DiagnoseAgain = 120.0;
        private const int LineLimit = 180;
        private const int Named = 3;

        internal sealed class Entry
        {
            public Character Patient;
            public Triage.Gravity Level;
            public bool Down, Lacking;
            public string Text, Key;
            /// <summary>What is named, by affliction (sorted): the ward round says a diagnosis again when this changes.</summary>
            public string Detail = "";
            public List<Identifier> Missing = new List<Identifier>();
        }

        private static readonly Dictionary<Character, (string Key, string Detail, double At)> diagnosed = new Dictionary<Character, (string, string, double)>();
        private static readonly HashSet<Identifier> missingSaid = new HashSet<Identifier>();
        /// <summary>What the patients of the last look lack, and when that was.</summary>
        private static HashSet<Identifier> missingNow = new HashSet<Identifier>();
        private static double missingAt = double.NegativeInfinity;
        private const double MissingFor = 30.0;

        /// <summary>
        /// What a patient needs now and nothing aboard gives (2.20.5: the medic makes these first, <see cref="MedicalCrafting"/>),
        /// for the report's patients and for those a ward round found lacking something (<see cref="ExamMissing"/>);
        /// empty when the report is off or nobody has looked for half a minute.
        /// </summary>
        internal static IReadOnlyCollection<Identifier> MissingNow =>
            Settings.Enabled && Timing.TotalTime - missingAt < MissingFor ? missingNow : (IReadOnlyCollection<Identifier>)Array.Empty<Identifier>();
        private static string lastKey = "";
        private static double lastAt = double.NegativeInfinity, nextUpdate;
        private static int reports, diagnoses;

        /// <summary>Staying put: above tidying and stowing (the quiet first aid's place), below guns, repairs and real first aid.</summary>
        internal const float StandbyPriority = 44f;
        /// <summary>Where each caregiver stands by, and since when without a break.</summary>
        private static readonly Dictionary<Character, (ISpatialEntity Place, double Since)> standby = new Dictionary<Character, (ISpatialEntity, double)>();
        private static int standbys;
        private const double StandbyHold = 15.0;
        private static double standbyHold;

        /// <summary>Where this caregiver stays while nothing can be given (null: not standing by).</summary>
        internal static ISpatialEntity StandbyPlace(Character medic) =>
            Settings.Enabled && Settings.Standby && medic != null && standby.TryGetValue(medic, out var at) && !medic.IsIncapacitated ? at.Place : null;

        /// <summary>
        /// How long this caregiver has stood by without a break, in seconds (negative: it isn't standing by). The ward
        /// round waits for a standby only so long (<see cref="Rounds.StandbyHolds"/>): with a patient nothing aboard
        /// treats the standby lasts the whole trip, and nobody else was ever looked at.
        /// </summary>
        internal static double StandbyFor(Character medic) => StandbyPlace(medic) != null ? Timing.TotalTime - standby[medic].Since : -1.0;

        /// <summary>
        /// The pure rule: stand by while someone serious can be given nothing, unless the caregiver is badly hurt or under
        /// a player's order itself. Patients that can be treated don't end it: their first aid outranks it anyway, and the
        /// caregiver comes back to its place afterwards (ending it there let blood typing and tidying take it for walks
        /// between two faints of a patient).
        /// </summary>
        internal static bool StandsBy(int serious, bool wounded, bool ordered) => serious > 0 && !wounded && !ordered;

        private static void Standby(Character medic, List<Entry> patients, double now)
        {
            if (!Settings.Standby || !Config.IsManagedBot(medic) || !WorldState.IsCaregiver(medic) || medic.AIController is not HumanAIController ai || !HomeScope.IsHome(medic.Submarine))
            {
                standby.Clear();
                Gunnery.CareStandbyOver(null);
                return;
            }
            var others = patients.Where(e => e.Patient != medic).ToList();
            // Asked of the rescue gate itself (what anyone could give now), not of the report's wording.
            // Only small wounds being watched (Watch) are no reason to stand by: nothing is given for them on purpose.
            var serious = others.Where(e => e.Level >= Triage.Gravity.Serious && !RescueGate.Treatable(e.Patient) && !Watch.WatchOnly(e.Patient)).ToList();
            if (!StandsBy(serious.Count, Casualty.IsWounded(medic), ai.ObjectiveManager.HasOrders()))
            {
                // Held a little longer: what can be given flips for a moment (a dose wearing off, an item changing hands).
                if (serious.Count > 0 || !standby.ContainsKey(medic) || now > standbyHold)
                {
                    standby.Remove(medic);
                    Gunnery.CareStandbyOver(medic);
                }
                // 2.21.0: still standing by while held: its offer stays on the board (its 4 s TTL is shorter than the hold).
                else { Gunnery.CareStandby(medic, standby[medic].Place, ai.ObjectiveManager); }
                return;
            }
            // 2.21.0 with the Standby kind on: how long it is held is the caregiver's own (its mind; strength 0: 15 s exactly).
            standbyHold = now + (WorkBoard.IsOn(WorkKind.Standby) ? Minds.Shift(medic, MindDial.StandbyKeep, (float)StandbyHold) : StandbyHold);
            // The sub's medbay is the medic's post: a bed in our station (while it is home) only when the sub has none.
            ISpatialEntity place = HomeScope.SubFirst(Surgery.Stations.Where(s => s.Item != null && !s.Item.Removed && HomeScope.IsHome(s.Item.Submarine)), s => HomeScope.PlaceOf(s.Item.Submarine))
                .OrderBy(s => Vector2.DistanceSquared(s.Item.WorldPosition, medic.WorldPosition)).FirstOrDefault()?.Item;
            place ??= HomeScope.SubFirst(serious.Where(e => HomeScope.IsHome(e.Patient.Submarine)), e => HomeScope.PlaceOf(e.Patient.Submarine)).Select(e => e.Patient).FirstOrDefault();
            if (place == null)
            {
                standby.Remove(medic);
                Gunnery.CareStandbyOver(medic);
                return;
            }
            bool started = !standby.TryGetValue(medic, out var was);
            standby[medic] = (place, started ? now : was.Since);
            if (!ai.ObjectiveManager.Objectives.Any(o => o is AIObjectiveStandBy)) { ai.ObjectiveManager.AddObjective(new AIObjectiveStandBy(medic, ai.ObjectiveManager)); }
            // 2.21.0: the standby on the work board (Standby kind, care): pinned to this caregiver, bound to its standby objective.
            Gunnery.CareStandby(medic, place, ai.ObjectiveManager);
            if (!started) { return; }
            standbys++;
            string where = place is Item bed ? $"{Storage.HullName(bed.CurrentHull)}的{bed.Name}旁" : $"{(place as Character)?.DisplayName}旁邊";
            Log.Line($"[CWP 醫療] {medic.Name} 沒有能給的藥（{string.Join("、", serious.Take(3).Select(e => e.Patient.Name))}）→ 在{where}待命，有藥了就治", Color.LightBlue);
            Speech.Say(medic, Talk.Report, Topic.Medic, $"這些傷病我現在沒有藥能治，我在{where}待命，藥一到就處理。", "cwpmedstandby", 300f);
        }

        public static void Reset()
        {
            standby.Clear();
            briefs.Clear();
            ResetDeaths();
            examLacking.Clear();
            standbys = 0;
            diagnosed.Clear();
            missingSaid.Clear();
            missingNow = new HashSet<Identifier>();
            missingAt = double.NegativeInfinity;
            lastKey = "";
            lastAt = double.NegativeInfinity;
            nextUpdate = 0.0;
            reports = diagnoses = 0;
            ResetLook();
        }

        /// <summary>Who assesses and talks: a caregiver who can speak (the medic first; aboard, then at home in our station, then away), else anyone who can.</summary>
        private static Character Speaker() =>
            Character.CharacterList.Where(c => WorldState.IsCaregiver(c) && Speech.CanSpeak(c) && Config.IsManagedBot(c))
                .OrderByDescending(c => c.IsMedic).ThenByDescending(c => WorldState.IsCrewSub(c.Submarine)).ThenByDescending(c => HomeScope.IsHome(c.Submarine)).FirstOrDefault() ?? Speech.Anyone();

        /// <summary>Worth a place in the report: serious by the signs, taken off duty, down, or badly hurt.</summary>
        private static bool Reportable(Character c) =>
            Triage.Serious(c) || Casualty.IsWounded(c) || c.IsIncapacitated || AIObjectiveRescueAll.GetVitalityFactor(c) < 50f;

        /// <summary>The crew's patients as <paramref name="medic"/> sees them, worst first.</summary>
        internal static List<Entry> Patients(Character medic)
        {
            var list = new List<Entry>();
            if (medic == null) { return list; }
            foreach (var c in Character.CharacterList)
            {
                if (Listed(c)) { list.Add(EntryOf(c, medic)); }
            }
            return Sorted(list);
        }

        /// <summary>One crewmate as <paramref name="medic"/> sees them: the report's entry, and what the ward round's look comes to (MedBrief.Exam.cs).</summary>
        private static Entry EntryOf(Character c, Character medic)
        {
            var brief = BriefOf(c, medic);
            var signs = Triage.VitalsOf(c);
            float vitality = AIObjectiveRescueAll.GetVitalityFactor(c);
            string text = brief?.Text ?? signs.Text;
            if (string.IsNullOrEmpty(text)) { text = c.IsIncapacitated ? $"倒地（生命 {vitality:0}%）" : $"生命 {vitality:0}%"; }
            else if (vitality < 50f) { text = $"生命 {vitality:0}%、{text}"; }
            var entry = new Entry { Patient = c, Level = signs.Level, Down = c.IsIncapacitated && !Triage.Seizing(c), Lacking = brief?.Lacking == true, Text = text };
            if (brief != null)
            {
                entry.Missing.AddRange(brief.Missing);
                entry.Detail = string.Join(",", brief.Conditions.Select(id => id.Value).Distinct().OrderBy(id => id));
            }
            entry.Key = Key(c.ID, entry.Level, entry.Down, entry.Lacking, entry.Missing);
            return entry;
        }

        private const double BriefCache = 5.0;
        private static readonly Dictionary<Character, (double At, Character Medic, long Print, MedicalKnowledge.BriefInfo Info)> briefs = new Dictionary<Character, (double, Character, long, MedicalKnowledge.BriefInfo)>();

        /// <summary>
        /// The medic's assessment of one patient, at most <see cref="BriefCache"/> seconds old (it asks vanilla once per finding).
        /// 2.22.2 (snapshot, SPEC §3.3): kept while the patient's afflictions are the same (<see cref="MedStock.Fingerprint"/>),
        /// whoever speaks, instead of only for the same speaker.
        /// </summary>
        private static MedicalKnowledge.BriefInfo BriefOf(Character patient, Character medic)
        {
            double now = Timing.TotalTime;
            long print = Fixes.Snapshot.On ? MedStock.Fingerprint(patient) : 0L;
            if (briefs.TryGetValue(patient, out var known) && (Fixes.Snapshot.On ? known.Print == print : known.Medic == medic) && now >= known.At && now - known.At < BriefCache) { return known.Info; }
            if (briefs.Count > 64) { briefs.Clear(); }
            var info = MedicalKnowledge.BriefOf(patient, medic);
            briefs[patient] = (now, medic, print, info);
            return info;
        }

        /// <summary>What a material change is (pure): who, how bad, down or not, and whether something for them is missing.</summary>
        internal static string Key(int id, Triage.Gravity level, bool down, bool lacking, IEnumerable<Identifier> missing) =>
            $"{id}:{(int)level}{(down ? "d" : "")}{(lacking ? "x" : "")}{string.Join(",", missing.Select(m => m.Value).OrderBy(m => m))}";

        /// <summary>
        /// Whether to report now (pure): never within the gap; when the state changed; else every interval while there is
        /// someone to report (interval 0: only on a change).
        /// </summary>
        internal static bool Due(string key, string lastKey, double sinceLast, float gap, float interval) =>
            sinceLast >= gap && (key != lastKey || (key.Length > 0 && interval > 0f && sinceLast >= interval));

        /// <summary>"醫療回報：A …；B …，另外 2 人" in lines of at most <see cref="LineLimit"/> characters (the chat's limit is 200).</summary>
        internal static List<string> Lines(IReadOnlyList<(string Name, string Text)> patients, int named = Named)
        {
            var lines = new List<string>();
            if (patients.Count == 0) { lines.Add("醫療回報：目前沒有重傷病的人。"); return lines; }
            string line = "醫療回報：";
            int said = 0;
            foreach (var (name, text) in patients.Take(named))
            {
                string part = $"{name} {text}";
                if (part.Length > LineLimit - 8) { part = part.Substring(0, LineLimit - 9) + "…"; }
                if (said > 0 && line.Length + part.Length + 1 > LineLimit)
                {
                    lines.Add(line);
                    line = "（續）";
                }
                else if (said > 0) { line += "；"; }
                line += part;
                said++;
            }
            if (patients.Count > said) { line += $"，另外 {patients.Count - said} 人也要看"; }
            lines.Add(line + "。");
            return lines;
        }

        /// <summary>
        /// From the per-bot tick; does its work every other second. 2.22.4 (K1, §3.6 task 6): with the frame driver running,
        /// the patients are looked at by a spread job (MedBrief.Slices.cs) and what it found is acted on here, at the next beat.
        /// </summary>
        public static void Update()
        {
            if (!Settings.Enabled || !Config.Enabled || !Config.IsAuthority) { return; }
            double now = Timing.TotalTime;
            if (TakeLooked(now, out var looked, out var lookedBy)) { Act(lookedBy, looked, now); }
            if (now < nextUpdate) { return; }
            nextUpdate = now + Step;
            if (Submarine.MainSub == null) { return; }
            var medic = Speaker();
            if (medic == null) { return; }
            if (Spread.Active)
            {
                StartLook(medic);
                return;
            }
            Act(medic, Patients(medic), now);
        }

        /// <summary>What the look at the crew comes to: what is missing, deaths, diagnoses, the standby and the report when due.</summary>
        private static void Act(Character medic, List<Entry> patients, double now)
        {
            missingNow = patients.SelectMany(e => e.Missing).Concat(ExamMissing(medic, patients, now)).ToHashSet();
            missingAt = now;
            Deaths(medic, patients, now);
            if (Settings.Diagnose) { Diagnose(medic, patients, now); }
            Standby(medic, patients, now);
            string key = string.Join("|", patients.Select(e => e.Key));
            if (!Due(key, lastKey, now - lastAt, Settings.Gap, Settings.Interval)) { return; }
            // Nothing to report and nothing was: silence (the all-clear is only said after a report).
            if (key.Length == 0 && lastKey.Length == 0) { return; }
            // Nobody left on the list because the patient died: no "nobody is seriously ill" on top of that.
            if (key.Length == 0 && !AllClearAllowed(now - lastDeath))
            {
                lastKey = key;
                lastAt = now;
                return;
            }
            Say(medic, patients, now);
            lastKey = key;
            lastAt = now;
        }

        private static void Say(Character medic, List<Entry> patients, double now)
        {
            reports++;
            var lines = Lines(patients.Select(e => (e.Patient.DisplayName, e.Text)).ToList());
            Log.Line($"[CWP 醫療回報] {medic.Name}：{string.Join(" ", lines)}", patients.Count == 0 ? Color.LightGreen : Color.Orange);
            for (int i = 0; i < lines.Count; i++)
            {
                Speech.Say(medic, patients.Any(e => e.Down || e.Level == Triage.Gravity.Critical) ? Talk.Alert : Talk.Report, Topic.Medic, lines[i], $"cwpmedbrief{i}", 5f, delay: i * 2.5f, crew: true);
            }
            SayMissing(medic, patients, now, lines.Count * 2.5f);
        }

        /// <summary>What nothing aboard treats: once per missing item, with how to get it.</summary>
        private static void SayMissing(Character medic, List<Entry> patients, double now, float delay)
        {
            foreach (var id in patients.SelectMany(e => e.Missing).Distinct().ToList())
            {
                // Aboard again (bought, made): said anew if it runs out later.
                if (MedicalKnowledge.CountAboard(id) > 0) { missingSaid.Remove(id); continue; }
                if (!missingSaid.Add(id)) { continue; }
                string name = ItemPrefab.Prefabs.TryGet(id, out var prefab) ? prefab.Name.Value : id.Value;
                var who = patients.Where(e => e.Missing.Contains(id)).Select(e => e.Patient.DisplayName).ToList();
                // 2.20.5: when the medic can make it from what is aboard, the plan is said, not where to buy it.
                string how = MedicalKnowledge.Obtain(id, out bool planned);
                string text = planned ? $"缺{name}（{string.Join("、", who.Take(4))}要用）：{how}。" : $"船上沒有{name}（{string.Join("、", who.Take(4))}要用，至少 {who.Count} 個）：{how}。";
                Log.Problem(LogArea.Medical, $"[CWP 醫療回報] 缺藥：{text}", Color.Orange);
                Speech.Say(medic, Talk.Alert, Topic.Medic, text.Length > LineLimit ? text.Substring(0, LineLimit - 1) + "…" : text, $"cwpmedmissing{id}", 300f, delay: delay, crew: true);
                delay += 2.5f;
            }
        }

        /// <summary>cwp_medreport: everyone worth naming, in full, and said on the radio now.</summary>
        public static string Command()
        {
            try
            {
                if (!Config.IsAuthority || Submarine.MainSub == null) { return "[CWP] 醫療回報：沒有進行中的回合"; }
                var medic = Speaker();
                if (medic == null) { return "[CWP] 醫療回報：沒有能回報的船員"; }
                var patients = Patients(medic);
                double now = Timing.TotalTime;
                briefs.Clear();
                patients = Patients(medic);
                foreach (var id in patients.SelectMany(e => e.Missing)) { missingSaid.Remove(id); }
                Say(medic, patients, now);
                lastKey = string.Join("|", patients.Select(e => e.Key));
                lastAt = now;
                var missing = patients.SelectMany(e => e.Missing).Distinct().Select(id => $"  缺 {(ItemPrefab.Prefabs.TryGet(id, out var p) ? p.Name.Value : id.Value)}：{MedicalKnowledge.Obtain(id)}");
                return $"[CWP] 醫療回報（{medic.Name}；{patients.Count} 人）\n" +
                    string.Join("\n", patients.Select(e => $"  {e.Patient.Name}：{e.Text}{(Casualty.OnLightDuty(e.Patient) ? "｜沒藥可治，先做輕的工作" : Casualty.IsWounded(e.Patient) ? "｜退下來等治療" : "")}").Concat(missing)) +
                    (patients.Count == 0 ? "  目前沒有重傷病的人" : "") + $"\n{Hazards.Summary()}\n{Efficacy.Report()}";
            }
            catch (Exception e)
            {
                ModLog.Error("MedBrief.Command", e);
                return $"[CWP] cwp_medreport 失敗：{e.Message}";
            }
        }

        /// <summary>Dev harness: reports and diagnoses so far, whether this patient was diagnosed, and the last report's state.</summary>
        internal static (int Reports, int Diagnoses, string LastKey) TestCounts => (reports, diagnoses, lastKey);

        internal static bool TestDiagnosed(Character patient) => diagnosed.ContainsKey(patient);

        public static string Summary() => !Settings.Enabled ? "醫療回報：關閉" :
            $"醫療回報：回報 {reports} 次、確診 {diagnoses} 次（每 {Settings.Interval:0} 秒或有變化時，最少隔 {Settings.Gap:0} 秒；cwp_medreport 馬上回報）{(standbys > 0 ? $"｜沒藥可給而待命 {standbys} 次" : "")}";
    }
}
