// What the test harness reads and sets in Crew's classes, each member a part of its class (2.27.0 R4: it stood among the feature's own
// code). A member the harness no longer calls is deleted.
using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    internal static partial class Awareness
    {
        /// <summary>Rooms with a wired smoke detector in them (as of the last scan, every 15 seconds).</summary>
        internal static IEnumerable<Hull> SmokeDetectorRooms() =>
            detectors.Where(d => d is SmokeDetector && !d.Item.Removed && d.Item.CurrentHull != null).Select(d => d.Item.CurrentHull);

        /// <summary>
        /// The test harness: this crew member reports what is in that room (reportbreach, reportintruders…) as with vanilla's
        /// report buttons, so a scenario doesn't depend on who happens to look into the room.
        /// </summary>
        internal static void Report(Character reporter, string order, Hull hull)
        {
            if (OrderPrefab.Prefabs.TryGet(order.ToIdentifier(), out OrderPrefab prefab)) { Reported(reporter, new Order(prefab, hull, null, reporter), hull); }
        }
    }

    internal static partial class HomeScope
    {
        /// <summary>
        /// A resident machine of the station (Home &amp; Harbor's workstation, pen, planter: every resource generator) by its
        /// component types' names, as declared to <see cref="HomeFacts"/> (2.22.7, H1: the names are the adapter's; none
        /// declared: false).
        /// </summary>
        internal static bool IsHarborMachineType(IReadOnlyList<string> typeNames) => HomeFacts.KindOfChain(typeNames) != 0;
    }
}
