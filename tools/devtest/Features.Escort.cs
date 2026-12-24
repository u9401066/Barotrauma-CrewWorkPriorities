// What the test harness reads and sets in Escort's classes, each member a part of its class (2.27.0 R4: it stood among the feature's own
// code). A member the harness no longer calls is deleted.
using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    internal static partial class Scooters
    {
        /// <summary>Changes recorded within the last <paramref name="window"/> seconds, oldest first (the smoke check reads them).</summary>
        internal static List<Change> RecentChanges(double window)
        {
            double now = GameClock.Now;
            return flips.Where(c => now - c.Time <= window && !c.Bot.Removed).ToList();
        }
    }

    internal sealed partial class AIObjectiveEscort
    {
        /// <summary>Stepping out of the line right now (the smoke check reads it).</summary>
        internal bool SteppingAside => steppingAside;

        /// <summary>Following its charge right now (the job, with its go-to in place; the smoke check reads it).</summary>
        internal bool FollowingNow => job == Job.Follow && follow != null && subObjectives.Contains(follow);
    }
}
