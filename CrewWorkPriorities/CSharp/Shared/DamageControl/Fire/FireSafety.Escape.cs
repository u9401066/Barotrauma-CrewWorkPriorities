using Barotrauma;
using FarseerPhysics;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Fire safety: the floor around a fire (a room and the rooms on the same level through open doors), the flames'
    /// reach on it, the ways off it, and the way out of that reach (how the flames grow: FireSafety.Spread.cs). Vanilla's
    /// own escape steers away from a fire's left edge only (FindSafety.UpdateSimpleEscape), so a bot right of that edge
    /// runs through the whole fire.
    /// </summary>
    internal static partial class FireSafety
    {
        private const float WallGap = 30f;
        private const float ScanStep = 10f;
        /// <summary>Rooms whose floors are this close count as one level.</summary>
        private const float SameLevel = 40f;
        /// <summary>An escape spot with no way off the floor on its side counts this much (px) farther than it is.</summary>
        private const float DeadEnd = 400f;
        /// <summary>
        /// A px walked inside a flame's reach on the way out weighs this many px walked clear of it. Walking through a
        /// flame is allowed: it burns no more than standing anywhere else in its reach (FireSource.DamageCharacters), and
        /// a bot between two flames had no way out at all and stood in them (live run 127).
        /// </summary>
        private const float InReachWeight = 3f;
        /// <summary>Climbing a px weighs this many px walked (the way to a room through a hatch).</summary>
        private const float ClimbWeight = 3f;
        /// <summary>An escape spot stays clear this long beyond the wait before going back in (the plan is redone every half second).</summary>
        private const float PlanSlack = 1f;

        /// <summary>
        /// The floor a bot can walk without climbing: the room, plus the rooms on its level through open doors. Vanilla's
        /// IsHorizontal is true for the openings between rooms side by side (doors: Gap.AutoOrient, taller than wide); the
        /// others are hatches.
        /// </summary>
        internal static void Strip(Hull hull, List<Hull> rooms, out float left, out float right)
        {
            rooms.Clear();
            rooms.Add(hull);
            left = hull.WorldRect.X;
            right = hull.WorldRect.Right;
            float floor = hull.WorldRect.Y - hull.WorldRect.Height;
            foreach (var gap in hull.ConnectedGaps)
            {
                if (gap == null || !gap.IsHorizontal || !gap.IsRoomToRoom || gap.Open <= 0f) { continue; }
                foreach (var entity in gap.linkedTo)
                {
                    if (entity is not Hull other || other == hull || rooms.Contains(other)) { continue; }
                    if (Math.Abs(other.WorldRect.Y - other.WorldRect.Height - floor) > SameLevel) { continue; }
                    rooms.Add(other);
                    left = Math.Min(left, other.WorldRect.X);
                    right = Math.Max(right, other.WorldRect.Right);
                }
            }
        }

        /// <summary>
        /// A bot gets through: open, or a door it can open (not jammed or welded shut), not a door nobody passes (a duct
        /// block: doors.xml, Door.Impassable), and wide enough for its body (<paramref name="minGap"/>:
        /// AIController.MinGapSize, as vanilla's path finder and go-to check with Gap.CanFitThrough). K-01's 43 px ducts
        /// between the engine room and the reactor room counted as a way out (live run 128).
        /// </summary>
        internal static bool Passes(Gap gap, float minGap = 0f) =>
            gap != null && gap.IsRoomToRoom && gap.ConnectedDoor?.Impassable != true &&
            (gap.Open > 0f || (gap.ConnectedDoor is Barotrauma.Items.Components.Door door && !door.IsJammed && !door.IsStuck)) &&
            (minGap <= 0f || gap.CanFitThrough(minGap));

        /// <summary>The narrowest opening this bot's body gets through (vanilla's AIController.MinGapSize; 0: not known).</summary>
        internal static float MinGap(Character c) => c?.AIController?.MinGapSize ?? 0f;

        /// <summary>
        /// The ways off these floors, as world X: openings from them into a room without fire that a bot gets through
        /// (<paramref name="minGap"/>: as <see cref="Passes"/>), hatches included. The far wall of a room is no way out.
        /// </summary>
        internal static void Exits(List<Hull> rooms, List<float> exits, float minGap = 0f)
        {
            exits.Clear();
            foreach (var hull in rooms)
            {
                foreach (var gap in hull.ConnectedGaps)
                {
                    if (!Passes(gap, minGap)) { continue; }
                    if (gap.linkedTo.Any(e => e is Hull other && other != hull && !rooms.Contains(other) && other.FireSources.Count == 0)) { exits.Add(gap.WorldPosition.X); }
                }
            }
        }

        /// <summary>From <paramref name="x"/> a way off the floor can be reached without a flame's body or reach on it.</summary>
        private static bool WayOut(float x, List<float> exits, List<(float Lo, float Hi, float Left, float Right, FireSource Fire)> zones)
        {
            foreach (float e in exits)
            {
                if (!InZone(e, zones) && Passable(x, e, zones)) { return true; }
            }
            return false;
        }

        /// <summary>The flames on those floors: their bodies and their reach (widened by <paramref name="margin"/>), as world X, sorted by where the reach starts.</summary>
        internal static void Zones(List<Hull> rooms, float margin, List<(float Lo, float Hi, float Left, float Right, FireSource Fire)> zones)
        {
            zones.Clear();
            foreach (var f in Fires())
            {
                if (!rooms.Contains(f.Hull)) { continue; }
                float x = f.WorldPosition.X, w = f.Size.X, reach = f.DamageRange + margin;
                zones.Add((x - reach, x + w + reach, x, x + w, f));
            }
            zones.Sort((a, b) => a.Lo.CompareTo(b.Lo));
        }

        private static bool InZone(float x, List<(float Lo, float Hi, float Left, float Right, FireSource Fire)> zones)
        {
            foreach (var z in zones) { if (x >= z.Lo && x <= z.Hi) { return true; } }
            return false;
        }

        /// <summary>No flame's body between the two points (inside one, either way out is allowed): where a fire-fighter may walk to spray.</summary>
        private static bool Passable(float from, float to, List<(float Lo, float Hi, float Left, float Right, FireSource Fire)> zones)
        {
            float a = Math.Min(from, to), b = Math.Max(from, to);
            foreach (var z in zones)
            {
                if (from >= z.Left && from <= z.Right) { continue; }
                if (z.Right > a && z.Left < b) { return false; }
            }
            return true;
        }

        /// <summary>
        /// How much of the way between two points (world X) lies inside some flame's reach, in px, overlaps counted once:
        /// the burns on the way. <paramref name="zones"/> sorted by Lo, as <see cref="Zones"/> gives them. Checked by cwp:selftest.
        /// </summary>
        internal static float InReach(float from, float to, List<(float Lo, float Hi, float Left, float Right, FireSource Fire)> zones)
        {
            float a = Math.Min(from, to), b = Math.Max(from, to), covered = a, sum = 0f;
            foreach (var z in zones)
            {
                float lo = Math.Max(z.Lo, covered), hi = Math.Min(z.Hi, b);
                if (hi <= lo) { continue; }
                sum += hi - lo;
                covered = hi;
            }
            return sum;
        }

        /// <summary>
        /// The best spot on the bot's floor out of every flame's reach widened by <paramref name="margin"/> (NaN: none):
        /// with <paramref name="hold"/>, still out of it once the flames have grown until the bot is there and has waited
        /// that long (<see cref="InZoneLater"/>). The way there may cross a flame: what counts is the way, the part of it
        /// inside a reach <see cref="InReachWeight"/> times, and <see cref="DeadEnd"/> more without a way off the floor
        /// from there (with the hold: once the flames have grown): there the fire corners the bot.
        /// </summary>
        internal static float ClearSpot(Character c, float margin, float hold = 0f, Func<float, bool> extra = null)
        {
            var hull = c.CurrentHull;
            if (hull == null) { return float.NaN; }
            var rooms = new List<Hull>();
            var zones = new List<(float, float, float, float, FireSource)>();
            var cornered = new List<(float, float, float, float, FireSource)>();
            var exits = new List<float>();
            Strip(hull, rooms, out float left, out float right);
            Zones(rooms, margin, zones);
            Exits(rooms, exits, MinGap(c));
            float from = c.WorldPosition.X, best = float.NaN, bestScore = float.MaxValue;
            float speed = c.AnimController.GetCurrentSpeed(useMaxSpeed: true);
            if (hold > 0f) { Later(zones, margin, SecondsOut(Math.Max(from - left, right - from), speed) + hold, cornered); }
            for (float x = left + WallGap; x <= right - WallGap; x += ScanStep)
            {
                float d = Math.Abs(x - from);
                if (d >= bestScore || InZone(x, zones)) { continue; }
                if (hold > 0f && InZoneLater(x, zones, margin, SecondsOut(d, speed) + hold)) { continue; }
                float score = d + InReachWeight * InReach(from, x, zones) + (WayOut(x, exits, hold > 0f ? cornered : zones) ? 0f : DeadEnd);
                if (score >= bestScore || (extra != null && !extra(x))) { continue; }
                best = x;
                bestScore = score;
            }
            return best;
        }

        /// <summary>How far (px) the bot has to walk to get out of the flames' reach (to the room's end when there's no way out on this floor).</summary>
        internal static float OutDistance(Character c)
        {
            float spot = ClearSpot(c, 0f);
            if (!float.IsNaN(spot)) { return Math.Abs(spot - c.WorldPosition.X); }
            var hull = c.CurrentHull;
            return hull == null ? 0f : Math.Min(c.WorldPosition.X - hull.WorldRect.X, hull.WorldRect.Right - c.WorldPosition.X) + 100f;
        }

        /// <summary>
        /// Where to go when taken out. With <paramref name="floor"/> (not from a ladder): the best spot on this floor out of
        /// the flames' reach by half the standoff, now and until the bot has got there and waited
        /// <see cref="Settings.Reentry"/> seconds while they grow. When the floor will be ablaze by then (live run 127: a
        /// spot inside the burning room was swallowed before the bot got there), a room without fire (<see cref="WayOff"/>:
        /// through a door or a hatch, vanilla's go-to takes the bot there), keeping <paramref name="keep"/> while it still
        /// will do. Failing both, the best spot on the floor clear only now. Short of air (<see cref="ShortOfAir"/>), only
        /// where it can breathe without gear: vanilla's finding safety, let go first for air, fetched a mask through the
        /// flames and was turned round in them, back and forth (2.18.0 review); with nowhere like that it is vanilla's
        /// (<see cref="AirFirst"/>). <paramref name="avoid"/>: rooms the go-to just gave up on. True: a spot; false: a room or nothing.
        /// Not into a compartment being shut in (<see cref="ContainedArea"/>; with nowhere else, as before), and with
        /// <paramref name="keepOut"/> (leaving a contained compartment) never into that one.
        /// </summary>
        internal static bool EscapeSpot(Character c, out float x, out Hull room, bool floor = true, Hull keep = null, ICollection<Hull> avoid = null, ICollection<Hull> keepOut = null)
        {
            var shut = keepOut ?? (containedArea.Count > 0 ? containedArea : null);
            if (FindEscape(c, out x, out room, floor, keep, avoid, shut) || room != null || keepOut != null || shut == null) { return !float.IsNaN(x); }
            return FindEscape(c, out x, out room, floor, keep, avoid, null);
        }

        private static bool FindEscape(Character c, out float x, out Hull room, bool floor, Hull keep, ICollection<Hull> avoid, ICollection<Hull> shut)
        {
            room = null;
            x = float.NaN;
            float y = c.WorldPosition.Y, margin = Settings.Standoff / 2f, hold = Math.Max(1f, Settings.Reentry) + PlanSlack;
            var ai = c.AIController as HumanAIController;
            bool air = ShortOfAir(c);
            // Flames below can reach up through a hatch: the spot has to be clear of every one of them.
            bool Clear(float at) => !InDanger(new Vector2(at, y), margin) && (!air || Breathable(ai, Hull.FindHull(new Vector2(at, y), c.CurrentHull))) &&
                (shut == null || !shut.Contains(Hull.FindHull(new Vector2(at, y), c.CurrentHull)));
            if (floor) { x = ClearSpot(c, margin, hold, Clear); }
            if (!float.IsNaN(x)) { return true; }
            room = keep != null && keep != c.CurrentHull && Fits(c, keep, ai, null, air, avoid, shut) ? keep : WayOff(c, margin, hold, air, avoid, shut);
            if (room != null) { return false; }
            if (floor) { x = ClearSpot(c, margin, 0f, Clear); }
            return !float.IsNaN(x);
        }

        /// <summary>The bot can breathe in this room without diving gear (vanilla's line: HumanAIController.NeedsDivingGear).</summary>
        internal static bool Breathable(HumanAIController ai, Hull hull) => hull != null && (ai == null || !ai.NeedsDivingGear(hull, out _));

        /// <summary>
        /// The room to go to when no spot on this floor stays clear: within three openings a bot gets through (shut doors
        /// it can open, hatches), one that <see cref="Fits"/>. One still out of the flames' reach once they have grown until
        /// the bot is there plus <paramref name="hold"/> goes first; then the cheapest way: to the first opening (the part
        /// inside a reach <see cref="InReachWeight"/> times, climbing <see cref="ClimbWeight"/> times), then on to the
        /// middle of the room. Within a running meltdown's blast a room whose every way out of it leads through fire
        /// (Meltdown.Trapped) counts <see cref="DeadEnd"/> farther and the search goes on past it (live run 128: the
        /// escape took three bots into the engine room under the burning reactor room, and they were caught there).
        /// </summary>
        private static Hull WayOff(Character c, float margin, float hold, bool air, ICollection<Hull> avoid, ICollection<Hull> shut)
        {
            var start = c.CurrentHull;
            if (start == null) { return null; }
            var strip = new List<Hull>();
            var zones = new List<(float, float, float, float, FireSource)>();
            Strip(start, strip, out _, out _);
            Zones(strip, margin, zones);
            float speed = c.AnimController.GetCurrentSpeed(useMaxSpeed: true), minGap = MinGap(c);
            var ai = c.AIController as HumanAIController;
            bool gear = HumanAIController.HasDivingGear(c), blast = Meltdown.Covers(c);
            var way = new Dictionary<Hull, (float Cost, Vector2 At)> { [start] = (0f, c.WorldPosition) };
            var frontier = new List<Hull> { start };
            Hull best = null;
            float bestScore = float.MaxValue;
            bool bestClear = false;
            // Out of a contained compartment the way may be longer (through its rooms without doors).
            int depths = shut == null ? 3 : Math.Max(3, shut.Count + 2);
            for (int depth = 0; depth < depths && !(bestClear && !(blast && Meltdown.Trapped(best))); depth++)
            {
                var next = new List<Hull>();
                foreach (var hull in frontier)
                {
                    var (cost, at) = way[hull];
                    foreach (var gap in hull.ConnectedGaps)
                    {
                        if (!Passes(gap, minGap)) { continue; }
                        var door = gap.WorldPosition;
                        float step = Math.Abs(door.X - at.X) + ClimbWeight * Math.Abs(door.Y - at.Y) + (depth == 0 ? InReachWeight * InReach(at.X, door.X, zones) : 0f);
                        foreach (var entity in gap.linkedTo)
                        {
                            if (entity is not Hull other || other == hull || way.ContainsKey(other)) { continue; }
                            way[other] = (cost + step, door);
                            next.Add(other);
                        }
                    }
                }
                foreach (var h in next)
                {
                    if (!Fits(c, h, ai, gear, air, avoid, shut)) { continue; }
                    var (cost, at) = way[h];
                    float score = cost + Vector2.Distance(at, h.WorldPosition);
                    bool clear = !InReachLater(h.WorldPosition, h, margin, SecondsOut(score, speed) + hold);
                    if (blast && Meltdown.Trapped(h)) { score += DeadEnd; }
                    if ((clear && !bestClear) || (clear == bestClear && score < bestScore))
                    {
                        best = h;
                        bestScore = score;
                        bestClear = clear;
                    }
                }
                frontier = next;
            }
            return best;
        }

        /// <summary>
        /// A room to go to out of the flames: no fire in it, its middle out of their reach now, safe but for fire (the
        /// go-to ignores unsafe rooms on the way out, so enemies, deep water or deadly pressure there weren't weighed), and
        /// none vanilla's go-to stands still in front of: one finding safety found unreachable (3 s a try whatever the bot
        /// ignores, two tries in the flames: 2.18.0 review), one too low to stand in (finding safety leaves those out too),
        /// one that needs diving gear the bot doesn't have (AIObjectiveGoTo without getting gear). Short of air
        /// (<paramref name="air"/>): one it can breathe in without gear. None in <paramref name="shut"/> (a compartment being shut in).
        /// </summary>
        private static bool Fits(Character c, Hull h, HumanAIController ai, bool? gear, bool air, ICollection<Hull> avoid, ICollection<Hull> shut = null)
        {
            if (h == null || h.FireSources.Count > 0 || (avoid != null && avoid.Contains(h)) || (shut != null && shut.Contains(h)) || (ai != null && ai.UnreachableHulls.Contains(h))) { return false; }
            if (h.Rect.Height < ConvertUnits.ToDisplayUnits(c.AnimController.ColliderHeightFromFloor) * 2f || InDanger(h.WorldPosition, 0f, h)) { return false; }
            bool hasGear = !air && (gear ?? HumanAIController.HasDivingGear(c));
            if (ai != null && ai.NeedsDivingGear(h, out _) && !hasGear) { return false; }
            return HumanAIController.CalculateHullSafety(h, null, c, ignoreOxygen: hasGear, ignoreFire: true) > UnsafeSafety;
        }
    }
}
