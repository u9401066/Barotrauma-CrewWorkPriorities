// 2.22.5 (K4, SPEC-2.22.5 §3.4): the upkeep round's side of recovery's survey (moved out of Upkeep.Round.cs in the
// 2.22.5 recheck 2 for the file-size rule): the rooms asked first, the early round they start, what the round saw.
using Barotrauma;
using Microsoft.Xna.Framework;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>The rooms recovery asks the upkeep round to see first.</summary>
    internal static partial class Upkeep
    {
        /// <summary>2.22.5 recheck 2: scratch, the bots free to walk a round when recovery asks.</summary>
        private static List<Character> askWalkers => Mine.askWalkers;

        /// <summary>
        /// 2.22.5 (K4, SPEC-2.22.5 §3.4, &lt;IncidentFixes survey&gt;): recovery's survey asks for an early upkeep round when calm
        /// (ShipMode Cruising or Docked, not Alert; without the live ship mode: upkeep's own quiet) with
        /// <paramref name="hulls"/> at the front of its rooms. A round under way takes them at once (walkable ones it already
        /// saw go back on it); otherwise those a free walker could walk into now wait for the next round, which starts early
        /// (2.22.5 recheck 2: the others are left for a later ask). Nothing here adds an objective (recovery asks from the
        /// phase-4 chain). False: none joined or to come (upkeep or its round off, not calm, or no engineer, mechanic
        /// or assistant free to walk into any of them now).
        /// </summary>
        internal static bool InsertFirst(List<Hull> hulls, string why)
        {
            if (!Settings.Enabled || !Settings.Round || hulls == null || hulls.Count == 0 || Submarine.MainSub == null) { return false; }
            if (!RoundCalm()) { return false; }
            double now = GameClock.Now;
            if (walk != null)
            {
                int added = 0;
                foreach (var h in hulls)
                {
                    if (h == null || h.Removed || RecentlySeen(h, now)) { continue; }
                    if (!walk.Due.Contains(h))
                    {
                        if (!WorldState.IsCrewSub(h.Submarine) || !Walkable(walk.Walker, h)) { continue; }
                        walk.Due.Add(h);
                    }
                    if (walk.First.Add(h)) { added++; }
                }
                // The next room is picked again with the asked ones first (the one under way is left as it is).
                if (added > 0) { Log($"保養巡檢第 {rounds} 輪：事故後先巡 {added} 間（{why}）", Color.LightBlue); }
                return true;
            }
            // 2.22.5 recheck 2 (r2a-2): only rooms a free walker could take now (TakeAsked's test) are kept for the next
            // round; a room still flooded, burning or seen a moment ago is not (it is asked again in 15 s), so the repeated
            // asks don't start one full early round after another that never goes there.
            FillWalkable();
            askWalkers.Clear();
            foreach (var c in Character.CharacterList)
            {
                if (MayWalk(c)) { askWalkers.Add(c); }
            }
            bool any = false;
            foreach (var h in hulls)
            {
                if (h == null) { continue; }
                if (h.Removed || RecentlySeen(h, now) || !WorldState.IsCrewSub(h.Submarine) || !AnyWalks(h))
                {
                    askedFirst.Remove(h);
                    continue;
                }
                if (!askedFirst.Contains(h)) { askedFirst.Add(h); }
                any = true;
            }
            askWalkers.Clear();
            if (!any) { return false; }
            askedAt = now;
            askedWhy = why;
            return true;
        }

        /// <summary>2.22.5 recheck 2: one of <see cref="askWalkers"/> could walk into <paramref name="h"/> now (<see cref="Walkable"/>).</summary>
        private static bool AnyWalks(Hull h)
        {
            foreach (var c in askWalkers)
            {
                if (Walkable(c, h)) { return true; }
            }
            return false;
        }

        /// <summary>
        /// 2.22.5 recheck 3 (r3a-3): who walks the round (<see cref="MayWalk"/>, the one whose last round is longest ago). While
        /// rooms asked first wait, only among the bots that could walk into one of them now
        /// (<see cref="WalksAsked"/>, per-bot hazards included), so an early round is not given to one kept out of them; none
        /// such: no early round (the regular one, when due, as before).
        /// </summary>
        private static Character PickWalker(double now)
        {
            FillWalkable();
            bool asked = askedFirst.Count > 0 && now - askedAt <= AskKeep;
            if (asked)
            {
                var first = Oldest(now, true);
                if (first != null || now - lastRoundStart < Settings.Interval) { return first; }
            }
            return Oldest(now, false);
        }

        /// <summary>The <see cref="MayWalk"/> bot whose last round is longest ago (then the lowest id); <paramref name="asked"/>: one that <see cref="WalksAsked"/>.</summary>
        private static Character Oldest(double now, bool asked)
        {
            Character best = null;
            double bestAt = 0;
            foreach (var c in Character.CharacterList)
            {
                if (!MayWalk(c) || (asked && !WalksAsked(c, now))) { continue; }
                double at = lastWalked.TryGetValue(c, out double w) ? w : double.NegativeInfinity;
                if (best != null && (at > bestAt || (at == bestAt && c.ID >= best.ID))) { continue; }
                best = c;
                bestAt = at;
            }
            return best;
        }

        /// <summary>2.22.5 recheck 3 (r3a-3): <paramref name="c"/> could walk into a room asked first now (<see cref="TakeAsked"/>'s test).</summary>
        private static bool WalksAsked(Character c, double now)
        {
            foreach (var h in askedFirst)
            {
                if (!h.Removed && !RecentlySeen(h, now) && WorldState.IsCrewSub(h.Submarine) && Walkable(c, h)) { return true; }
            }
            return false;
        }

        /// <summary>The rooms with a waypoint inside, listed once per round of the game (the first round or the first ask).</summary>
        private static void FillWalkable()
        {
            if (walkable.Count == 0) { foreach (var wp in WayPoint.WayPointList) { if (wp.CurrentHull != null) { walkable.Add(wp.CurrentHull); } } }
        }

        /// <summary>
        /// 2.22.5 review (survey-2): a room of the crew subs the round can ever walk into (Walkable's lasting tests: a waypoint
        /// inside, not a wet room such as a ballast tank, an airlock, a bilge or a docking port); recovery's Survey item waives any other.
        /// Ref R63: Hull.cs ForceAsWetRoom :336-341, IsWetRoom :345 @ v1.15.40.0.
        /// </summary>
        internal static bool Surveyable(Hull h)
        {
            if (h == null || h.Removed || h.IsWetRoom || !WorldState.IsCrewSub(h.Submarine)) { return false; }
            FillWalkable();
            return walkable.Contains(h);
        }

        /// <summary>
        /// Where a bot stands to look into a hull: there, with a waypoint inside; else the nearest one with a waypoint joined to it by
        /// gaps, one of the same room first; null: no way near. The slivers in a bow (up to four in a row) have none, and vanilla's
        /// go-to never ends in one: on 12-22 seven bots in turn stood 90 s each by the command room for one knock.
        /// </summary>
        internal static Hull Lookout(Hull h)
        {
            if (h == null || h.Removed) { return null; }
            FillWalkable();
            if (walkable.Contains(h)) { return h; }
            var seen = new List<Hull> { h };
            for (int ring = 0, at = 0; ring < LookoutRings; ring++)
            {
                Hull best = null;
                for (int end = seen.Count; at < end; at++)
                {
                    foreach (var next in seen[at].ConnectedGaps.SelectMany(g => g.linkedTo).OfType<Hull>())
                    {
                        if (seen.Contains(next)) { continue; }
                        seen.Add(next);
                        if (walkable.Contains(next) && (best == null || Far(next).CompareTo(Far(best)) < 0)) { best = next; }
                    }
                }
                if (best != null) { return best; }
            }
            return null;
            (bool OtherRoom, float Distance) Far(Hull o) => (o.RoomName != h.RoomName, Vector2.DistanceSquared(o.WorldPosition, h.WorldPosition));
        }

        /// <summary><see cref="Lookout"/> looks this many gaps away at most.</summary>
        private const int LookoutRings = 4;

        /// <summary>2.22.5 (K4, §3.4): the upkeep round visited <paramref name="hull"/> after <paramref name="since"/> (the Survey item's Done).</summary>
        internal static bool Visited(Hull hull, double since) => hull != null && visitedAt.TryGetValue(hull, out double at) && at >= since;

        /// <summary>2.22.5 (K4): the ship is calm for an early round: ShipMode Cruising or Docked when it is live, else upkeep's own quiet.</summary>
        private static bool RoundCalm() =>
            ShipMode.Live ? ShipMode.Mode == ShipModeState.Cruising || ShipMode.Mode == ShipModeState.Docked : Busy() == null;

        /// <summary>2.22.5 (K4): rooms recovery asked first wait (asked within the last minute) and the ship is calm: the next round starts now.</summary>
        private static bool EarlyRound(double now)
        {
            if (askedFirst.Count == 0) { return false; }
            if (now - askedAt > AskKeep)
            {
                askedFirst.Clear();
                return false;
            }
            return RoundCalm();
        }

        /// <summary>2.22.5 (K4): the round just started takes the rooms asked first (walkable ones not seen a moment ago); how many.</summary>
        private static int TakeAsked(Walk w, double now)
        {
            int n = 0;
            if (now - askedAt <= AskKeep)
            {
                foreach (var h in askedFirst)
                {
                    if (h.Removed || RecentlySeen(h, now)) { continue; }
                    if (!w.Due.Contains(h))
                    {
                        if (!WorldState.IsCrewSub(h.Submarine) || !Walkable(w.Walker, h)) { continue; }
                        w.Due.Add(h);
                    }
                    if (w.First.Add(h)) { n++; }
                }
            }
            askedFirst.Clear();
            return n;
        }

        /// <summary>2.22.5 (K4): the round saw this room within <see cref="SeenRecently"/> seconds.</summary>
        private static bool RecentlySeen(Hull h, double now) => visitedAt.TryGetValue(h, out double at) && now - at < SeenRecently;
    }
}
