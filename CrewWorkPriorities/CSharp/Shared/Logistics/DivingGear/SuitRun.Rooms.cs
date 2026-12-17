using Barotrauma;
using FarseerPhysics;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The rooms as a bot without a suit has to see them in a flood: how soon each one crushes it (<see cref="Lethal"/>:
    /// the water the crew knows of, its own inflow, its known breaches, a full pressurised room it opens to), and the
    /// way through them (<see cref="Routes"/>): through openings a body fits, never into a burning room or one unsafe for
    /// anything but water, round deep water as vanilla's path finder goes, and out of each room before it turns deadly.
    /// A straight line made a suit 16 m away through four rooms look as near as one 5 m away (live run 128).
    /// </summary>
    internal static partial class SuitRun
    {
        /// <summary>A px climbed weighs this many px walked (SuitChoice's 2.5); one through a room over 60 % water this many (swimming).</summary>
        private const float ClimbWeight = 2.5f, SwimWeight = 1.5f;
        /// <summary>
        /// Vanilla's path finder for a bot without a suit (IndoorsSteeringManager.GetNodePenalty): +500 a step through a room
        /// with water over 100 px deep, +1000 through an overfull one; it goes round them whenever it can, so the run's way
        /// does too (these px only steer the choice, not the time).
        /// </summary>
        private const float DeepDetour = 5000f, OverfullDetour = 10000f;
        /// <summary>Each second the bot is still in its own room after that turns deadly weighs this many px (the way out soonest wins).</summary>
        private const float LateWeight = 10000f;
        /// <summary>The crew's view of a room's water counts as watched when seen within this many seconds.</summary>
        private const double WatchedWithin = 2.0;

        private sealed class Room
        {
            public float Water, Rate, Latest, Pressure, Slope, Lethal = float.PositiveInfinity;
            public int Measured, PressureSamples;
            public double At;
        }

        private static readonly Dictionary<Hull, Room> roomStates = new Dictionary<Hull, Room>();
        private static readonly Dictionary<Hull, float> ownRates = new Dictionary<Hull, float>();
        private static readonly Dictionary<Hull, float> breachInflow = new Dictionary<Hull, float>();
        /// <summary>Rooms a bot may go through, worked out once per plan for the whole crew (all on one team).</summary>
        private static readonly Dictionary<Hull, bool> enterable = new Dictionary<Hull, bool>();
        private static double sampledAt = double.NegativeInfinity;

        /// <summary>The water the crew knows of in the room (Awareness: unseen rooms count as dry, as for every other rule).</summary>
        private static float KnownWater(Hull h) => Awareness.WaterVolume(h);

        private static bool KnownFull(Hull h) => h != null && KnownWater(h) >= h.Volume * FullShare;

        /// <summary>The room's pressure once the crew knows it is full (only a full room has any: Hull.cs).</summary>
        private static float KnownPressure(Hull h) => KnownFull(h) ? h.LethalPressure : 0f;

        /// <summary>
        /// Once a second (each plan) while suiting up: each room's water, its net inflow (the first measurement as it is,
        /// then smoothed), the pressure's rise once it is full, its breaches' pressure rate and how soon it turns deadly
        /// (<see cref="LethalEta"/>). Before the inflow has been measured twice, or while nobody watches the water, the
        /// known breaches' own inflow counts too (DamageControl.BreachInflow, <see cref="Inflow"/>).
        /// </summary>
        private static void Sample(double now)
        {
            sampledAt = now;
            ownRates.Clear();
            breachInflow.Clear();
            foreach (var gap in Gap.GapList)
            {
                if (!ShipFacts.IsBreach(gap) || !Awareness.Known(Awareness.Kind.Breach, gap)) { continue; }
                foreach (var entity in gap.linkedTo)
                {
                    if (entity is not Hull h) { continue; }
                    ownRates.TryGetValue(h, out float rate);
                    ownRates[h] = rate + PressureRate(new[] { (gap.Size, gap.Open) }, gap.Submarine?.AtDamageDepth == true);
                    breachInflow.TryGetValue(h, out float inflow);
                    breachInflow[h] = inflow + DamageControl.BreachInflow(gap.Size, gap.Open);
                }
            }
            foreach (var h in Hull.HullList)
            {
                if (h.Submarine == null || !HomeScope.IsHome(h.Submarine)) { continue; }
                float water = KnownWater(h), pressure = KnownPressure(h);
                if (!roomStates.TryGetValue(h, out var r))
                {
                    roomStates[h] = new Room { Water = water, Pressure = pressure, PressureSamples = pressure > 0f ? 1 : 0, Slope = pressure > 0f ? float.NaN : 0f, At = now };
                    continue;
                }
                if (now <= r.At) { continue; }
                float dt = (float)(now - r.At);
                r.Latest = (water - r.Water) / dt;
                r.Rate = r.Measured == 0 ? r.Latest : 0.5f * r.Rate + 0.5f * r.Latest;
                r.Measured++;
                // The pressure's own rise, from its second reading on (unknown before: NaN).
                r.PressureSamples = pressure > 0f ? r.PressureSamples + 1 : 0;
                r.Slope = pressure <= 0f ? 0f : r.PressureSamples >= 2 ? (pressure - r.Pressure) / dt : float.NaN;
                r.Water = water;
                r.Pressure = pressure;
                r.At = now;
            }
            foreach (var pair in roomStates)
            {
                var h = pair.Key;
                var r = pair.Value;
                if (h.Removed) { continue; }
                ownRates.TryGetValue(h, out float own);
                breachInflow.TryGetValue(h, out float inflow);
                bool via = ViaNeighbour(h);
                bool watched = now - Awareness.WaterSeenAt(h) <= WatchedWithin;
                // A full room with pressure and no source known yet: as fast as through a neighbour (review: it counted as never deadly).
                float slope = float.IsNaN(r.Slope) ? (own <= 0f && !via ? NeighbourPressureRate : 0f) : Math.Max(0f, r.Slope);
                r.Lethal = LethalEta(h.Volume, r.Water, Inflow(r.Measured, watched, r.Rate, r.Latest, inflow), r.Pressure, own, via, slope);
            }
        }

        /// <summary>An open gap to a full room the crew knows has pressure or a breach: this one takes its pressure once full.</summary>
        private static bool ViaNeighbour(Hull h)
        {
            foreach (var gap in h.ConnectedGaps)
            {
                if (!gap.IsRoomToRoom || gap.Open <= 0f) { continue; }
                foreach (var entity in gap.linkedTo)
                {
                    if (entity is Hull other && other != h && KnownFull(other) && (KnownPressure(other) > 0f || ownRates.ContainsKey(other))) { return true; }
                }
            }
            return false;
        }

        /// <summary>Seconds until the room crushes a bot without a suit (infinite: never, as far as the crew knows; outside: 0).</summary>
        internal static float Lethal(Hull h)
        {
            if (h == null) { return 0f; }
            if (!roomStates.TryGetValue(h, out var r)) { return float.PositiveInfinity; }
            return Math.Max(0f, r.Lethal - (float)(Timing.TotalTime - sampledAt));
        }

        /// <summary>
        /// 2.22.3 (K3): <see cref="Lethal"/> only while this second's sample stands (PressureDoors reads it outside the suit
        /// run; between samples an old one says nothing about now): +infinity when stale, not sampled or no room.
        /// </summary>
        internal static float KnownLethal(Hull h) => h != null && roomStates.ContainsKey(h) && Fresh(Timing.TotalTime) ? Lethal(h) : float.PositiveInfinity;

        /// <summary>2.22.3 (K3): the room's pressure as the crew knows it (only once it is known to be full; 0 otherwise or no room).</summary>
        internal static float CrewPressure(Hull h) => h == null ? 0f : KnownPressure(h);

        /// <summary>For the log and the test harness: how soon the room turns deadly, in words.</summary>
        internal static string LethalText(float seconds) =>
            float.IsPositiveInfinity(seconds) ? "不會淹滿受壓" : seconds <= 0f ? "已經是致命水壓" : $"約 {seconds:0} 秒後致命";

        /// <summary>
        /// One room on the way: the px walked to where the bot comes in (climbs and swims weighed), the path cost the way
        /// was chosen by, the seconds it is still in its own room after that turns deadly, where it comes in, the room before
        /// and (2.22.3, K3) the opening it comes in through (PressureDoors keeps a door on the way open).
        /// </summary>
        private struct Leg
        {
            public float Px, Cost, Late;
            public Vector2 At;
            public Hull Prev;
            public Gap Via;
        }

        private static float Speed(Character c) => Math.Max(0.5f, c.AnimController.GetCurrentSpeed(useMaxSpeed: true));

        /// <summary>Seconds to walk this many px (weighed) at this speed (sim units a second).</summary>
        private static float Seconds(float px, float speed) => ConvertUnits.ToSimUnits(Math.Max(0f, px)) / Math.Max(0.5f, speed);

        /// <summary>The px from where the bot comes into the room to a point in it.</summary>
        private static float Inside(Hull h, Vector2 from, Vector2 to) =>
            (Math.Abs(to.X - from.X) + ClimbWeight * Math.Abs(to.Y - from.Y)) * (KnownWater(h) > 0.6f * h.Volume ? SwimWeight : 1f);

        /// <summary>What vanilla's path finder adds for a bot without a suit going into this room (it goes round when it can).</summary>
        private static float Detour(Hull h) =>
            h.WaterVolume > h.Volume ? OverfullDetour : h.WaterVolume / Math.Max(1f, h.Rect.Width) > 100f ? DeepDetour : 0f;

        /// <summary>
        /// The way to every room the bot can get to (Dijkstra over the rooms, as AIObjectiveLeaveBlast.SafeRoom): through
        /// openings it gets through (FireSafety.Passes, wide enough for its body: K-01's ducts aren't), into rooms that
        /// aren't burning or unsafe for anything but water (<see cref="Enterable"/>) nor ones vanilla's path goes round at
        /// any cost (crushing: <see cref="PressurePenalty"/>), round deep water as vanilla does (<see cref="Detour"/>), and
        /// out of each room it passes through before that turns deadly, by <paramref name="margin"/> seconds. Its own room
        /// it has to leave anyway: the seconds it is still in it after it turns deadly are kept (<see cref="Leg.Late"/>) and
        /// weigh heavily (review: a way out after the room turned deadly counted the same as one before).
        /// </summary>
        private static Dictionary<Hull, Leg> Routes(Character c, float margin)
        {
            var way = new Dictionary<Hull, Leg>();
            var start = c.CurrentHull;
            if (start == null) { return way; }
            float speed = Speed(c);
            float minGap = c.AIController?.MinGapSize ?? 0f;
            float startLethal = Lethal(start);
            way[start] = new Leg { At = c.WorldPosition };
            var open = new List<Hull> { start };
            var done = new HashSet<Hull>();
            while (open.Count > 0)
            {
                var hull = open[0];
                foreach (var h in open) { if (way[h].Cost < way[hull].Cost) { hull = h; } }
                open.Remove(hull);
                done.Add(hull);
                var leg = way[hull];
                float lethal = hull == start ? startLethal : Lethal(hull);
                foreach (var gap in hull.ConnectedGaps)
                {
                    if (!FireSafety.Passes(gap, minGap)) { continue; }
                    float px = leg.Px + Inside(hull, leg.At, gap.WorldPosition);
                    float leave = Seconds(px, speed), late = leg.Late;
                    if (hull == start) { late = Math.Max(0f, leave - lethal); }
                    else if (!Passable(leave, lethal, margin)) { continue; }
                    foreach (var entity in gap.linkedTo)
                    {
                        if (entity is not Hull other || other == hull || done.Contains(other) || !Enterable(c, other)) { continue; }
                        if (Settings.Avoid && PressurePenalty(other.WaterVolume >= other.Volume * FullShare, other.LethalPressure, false) > 0f) { continue; }
                        float cost = leg.Cost + (px - leg.Px) + (hull == start ? late * LateWeight : 0f) + Detour(other);
                        if (way.TryGetValue(other, out var known) && known.Cost <= cost) { continue; }
                        way[other] = new Leg { Px = px, Cost = cost, Late = late, At = gap.WorldPosition, Prev = hull, Via = gap };
                        if (!open.Contains(other)) { open.Add(other); }
                    }
                }
            }
            return way;
        }

        /// <summary>A room the bot may go through: at home (a crew sub, our station joined to it), no fire in it or reaching into it, safe for anything but water (enemies).</summary>
        private static bool Enterable(Character c, Hull h)
        {
            if (enterable.TryGetValue(h, out bool known)) { return known; }
            bool ok = h.Submarine != null && HomeScope.IsHome(h.Submarine) && !Meltdown.Burning(h) &&
                HumanAIController.CalculateHullSafety(h, null, c, ignoreWater: true, ignoreOxygen: true, ignoreFire: true, ignorePressureProtection: true) > UnsafeSafety;
            if (enterable.Count > 512) { enterable.Clear(); }
            enterable[h] = ok;
            return ok;
        }

        /// <summary>Vanilla's line for an unsafe room (HumanAIController.RefreshHullSafety).</summary>
        private const float UnsafeSafety = 40f;

        /// <summary>
        /// A room to wait in: tall enough to stand in, not a wet room, no fire, air to breathe and nothing else unsafe but
        /// water, and (another room) one vanilla's go-to walks a bot without a suit into: it gives up at once on a room it
        /// wants diving gear for (over 60 % water, under 31 % oxygen, an opening to the sea or any pressure: AIObjectiveGoTo,
        /// HumanAIController.NeedsDivingGear) when told not to fetch any, as the wait's go-to is.
        /// </summary>
        private static bool Shelters(Character c, Hull h)
        {
            if (h.IsWetRoom || Meltdown.Burning(h)) { return false; }
            if (h.Rect.Height < ConvertUnits.ToDisplayUnits(c.AnimController.ColliderHeightFromFloor) * 2f) { return false; }
            if (h != c.CurrentHull && GoToRefuses(c, h)) { return false; }
            return HumanAIController.CalculateHullSafety(h, null, c, ignoreWater: true, ignoreFire: true, ignorePressureProtection: true) > UnsafeSafety;
        }

        /// <summary>Vanilla's go-to without fetching diving gear (AIObjectiveGoTo.Act) gives up on this room for the bot as it is now.</summary>
        private static bool GoToRefuses(Character c, Hull h)
        {
            if (c.AIController is not HumanAIController ai || !ai.NeedsDivingGear(h, out bool suit)) { return false; }
            float min = AIObjectiveFindDivingGear.GetMinOxygen(c);
            return suit ? !HumanAIController.HasDivingSuit(c, min) : !HumanAIController.HasDivingGear(c, min);
        }

        /// <summary>The seconds and px until the bot is at <paramref name="at"/> in room <paramref name="h"/> by these routes (infinite: not reached).</summary>
        private static float Arrival(Dictionary<Hull, Leg> way, Hull h, Vector2 at, float speed, out float px)
        {
            px = float.PositiveInfinity;
            if (h == null || !way.TryGetValue(h, out var leg)) { return float.PositiveInfinity; }
            px = leg.Px + Inside(h, leg.At, at);
            return Seconds(px, speed);
        }

        /// <summary>The first room on the way to <paramref name="h"/> that turns deadly soonest, and when (for the log).</summary>
        private static (Hull Room, float Lethal) Soonest(Dictionary<Hull, Leg> way, Hull h)
        {
            Hull worst = null;
            float soonest = float.PositiveInfinity;
            for (int guard = 0; h != null && way.TryGetValue(h, out var leg) && guard < 64; guard++)
            {
                float lethal = Lethal(h);
                if (lethal < soonest)
                {
                    worst = h;
                    soonest = lethal;
                }
                h = leg.Prev;
            }
            return (worst, soonest);
        }
    }
}
