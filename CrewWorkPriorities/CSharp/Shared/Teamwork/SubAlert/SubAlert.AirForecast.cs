using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// When an air forecast is worth saying. The forecast is this second's fall drawn out to the end (DamageControl.UpdateAir), so
    /// a generator starved of power for a few seconds, or a door opened on a room with less air, gave "about 75 seconds of
    /// air" (play 12-22: ten radio warnings in 40 minutes, none came true). A forecast is now said only once it has held: the
    /// room's countdown ran without a break and really went down with the clock for <see cref="HoldFor"/>.
    /// </summary>
    internal static partial class SubAlert
    {
        /// <summary>The longest a forecast is watched before it is said (s; APPROX).</summary>
        private const double HoldMax = 20.0;
        /// <summary>The share of the forecast's time it is watched for: a short one is said sooner.</summary>
        private const float HoldShare = 0.25f;
        /// <summary>A countdown not seen running for this long starts over (the report runs once a second).</summary>
        private const double HoldBreak = 3.0;
        /// <summary>The countdown may stay this share of the watched time above what the clock says (the fall is never even).</summary>
        private const double HoldSlack = 0.5;

        /// <summary>A forecast being watched.</summary>
        private struct Watched
        {
            /// <summary>Since when, how many seconds it gave then, and when it last ran.</summary>
            public double Since, Seconds, Seen;
            /// <summary>When the countdown began to run, and the shortest forecast since.</summary>
            public double Began, Shortest;
            /// <summary>It held once: news until its episode ends.</summary>
            public bool Holds;
        }

        /// <summary>The air forecasts running now, by room.</summary>
        private static readonly Dictionary<int, Watched> airWatched = new Dictionary<int, Watched>();

        /// <summary>How long a forecast of this many seconds has to hold before it is said.</summary>
        private static double HoldFor(double seconds) => Math.Min(HoldMax, seconds * HoldShare);

        /// <summary>
        /// This second's look at a room's air forecast; true once it has held. Below the line already: at once (that is no
        /// forecast). One that stands still or goes up is watched afresh from here.
        /// </summary>
        private static bool AirHolds(int site, float seconds, double now)
        {
            if (seconds < 1f) { return true; }
            bool known = airWatched.TryGetValue(site, out var w) && now - w.Seen < HoldBreak;
            double watched = known ? now - w.Since : 0.0;
            if (!known || (!w.Holds && seconds > w.Seconds - watched * HoldSlack + 1.0))
            {
                w = new Watched { Since = now, Seconds = seconds, Began = known ? w.Began : now, Shortest = known ? w.Shortest : seconds };
            }
            else if (watched >= HoldFor(w.Seconds)) { w.Holds = true; }
            w.Seen = now;
            w.Shortest = Math.Min(w.Shortest, seconds);
            airWatched[site] = w;
            return w.Holds;
        }

        /// <summary>Forgets the forecasts that stopped running; one that would have gone out on the radio before 2.23.1 and didn't hold is noted.</summary>
        private static void TrimAirWatched(double now)
        {
            if (airWatched.Count == 0) { return; }
            foreach (int site in airWatched.Where(p => now - p.Value.Seen >= HoldBreak).Select(p => p.Key).ToList())
            {
                var w = airWatched[site];
                if (!w.Holds && w.Shortest < AirRadio)
                {
                    Journal.Verbose("通報", $"{Storage.HullName(Leases.HullOf(site))}一帶的空氣一度像是只剩 {w.Shortest:0} 秒，{w.Seen - w.Began:0} 秒後就不掉了 → 沒說");
                }
                airWatched.Remove(site);
            }
        }

        /// <summary>The room's air forecast held (the away alert asks; the report asked AirHolds this second).</summary>
        private static bool AirHeld(int site, float seconds) => seconds < 1f || (airWatched.TryGetValue(site, out var w) && w.Holds);
    }
}
