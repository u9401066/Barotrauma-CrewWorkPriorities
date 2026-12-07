using Barotrauma;
using FarseerPhysics;
using Microsoft.Xna.Framework;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>The swim of <see cref="AIObjectiveOutsideWeld"/>: the way round the hull, and what is in the water.</summary>
    internal sealed partial class AIObjectiveOutsideWeld
    {
        /// <summary>
        /// The next point to swim to on the way round the hull to the spot (planned again every few seconds: the sub
        /// drifts, the bot gets pushed). False: there is no way there, the trip is over.
        /// </summary>
        private bool NextOnRoute(Vector2 from, Vector2 spot, out Vector2 goal)
        {
            goal = spot;
            Vector2 origin = Leak.Submarine?.WorldPosition ?? Vector2.Zero;
            double now = Timing.TotalTime;
            if (route == null || now > routeNext)
            {
                routeNext = now + RoutePlanInterval;
                var planned = WeldReach.RouteOutside(Leak, from, spot);
                if (planned == null)
                {
                    route = null;
                    if (++noRoute < 2) { return true; }
                    TurnBack(false, $"找不到游到破洞外側的路（外側被船體或岩石擋住，還差 {Vector2.Distance(from, spot) / 100f:0.0} 公尺）");
                    return false;
                }
                noRoute = 0;
                route = planned.Select(p => p - origin).ToList();
                routeIndex = 0;
                if (!routeSaid)
                {
                    routeSaid = true;
                    float length = 0f;
                    Vector2 at = from;
                    foreach (var p in planned) { length += Vector2.Distance(at, p); at = p; }
                    DebugConsole.NewMessage($"[CWP 船外焊補] {character.Name} 繞船殼游過去：{planned.Count} 段、{length / 100f:0.0} 公尺（直線 {Vector2.Distance(from, spot) / 100f:0.0} 公尺）", Color.LightGray);
                }
            }
            while (routeIndex < route.Count - 1 && Vector2.DistanceSquared(from, route[routeIndex] + origin) < 70f * 70f) { routeIndex++; }
            goal = route[routeIndex] + origin;
            return true;
        }

        /// <summary>Nothing solid (the hull, rock) between two points in the water.</summary>
        private static bool Clear(Vector2 from, Vector2 to) =>
            Submarine.CheckVisibility(ConvertUnits.ToSimUnits(from), ConvertUnits.ToSimUnits(to), ignoreLevel: false, ignoreSubs: false, ignoreSensors: true) == null;

        /// <summary>A crewmate along the beam (it burns people too).</summary>
        private bool FriendlyInBeam(Vector2 from, Vector2 to)
        {
            foreach (var other in Character.CharacterList)
            {
                if (other == character || other.Removed || other.IsDead || other.CurrentHull != null || !HumanAIController.IsFriendly(character, other)) { continue; }
                if (Mining.SegmentDistance(other.WorldPosition, from, to) < 70f) { return true; }
            }
            return false;
        }
    }
}
