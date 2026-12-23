// 2.26.0 (<SealGuard calmballast>): the quiet part of a fight. WorldState.InCombat lasts 30 s past the last target, and the guns track
// what swims far off: on 12-23 the holes in the docking port stayed open for a minute after the last crawler was dead, while seven bots
// had no job. Waiting is right when something is at the hole (12-09: seven bots were sent into a ballast tank with a creature in it, one
// died of it) and wrong when nothing is.
using Barotrauma;
using Barotrauma.Items.Components;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>One bot for one ballast tank or airlock while a fight goes on elsewhere.</summary>
    internal static partial class SealGuard
    {
        /// <summary>Nothing hostile was seen in the room or at its holes, and no hole was struck into it, for this long (seconds).</summary>
        private const double QuietAfter = 10.0;
        /// <summary>The welders free now before one is spared for a hole that only costs buoyancy.</summary>
        private const int SpareWelders = 2;
        /// <summary>
        /// A creature the crew knows of is at the hull within this (s, the guns' own estimate: one that isn't closing in counts at 1 m/s):
        /// nobody is sent in, and who is in there comes out at the second figure.
        /// </summary>
        private const float ComesWithin = 25f, OutWithin = 12f;

        /// <summary>
        /// The one room whose harmless holes are sealed although there is a fight (null: none; not asked with boarders aboard): the
        /// room undisturbed (<see cref="Undisturbed"/>), a welder who knows of the hole and has a way back out of there (<see cref="WayBack"/>), and another
        /// one free; and no known creature about to reach the hull (12-23: the boarding was over two seconds after the gunner had called a
        /// hammerhead at 74 m). The room that has its welder keeps him; else the one with the most holes.
        /// </summary>
        private static Room LullRoom(List<Character> welders, double now)
        {
            if (!Settings.CalmBallast) { return null; }
            Gunnery.MonsterLead(out float arrival);
            Room best = null;
            bool bestHas = false;
            foreach (var room in rooms.Values)
            {
                if (DamageControl.MeantDry(room.Hull) || !Undisturbed(room, now)) { continue; }
                // He isn't called back half done because the last other hand was needed elsewhere.
                bool has = allotted.ContainsValue(room);
                if (arrival < (has ? OutWithin : ComesWithin) || (!has && welders.Count < SpareWelders) || !welders.Any(w => Reaches(w, room) && WayBack(room, w))) { continue; }
                if (best != null && (bestHas != has ? bestHas : best.Gaps.Count != room.Gaps.Count ? best.Gaps.Count > room.Gaps.Count : best.Hull.ID < room.Hull.ID)) { continue; }
                best = room;
                bestHas = has;
            }
            return best;
        }

        /// <summary>No known hostile in the room, none outside at its holes and no new hole in it for <see cref="QuietAfter"/> seconds.</summary>
        private static bool Undisturbed(Room room, double now) =>
            now - room.InsideAt >= QuietAfter && now - room.OutsideAt >= QuietAfter && !DamageControl.BrokenLately(room.Hull, QuietAfter);

        /// <summary>
        /// From the room back to where the bot is now there is a way in the hull chart: no jammed door, none whose button is only on
        /// the other side, no fire the crew knows of (as for someone in a suit: the welder puts one on for the water). The room's own
        /// doors are asked here: the chart takes it that everyone can leave the room he is in, and a tank's hatch with its only
        /// button outside is the one that matters.
        /// </summary>
        private static bool WayBack(Room room, Character bot)
        {
            if (bot.CurrentHull == room.Hull) { return true; }
            foreach (var gap in room.Hull.ConnectedGaps)
            {
                if (!gap.IsRoomToRoom || !HullChart.Passable(gap) || (gap.ConnectedDoor is Door door && !HullChart.DoorSide(door, room.Hull))) { continue; }
                foreach (var linked in gap.linkedTo)
                {
                    if (linked is not Hull next || next == room.Hull) { continue; }
                    if (next == bot.CurrentHull || !float.IsInfinity(HullChart.Seconds(next.WorldPosition, bot.WorldPosition, suited: true))) { return true; }
                }
            }
            return false;
        }
    }
}
