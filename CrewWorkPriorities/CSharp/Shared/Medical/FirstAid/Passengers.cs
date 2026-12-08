using Barotrauma;
using Microsoft.Xna.Framework;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 客運乘客照護. Escort-mission passengers (VIPs, refugees, prisoners until they turn) are on another team
    /// (FriendlyNPC), and vanilla first aid only treats its own team: an injured passenger is never treated, and a dead
    /// one fails the mission. Here the medics (and whoever may give first aid) treat this round's passengers like a
    /// player: same thresholds, cared for up to the same level, the nearest helper for an urgent case. The crew also
    /// brings a downed passenger air (buddy aid) and carries them to the medic (teamwork), and armed crew go for an
    /// intruder in a passenger's room before anything else they'd do on their own. Passengers who turned hostile
    /// (terrorists) are never helped. 2.20.7: who is a patient and who is urgent is <see cref="Patients"/>' (one answer for
    /// every kind); a hurt passenger or dweller is known to the whole crew and the medic is sent like for a crewmate
    /// (<see cref="Settings.Dispatch"/>: in play the medic idled for two and a half minutes while a rescued survivor bled
    /// with a broken leg, because only a medic who saw her himself would go); and every injury is written down, also
    /// Neurotrauma's at full vitality (<see cref="Hurt"/>), with when it began, so the log shows how long until a medic knew.
    /// </summary>
    internal static partial class Passengers
    {
        internal static Module Register() => new Module("乘客照護")
        {
            Tick = (m, c) => Update(),
            Reset = Reset,
            Sections = new[] { new SettingsSection("Passengers", Settings.Load) }
        };

        /// <summary>&lt;Passengers&gt;: treat, protect and carry escort-mission passengers.</summary>
        internal static class Settings
        {
            public static bool Enabled = true;
            public static bool Guard = true;
            /// <summary>care="report": looked over and reported first, one caretaker, supplies rationed (<see cref="Ration"/>); "full": like a player.</summary>
            public static bool Report = true;
            /// <summary>Until it's urgent, the last this many of each supply aboard stay for the crew.</summary>
            public static int Reserve = 2;
            /// <summary>Below this vitality (%) a passenger or dweller is urgent (<see cref="Patients.UrgentVitality"/>; under 50 everyone is): the medic and one helper, with anything aboard.</summary>
            public static float UrgentBelow = 40f;
            /// <summary>Our station's dwellers (2.20.6): none, report, air (a mask, the drag to air, life-saving care) or care (default since 2.20.7: treated like a passenger).</summary>
            public static DwellerCare Dwellers = DwellerCare.Care;
            /// <summary>
            /// 2.20.7: a hurt passenger or dweller is a patient the whole crew can know about (seen, heard, told on the radio)
            /// and the medic is sent like for a crewmate; false: as before, only a medic who sees them himself goes.
            /// </summary>
            public static bool Dispatch = true;
            /// <summary>2.20.7: under dwellers="air", a dweller whose life is at stake gets life-saving care (false: only air, as 2.20.6).</summary>
            public static bool AirLife = true;
            /// <summary>2.20.7: whoever a mission of the round depends on is never rationed (<see cref="Patients.MissionCritical"/>); false: rationed like any passenger.</summary>
            public static bool Mission = true;

            public static void Load(SectionReader r)
            {
                Enabled = r.Bool("enabled", true);
                Guard = r.Bool("guard", true);
                Report = r.Choice("care", "report", "report", "full") == "report";
                Reserve = r.Int("reserve", 2, 0, 20);
                UrgentBelow = r.Float("urgent", 40f, 0f, 100f);
                Dwellers = ReadDwellers(r);
                Dispatch = r.Bool("dispatch", true);
                AirLife = r.Bool("airlife", true);
                Mission = r.Bool("mission", true);
            }
        }

        private const double CheckInterval = 2.0;

        private static readonly Dictionary<Character, float> lastNoted = new Dictionary<Character, float>();
        /// <summary>Who is treating which passenger right now (a new pair is logged once).</summary>
        private static readonly HashSet<(Character Medic, Character Passenger)> treating = new HashSet<(Character, Character)>();
        /// <summary>When each passenger or dweller got hurt this time (until they are well again), and which caregivers learned of it since.</summary>
        private static readonly Dictionary<Character, double> hurtSince = new Dictionary<Character, double>();
        private static readonly HashSet<(Character Medic, Character Patient)> learned = new HashSet<(Character, Character)>();
        /// <summary>Since when a hurt one has looked well (an injury ends only after <see cref="WellFor"/> s: no new "first injury" at every flicker).</summary>
        private static readonly Dictionary<Character, double> wellSince = new Dictionary<Character, double>();
        private const double WellFor = 30.0;
        private static double nextCheck;
        private static int treated, learnedCount;
        private static double learnedSeconds;

        public static void Reset()
        {
            lastNoted.Clear();
            dwellerNoted.Clear();
            treating.Clear();
            hurtSince.Clear();
            learned.Clear();
            wellSince.Clear();
            nextCheck = 0;
            treated = learnedCount = 0;
            learnedSeconds = 0.0;
            ResetCare();
            Patients.Reset();
        }

        /// <summary>An escort-mission passenger of this round, or an abandoned outpost's hostage (<see cref="Patients.Hostage"/>), alive and not hostile.</summary>
        internal static bool IsPassenger(Character c) =>
            // Not IsHostileEscortee: vanilla sets it on the planned terrorists at the start (skipping them would give them
            // away); once they turn, their team changes and they drop out here.
            Settings.Enabled && c != null && !c.Removed && !c.IsDead && Patients.FriendlyNpcHuman(c) && (c.IsEscorted || Patients.Hostage(c)) && !c.HasTeamChange("terrorist");

        /// <summary>
        /// Vanilla's first-aid check for a passenger (or a dweller the crew treats now, <see cref="TreatedNow"/>), minus the
        /// same-team rule it fails on (the rest as vanilla: visible, not an instigator, the AI's own checks, below the
        /// vitality threshold, or urgent (2.20.7: down at 78 % with hypoxemia at 100 is no minor wound), with something
        /// treatable).
        /// </summary>
        internal static bool Treatable(Character target, Character character, HumanAIController ai, bool onlyTreatAutomaticallyIfMedicOrOrdered, out bool ignoredAsMinorWounds)
        {
            ignoredAsMinorWounds = false;
            if (!TreatedNow(target) || target.InvisibleTimer > 0f || target.IsInstigator || target.IsPet) { return false; }
            if (!AIObjectiveRescueAll.IsValidTargetForAI(target, ai, onlyTreatAutomaticallyIfMedicOrOrdered)) { return false; }
            float vitality = AIObjectiveRescueAll.GetVitalityFactor(target);
            bool low = vitality < AIObjectiveRescueAll.GetVitalityThreshold(ai.ObjectiveManager, character, target) || Patients.IsUrgent(target);
            bool treatable = AIObjectiveRescueAll.GetTreatableAfflictions(target, ignoreTreatmentThreshold: false).Any();
            if (low && treatable) { return MayTreat(character, target); }
            ignoredAsMinorWounds = treatable || vitality < 100f;
            return false;
        }

        private static void NoteTreatment(Character medic, Character patient)
        {
            treated++;
            float vitality = AIObjectiveRescueAll.GetVitalityFactor(patient);
            string who = Patients.KindName(Patients.KindOf(patient));
            string urgency = Patients.UrgencyOf(patient);
            DebugConsole.NewMessage($"[CWP 乘客] {medic.Name} 去治療{who} {patient.Name}（生命 {vitality:0}%{(urgency != null ? $"，危急：{urgency}" : "")}" +
                $"{(AirOnly(patient) ? "，只送空氣的居民：救命時才治療" : "")}）", Color.LightGreen);
            // Once looked over (report="care"), the report said it all.
            if (!charts.ContainsKey(patient)) { Speech.Say(medic, Talk.Report, Topic.Passenger, $"{who}{patient.DisplayName}受傷了，我去處理。", $"cwppassenger{patient.ID}", 120f, crew: true); }
        }

        /// <summary>The passengers at home (aboard, or walked into our station while it is home; for the blood bank, the log and the status).</summary>
        internal static IEnumerable<Character> Aboard() =>
            Character.CharacterList.Where(c => IsPassenger(c) && Submarine.MainSub != null && HomeScope.IsAtHome(c));

        /// <summary>
        /// Hurt (2.20.7, for the injury log and the time a medic learned of it), as the first-aid dispatch counts a patient:
        /// down, below the care threshold (<see cref="Patients.CareThreshold"/>: 90 % for a passenger), serious by
        /// Neurotrauma's signs or with something a known treatment covers (Neurotrauma's wounds take no vitality: a
        /// mission patient with heart failure was at 100 % and never written down; it was only below 80 %).
        /// </summary>
        internal static bool Hurt(Character c) =>
            c != null && !c.Removed && !c.IsDead && (c.IsIncapacitated || AIObjectiveRescueAll.GetVitalityFactor(c) < Patients.CareThreshold(null, null, c) ||
                Triage.Serious(c) || MedicalKnowledge.NeedsCare(c));

        /// <summary>
        /// From the first-aid dispatch (TaskSpawner): a caregiver now knows of this hurt passenger or dweller. Logged once
        /// per caregiver and injury, with the seconds since it began: "[CWP 乘客] 醫官 X 得知乘客 Y 受傷（第一次受傷後 t 秒）".
        /// </summary>
        internal static void Learned(Character medic, Character patient)
        {
            if (medic == null || patient == null || !WorldState.IsCaregiver(medic) || !Patients.Outsider(patient) || !learned.Add((medic, patient))) { return; }
            double now = Timing.TotalTime;
            if (!hurtSince.TryGetValue(patient, out double since)) { hurtSince[patient] = since = now; }
            learnedCount++;
            learnedSeconds += now - since;
            string urgency = Patients.UrgencyOf(patient);
            DebugConsole.NewMessage($"[CWP 乘客] 醫官 {medic.Name} 得知{Patients.KindName(Patients.KindOf(patient))} {patient.Name} 受傷（第一次受傷後 {now - since:0} 秒）" +
                $"{(urgency != null ? $"｜危急：{urgency}" : "")}", Color.LightGreen);
        }

        /// <summary>Logs passengers who got hurt (and why nobody treats them, if nobody can).</summary>
        internal static void Update()
        {
            if (!Settings.Enabled || !Config.Enabled || !Config.IsAuthority) { return; }
            double now = Timing.TotalTime;
            if (now < nextCheck) { return; }
            nextCheck = now + CheckInterval;
            treating.RemoveWhere(pair => pair.Medic.Removed || pair.Medic.AIController is not HumanAIController mai || MedicDuty.RescueTarget(mai) != pair.Passenger);
            foreach (var c in Character.CharacterList)
            {
                if (!c.IsBot || c.AIController is not HumanAIController ai || !Config.IsManagedBot(c)) { continue; }
                var target = MedicDuty.RescueTarget(ai);
                if (target != null && Patients.Outsider(target) && treating.Add((c, target))) { NoteTreatment(c, target); }
            }
            foreach (var p in Aboard())
            {
                if (!Track(p, now, lastNoted)) { continue; }
                float vitality = AIObjectiveRescueAll.GetVitalityFactor(p);
                bool medic = MedicDuty.HasFreeMedicFor(p);
                DebugConsole.NewMessage($"[CWP 乘客] 乘客 {p.Name} {State(p, vitality)} @ {Storage.HullName(p.CurrentHull)}" +
                    $"{(medic ? "" : "｜目前沒有空著的醫師/急救員")}", p.IsIncapacitated ? Color.Orange : Color.Yellow);
            }
            NoteDwellers(now);
            foreach (var c in hurtSince.Keys.ToList())
            {
                if (!c.Removed && !c.IsDead && Hurt(c)) { wellSince.Remove(c); continue; }
                if (!wellSince.TryGetValue(c, out double since)) { wellSince[c] = since = now; }
                if (c.Removed || c.IsDead || now - since >= WellFor) { Forget(c); }
            }
        }

        /// <summary>
        /// Follows one passenger's or dweller's injury: when it began (for <see cref="Learned"/>), and whether it is worth a
        /// line now (the first time, 15 points of vitality lower, or newly down).
        /// </summary>
        private static bool Track(Character p, double now, Dictionary<Character, float> notes)
        {
            if (!Hurt(p)) { return false; }
            if (!hurtSince.ContainsKey(p)) { hurtSince[p] = now; }
            float vitality = AIObjectiveRescueAll.GetVitalityFactor(p);
            if (notes.TryGetValue(p, out float last) && last - vitality < 15f && !(p.IsIncapacitated && last > 0f)) { return false; }
            notes[p] = p.IsIncapacitated ? 0f : vitality;
            return true;
        }

        /// <summary>Well again: the next injury is a new one (logged, learned of and timed again).</summary>
        private static void Forget(Character c)
        {
            hurtSince.Remove(c);
            wellSince.Remove(c);
            lastNoted.Remove(c);
            dwellerNoted.Remove(c);
            learned.RemoveWhere(pair => pair.Patient == c);
        }

        /// <summary>"倒下了" or "受傷（生命 80%）", with Neurotrauma's signs and what makes it urgent.</summary>
        private static string State(Character p, float vitality)
        {
            string signs = Triage.SignsText(p);
            string urgency = Patients.UrgencyOf(p);
            return (p.IsIncapacitated ? "倒下了" : $"受傷（生命 {vitality:0}%）") + (signs != null ? $"（{signs}）" : "") + (urgency != null ? $"｜危急：{urgency}" : "");
        }

        public static string Summary()
        {
            if (!Settings.Enabled) { return "乘客照護：關閉"; }
            var aboard = Aboard().ToList();
            string dwellers = HomeScope.Station != null ? $"｜{DwellerSummary()}" : "";
            string known = learnedCount > 0 ? $"｜醫官得知 {learnedCount} 次，平均受傷後 {learnedSeconds / learnedCount:0} 秒" : "";
            if (aboard.Count == 0) { return $"乘客照護：船上沒有乘客{(treated > 0 ? $"（本回合治療 {treated} 次）" : "")}{known}{dwellers}"; }
            return $"乘客照護：{aboard.Count} 位（" + string.Join("、", aboard.Select(p => $"{p.Name} {(p.IsIncapacitated ? "倒地" : $"{AIObjectiveRescueAll.GetVitalityFactor(p):0}%")}{(Patients.IsUrgent(p) ? " 危急" : "")}")) +
                $"）｜本回合治療 {treated} 次{known}｜{CareSummary()}{dwellers}";
        }
    }
}
