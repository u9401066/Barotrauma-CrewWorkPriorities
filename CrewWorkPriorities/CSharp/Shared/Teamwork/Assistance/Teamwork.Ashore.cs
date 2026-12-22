// 2.25.2: a player (or a bot of ours) down inside a friendly outpost we are docked to. Nobody fetched him: the escorts and the water
// party count a friendly outpost as "not away" (<Escort outposts>), the first aid of both sides stays with its own team, and at home
// ends at our own docks. Now he is a Carry job like a downed crewmate at home, for whoever is ashore or aboard, and once he
// lies aboard the usual care takes over (bed, medic, operation).
// Nothing in the outpost is touched: the carrier takes no item, opens only doors that open for it (SelfRescue never cuts anything
// in an outpost), and holding one's own crewmate is no offence to anybody (vanilla's guards act on attacks and theft only). With
// someone hostile near him nobody is sent: bots start no fight in a town. Not covered: undocked from the outpost, no way there.
using Barotrauma;
using Microsoft.Xna.Framework;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>The downed in a friendly outpost, carried aboard (2.25.2, &lt;Teamwork ashore&gt;).</summary>
    internal static partial class Teamwork
    {
        /// <summary>Someone hostile this near (px) to the downed: nobody is sent.</summary>
        private const float AshoreHostile = 1500f;
        /// <summary>When the reason nobody goes was last written, per patient (s).</summary>
        private static readonly Dictionary<Character, double> ashoreNoted = new Dictionary<Character, double>();

        /// <summary>In a room of a friendly outpost that isn't ours, docked to our sub.</summary>
        internal static bool IsAshore(Character c) => Settings.Ashore && c?.CurrentHull?.Submarine is Submarine port &&
            HomeScope.PlaceOf(port) == HomePlace.Away && WorldState.IsFriendlyOutpost(port) && Submarine.MainSub is Submarine main && port.IsConnectedTo(main);

        /// <summary>The downed one ashore may be fetched now: the crew knows of him, and nobody hostile is near him (said in F3 when that holds it).</summary>
        private static bool MayFetchAshore(Character patient, double now)
        {
            if (!IsAshore(patient) || !Patients.IsCrew(patient) || !OutsideRescue.CrewKnows(patient)) { return false; }
            if (!OutsideRescue.NearestHostile(patient.WorldPosition, AshoreHostile, out var enemy, out float gap)) { return true; }
            if (!ashoreNoted.TryGetValue(patient, out double at) || now - at >= 30.0)
            {
                ashoreNoted[patient] = now;
                Log.Problem(LogArea.Medical, $"[CWP 協作] {patient.Name} 倒在據點裡，旁邊有敵人 {enemy.DisplayName}（{gap / 100f:0} 公尺）→ 先不派人去接（bot 不在據點裡開打）", Color.Orange);
            }
            return false;
        }

        /// <summary>Where aboard he is brought: the medbay, else the nearest settled room (null: no room aboard is safe).</summary>
        private static Hull AboardFrom(Character patient)
        {
            var medbay = Storage.MedicalHull(Submarine.MainSub?.WorldPosition ?? patient.WorldPosition);
            if (medbay != null && WorldState.IsCrewSub(medbay.Submarine) && Safe(medbay)) { return medbay; }
            return Hull.HullList.Where(h => WorldState.IsCrewSub(h.Submarine) && Safe(h) && OutsideRescue.Settled(h))
                .OrderBy(h => Vector2.DistanceSquared(h.WorldPosition, patient.WorldPosition)).FirstOrDefault();
        }
    }
}
