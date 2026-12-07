using Barotrauma;
using Microsoft.Xna.Framework;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// What watchful waiting says, once: a console line when a patient's watch begins (and, for a player, one radio line
    /// from the medic that it heals by itself in about N minutes and that a first-aid order gets it treated now), a line
    /// when a watched wound turns and is treated with the trend that decided it, and the "觀察中" text the reports use
    /// instead of a treatment or a missing item.
    /// </summary>
    internal static partial class Watch
    {
        /// <summary>A patient's watch begins again in the log at most this often.</summary>
        private const double BeginEvery = 300.0;

        private static readonly HashSet<Character> wasWatching = new HashSet<Character>();
        private static readonly Dictionary<Character, double> begunSaid = new Dictionary<Character, double>();

        private static void ResetSaid()
        {
            wasWatching.Clear();
            begunSaid.Clear();
        }

        /// <summary>From <see cref="Update"/>: the watches that began and turned this second, one line per patient.</summary>
        private static void Speak(double now)
        {
            foreach (var group in turned.GroupBy(p => p.Patient))
            {
                var parts = group.Select(p => $"{p.Affliction.Prefab.Name.Value}{Where(p.Patient, p.Affliction)} {p.Affliction.Strength:0}（{TurnText(p.Track)}）");
                DebugConsole.NewMessage($"[CWP 觀察] {group.Key.Name}：{string.Join("、", parts)} → 改為治療", Color.Orange);
            }
            turned.Clear();
            foreach (var patient in watching.Keys)
            {
                if (wasWatching.Contains(patient) || (begunSaid.TryGetValue(patient, out double last) && now - last < BeginEvery)) { continue; }
                begunSaid[patient] = now;
                Begin(patient);
            }
            wasWatching.Clear();
            wasWatching.UnionWith(watching.Keys);
        }

        /// <summary>A patient's watch begins: the console, and for a player a radio line from the medic.</summary>
        private static void Begin(Character patient)
        {
            var mine = Watching(patient).ToList();
            if (mine.Count == 0) { return; }
            string list = string.Join("、", mine.Take(4).Select(p => $"{p.A.Prefab.Name.Value}{Where(patient, p.A)} {p.A.Strength:0}（{Trend(p.T, p.A)}）"));
            DebugConsole.NewMessage($"[CWP 觀察] {patient.Name}：先觀察 {list}，不用藥；上升、超過上限、快到會惡化的程度或 {Settings.Recheck:0} 秒沒變小就治療", Color.LightBlue);
            if (!Patients.IsPlayerPatient(patient) || Speaker() is not Character medic) { return; }
            // The longest time to heal among those with a trend; a fresh wound has none yet.
            var known = mine.Where(p => p.T.Rate < 0f).Select(p => (double)SecondsTo(p.A.Strength, p.T.Rate, 0f)).DefaultIfEmpty(double.NaN).Max();
            string when = double.IsNaN(known) ? "幾分鐘內" : Eta(known);
            string names = string.Join("、", mine.Select(p => p.A.Prefab.Name.Value).Distinct().Take(3));
            Speech.Say(medic, Talk.Report, Topic.Medic,
                $"{patient.DisplayName}，你的{names}不重，{when}會自己好，我先不用藥；要現在處理就對我下急救命令。", $"cwpwatch{patient.ID}", 600f);
        }

        /// <summary>Who tells a player: a caregiver who can talk (the medic first).</summary>
        private static Character Speaker() =>
            Character.CharacterList.Where(c => WorldState.IsCaregiver(c) && Config.IsManagedBot(c) && Speech.CanSpeak(c)).OrderByDescending(c => c.IsMedic).FirstOrDefault();

        /// <summary>The patient's watched afflictions with their tracks.</summary>
        private static IEnumerable<(Affliction A, Track T)> Watching(Character patient) =>
            tracks.Where(p => p.Value.Patient == patient && p.Value.Watched).Select(p => (p.Key, p.Value));

        /// <summary>"（LeftArm）" for one on a limb.</summary>
        private static string Where(Character patient, Affliction a) =>
            a.Prefab.LimbSpecific && patient.CharacterHealth.GetAfflictionLimb(a) is Limb limb ? $"（{MedicalKnowledge.MainLimb(limb.type)}）" : "";

        /// <summary>"每分鐘 -2，約 9 分鐘後好", or "剛受傷，還在看趨勢" without one yet.</summary>
        private static string Trend(Track t, Affliction a)
        {
            if (float.IsNaN(t.Rate)) { return "剛受傷，還在看趨勢"; }
            string perMinute = $"每分鐘 {t.Rate * 60f:+0.#;-0.#;0}";
            return t.Rate < 0f ? $"{perMinute}，{Eta(SecondsTo(a.Strength, t.Rate, 0f))}後好" : perMinute;
        }

        /// <summary>What turned a watch into a treatment, with the numbers that decided it.</summary>
        private static string TurnText(Track t) => t.Why switch
        {
            Reason.Rising => $"在上升，每分鐘 {t.Rate * 60f:+0.#}",
            Reason.Above => $"到了上限 {t.Row.Below:0}",
            Reason.Soon => $"{t.Row.Within:0} 秒內會到 {t.Row.Turns:0}，或病人撐不久",
            Reason.Fresh => "又受傷了，還沒有趨勢",
            Reason.Stalled => $"{(t.Row.Recheck > 0f ? t.Row.Recheck : Settings.Recheck):0} 秒沒有變小",
            _ => "病人狀況變差（危急、倒地或生命徵象惡化）",
        };

        /// <summary>
        /// For the reports, in place of a treatment: "觀察中，每分鐘 -2，約 9 分鐘後好" (null: not watched, by this
        /// <paramref name="user"/>'s reckoning).
        /// </summary>
        internal static string Note(Character patient, Affliction a, Character user) =>
            Watched(patient, a, user) && tracks.TryGetValue(a, out var t) ? $"觀察中，{Trend(t, a)}" : null;

        /// <summary>"撕裂傷 18（觀察中，每分鐘 -2，約 9 分鐘後好）、…" for the rescue gate's log line.</summary>
        internal static string Text(Character patient) =>
            string.Join("、", Watching(patient).OrderByDescending(p => p.A.Strength).Take(3).Select(p => $"{p.A.Prefab.Name.Value} {p.A.Strength:0}（觀察中，{Trend(p.T, p.A)}）"));
    }
}
