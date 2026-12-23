using Barotrauma;
using Microsoft.Xna.Framework;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// What watchful waiting says: a console line when a patient's watch begins, a line when a watched wound turns and is
    /// treated with the trend that decided it, and the "觀察中" text the reports use instead of a treatment or a missing item.
    /// A player is told by his medic (<see cref="TellPlayers"/>): that it heals by itself in about N minutes and that a
    /// first-aid order gets it treated now, and again when it got clearly worse.
    /// </summary>
    internal static partial class Watch
    {
        /// <summary>A patient's watch begins again in the log at most this often.</summary>
        private const double BeginEvery = 300.0;

        private static HashSet<Character> wasWatching => Mine.wasWatching;
        private static Dictionary<Character, double> begunSaid => Mine.begunSaid;

        /// <summary>
        /// A player is told from this summed strength of his watched wounds on (a scratch of 1.3 is nothing to talk about), and
        /// again when it is this much above what he knows of (APPROX, both).
        /// </summary>
        private const float ToldFrom = 5f, ToldAgain = 8f;
        /// <summary>What each player knows of (the summed strength when he was told, or the least since), and when anything on him was last watched.</summary>
        private static Dictionary<Character, (float Sum, double At)> told => Mine.told;

        /// <summary>From <see cref="Update"/>: the watches that began and turned this second, one line per patient.</summary>
        private static void Speak(double now)
        {
            foreach (var group in turned.GroupBy(p => p.Patient))
            {
                var parts = group.Select(p => $"{p.Affliction.Prefab.Name.Value}{Where(p.Patient, p.Affliction)} {Shown(p.Affliction)}（{TurnText(p.Track)}）");
                Log.Line($"[CWP 觀察] {group.Key.Name}：{string.Join("、", parts)} → 改為治療", Color.Orange);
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
            TellPlayers(now);
        }

        /// <summary>
        /// 2.26.0: by how much is watched on a player, not by when a watch began (play 12-23: he heard that a bite of 1.3 was
        /// nothing, was shot five seconds later and heard nothing more all round). For his ears alone, by a caregiver he hears;
        /// what can't be said now (a fight, his last line too short ago, nobody near) is asked again next second with the wounds
        /// he has then. What heals meanwhile is taken off what he knows of, so it hides no new wound.
        /// </summary>
        private static void TellPlayers(double now)
        {
            foreach (var over in told.Where(p => now - p.Value.At >= BeginEvery).Select(p => p.Key).ToList()) { told.Remove(over); }
            foreach (var patient in watching.Keys)
            {
                if (!Patients.IsPlayerPatient(patient)) { continue; }
                var mine = Watching(patient).OrderByDescending(p => p.A.Strength).ToList();
                float sum = mine.Sum(p => p.A.Strength);
                bool again = told.TryGetValue(patient, out var knows);
                if (again) { told[patient] = knows = (System.Math.Min(knows.Sum, sum), now); }
                if (sum < (again ? knows.Sum + ToldAgain : ToldFrom)) { continue; }
                var word = AIObjectiveRescueAll.GetVitalityFactor(patient) < Patients.PlayerUrgentVitality ? Word.Life : Word.Other;
                if (!Speech.MayTell(patient, word, now) || Speaker(patient) is not Character medic) { continue; }
                // Left unsaid now only when he has muted such lines: then he isn't asked every second either.
                Speech.Tell(medic, patient, word, Topic.Medic, again ? WorseText(patient, mine) : FirstText(patient, mine), "cwpwatch", 0f);
                told[patient] = (sum, now);
            }
        }

        /// <summary>The first time: how long it takes, and how to have it treated all the same.</summary>
        private static string FirstText(Character patient, List<(Affliction A, Track T)> mine)
        {
            // The longest time to heal among those with a trend; a fresh wound has none yet.
            var known = mine.Where(p => p.T.Rate < 0f).Select(p => (double)SecondsTo(p.A.Strength, p.T.Rate, 0f)).DefaultIfEmpty(double.NaN).Max();
            string when = double.IsNaN(known) ? "幾分鐘內" : Eta(known);
            string names = string.Join("、", Names(mine));
            return $"{patient.DisplayName}，你的{names}不重，{when}會自己好，我先不用藥；要現在處理就對我下急救命令。";
        }

        /// <summary>It got worse, and is still only watched.</summary>
        private static string WorseText(Character patient, List<(Affliction A, Track T)> mine) =>
            Lines.Get("care.mild.again", "[player]，你的[what]我看著，現在不用藥；變嚴重我馬上過去。",
                ("player", patient.DisplayName), ("what", Worded.Join("、", ", ", Names(mine).Select(n => (Worded)n)).Said));

        /// <summary>The three strongest by name.</summary>
        private static IEnumerable<string> Names(List<(Affliction A, Track T)> mine) => mine.Select(p => p.A.Prefab.Name.Value).Distinct().Take(3);

        /// <summary>A patient's watch begins: the console.</summary>
        private static void Begin(Character patient)
        {
            var mine = Watching(patient).ToList();
            if (mine.Count == 0) { return; }
            string list = string.Join("、", mine.Take(4).Select(p => $"{p.A.Prefab.Name.Value}{Where(patient, p.A)} {Shown(p.A)}（{Trend(p.T, p.A)}）"));
            Log.Detail(LogArea.Medical, $"[CWP 觀察] {patient.Name}：先觀察 {list}，不用藥；上升、超過上限、快到會惡化的程度或 {Settings.Recheck:0} 秒沒變小就治療", Color.LightBlue);
        }

        /// <summary>Who tells a player: a caregiver he hears (the medic first).</summary>
        private static Character Speaker(Character player) =>
            Character.CharacterList.Where(c => WorldState.IsCaregiver(c) && Config.IsManagedBot(c) && Speech.Hears(c, player)).OrderByDescending(c => c.IsMedic).FirstOrDefault();

        /// <summary>The patient's watched afflictions with their tracks.</summary>
        private static IEnumerable<(Affliction A, Track T)> Watching(Character patient) =>
            tracks.Where(p => p.Value.Patient == patient && p.Value.Watched).Select(p => (p.Key, p.Value));

        /// <summary>Its strength; one decimal under 1, or an infection of 0.3 reads 0.</summary>
        private static string Shown(Affliction a) => a.Strength < 1f ? $"{a.Strength:0.0}" : $"{a.Strength:0}";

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
            string.Join("、", Watching(patient).OrderByDescending(p => p.A.Strength).Take(3).Select(p => $"{p.A.Prefab.Name.Value} {Shown(p.A)}（觀察中，{Trend(p.T, p.A)}）"));
    }
}
