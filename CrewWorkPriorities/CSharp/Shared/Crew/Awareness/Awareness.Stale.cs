using Barotrauma;
using Microsoft.Xna.Framework;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 2.21.1 (WP10, &lt;KnowingFixes stale stalehold&gt;): a room nobody has looked at for a minute keeps its last seen water and
    /// air for stalehold seconds (2.21.0 counted it dry and breathable at once: damage control's flooded count dropped and
    /// its base could start in a room last seen 80 % flooded), then is unknown. The lines say which rooms go by old values.
    /// </summary>
    internal static partial class Awareness
    {
        /// <summary>Water (%) worth a line when a room goes by its last value (a dry room held as dry says nothing new).</summary>
        private const float HeldWater = 5f;
        /// <summary>Oxygen (%) below which a room going by its last value is worth a line.</summary>
        private const float HeldAir = 30f;

        /// <summary>Per room, the sighting whose hold was written ("沿用最後水位").</summary>
        private static readonly Dictionary<Hull, double> heldNoted = new Dictionary<Hull, double>();
        /// <summary>Per room, the sighting whose expiry was written ("不知道").</summary>
        private static readonly Dictionary<Hull, double> unknownNoted = new Dictionary<Hull, double>();

        /// <summary>Forgets the stale-room lines (round start).</summary>
        private static void ResetStale()
        {
            heldNoted.Clear();
            unknownNoted.Clear();
        }

        /// <summary>
        /// Once a second (stale on): one line per room and sighting when its last values start to be held
        /// ("[CWP 損管] 壓載艙B 超過 60 秒沒人看，沿用最後水位 80%") and when they run out ("…水位不知道"), for the sub's dry
        /// rooms last seen with water or thin air.
        /// </summary>
        private static void NoteStale(double now)
        {
            if (!Fixes.Stale.On || !Config.IsAuthority) { return; }
            double kept = Kept;
            foreach (var pair in observed)
            {
                var hull = pair.Key;
                var o = pair.Value;
                double age = now - o.Time;
                if (age < ObservationTtl || (o.Water < HeldWater && o.Oxygen >= HeldAir) || hull.IsWetRoom || !WorldState.IsCrewSub(hull.Submarine)) { continue; }
                string air = o.Oxygen < HeldAir ? $"、氧氣 {o.Oxygen:0}%" : "";
                if (age < kept)
                {
                    if (heldNoted.TryGetValue(hull, out double at) && at == o.Time) { continue; }
                    heldNoted[hull] = o.Time;
                    Audit.Count(Audit.Mechanism.Dispatch, "沿用舊水位的房間");
                    DebugConsole.NewMessage($"[CWP 損管] {RoomName(hull)} 超過 {ObservationTtl:0} 秒沒人看，沿用最後水位 {o.Water:0}%{air}（最多再 {Fixes.StaleHold.Value:0} 秒）", Color.LightBlue);
                }
                else
                {
                    if (unknownNoted.TryGetValue(hull, out double at) && at == o.Time) { continue; }
                    unknownNoted[hull] = o.Time;
                    DebugConsole.NewMessage($"[CWP 損管] {RoomName(hull)} 超過 {kept:0} 秒沒人看，水位不知道（最後 {o.Water:0}%{air}；不當作乾的）", Color.LightBlue);
                }
            }
        }
    }
}
