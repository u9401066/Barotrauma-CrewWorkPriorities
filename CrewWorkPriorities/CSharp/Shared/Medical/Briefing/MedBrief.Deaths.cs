using Barotrauma;
using Microsoft.Xna.Framework;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 死亡回報 (2.20.4). A patient of the report who dies is said so, with what they had last, and the "nobody is seriously
    /// ill" line stays unsaid for a while after: in play the report after a crewman died of brain damage was "目前沒有重傷病的人".
    /// </summary>
    internal static partial class MedBrief
    {
        private static readonly Dictionary<Character, string> lastText = new Dictionary<Character, string>();
        private static double lastDeath = double.NegativeInfinity;
        /// <summary>No all-clear this long after a death.</summary>
        internal const double DeathQuiet = 180.0;

        private static void ResetDeaths()
        {
            lastText.Clear();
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
                string text = $"醫療回報：{gone.DisplayName} 死亡{(string.IsNullOrEmpty(cause) ? "" : $"（{cause}）")}。最後的狀況：{had}";
                if (text.Length > LineLimit) { text = text.Substring(0, LineLimit - 1) + "…"; }
                DebugConsole.NewMessage($"[CWP 醫療回報] {medic.Name}：{text}", Color.OrangeRed);
                Speech.Say(medic, Talk.Alert, Topic.Medic, text, $"cwpmeddeath{gone.ID}", 5f, crew: true);
            }
            foreach (var e in patients) { lastText[e.Patient] = e.Text; }
            if (lastText.Count > 64) { foreach (var c in lastText.Keys.Where(c => !patients.Any(e => e.Patient == c)).ToList()) { lastText.Remove(c); } }
        }
    }
}
