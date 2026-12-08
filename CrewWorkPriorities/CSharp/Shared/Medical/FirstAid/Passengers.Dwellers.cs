using Barotrauma;
using Microsoft.Xna.Framework;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>How much of the crew's care a Home &amp; Harbor dweller gets (&lt;Passengers dwellers&gt;), each including the ones before it.</summary>
    internal enum DwellerCare { None, Report, Air, Care }

    /// <summary>
    /// 居民照護 (2.20.6). Home &amp; Harbor's dwellers are the station's own people on another team (FriendlyNPC): vanilla's
    /// first aid never treats them and CWP never managed them, so one down in an airless corridor of our station was left
    /// there. Here they are looked after through the passengers' rules, not a rule set of their own: dwellers="report" makes
    /// a dweller down or hurt a patient the crew knows about and reports; "air" also brings them a mask and drags them to
    /// air (buddy aid, the first-aid drag), while our station counts for life support, and (2.20.7) gives them the
    /// life-saving care while their life is at stake (<see cref="Patients.AirLife"/>: down, out of breath, critical; in
    /// play David Ulrich died of brain damage in the station with nobody coming); "care" (the default since 2.20.7: the
    /// user found the own station looked after too little) also treats them like an escort passenger (looked over first,
    /// the crew's last doses kept until it is urgent), only while the station is home (joined). "none" leaves them to
    /// Home &amp; Harbor and doesn't count them as people for the air. They are never hands: never dispatched to work,
    /// never counted among the station's workers.
    /// </summary>
    internal static partial class Passengers
    {
        private static readonly Dictionary<Character, float> dwellerNoted = new Dictionary<Character, float>();

        /// <summary>&lt;Passengers dwellers&gt;: none, report, air or care (the default since 2.20.7, also for a word it doesn't know, with a warning).</summary>
        internal static DwellerCare ReadDwellers(SectionReader r) => r.Choice("dwellers", "care", "none", "report", "air", "care") switch
        {
            "none" => DwellerCare.None,
            "report" => DwellerCare.Report,
            "air" => DwellerCare.Air,
            _ => DwellerCare.Care
        };

        /// <summary>
        /// The care a dweller gets now (checked by cwp:selftest): none while it isn't one of our station's dwellers or the
        /// station doesn't count for life support; "care" only while the station is home (joined), else air; otherwise
        /// the setting.
        /// </summary>
        internal static DwellerCare Effective(DwellerCare setting, bool isDweller, bool stationLife, bool stationHome) =>
            !isDweller || !stationLife ? DwellerCare.None
            : setting == DwellerCare.Care && !stationHome ? DwellerCare.Air
            : setting;

        /// <summary>The care this character gets as a dweller of our station right now (None for anyone else).</summary>
        internal static DwellerCare DwellerMode(Character c) =>
            !Settings.Enabled || c == null ? DwellerCare.None
            : Effective(Settings.Dwellers, HomeScope.IsDweller(c), HomeScope.Station != null && HomeScope.IsLifeHome(HomeScope.Station),
                HomeScope.Station != null && HomeScope.IsHome(HomeScope.Station));

        /// <summary>Gets air from the crew when down or suffocating: an escort passenger, or a dweller with dwellers="air" or "care".</summary>
        internal static bool AirFor(Character c) => IsPassenger(c) || DwellerMode(c) >= DwellerCare.Air;

        /// <summary>Treated like a passenger (looked over, rationed): an escort passenger, or a dweller with dwellers="care" while the station is home.</summary>
        internal static bool IsCared(Character c) => IsPassenger(c) || DwellerMode(c) == DwellerCare.Care;

        /// <summary>A dweller the crew gets air to but doesn't treat routinely (dwellers="air"): no medicine unless their life is at stake (<see cref="TreatedNow"/>).</summary>
        internal static bool AirOnly(Character c) => DwellerMode(c) == DwellerCare.Air;

        /// <summary>
        /// Treated with medicine now: an escort passenger or a dweller under dwellers="care" (<see cref="IsCared"/>), or a
        /// dweller under dwellers="air" while their life is at stake (<see cref="Patients.AirLife"/>; &lt;Passengers airlife&gt;).
        /// </summary>
        internal static bool TreatedNow(Character c) => IsCared(c) || (Settings.AirLife && AirOnly(c) && Patients.AirLife(c));

        /// <summary>A dweller the crew knows about when down or hurt (a patient event, reported like a crewmate).</summary>
        internal static bool Reported(Character c) => DwellerMode(c) >= DwellerCare.Report;

        /// <summary>The dwellers of our station the crew looks after now (for the log and the status).</summary>
        internal static IEnumerable<Character> Dwellers() => Character.CharacterList.Where(Reported);

        /// <summary>From <see cref="Update"/>: a dweller who got hurt or went down is written to the console (as a passenger is).</summary>
        private static void NoteDwellers(double now)
        {
            foreach (var d in Dwellers())
            {
                if (!Track(d, now, dwellerNoted)) { continue; }
                float vitality = AIObjectiveRescueAll.GetVitalityFactor(d);
                string care = DwellerMode(d) switch { DwellerCare.Care => "會治療", DwellerCare.Air => TreatedNow(d) ? "只送空氣，但有生命危險：會救命" : "只送空氣", _ => "只回報" };
                DebugConsole.NewMessage($"[CWP 乘客] 居民 {d.Name} {State(d, vitality)} @ {Storage.HullName(d.CurrentHull)}（{care}）",
                    d.IsIncapacitated ? Color.Orange : Color.Yellow);
            }
        }

        /// <summary>cwp_status: the dwellers looked after and how.</summary>
        private static string DwellerSummary()
        {
            if (Settings.Dwellers == DwellerCare.None) { return "居民：不管（dwellers=none）"; }
            var list = Dwellers().ToList();
            string mode = Settings.Dwellers switch { DwellerCare.Care => "會治療", DwellerCare.Air => "倒地送空氣", _ => "只回報" };
            if (list.Count == 0) { return $"居民：{mode}（目前沒有）"; }
            return $"居民：{mode}，{list.Count} 位（" + string.Join("、", list.Take(4).Select(d => $"{d.Name} {(d.IsIncapacitated ? "倒地" : $"{AIObjectiveRescueAll.GetVitalityFactor(d):0}%")}")) + "）";
        }
    }
}
