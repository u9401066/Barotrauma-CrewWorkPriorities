// 2.22.9 K3 (SPEC-2.22.9 §10.3 留船 (b)): the keepaboard shortfall watch of the water way (Boarding.WaterWay.cs counts the
// spare hands; this file says whether someone more was sent out while the ship was already short). Split from
// Boarding.WaterWay.cs at 2.22.9 recheck 2 (r2a-7, the 400-line rule). Read-only for the live check.

namespace CrewWorkPriorities
{
    /// <summary>The Boarding kind's water cells: the keepaboard shortfall watch.</summary>
    internal static partial class Boarding
    {
        /// <summary>The water publisher's keepaboard shortfall watch (留船 (b)).</summary>
        internal static partial class Water
        {
            /// <summary>The fewest leaving from aboard since the spare hands went below zero (-1: not short now).</summary>
            private static ref int leavingWhileShort => ref Mine.leavingWhileShort;
            /// <summary>2.22.9 review (experience-10): someone more was sent out while the ship was already short (null: never this round).</summary>
            private static ref string sentWhileShort => ref Mine.sentWhileShort;
            /// <summary>2.22.9 recheck 2 (r2a-7): game seconds the current shortfall was first counted (NaN: not short now).</summary>
            private static ref double shortSince => ref Mine.shortSince;

            /// <summary>
            /// 2.22.9 K3 (SPEC-2.22.9 §10.3 留船 (b), for the live check): null while fine; else the words. Broken when someone
            /// is leaving from aboard (a water holder or a sortie still at home) and fewer than &lt;Escort keepaboard&gt; able crew
            /// stay (players counted), and the 2.22.9 review (experience-10) adds: someone more was sent after the ship was short
            /// (<see cref="WatchShort"/>); latched for the round.
            /// </summary>
            internal static string KeepAboardBroken()
            {
                SpareHands();
                return sentWhileShort;
            }

            /// <summary>
            /// 2.22.9 review (experience-10): a shortfall alone is not CWP's doing (a player dives out, a bot goes down after a
            /// correct grant); 留船 (b) fails only when the number leaving from aboard rose while the ship was already short,
            /// that is, a grant or sortie was made after the drop. Counted from the fewest leaving since the shortfall began.
            /// 2.22.9 recheck 2 (r2a-7): only a new departure counts: the latest grant or sortie start among those leaving
            /// (<paramref name="latest"/>) is at or after the shortfall began; a holder or sortie stepping back aboard (granted
            /// or sent before it) raises the count without anyone being sent.
            /// </summary>
            private static void WatchShort(int leaving, double latest, double now)
            {
                if (spare >= 0)
                {
                    leavingWhileShort = -1;
                    shortSince = double.NaN;
                    return;
                }
                if (double.IsNaN(shortSince)) { shortSince = now; }
                if (leavingWhileShort < 0 || leaving < leavingWhileShort) { leavingWhileShort = leaving; return; }
                if (leaving > leavingWhileShort)
                {
                    if (latest >= shortSince)
                    {
                        sentWhileShort = $"船上能行動 {aboard} 人、已經留不到 {Escort.Settings.KeepAboard} 人時，出艙途中又從 {leavingWhileShort} 人增加到 {leaving} 人";
                    }
                    leavingWhileShort = leaving;
                }
            }

            /// <summary>Round start: forgets the shortfall watch (<see cref="Reset"/> calls it).</summary>
            private static void ResetShort()
            {
                leavingWhileShort = -1;
                sentWhileShort = null;
                shortSince = double.NaN;
            }
        }
    }
}
