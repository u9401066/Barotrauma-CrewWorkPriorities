using Barotrauma;
using FarseerPhysics;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>Recording the way out.</summary>
    internal static partial class Trail
    {
        /// <summary>From the per-bot tick; does its work twice a second for the whole crew (players included).</summary>
        public static void Update()
        {
            if (!Settings.Enabled || !Config.Enabled || !Config.IsAuthority) { return; }
            double now = GameClock.Now;
            if (!Cadence.Due(ref nextRecord, now, RecordInterval)) { return; }
            foreach (var c in Character.CharacterList)
            {
                if (c.Removed || c.IsDead || !c.OnOurTeam() || !c.IsHuman) { continue; }
                bool aboard = c.CurrentHull != null && HomeScope.IsHome(c.Submarine);
                routes.TryGetValue(c, out var route);
                if (aboard)
                {
                    if (route != null && route.Active)
                    {
                        route.Active = false;
                        route.Ended = now;
                    }
                    steering.Remove(c);
                    if (guided.Remove(c))
                    {
                        arrivedTotal++;
                        Log.Line($"[CWP 回船] {c.Name} 照原路回到船上（{c.CurrentHull.DisplayName.Value}）", Color.LightGreen);
                        Speech.Say(c, Talk.Report, Topic.Return, "我回到船上了。", $"cwptrailhome{c.ID}", 30f);
                    }
                    continue;
                }
                if (route == null || !route.Active)
                {
                    route = new Route();
                    routes[c] = route;
                }
                Record(route.Points, new Crumb(c.WorldPosition, c.Submarine, c.CurrentHull != null), OpenWater);
            }
            foreach (var c in routes.Keys.Where(c => c.Removed || c.IsDead || (!routes[c].Active && now - routes[c].Ended > KeepAfterReturn)).ToList())
            {
                routes.Remove(c);
            }
            foreach (var c in steering.Keys.Where(c => c.Removed || c.IsDead).ToList()) { steering.Remove(c); }
            guided.RemoveWhere(c => c.Removed || c.IsDead);
        }

        /// <summary>Cut a loop only when the old point can reach the new one without crossing a wall.</summary>
        internal static void Record(List<Crumb> points, Crumb crumb, Func<Vector2, Vector2, bool> openWater)
        {
            Vector2 position = crumb;
            if (points.Count > 0 && Vector2.DistanceSquared(points[points.Count - 1], position) < Step * Step) { return; }
            // A winding passage can put many old points across a rock. Keep the detour if the budget runs out.
            int probes = 0;
            for (int i = 0; i < points.Count - 2; i++)
            {
                if (points[i].Sub != crumb.Sub || Vector2.DistanceSquared(points[i], position) >= LoopCut * LoopCut) { continue; }
                if (crumb.Sub == null)
                {
                    if (++probes > 3) { break; }
                    if (!openWater(points[i], position)) { continue; }
                }
                else if (!Open(points[i], crumb)) { continue; }
                points.RemoveRange(i + 1, points.Count - i - 1);
                break;
            }
            if (points.Count < MaxPoints) { points.Add(crumb); }
        }

        private static bool OpenWater(Vector2 a, Vector2 b) =>
            Submarine.CheckVisibility(ConvertUnits.ToSimUnits(a), ConvertUnits.ToSimUnits(b),
                ignoreLevel: false, ignoreSubs: false, ignoreSensors: true) == null;

        /// <summary>No wall between two points of the same sub.</summary>
        private static bool Open(Crumb a, Crumb b) =>
            Submarine.PickBody(ConvertUnits.ToSimUnits(a.World - a.Sub.Position), ConvertUnits.ToSimUnits(b.World - b.Sub.Position),
                collisionCategory: Physics.CollisionWall) == null;
    }
}
