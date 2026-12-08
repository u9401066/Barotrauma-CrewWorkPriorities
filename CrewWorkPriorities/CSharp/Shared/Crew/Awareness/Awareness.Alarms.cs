using Barotrauma;
using Barotrauma.Items.Components;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>What detectors and alarms give away.</summary>
    internal static partial class Awareness
    {
        /// <summary>Smoke and water detectors at home (the sub, our station while it is home) whose output is wired to something (an alarm, a light…).</summary>
        private static void ScanDetectors()
        {
            detectors.Clear();
            foreach (var item in Item.ItemList)
            {
                if (item.Removed || !HomeScope.IsHome(item.Submarine)) { continue; }
                ItemComponent detector = item.GetComponent<SmokeDetector>();
                detector ??= item.GetComponent<WaterDetector>();
                if (detector == null || item.Connections == null) { continue; }
                if (item.Connections.Any(c => c.Name == "signal_out" && c.IsConnectedToSomething())) { detectors.Add(detector); }
            }
        }

        /// <summary>Rooms with a wired smoke detector in them (as of the last scan, every 15 seconds).</summary>
        internal static IEnumerable<Hull> SmokeDetectorRooms() =>
            detectors.Where(d => d is SmokeDetector && !d.Item.Removed && d.Item.CurrentHull != null).Select(d => d.Item.CurrentHull);

        private static void Alarms(double now)
        {
            foreach (var reactor in ShipFacts.Reactors)
            {
                // The vanilla meltdown siren.
                if (reactor.TemperatureCritical && events.TryGetValue((Kind.Overheat, reactor.Item), out var e)) { Alarm(e, reactor.Item.Name); }
            }
            foreach (var detector in detectors)
            {
                var item = detector.Item;
                if (item.Removed || item.CurrentHull is not Hull hull) { continue; }
                if (detector is SmokeDetector smoke && smoke.FireInRange)
                {
                    foreach (var other in hull.GetConnectedHulls(includingThis: true, searchDepth: 10, ignoreClosedGaps: true))
                    {
                        if (!events.TryGetValue((Kind.Fire, other), out var e)) { continue; }
                        if (other.FireSources.Any(fs => fs.IsInDamageRange(item.WorldPosition, Math.Max(fs.DamageRange * 2f, 500f)))) { Alarm(e, item.Name); }
                    }
                }
                else if (detector is WaterDetector water && water.WaterDetected && !hull.IsWetRoom)
                {
                    Observe(hull, now);
                    foreach (var gap in hull.ConnectedGaps)
                    {
                        if (!gap.IsRoomToRoom && events.TryGetValue((Kind.Breach, gap), out var e)) { Alarm(e, item.Name); }
                    }
                }
            }
        }

        private static void Alarm(Event e, string source)
        {
            foreach (var c in crew)
            {
                // Everyone at home hears it: the sub's alarm in the joined station, the station's aboard.
                if (HomeScope.IsHome(c.Submarine)) { e.Knowers.Add(c); }
            }
            e.Broadcast = true;
            if (e.Alarmed) { return; }
            e.Alarmed = true;
            alarms.Add((source, Describe(e)));
        }
    }
}
