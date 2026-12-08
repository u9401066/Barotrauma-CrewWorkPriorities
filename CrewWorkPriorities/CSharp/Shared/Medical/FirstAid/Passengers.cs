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
    /// (terrorists) are never helped.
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
            /// <summary>Below this vitality (%) a passenger is urgent: the medic and one helper, with anything aboard.</summary>
            public static float UrgentBelow = 40f;
            /// <summary>Our station's dwellers (2.20.6): none, report, air (default: a mask and the drag to air) or care (treated like a passenger).</summary>
            public static DwellerCare Dwellers = DwellerCare.Air;

            public static void Load(SectionReader r)
            {
                Enabled = r.Bool("enabled", true);
                Guard = r.Bool("guard", true);
                Report = r.Choice("care", "report", "report", "full") == "report";
                Reserve = r.Int("reserve", 2, 0, 20);
                UrgentBelow = r.Float("urgent", 40f, 0f, 100f);
                Dwellers = ReadDwellers(r);
            }
        }

        private const double CheckInterval = 2.0;
        private const float HurtVitality = 80f;

        private static readonly Dictionary<Character, float> lastNoted = new Dictionary<Character, float>();
        /// <summary>Who is treating which passenger right now (a new pair is logged once).</summary>
        private static readonly HashSet<(Character Medic, Character Passenger)> treating = new HashSet<(Character, Character)>();
        private static double nextCheck;
        private static int treated;

        public static void Reset()
        {
            lastNoted.Clear();
            dwellerNoted.Clear();
            treating.Clear();
            nextCheck = 0;
            treated = 0;
            ResetCare();
        }

        /// <summary>An escort-mission passenger of this round, alive and not hostile.</summary>
        internal static bool IsPassenger(Character c) =>
            // Not IsHostileEscortee: vanilla sets it on the planned terrorists at the start (skipping them would give them
            // away); once they turn, their team changes and they drop out here.
            Settings.Enabled && c != null && !c.Removed && !c.IsDead && c.IsEscorted && !c.HasTeamChange("terrorist") &&
            !c.IsOnPlayerTeam && c.TeamID == CharacterTeamType.FriendlyNPC && c.IsHuman;

        /// <summary>
        /// Vanilla's first-aid check for a passenger (or a dweller under dwellers="care"), minus the same-team rule it fails
        /// on (the rest as vanilla: visible, not an instigator, the AI's own checks, below the vitality threshold with
        /// something treatable).
        /// </summary>
        internal static bool Treatable(Character target, Character character, HumanAIController ai, bool onlyTreatAutomaticallyIfMedicOrOrdered, out bool ignoredAsMinorWounds)
        {
            ignoredAsMinorWounds = false;
            if (!IsCared(target) || target.InvisibleTimer > 0f || target.IsInstigator || target.IsPet) { return false; }
            if (!AIObjectiveRescueAll.IsValidTargetForAI(target, ai, onlyTreatAutomaticallyIfMedicOrOrdered)) { return false; }
            float vitality = AIObjectiveRescueAll.GetVitalityFactor(target);
            bool low = vitality < AIObjectiveRescueAll.GetVitalityThreshold(ai.ObjectiveManager, character, target);
            bool treatable = AIObjectiveRescueAll.GetTreatableAfflictions(target, ignoreTreatmentThreshold: false).Any();
            if (low && treatable) { return MayTreat(character, target); }
            ignoredAsMinorWounds = treatable || vitality < 100f;
            return false;
        }

        private static void NoteTreatment(Character medic, Character passenger)
        {
            treated++;
            float vitality = AIObjectiveRescueAll.GetVitalityFactor(passenger);
            string who = IsPassenger(passenger) ? "乘客" : "居民";
            DebugConsole.NewMessage($"[CWP 乘客] {medic.Name} 去治療{who} {passenger.Name}（生命 {vitality:0}%）", Color.LightGreen);
            // Once looked over (report="care"), the report said it all.
            if (!charts.ContainsKey(passenger)) { Speech.Say(medic, Talk.Report, Topic.Passenger, $"{who}{passenger.DisplayName}受傷了，我去處理。", $"cwppassenger{passenger.ID}", 120f, crew: true); }
        }

        /// <summary>The passengers at home (aboard, or walked into our station while it is home; for the blood bank, the log and the status).</summary>
        internal static IEnumerable<Character> Aboard() =>
            Character.CharacterList.Where(c => IsPassenger(c) && Submarine.MainSub != null && HomeScope.IsAtHome(c));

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
                if (target != null && IsCared(target) && treating.Add((c, target))) { NoteTreatment(c, target); }
            }
            foreach (var p in Aboard())
            {
                float vitality = AIObjectiveRescueAll.GetVitalityFactor(p);
                if (vitality >= HurtVitality || (lastNoted.TryGetValue(p, out float last) && last - vitality < 15f && !(p.IsIncapacitated && last > 0f))) { continue; }
                lastNoted[p] = p.IsIncapacitated ? 0f : vitality;
                bool medic = MedicDuty.HasFreeMedicFor(p);
                DebugConsole.NewMessage($"[CWP 乘客] 乘客 {p.Name} {(p.IsIncapacitated ? "倒下了" : $"受傷（生命 {vitality:0}%）")} @ {p.CurrentHull?.DisplayName?.Value ?? "?"}" +
                    $"{(medic ? "" : "｜目前沒有空著的醫師/急救員")}", p.IsIncapacitated ? Color.Orange : Color.Yellow);
            }
            NoteDwellers();
        }

        public static string Summary()
        {
            if (!Settings.Enabled) { return "乘客照護：關閉"; }
            var aboard = Aboard().ToList();
            string dwellers = HomeScope.Station != null ? $"｜{DwellerSummary()}" : "";
            if (aboard.Count == 0) { return $"乘客照護：船上沒有乘客{(treated > 0 ? $"（本回合治療 {treated} 次）" : "")}{dwellers}"; }
            return $"乘客照護：{aboard.Count} 位（" + string.Join("、", aboard.Select(p => $"{p.Name} {(p.IsIncapacitated ? "倒地" : $"{AIObjectiveRescueAll.GetVitalityFactor(p):0}%")}{(Urgent(p) ? " 危急" : "")}")) +
                $"）｜本回合治療 {treated} 次｜{CareSummary()}{dwellers}";
        }
    }
}
