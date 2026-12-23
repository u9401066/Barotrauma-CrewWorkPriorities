// 2.22.0 P2 (M1, design §3.11): the suit run's lethal-pressure forecast into the ship's ledger. Called by the 維生 domain's
// Detect stage; returns how many countdowns it wrote.
using Barotrauma;
using System;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The suit run's lethal-pressure forecast into the ship's ledger (2.22.0 M1): each room's <see cref="Lethal"/> as the
    /// suit run sampled it (the water the crew knows of, its known breaches), copied as a Life countdown while it runs.
    /// Only while the suit run is sampling (damage control's suit-up): between samples the rooms keep their last state and
    /// <see cref="Lethal"/> would count it down from an old sample, which says nothing about now.
    /// </summary>
    internal static partial class SuitRun
    {
        /// <summary>A sample older than this many seconds is not this second's (the suit run samples once a second while it runs).</summary>
        private const double LedgerFresh = 2.0;
        /// <summary>Game seconds the writer last ran (NaN: never), for the live check.</summary>
        private static ref double pressureRan => ref Mine.pressureRan;

        /// <summary>Game seconds <see cref="LedgerPressure"/> last ran (NaN: never).</summary>
        internal static double LedgerRan => pressureRan;

        /// <summary>The rooms were sampled recently enough at <paramref name="now"/> for their forecast to stand.</summary>
        private static bool Fresh(double now) => now >= sampledAt && now - sampledAt <= LedgerFresh;

        /// <summary>One Pressure countdown per room with a running forecast (Estimated: from known water and breaches); returns how many it wrote.</summary>
        internal static int LedgerPressure(DetectContext c)
        {
            pressureRan = c.Now;
            if (!Fresh(c.Now)) { return 0; }
            int n = 0;
            foreach (var h in roomStates.Keys)
            {
                if (h.Removed) { continue; }
                float seconds = Lethal(h);
                if (float.IsInfinity(seconds) || float.IsNaN(seconds)) { continue; }
                string name = Storage.HullName(h);
                c.Clock(new Countdown(new StockId(StockKind.Pressure, h.ID), seconds, WorkClass.Life, Basis.Estimated,
                    seconds <= 0f ? $"{name} 已經是致命水壓" : $"{name} 將有致命水壓（{seconds:0} 秒）", site: h.ID));
                n++;
            }
            return n;
        }

        /// <summary>
        /// The live check's other path: the soonest room's <see cref="Lethal"/> now, if the rooms were fresh at
        /// <paramref name="at"/> (infinite otherwise); <paramref name="comparable"/> is false once a newer sample replaced
        /// the one the ledger copied at <paramref name="at"/>.
        /// </summary>
        internal static float SoonestLethal(double at, out bool comparable)
        {
            comparable = sampledAt <= at;
            if (!Fresh(at)) { return float.PositiveInfinity; }
            float soonest = float.PositiveInfinity;
            foreach (var h in roomStates.Keys)
            {
                float seconds = h.Removed ? float.PositiveInfinity : Lethal(h);
                if (!float.IsNaN(seconds)) { soonest = Math.Min(soonest, seconds); }
            }
            return soonest;
        }
    }
}
