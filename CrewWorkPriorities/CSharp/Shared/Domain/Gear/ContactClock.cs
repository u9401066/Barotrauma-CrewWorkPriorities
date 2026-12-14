// 2.21.3 (R2, combat loadout): the contact clock's arithmetic. Pure: BCL only, no game type, no clock (SPEC section 1).
using System;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The combat loadout's contact clock (2.21.3, SPEC section 1), on plain seconds: how soon a hostile can reach a bot or the
    /// armour it would fetch, whether the way to the armour keeps clear of every intruder's room, and whether a trip fits
    /// before contact. The times come from the hull chart; the rules never read the game's clock.
    /// </summary>
    internal static class ContactClock
    {
        /// <summary>Seconds a hostile craft needs between touching our hull and someone inside (docking or swimming over, then the airlock), const.</summary>
        public const float BoardLag = 20f;
        /// <summary>The slack of <see cref="PathAvoids"/> (seconds): an intruder's room within this detour lies on or next to the route.</summary>
        public const float RouteSlack = 5f;
        /// <summary>Seconds added to a walk for the swap at the cabinet.</summary>
        public const float SwapSeconds = 2f;

        /// <summary>
        /// How fast a hostile walks compared with a crewmate, as a factor on its walking seconds: a human 1, a husk 0.8, any other
        /// creature 0.6 (faster; a monster breaks doors). Smaller is sooner.
        /// </summary>
        public static float Pace(bool human, bool husk) => husk ? 0.8f : human ? 1f : 0.6f;

        /// <summary>
        /// The route from the bot (b) to the armour (a) keeps clear of an intruder (i): false when going by the intruder's room
        /// costs at most <paramref name="slack"/> seconds more than the shortest route (d(b,i) + d(i,a) ≤ d(b,a) + slack: the room
        /// is on or next to it). Unknown distances (infinite) avoid it only when the direct one is known.
        /// </summary>
        public static bool PathAvoids(float dbi, float dia, float dba, float slack)
        {
            if (float.IsNaN(dbi) || float.IsNaN(dia) || float.IsNaN(dba)) { return false; }
            if (float.IsPositiveInfinity(dba)) { return false; }
            if (float.IsPositiveInfinity(dbi) || float.IsPositiveInfinity(dia)) { return true; }
            return dbi + dia > dba + Math.Max(0f, slack);
        }

        /// <summary>
        /// A trip may start: the route avoids every intruder, the walk (<paramref name="eta"/>, the swap included) is at most
        /// <paramref name="maxTrip"/> seconds, and it ends at least <paramref name="margin"/> seconds before contact.
        /// </summary>
        public static bool TripSafe(float eta, float margin, float maxTrip, float contact, bool avoids) =>
            avoids && !float.IsNaN(eta) && eta <= maxTrip && eta + Math.Max(0f, margin) < contact;

        /// <summary>
        /// The trip under way may go on (the FETCHING recheck, each second): contact is still at least the walk left plus half
        /// the margin away.
        /// </summary>
        public static bool StillInTime(float remaining, float margin, float contact) =>
            !float.IsNaN(remaining) && remaining + Math.Max(0f, margin) * 0.5f <= contact;

        /// <summary>Why a trip is refused, in a few words (null: it isn't): the route, the length, or contact too soon.</summary>
        public static string WhyNot(float eta, float margin, float maxTrip, float contact, bool avoids)
        {
            if (!avoids) { return "路上有敵人"; }
            if (float.IsNaN(eta) || float.IsPositiveInfinity(eta)) { return "走不到"; }
            if (eta > maxTrip) { return $"太遠（{eta:0} 秒 > {maxTrip:0}）"; }
            if (eta + Math.Max(0f, margin) >= contact) { return $"來不及（{eta:0}+{margin:0} 秒 ≥ 接敵 {contact:0} 秒）"; }
            return null;
        }

        /// <summary>
        /// Contact for a hostile craft that is still outside: its arrival at our hull plus <see cref="BoardLag"/>; for the
        /// monster alarm the lead's arrival plus the same lag. Negative or unknown arrivals count as now.
        /// </summary>
        public static float FromArrival(float arrival) =>
            (float.IsNaN(arrival) || arrival < 0f ? 0f : arrival) + BoardLag;

        /// <summary>
        /// Seconds until a craft reaches our hull: the gap between the two bounding boxes (px) over the closing speed (px/s),
        /// never slower than <paramref name="minClosing"/>.
        /// </summary>
        public static float CraftEta(float gap, float closing, float minClosing) =>
            Math.Max(gap, 0f) / Math.Max(Math.Max(closing, minClosing), 1f);

        /// <summary>
        /// 2.21.3 review: <see cref="CraftEta(float, float, float)"/> for a craft that really comes: one closing slower than
        /// <paramref name="minReal"/> px/s (stationary, drifting or leaving) never arrives (infinite), unless it already lies
        /// within <paramref name="nearGap"/> px of our hull.
        /// </summary>
        public static float CraftEta(float gap, float closing, float minClosing, float minReal, float nearGap) =>
            closing < minReal && gap > nearGap ? float.PositiveInfinity : CraftEta(gap, closing, minClosing);

        /// <summary>
        /// The gap (px) between two boxes given by their left, right, bottom and top edges (0 when they touch or overlap).
        /// </summary>
        public static float BoxGap(float l1, float r1, float b1, float t1, float l2, float r2, float b2, float t2)
        {
            float dx = Math.Max(0f, Math.Max(l1 - r2, l2 - r1));
            float dy = Math.Max(0f, Math.Max(b1 - t2, b2 - t1));
            return (float)Math.Sqrt(dx * dx + dy * dy);
        }

        /// <summary>
        /// The quiet a restore waits for (seconds): <paramref name="restoreAfter"/>, never before the armory's weapon return plus
        /// 10 s; <paramref name="flapQuiet"/> instead after a flap (a fight within the flap window of the last restore); a test
        /// value when one is given (≥ 0).
        /// </summary>
        public static float Quiet(float restoreAfter, float returnAfter, float flapQuiet, bool flapped, float test)
        {
            if (test >= 0f) { return test; }
            float q = Math.Max(restoreAfter, returnAfter + 10f);
            return flapped ? Math.Max(q, flapQuiet) : q;
        }
    }
}
