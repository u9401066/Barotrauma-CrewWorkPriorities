// 2.26.0: a diagnosis, once a round. On two evenings the same two inner walls had holes that nobody closed; whether vanilla finds
// them too small to bother (Ref: AIObjectiveFixLeaks.GetLeakSeverity, 1 to 10 by the wall's size times how open the hole is; the loop
// does nothing under a sum of 1) could not be read in the log. This line gives the numbers.
using Barotrauma;
using Microsoft.Xna.Framework;
using System.Globalization;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>The holes between two rooms, for the log: how open they are and what vanilla's repair thinks of them.</summary>
    internal static partial class DamageControl
    {
        /// <summary>Seconds into the round the line is written (the crew has settled, the first repairs are done).</summary>
        private const double InnerHolesAt = 60.0;
        /// <summary>Holes named in the line at most, the worst first.</summary>
        private const int InnerHolesNamed = 6;
        /// <summary>The line was written, or there was nothing to write.</summary>
        private static ref bool innerHolesSaid => ref Mine.innerHolesSaid;

        /// <summary>Once a round: the holes in our sub's inner walls (none: no line). Read-only: nobody is sent, nobody is told.</summary>
        private static void SayInnerHoles(double now)
        {
            if (innerHolesSaid || !Config.IsAuthority || now - WorldState.RoundStart < InnerHolesAt) { return; }
            innerHolesSaid = true;
            var holes = Gap.GapList.Where(g => g.IsRoomToRoom && ShipFacts.IsLeak(g)).OrderByDescending(AIObjectiveFixLeaks.GetLeakSeverity).ToList();
            if (holes.Count == 0) { return; }
            Log.Detail(LogArea.Damage, $"[CWP 損管] 內牆破洞 {holes.Count} 處：{string.Join("、", holes.Take(InnerHolesNamed).Select(InnerHole))}（原版評分合計不到 1 就沒人補）", Color.LightGray);
        }

        /// <summary>One hole: its two rooms, how open it is, vanilla's rating, and whether the crew knows of it.</summary>
        private static string InnerHole(Gap gap)
        {
            string rooms = string.Join("／", gap.linkedTo.OfType<Hull>().Select(Awareness.RoomName));
            string known = Awareness.Known(Awareness.Kind.Breach, gap) ? "" : "，沒人發現";
            return string.Format(CultureInfo.InvariantCulture, "{0} 開 {1:0.00}（原版評 {2:0.0}{3}）", rooms, gap.Open, AIObjectiveFixLeaks.GetLeakSeverity(gap), known);
        }
    }
}
