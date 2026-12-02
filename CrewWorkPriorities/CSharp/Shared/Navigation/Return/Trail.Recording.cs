using Barotrauma;
using FarseerPhysics;
using Microsoft.Xna.Framework;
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
            double now = Timing.TotalTime;
            if (now < nextRecord) { return; }
            nextRecord = now + RecordInterval;
            foreach (var c in Character.CharacterList)
            {
                if (c.Removed || c.IsDead || !c.IsOnPlayerTeam || !c.IsHuman) { continue; }
                bool aboard = c.CurrentHull != null && WorldState.IsCrewSub(c.Submarine);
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
                        DebugConsole.NewMessage($"[CWP 回船] {c.Name} 照原路回到船上（{c.CurrentHull.DisplayName.Value}）", Color.LightGreen);
                        Speech.Say(c, Talk.Report, Topic.Return, "我回到船上了。", $"cwptrailhome{c.ID}", 30f);
                    }
                    continue;
                }
                if (route == null || !route.Active)
                {
                    route = new Route();
                    routes[c] = route;
                }
                Add(route, new Crumb(c.WorldPosition, c.Submarine, c.CurrentHull != null));
            }
            foreach (var c in routes.Keys.Where(c => c.Removed || c.IsDead || (!routes[c].Active && now - routes[c].Ended > KeepAfterReturn)).ToList())
            {
                routes.Remove(c);
            }
            foreach (var c in steering.Keys.Where(c => c.Removed || c.IsDead).ToList()) { steering.Remove(c); }
            guided.RemoveWhere(c => c.Removed || c.IsDead);
        }

        private static void Add(Route route, Crumb crumb)
        {
            Vector2 position = crumb;
            var points = route.Points;
            if (points.Count > 0 && Vector2.DistanceSquared(points[points.Count - 1], position) < Step * Step) { return; }
            // Came back to where it was before: the way out is the shorter one, without the detour.
            for (int i = 0; i < points.Count - 2; i++)
            {
                // Not through a wall: the next room can be this close.
                if (points[i].Sub == crumb.Sub && Vector2.DistanceSquared(points[i], position) < LoopCut * LoopCut && Open(points[i], crumb))
                {
                    points.RemoveRange(i + 1, points.Count - i - 1);
                    break;
                }
            }
            if (points.Count < MaxPoints) { points.Add(crumb); }
        }

        /// <summary>No wall between two points of the same sub.</summary>
        private static bool Open(Crumb a, Crumb b) =>
            a.Sub == null || Submarine.PickBody(ConvertUnits.ToSimUnits(a.World - a.Sub.Position), ConvertUnits.ToSimUnits(b.World - b.Sub.Position),
                collisionCategory: Physics.CollisionWall) == null;
    }
}
