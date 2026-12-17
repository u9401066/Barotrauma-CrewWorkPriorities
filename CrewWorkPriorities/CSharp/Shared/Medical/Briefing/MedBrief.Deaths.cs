using Barotrauma;
using Microsoft.Xna.Framework;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 死亡回報 (2.20.4). A patient of the report who dies is said so, with what they had last, and the "nobody is seriously
    /// ill" line stays unsaid for a while after: in play the report after a crewman died of brain damage was "目前沒有重傷病的人".
    /// 2.20.7 (&lt;MedReport outsiders&gt;): a passenger or dweller who was hurt and dies is reported too, with what the crew did
    /// for them in their last minute (CPR, what was given: Resuscitation.CareText) and the mission they failed; in play a
    /// rescue mission's survivor died and nobody said a word.
    /// </summary>
    internal static partial class MedBrief
    {
        private static readonly Dictionary<Character, string> lastText = new Dictionary<Character, string>();
        /// <summary>The hurt passengers and dwellers: who they were ("乘客") and their state, as last seen alive.</summary>
        private static readonly Dictionary<Character, (string Kind, string State, string Mission)> outsiders = new Dictionary<Character, (string, string, string)>();
        private static double lastDeath = double.NegativeInfinity;
        /// <summary>No all-clear this long after a death.</summary>
        internal const double DeathQuiet = 180.0;

        private static void ResetDeaths()
        {
            lastText.Clear();
            outsiders.Clear();
            lastDeath = double.NegativeInfinity;
        }

        /// <summary>The all-clear may be said (pure): not right after someone died. Checked by cwp:selftest.</summary>
        internal static bool AllClearAllowed(double sinceDeath) => sinceDeath >= DeathQuiet;

        /// <summary>Remembers what each patient had, and reports the ones who died since the last look.</summary>
        private static void Deaths(Character medic, List<Entry> patients, double now)
        {
            foreach (var gone in lastText.Keys.Where(c => c.IsDead || c.Removed).ToList())
            {
                string had = lastText[gone];
                lastText.Remove(gone);
                if (!gone.IsDead) { continue; }
                lastDeath = now;
                string cause = gone.CauseOfDeath?.Affliction?.Name.Value;
                string shot = InjuryLog.WhoHit(gone, 120.0);
                string text = $"醫療回報：{gone.DisplayName} 死亡{(string.IsNullOrEmpty(cause) ? "" : $"（{cause}）")}{(shot != null ? $"，{shot}" : "")}。最後的狀況：{had}";
                if (text.Length > LineLimit) { text = text.Substring(0, LineLimit - 1) + "…"; }
                Log.Problem(LogArea.Medical, $"[CWP 醫療回報] {medic.Name}：{text}", Color.OrangeRed);
                Speech.Say(medic, Talk.Alert, Topic.Medic, text, $"cwpmeddeath{gone.ID}", 5f, crew: true);
            }
            foreach (var e in patients) { lastText[e.Patient] = e.Text; }
            if (lastText.Count > 64) { foreach (var c in lastText.Keys.Where(c => !patients.Any(e => e.Patient == c)).ToList()) { lastText.Remove(c); } }
            if (Settings.Outsiders) { OutsiderDeaths(medic, now); }
        }

        /// <summary>The passengers' and dwellers' deaths since the last look (they aren't in the crew report).</summary>
        private static void OutsiderDeaths(Character medic, double now)
        {
            foreach (var gone in outsiders.Keys.Where(c => c.IsDead || c.Removed).ToList())
            {
                var (kind, had, mission) = outsiders[gone];
                outsiders.Remove(gone);
                if (!gone.IsDead) { continue; }
                lastDeath = now;
                string cause = gone.CauseOfDeath?.Affliction?.Name.Value;
                string text = $"醫療回報：{kind}{gone.DisplayName} 死亡{(string.IsNullOrEmpty(cause) ? "" : $"（{cause}）")}。最後的狀況：{had}；最後一分鐘：{Resuscitation.CareText(gone, 60.0)}" +
                    $"{(mission != null ? $"；任務「{mission}」要救的人" : "")}";
                if (text.Length > LineLimit) { text = text.Substring(0, LineLimit - 1) + "…"; }
                Log.Problem(LogArea.Medical, $"[CWP 醫療回報] {medic.Name}：{text}", Color.OrangeRed);
                Speech.Say(medic, Talk.Alert, Topic.Medic, text, $"cwpmeddeath{gone.ID}", 5f, crew: true);
            }
            foreach (var c in Character.CharacterList)
            {
                if (c.Removed || c.IsDead || !global::CrewWorkPriorities.Patients.Outsider(c) || !Passengers.Hurt(c)) { continue; }
                float vitality = AIObjectiveRescueAll.GetVitalityFactor(c);
                string state = (c.IsIncapacitated ? "倒地" : $"生命 {vitality:0}%") + (Triage.SignsText(c) is string signs ? $"（{signs}）" : "");
                outsiders[c] = (global::CrewWorkPriorities.Patients.KindName(global::CrewWorkPriorities.Patients.KindOf(c)), state, global::CrewWorkPriorities.Patients.MissionOf(c));
            }
        }
    }
}
