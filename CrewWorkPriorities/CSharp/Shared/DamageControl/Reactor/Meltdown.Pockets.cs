using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The blast's surroundings as a graph of rooms: the pockets behind it (rooms that lead on only through rooms wholly
    /// inside it, live run 135), the end of a bot's own room once a fire has come into it, and the flames on the way to
    /// a room (the reactor's hand crossing them to controls that are clear, FireSafety).
    /// </summary>
    internal static partial class Meltdown
    {
        /// <summary>The openings between these rooms (of one sub) that a body of this size gets through, as pairs of their indices.</summary>
        private static List<(int, int)> Edges(List<Hull> hulls, float minGap)
        {
            var index = new Dictionary<Hull, int>();
            for (int i = 0; i < hulls.Count; i++) { index[hulls[i]] = i; }
            var edges = new List<(int, int)>();
            foreach (var gap in Gap.GapList)
            {
                if (hulls.Count == 0 || gap.Submarine != hulls[0].Submarine || !FireSafety.Passes(gap, minGap)) { continue; }
                var linked = gap.linkedTo.OfType<Hull>().Where(index.ContainsKey).ToList();
                if (linked.Count == 2) { edges.Add((index[linked[0]], index[linked[1]])); }
            }
            return edges;
        }

        /// <summary>
        /// The rooms not wholly inside the blast (<paramref name="inside"/>) from which a room beyond it
        /// (<paramref name="beyond"/>) is reached only through rooms wholly inside it: pockets behind the blast. The blast
        /// breaches what is inside it (reactor.xml: walls 300 at the reactor, less with the distance), so the way on from a
        /// pocket floods, and whoever waits there without a suit has nowhere to go. None when no room is beyond the blast
        /// (nothing to compare with). Checked by cwp:selftest on K-01's rooms.
        /// </summary>
        internal static bool[] Pocketed(int n, IList<(int A, int B)> edges, Func<int, bool> inside, Func<int, bool> beyond)
        {
            var pocket = new bool[n];
            var reached = Cut(n, edges, inside, beyond);
            if (!reached.Any(r => r)) { return pocket; }
            for (int i = 0; i < n; i++) { pocket[i] = !reached[i] && !inside(i); }
            return pocket;
        }

        /// <summary>The pockets behind this reactor's blast for a body of this size (<see cref="Pocketed"/>).</summary>
        private static HashSet<Hull> Pockets(Item reactor, float minGap)
        {
            var hulls = Hull.HullList.Where(h => h.Submarine == reactor.Submarine).ToList();
            var beyond = hulls.Select(h => Beyond(h, reactor)).ToArray();
            var inside = hulls.Select((h, i) => !beyond[i] && !Outside(h, reactor)).ToArray();
            var pocket = Pocketed(hulls.Count, Edges(hulls, minGap), i => inside[i], i => beyond[i]);
            return new HashSet<Hull>(hulls.Where((h, i) => pocket[i]));
        }

        /// <summary>The point is out of the blast's reach by half a body (<see cref="BodySlack"/>), as the spot of <see cref="Outside"/> is.</summary>
        internal static bool OutOfReach(Vector2 world, Item reactor) =>
            reactor == null || Vector2.Distance(world, reactor.WorldPosition) >= BlastRange(reactor.Prefab) + BodySlack;

        /// <summary>
        /// The end of the bot's own room out of the blast's reach, when that room no longer counts as one to wait in (a
        /// fire has come into it) and nothing else is left: still the place to go while the floor from the bot to it stays
        /// out of the flames' reach, as they will be when it gets there (null: no such end, or flames on the way). Live run
        /// 135 (blasttrap): a fire spread into the long corridor behind the bot, the plan became "nowhere farther", and it
        /// stopped 1.1 s short of the corridor's far end, 705 px from the reactor (the blast reaches 750).
        /// </summary>
        private static Vector2? OwnEnd(Character c, Item reactor, float speed)
        {
            var h = c.CurrentHull;
            if (h == null || c.IsClimbing || !Outside(h, reactor)) { return null; }
            var spot = FarSpot(h, reactor);
            var strip = new List<Hull>();
            var zones = new List<(float Lo, float Hi, float Left, float Right, FireSource Fire)>();
            FireSafety.Strip(h, strip, out _, out _);
            FireSafety.ZonesLater(strip, FireSafety.Settings.Standoff / 2f, FireSafety.SecondsOut(Math.Abs(spot.X - c.WorldPosition.X), speed), zones);
            return zones.Any(z => spot.X >= z.Lo && spot.X <= z.Hi) || FireSafety.InReach(c.WorldPosition.X, spot.X, zones) > 0f ? null : spot;
        }

        /// <summary>
        /// The flames on the bot's way to this room, as <see cref="Paths"/> finds it (through them, their reach weighing
        /// more): px of the way inside their reach, as they will be when it gets there, and the strongest burn on it
        /// (per second, whole body, before what the bot wears). False: no way, or none of it in the flames.
        /// </summary>
        internal static bool FireOnWay(Character c, Hull to, out float firePx, out float burn)
        {
            firePx = burn = 0f;
            if (c?.CurrentHull == null || to == null || !Paths(c, fireFree: false).TryGetValue(to, out var way)) { return false; }
            (firePx, burn) = (way.FirePx, way.Burn);
            return firePx > 0f;
        }
    }
}
