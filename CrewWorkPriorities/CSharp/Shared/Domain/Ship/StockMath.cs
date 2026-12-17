// contract 2.22.0 (base commit). Owner after fan-out: P2 ledger. Pure: BCL only, no game type, the time is a parameter.
using System;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The arithmetic of stocks and countdowns (2.22 design §3.1), on plain numbers: how long a stock lasts, when to top it
    /// up, how late a remedy may start, and whether two clocks agree (the ledger's "帳本 = 舊時鐘" self check).
    /// </summary>
    internal static class StockMath
    {
        /// <summary>Seconds until <paramref name="amount"/> is gone at <paramref name="netRate"/> per second (+infinity: not running down; 0: already gone).</summary>
        public static float Clock(float amount, float netRate) =>
            float.IsNaN(netRate) || netRate >= 0f ? float.PositiveInfinity : amount <= 0f ? 0f : amount / -netRate;

        /// <summary>The reorder point: the use within the lead time plus a safety stock (the use rate comes from this or the last trip).</summary>
        public static float ReorderPoint(float useRate, float leadSeconds, float safety) =>
            Math.Max(0f, useRate) * Math.Max(0f, leadSeconds) + Math.Max(0f, safety);

        /// <summary>A need's deadline: the driving clock minus the fastest remedy's time (+infinity stays +infinity; never below 0).</summary>
        public static float Deadline(float clock, float fastestRemedy) =>
            float.IsInfinity(clock) || float.IsNaN(clock) ? float.PositiveInfinity : Math.Max(0f, clock - Math.Max(0f, fastestRemedy));

        /// <summary>
        /// Two clocks say the same: both not running (infinite or NaN), or both finite within <paramref name="tolerance"/>
        /// seconds. For the self check that compares the ledger with the clock it was copied from.
        /// </summary>
        public static bool Agrees(float a, float b, float tolerance)
        {
            bool runA = !float.IsInfinity(a) && !float.IsNaN(a), runB = !float.IsInfinity(b) && !float.IsNaN(b);
            if (!runA || !runB) { return runA == runB; }
            return Math.Abs(a - b) <= Math.Max(0f, tolerance);
        }
    }
}
