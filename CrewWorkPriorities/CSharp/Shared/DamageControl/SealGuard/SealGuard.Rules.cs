using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The seal guard's rules on plain numbers (cwp:selftest feeds them made-up rooms and crews): which breaches start
    /// damage control, when ballast breaches wait, how many welders a room takes, who may go into a room with a hostile
    /// in or at it, and who gets which room (the rest wait their turn).
    /// </summary>
    internal static partial class SealGuard
    {
        /// <summary>Who may seal a room's breaches right now.</summary>
        internal enum Access
        {
            /// <summary>Its welders, up to the room's cap.</summary>
            Open,
            /// <summary>Only costs buoyancy and something else comes first: nobody for now.</summary>
            Deferred,
            /// <summary>A hostile in or at it and time enough: nobody welds; one armed bot clears the room first (inside), the turrets are asked (outside).</summary>
            ClearFirst,
            /// <summary>A hostile outside at a breach and time enough: one armed welder, nobody else.</summary>
            ArmedOne,
            /// <summary>A hostile in or at it and the clock is short: armed welders only, up to the cap.</summary>
            Forced,
            /// <summary>The sub itself is about to be lost and nobody armed could go for a while: unarmed welders too.</summary>
            LastResort
        }

        /// <summary>Vanilla's own limit: no more welders join when more than five others are on the leaks.</summary>
        internal const int CrowdLimit = 5;

        /// <summary>The sub loses its buoyancy or depth within <paramref name="risk"/> seconds (infinite clock: it doesn't).</summary>
        internal static bool BuoyancyAtRisk(float hullClock, float risk) => hullClock < risk;

        /// <summary>
        /// 2.22.0 A1 (&lt;ShipFixes ballastsinking&gt;): also at risk when the sub is already too heavy and sinking
        /// (<paramref name="sinkingHeavy"/>): then the hull clock is the crush clock, often far beyond the risk line (12-10:
        /// 1712 s), and ballast breaches were deferred while the sub went down.
        /// </summary>
        internal static bool BuoyancyAtRisk(float hullClock, float risk, bool sinkingHeavy) => sinkingHeavy || hullClock < risk;

        /// <summary>
        /// Already too heavy (the buoyancy clock at 0) and sinking (the crush clock finite: DamageControl.UpdateClocks writes it
        /// only for a sub too heavy whose vertical speed is below −0.05 in a loaded level).
        /// </summary>
        internal static bool SinkingHeavy(float buoyancyClock, float crushClock) =>
            buoyancyClock <= 0f && !float.IsInfinity(crushClock) && !float.IsNaN(crushClock);

        /// <summary>
        /// The breaches that count for starting damage control (at three): those into dry rooms, and those into ballast
        /// tanks and airlocks only while the buoyancy is at risk.
        /// </summary>
        internal static int CountedBreaches(int dry, int wet, bool buoyancyAtRisk) => buoyancyAtRisk ? dry + wet : dry;

        /// <summary>
        /// A room whose breaches only cost buoyancy waits while the buoyancy isn't at risk and there is a fight or boarders,
        /// or anything else with a shorter clock (within the dispatch's horizon). At risk it is only sorted behind the
        /// shorter clocks.
        /// </summary>
        internal static bool Deferred(bool ballast, bool atRisk, bool fighting, float clock, float shortestOther, float horizon) =>
            ballast && !atRisk && (fighting || shortestOther < Math.Min(clock, horizon));

        /// <summary>
        /// Welders for one room: a ballast tank or airlock <paramref name="ballastCap"/> (one more with the buoyancy at
        /// risk), a dry room <paramref name="roomCap"/>, a big one (<paramref name="bigArea"/> m² or more)
        /// <paramref name="bigCap"/>; a room about to be lost (its clock under <paramref name="force"/>) one per breach up to
        /// vanilla's five. Never more than its breaches.
        /// </summary>
        internal static int Cap(bool ballast, float area, int breaches, float clock, bool atRisk, int ballastCap, int roomCap, int bigCap, float bigArea, float force)
        {
            int cap = ballast ? ballastCap + (atRisk ? 1 : 0) : area >= bigArea ? bigCap : roomCap;
            if (clock < force) { cap = Math.Max(cap, Math.Min(breaches, CrowdLimit)); }
            return Math.Max(0, Math.Min(cap, breaches));
        }

        /// <summary>
        /// The danger rule. No hostile: open (or deferred). A known hostile inside (<paramref name="inside"/>) or one
        /// outside within reach of a breach (<paramref name="outside"/>): with time enough nobody unarmed goes (inside:
        /// nobody at all until one armed bot has cleared it; outside: one armed welder). With the clock under
        /// <paramref name="force"/> (or the room held for too long: the caller passes 0) the breach can't wait for the
        /// fight: armed welders go, and without one the crew calls for help and still nobody unarmed goes, unless the sub
        /// itself is about to be lost (<paramref name="shipAtStake"/>: its buoyancy, its depth, its last dry rooms) and
        /// nobody armed could go for <paramref name="lastResort"/> seconds (<paramref name="noArmedFor"/>; 0: never).
        /// </summary>
        internal static Access Decide(bool inside, bool outside, bool deferred, float clock, float force, bool armedWelder, bool shipAtStake, double noArmedFor, float lastResort)
        {
            if (!inside && !outside) { return deferred ? Access.Deferred : Access.Open; }
            if (clock < force) { return armedWelder ? Access.Forced : shipAtStake && lastResort > 0f && noArmedFor >= lastResort ? Access.LastResort : Access.ClearFirst; }
            if (inside) { return Access.ClearFirst; }
            return deferred ? Access.Deferred : armedWelder ? Access.ArmedOne : Access.ClearFirst;
        }

        /// <summary>
        /// A dry room held back by a hostile for <paramref name="maxWait"/> seconds counts as out of time (0: never): the
        /// crew only knows a room's water from looking, and nobody looks into a room everyone is kept out of.
        /// </summary>
        internal static bool Overdue(bool ballast, double heldFor, float maxWait) => !ballast && maxWait > 0f && heldFor >= maxWait;

        /// <summary>This welder may go under that verdict.</summary>
        internal static bool MayWeld(Access access, bool armed) => access switch
        {
            Access.Open or Access.LastResort => true,
            Access.ArmedOne or Access.Forced => armed,
            _ => false
        };

        /// <summary>
        /// Welders the verdict lets into a room: its cap; with a hostile there never the cap raised for a short clock
        /// (<paramref name="plainCap"/>: by its size only), a crowd in the room being the danger itself; one for a hostile outside.
        /// </summary>
        internal static int Slots(Access access, int cap, int plainCap) => access switch
        {
            Access.Open => cap,
            Access.Forced or Access.LastResort => Math.Min(cap, plainCap),
            Access.ArmedOne => Math.Min(cap, 1),
            _ => 0
        };

        /// <summary>One room asking for welders.</summary>
        internal sealed class Ask
        {
            public object Key;
            public int Slots;
            /// <summary>About to be lost: takes its welders whatever the ship-wide budget says.</summary>
            public bool Urgent;
        }

        /// <summary>
        /// Who seals where: the rooms in the order given (the most urgent first), each taking up to its slots, a welder in
        /// one room only. <paramref name="held"/> ranks a welder for a room: 0 it was there last second, 1 it had none, 2 it
        /// had another room, 3 it was taken off this one; then the lowest <paramref name="cost"/> (distance). Rooms that
        /// aren't urgent share <paramref name="budget"/> welders ship-wide; what doesn't fit waits for the next second.
        /// </summary>
        internal static Dictionary<object, Ask> Allot(List<Ask> asks, List<object> welders, int budget, Func<object, Ask, bool> may, Func<object, Ask, float> cost, Func<object, Ask, int> held)
        {
            var result = new Dictionary<object, Ask>();
            foreach (var ask in asks)
            {
                int slots = ask.Urgent ? ask.Slots : Math.Min(ask.Slots, Math.Max(0, budget));
                if (slots <= 0) { continue; }
                var takers = welders.Where(w => !result.ContainsKey(w) && may(w, ask)).OrderBy(w => held(w, ask)).ThenBy(w => cost(w, ask)).Take(slots).ToList();
                foreach (var w in takers) { result[w] = ask; }
                budget -= takers.Count;
            }
            return result;
        }
    }
}
