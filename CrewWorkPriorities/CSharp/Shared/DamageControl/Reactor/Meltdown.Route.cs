using Barotrauma;
using FarseerPhysics;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The way out of a blast when fire is in the way (live run 128: the only way out of the engine room went up through
    /// the burning reactor room; the bots climbed into the flames, were taken back down by the fire escape, and climbed up
    /// again, burned to a third). Rooms whose every way out of the blast leads through fire are known while a meltdown
    /// runs (<see cref="Trapped(Hull)"/>): their bots leave while the way is still passable, and the fire escape doesn't
    /// take bots into them when there is another room. The way itself (<see cref="Route"/>): fire-free first, then out of
    /// the blast's reach in a room partly inside it, then through the flames (as they will be when the bot gets there)
    /// only while it holds out for the crossing with the escape margin and a second more to spare, else wait at the
    /// farthest fire-free spot (<see cref="Choose"/>). A spot out of the blast's reach in a room that leads on only through
    /// rooms wholly inside it (<see cref="Pocketed"/>) is the last of these for a bot without a suit: live run 135, the
    /// engine bay behind K-01's reactor room, breached by the blast, its only way out through the burning, flooding
    /// reactor room; the bot waiting there survived the blast and was crushed 9 s later.
    /// </summary>
    internal static partial class Meltdown
    {
        /// <summary>A spot counts as out of the blast this far past its reach (half a body).</summary>
        internal const float BodySlack = 40f;
        private const float ClimbWeight = 3f;
        /// <summary>A px in the flames' reach weighs this many px walked when finding the way through them.</summary>
        private const float FireWeight = 2f;
        private const float WallGap = 30f;
        /// <summary>
        /// A crossing is planned only with this much more than the escape margin to spare: the way out of the flames turns a
        /// bot round once it holds out for less than the margin, and the burn measured in the flames can be worse than the
        /// estimate (review: planned at exactly the margin, it could be turned round halfway).
        /// </summary>
        internal const float CrossSlack = 1f;

        private static readonly HashSet<Hull> trapped = new HashSet<Hull>();

        /// <summary>A room within a running meltdown's blast whose every way out of it leads through fire (refreshed twice a second).</summary>
        internal static bool Trapped(Hull h) => h != null && trapped.Contains(h);

        /// <summary>Seconds until this reactor's run-up ends in the blast (infinite: none running).</summary>
        internal static float SecondsLeft(Item reactor) =>
            reactor != null && runs.TryGetValue(reactor, out var run) ? run.Left - (float)(Timing.TotalTime - run.At) : float.PositiveInfinity;

        /// <summary>Some running meltdown's blast and margin cover the bot.</summary>
        internal static bool Covers(Character c)
        {
            if (!On || c == null || runs.Count == 0) { return false; }
            foreach (var item in runs.Keys)
            {
                if (c.Submarine == item.Submarine && Vector2.Distance(c.WorldPosition, item.WorldPosition) < BlastRange(item.Prefab) + Settings.Margin) { return true; }
            }
            return false;
        }

        private static readonly Dictionary<Hull, bool> burns = new Dictionary<Hull, bool>();
        private static double burnsAt = double.NegativeInfinity;

        /// <summary>Fire in the room, or flames next door reaching into it (worked out at most four times a second per room).</summary>
        internal static bool Burning(Hull h)
        {
            if (h == null) { return false; }
            double now = Timing.TotalTime;
            if (now - burnsAt > 0.25 || now < burnsAt)
            {
                burns.Clear();
                burnsAt = now;
            }
            if (!burns.TryGetValue(h, out bool burning)) { burns[h] = burning = h.FireSources.Count > 0 || FireSafety.ReachedFire(h) > 0f; }
            return burning;
        }

        /// <summary>The point on the room's floor farthest from the reactor.</summary>
        internal static Vector2 FarSpot(Hull h, Item reactor)
        {
            var r = h.WorldRect;
            float y = r.Y - r.Height + 60f;
            var left = new Vector2(r.X + WallGap, y);
            var right = new Vector2(r.Right - WallGap, y);
            return Vector2.DistanceSquared(left, reactor.WorldPosition) >= Vector2.DistanceSquared(right, reactor.WorldPosition) ? left : right;
        }

        /// <summary>Part of the room's floor is out of the blast's reach (by <see cref="BodySlack"/>).</summary>
        internal static bool Outside(Hull h, Item reactor) => Vector2.Distance(FarSpot(h, reactor), reactor.WorldPosition) >= BlastRange(reactor.Prefab) + BodySlack;

        /// <summary>Some part of the room is within the blast and its margin.</summary>
        private static bool Within(Hull h, Item reactor)
        {
            var r = h.WorldRect;
            var at = reactor.WorldPosition;
            var nearest = new Vector2(MathHelper.Clamp(at.X, r.X, r.Right), MathHelper.Clamp(at.Y, r.Y - r.Height, r.Y));
            return Vector2.Distance(nearest, at) < BlastRange(reactor.Prefab) + Settings.Margin;
        }

        /// <summary>
        /// The rooms that can still reach a safe one (no fire, beyond the blast or partly out of it) without passing a burning
        /// room (<paramref name="blocked"/>): a search from all the safe ones at once over the openings a body fits through.
        /// Checked by cwp:selftest on K-01's rooms.
        /// </summary>
        internal static bool[] Cut(int n, IList<(int A, int B)> edges, Func<int, bool> blocked, Func<int, bool> safe)
        {
            var reached = new bool[n];
            var next = new List<int>[n];
            for (int i = 0; i < n; i++) { next[i] = new List<int>(); }
            foreach (var (a, b) in edges)
            {
                if (a < 0 || b < 0 || a >= n || b >= n) { continue; }
                next[a].Add(b);
                next[b].Add(a);
            }
            var queue = new Queue<int>();
            for (int i = 0; i < n; i++)
            {
                if (!blocked(i) && safe(i))
                {
                    reached[i] = true;
                    queue.Enqueue(i);
                }
            }
            while (queue.Count > 0)
            {
                int i = queue.Dequeue();
                foreach (int j in next[i])
                {
                    if (reached[j] || blocked(j)) { continue; }
                    reached[j] = true;
                    queue.Enqueue(j);
                }
            }
            return reached;
        }

        /// <summary>
        /// Twice a second: for each running meltdown, the rooms within its blast from which a safe room is reached only
        /// through fire (and would be without it: a sub wholly inside the blast has no trap, only nowhere to go).
        /// </summary>
        private static void MapTraps()
        {
            trapped.Clear();
            if (!On || !FireSafety.On || runs.Count == 0) { return; }
            float minGap = 0f;
            foreach (var c in Character.CharacterList)
            {
                if (c.IsBot && !c.IsDead && c.AIController != null && Config.IsManagedBot(c)) { minGap = Math.Max(minGap, c.AIController.MinGapSize); }
            }
            foreach (var item in runs.Keys)
            {
                var hulls = Hull.HullList.Where(h => h.Submarine == item.Submarine).ToList();
                if (!hulls.Any(Burning)) { continue; }
                var edges = Edges(hulls, minGap);
                var burning = hulls.Select(Burning).ToArray();
                var safe = hulls.Select(h => Beyond(h, item) || Outside(h, item)).ToArray();
                var clear = Cut(hulls.Count, edges, i => burning[i], i => safe[i]);
                var anyway = Cut(hulls.Count, edges, i => false, i => safe[i]);
                for (int i = 0; i < hulls.Count; i++)
                {
                    if (!clear[i] && anyway[i] && !burning[i] && Within(hulls[i], item)) { trapped.Add(hulls[i]); }
                }
            }
        }

        /// <summary>How the bot gets out of the blast: not at all, to a room beyond it, to the part of a room out of its reach, through the flames, or waiting at the farthest fire-free spot.</summary>
        internal enum WayKind { None, Beyond, Outside, Cross, Shelter }

        /// <summary>The way out (<see cref="Route"/>): where to, the spot to stand on (Outside, Shelter), the walk, and the crossing.</summary>
        internal struct Way
        {
            public WayKind Kind;
            public Hull Room;
            public Vector2 Spot;
            public float Seconds, FireSeconds, Life;
            /// <summary>An Outside spot in a pocket behind the blast (<see cref="Pocketed"/>): taken only with no other way.</summary>
            public bool Pocket;
        }

        /// <summary>
        /// The way out: <see cref="Choose"/> on every room the bot reaches without fire (and, separately, through it),
        /// the crossing allowed only with <see cref="FireSafety.Settings.EscapeMargin"/> + <see cref="CrossSlack"/> to spare
        /// (no escape halfway through), and none at all while the fire escape has just turned it back from one
        /// (<paramref name="refused"/>: the log says 10 s, so it is). <paramref name="keep"/>: the room it went for, kept
        /// while that is as good a way (the same tier of <see cref="Choose"/>). <paramref name="left"/>: seconds to the blast.
        /// For a bot the pressure would crush, a spot in a pocket behind the blast comes after all of these, the crossing
        /// too (<see cref="Pocketed"/>); one already standing out of the blast's reach with nothing better stays there.
        /// </summary>
        internal static Way Route(Character c, Item reactor, ICollection<Hull> avoid, Hull keep, float left, bool refused)
        {
            var none = new Way { Kind = WayKind.None };
            if (c.CurrentHull == null || reactor == null) { return none; }
            float speed = c.AnimController.GetCurrentSpeed(useMaxSpeed: true);
            var free = Paths(c, fireFree: true);
            var any = Paths(c, fireFree: false);
            var rooms = new List<(Hull Room, WayKind Kind, Vector2 Spot, float Cost, float Fire, float Life)>();
            var pockets = new List<(Hull Room, Vector2 Spot, float Cost)>();
            HashSet<Hull> behind = null;
            bool crushable = c.NeedsAir && !c.IsImmuneToPressure && !c.IsProtectedFromPressure && !HumanAIController.HasDivingSuit(c, 0f, requireOxygenTank: false);
            // The burn forecast once per burn strength (Triage's forecast isn't free).
            var lives = new Dictionary<float, float>();
            float Life(float burn) => burn <= 0f ? float.PositiveInfinity : lives.TryGetValue(burn, out float known) ? known
                : lives[burn] = FireSafety.SecondsToDown(c, burn * FireSafety.BurnFactor(c), measured: FireSafety.Exposed(c));
            foreach (var (paths, fireFree) in new[] { (free, true), (any, false) })
            {
                foreach (var pair in paths)
                {
                    var h = pair.Key;
                    var (cost, firePx, burn, at) = pair.Value;
                    if ((!fireFree && firePx <= 0f) || !AIObjectiveLeaveBlast.Fits(c, h, avoid)) { continue; }
                    bool beyond = Beyond(h, reactor);
                    if (!beyond && !Outside(h, reactor)) { continue; }
                    var spot = beyond ? h.WorldPosition : FarSpot(h, reactor);
                    float walk = cost + Math.Abs(spot.X - at.X) + ClimbWeight * Math.Abs(spot.Y - at.Y);
                    if (!beyond && crushable && (behind ??= Pockets(reactor, FireSafety.MinGap(c))).Contains(h))
                    {
                        if (fireFree) { pockets.Add((h, spot, walk)); }
                        continue;
                    }
                    rooms.Add((h, beyond ? WayKind.Beyond : WayKind.Outside, spot, walk, fireFree ? 0f : ToSeconds(firePx, speed), fireFree ? float.PositiveInfinity : Life(burn)));
                }
            }
            var options = rooms.Select(r => (r.Cost, r.Fire, r.Life, Beyond: r.Kind == WayKind.Beyond, InTime: FireSafety.SecondsOut(r.Cost, speed) * LeadFactor <= left)).ToList();
            float margin = refused ? float.PositiveInfinity : FireSafety.Settings.EscapeMargin + CrossSlack;
            // Keep the room it goes for while that is as good a way (a plan every half second doesn't send it back and forth).
            int pick = Choose(options, margin, keep == null ? -1 : rooms.FindIndex(r => r.Room == keep));
            // Out of the blast's reach already and clear of the flames: only a fire-free way farther out is worth leaving for.
            bool outNow = OutOfReach(c.WorldPosition, reactor) && !FireSafety.InDanger(c.WorldPosition, 0f, c.CurrentHull);
            if (pick >= 0 && !(outNow && Tier(options[pick], margin) > 2))
            {
                var r = rooms[pick];
                return new Way { Kind = r.Fire > 0f ? WayKind.Cross : r.Kind, Room = r.Room, Spot = r.Spot, Seconds = FireSafety.SecondsOut(r.Cost, speed), FireSeconds = r.Fire, Life = r.Life };
            }
            if (outNow) { return new Way { Kind = WayKind.Outside, Room = c.CurrentHull, Spot = c.WorldPosition }; }
            // Only a pocket behind the blast is left: out of the blast first, whatever comes after it.
            if (pockets.Count > 0)
            {
                int at = keep == null ? -1 : pockets.FindIndex(p => p.Room == keep);
                if (at < 0) { at = Enumerable.Range(0, pockets.Count).OrderBy(i => pockets[i].Cost).First(); }
                return new Way { Kind = WayKind.Outside, Room = pockets[at].Room, Spot = pockets[at].Spot, Seconds = FireSafety.SecondsOut(pockets[at].Cost, speed), Pocket = true };
            }
            // Its own room burns elsewhere now (the fire came in behind it): on to its end out of the blast while the floor is clear.
            if (OwnEnd(c, reactor, speed) is Vector2 end)
            {
                return new Way { Kind = WayKind.Outside, Room = c.CurrentHull, Spot = end, Seconds = FireSafety.SecondsOut(Math.Abs(end.X - c.WorldPosition.X), speed) };
            }
            // Nowhere out without too much fire: the fire-free spot farthest from the reactor, if farther than where it is.
            Hull far = null;
            float farDistance = -1f, farCost = 0f;
            foreach (var pair in free)
            {
                if (!AIObjectiveLeaveBlast.Fits(c, pair.Key, avoid)) { continue; }
                float d = Vector2.Distance(FarSpot(pair.Key, reactor), reactor.WorldPosition);
                if (d <= farDistance) { continue; }
                far = pair.Key;
                farDistance = d;
                farCost = pair.Value.Cost;
            }
            if (far == null || !AIObjectiveLeaveBlast.Farther(false, farDistance, Vector2.Distance(c.WorldPosition, reactor.WorldPosition) + 20f)) { return none; }
            return new Way { Kind = WayKind.Shelter, Room = far, Spot = FarSpot(far, reactor), Seconds = FireSafety.SecondsOut(farCost, speed) };
        }

        private static float ToSeconds(float px, float speed) => ConvertUnits.ToSimUnits(Math.Max(0f, px)) / Math.Max(0.5f, speed);


        /// <summary>
        /// The tier of a way out (<see cref="Choose"/>): 1 a room beyond the blast reached without fire in time (the walk ×
        /// 1.5 before the blast), 2 a room partly out of its reach without fire, 3 one beyond it without fire, late, 4 through
        /// the flames to either while the bot holds out for the crossing with <paramref name="margin"/> to spare; 0 none.
        /// </summary>
        internal static int Tier((float Cost, float Fire, float Life, bool Beyond, bool InTime) o, float margin) =>
            o.Fire <= 0f ? (o.Beyond ? (o.InTime ? 1 : 3) : 2) : o.Life - o.Fire >= margin ? 4 : 0;

        /// <summary>
        /// The way out of the blast, by <see cref="Tier"/>: the best tier, each the shortest walk (through the flames: the
        /// least fire first). <paramref name="keep"/>: the way it already goes, kept while it is in the same tier (review:
        /// a late room beyond the blast was kept over a spot out of its reach it could still get to). -1: none (wait at the
        /// farthest fire-free spot). Checked by cwp:selftest.
        /// </summary>
        internal static int Choose(IList<(float Cost, float Fire, float Life, bool Beyond, bool InTime)> options, float margin, int keep = -1)
        {
            int Best(Func<(float Cost, float Fire, float Life, bool Beyond, bool InTime), bool> ok, bool leastFire)
            {
                int best = -1;
                for (int i = 0; i < options.Count; i++)
                {
                    var o = options[i];
                    if (!ok(o)) { continue; }
                    if (best < 0 || (leastFire && o.Fire < options[best].Fire - 0.05f) ||
                        ((!leastFire || Math.Abs(o.Fire - options[best].Fire) <= 0.05f) && o.Cost < options[best].Cost)) { best = i; }
                }
                return best;
            }
            int pick = -1;
            for (int tier = 1; tier <= 4 && pick < 0; tier++) { pick = Best(o => Tier(o, margin) == tier, tier == 4); }
            if (pick >= 0 && keep >= 0 && keep < options.Count && Tier(options[keep], margin) == Tier(options[pick], margin)) { pick = keep; }
            return pick;
        }

        /// <summary>
        /// Every room the bot reaches (Dijkstra; climbing weighs <see cref="ClimbWeight"/>), through openings its body gets
        /// through: with <paramref name="fireFree"/> never into a burning room nor through an opening in the flames' reach;
        /// else through them, the px inside their reach weighing <see cref="FireWeight"/> more, counted (FirePx: a climb
        /// through them as slow as any climb) with the strongest burn on the way. The flames are taken as they will be when
        /// the bot gets to each room (FireSafety.ZonesLater: live run 128, 199 px grew to 315 px on the way).
        /// </summary>
        private static Dictionary<Hull, (float Cost, float FirePx, float Burn, Vector2 At)> Paths(Character c, bool fireFree)
        {
            var start = c.CurrentHull;
            float minGap = FireSafety.MinGap(c);
            float speed = c.AnimController.GetCurrentSpeed(useMaxSpeed: true);
            var way = new Dictionary<Hull, (float Cost, float FirePx, float Burn, Vector2 At)> { [start] = (0f, 0f, 0f, c.WorldPosition) };
            var weight = new Dictionary<Hull, float> { [start] = 0f };
            var open = new List<Hull> { start };
            var done = new HashSet<Hull>();
            var strip = new List<Hull>();
            var zones = new List<(float Lo, float Hi, float Left, float Right, FireSource Fire)>();
            while (open.Count > 0)
            {
                var hull = open[0];
                foreach (var h in open) { if (weight[h] < weight[hull]) { hull = h; } }
                open.Remove(hull);
                done.Add(hull);
                var (cost, firePx, burn, at) = way[hull];
                bool burns = Burning(hull);
                float ahead = Math.Min(ToSeconds(cost, speed), 30f);
                if (burns)
                {
                    FireSafety.Strip(hull, strip, out _, out _);
                    FireSafety.ZonesLater(strip, 0f, ahead, zones);
                }
                else { zones.Clear(); }
                float burnHere = zones.Sum(z => FireSafety.FlameBurn(z.Right - z.Left));
                foreach (var gap in hull.ConnectedGaps)
                {
                    if (!FireSafety.Passes(gap, minGap)) { continue; }
                    var door = gap.WorldPosition;
                    float step = Math.Abs(door.X - at.X) + ClimbWeight * Math.Abs(door.Y - at.Y);
                    float fire = burns ? FireSafety.InReach(at.X, door.X, zones) : 0f;
                    float burnDoor = burnHere;
                    // A hatch under the flames: climbing through it is in them (K-01's engine room hatch into the reactor room).
                    if (!gap.IsHorizontal && (FireSafety.InDanger(door, 0f) || FireSafety.InReachLater(door, null, 0f, ahead)))
                    {
                        fire += ClimbWeight * Math.Abs(door.Y - at.Y) + 50f;
                        burnDoor = Math.Max(burnDoor, FireSafety.BurnLater(door, start.Submarine, ahead));
                    }
                    foreach (var entity in gap.linkedTo)
                    {
                        if (entity is not Hull other || other == hull || done.Contains(other) || other.Submarine != start.Submarine) { continue; }
                        if (fireFree && (fire > 0f || Burning(other))) { continue; }
                        float next = weight[hull] + step + FireWeight * fire;
                        if (weight.TryGetValue(other, out float known) && known <= next) { continue; }
                        weight[other] = next;
                        way[other] = (cost + step, firePx + fire, fire > 0f ? Math.Max(burn, Math.Max(burnDoor, 1f)) : burn, door);
                        if (!open.Contains(other)) { open.Add(other); }
                    }
                }
            }
            return way;
        }
    }
}
