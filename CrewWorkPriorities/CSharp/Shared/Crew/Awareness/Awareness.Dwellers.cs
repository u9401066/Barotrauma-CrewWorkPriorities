using Barotrauma;
using Microsoft.Xna.Framework;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Dwellers as eyes (2.20.6). Our station has few detectors (Milda: none for smoke), and its own people, Home &amp;
    /// Harbor's dwellers, are not crew: what only they see would stay unknown until a crew member walks by. While the
    /// station is home, a dweller who sees a fire, a breach, someone down or (2.23.0) an intruder in its own room tells the nearest crew member
    /// at home (one with a working headset first), who then reports it like any finder: over the radio and with the
    /// vanilla report. Home &amp; Harbor takes the headset off its dwellers and puts them on another team, so they can't
    /// call it in themselves; this stands in for the station's own word of mouth. Dwellers never become knowers: the crew
    /// knows only once one of them was told.
    /// </summary>
    internal static partial class Awareness
    {
        /// <summary>How the crew member told by a dweller learned it (in the console's "感知" lines).</summary>
        private const string DwellerHow = "居民通報";

        private static List<Character> dwellers => Mine.dwellers;
        /// <summary>How often this round a dweller told the crew something nobody knew (cwp_status).</summary>
        private static ref int dwellerReports => ref Mine.dwellerReports;

        /// <summary>The dwellers who can look and talk, only while the station is home (the events there exist only then).</summary>
        private static void GatherDwellers()
        {
            dwellers.Clear();
            var station = HomeScope.Station;
            if (station == null || !HomeScope.IsHome(station)) { return; }
            foreach (var c in Character.CharacterList)
            {
                if (HomeScope.IsDweller(c) && !c.IsUnconscious && !c.IsIncapacitated && c.CurrentHull != null && c.SpeechImpediment < 100f) { dwellers.Add(c); }
            }
        }

        /// <summary>
        /// The kinds a dweller reports: what anyone sees in a room (not a worn device, not an overheating reactor). 2.23.0
        /// (&lt;HomeFixes stationdefence&gt;): an intruder too; before, one that only dwellers had met was unknown to the crew.
        /// </summary>
        private static bool Witnessed(Kind kind) => kind == Kind.Fire || kind == Kind.Breach || kind == Kind.Patient ||
            (kind == Kind.Intruder && Fixes.HomeStationDefence.On);

        /// <summary>After the crew looked around: what a dweller sees in its own room that no crew member knows yet, it tells one.</summary>
        private static void Witness()
        {
            foreach (var dweller in dwellers)
            {
                var room = dweller.CurrentHull;
                foreach (var e in events.Values)
                {
                    if (!Witnessed(e.Kind) || e.Knowers.Count > 0 || e.Target == dweller) { continue; }
                    bool here = e.Target is Gap gap ? gap.linkedTo.Contains(room) : e.Hull == room;
                    if (!here || Listener(dweller) is not Character told) { continue; }
                    e.Knowers.Add(told);
                    finders.Add((told, e, DwellerHow));
                    dwellerReports++;
                    Log.Line($"[CWP] 感知：居民 {dweller.Name} 看到{Describe(e)} → 告訴 {told.Name}", Color.LightBlue);
                }
            }
        }

        /// <summary>The crew member a dweller tells: at home, one with a working headset first, then the nearest.</summary>
        private static Character Listener(Character dweller)
        {
            Character best = null;
            bool bestRadio = false;
            float bestDistance = float.MaxValue;
            foreach (var c in crew)
            {
                if (!HomeScope.IsAtHome(c)) { continue; }
                bool radio = radioOut.ContainsKey(c);
                float distance = Vector2.DistanceSquared(c.WorldPosition, dweller.WorldPosition);
                if (best != null && (bestRadio && !radio || (bestRadio == radio && distance >= bestDistance))) { continue; }
                (best, bestRadio, bestDistance) = (c, radio, distance);
            }
            return best;
        }

        /// <summary>cwp_status: the dwellers' reports, when there were any.</summary>
        private static string DwellerSummary() => dwellerReports > 0 ? $"；居民通報 {dwellerReports} 次" : "";
    }
}
