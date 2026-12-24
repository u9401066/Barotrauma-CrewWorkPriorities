// What the test harness reads and sets in Navigation's classes, each member a part of its class (2.27.0 R4: it stood among the feature's own
// code). A member the harness no longer calls is deleted.
using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    internal static partial class Doorways
    {
        /// <summary>Why an open way out is left as it is (see the overload); null: it should be closed.</summary>
        internal static string WhyLeave(Door door, out bool urgent) => WhyLeave(door, out urgent, null);
    }

    internal static partial class Stranded
    {
        /// <summary>Idle in a site this long so far (the smoke check reads it); 0 if not idling there.</summary>
        internal static double IdleFor(Character bot) => idleSince.TryGetValue(bot, out double since) ? GameClock.Now - since : 0.0;
    }

    internal static partial class Trail
    {
        /// <summary>Tests: whether this module is steering the bot home right now, else why it isn't.</summary>
        internal static string DebugState(Character bot) =>
            steering.TryGetValue(bot, out var s) && GameClock.Now - s.LastCall < 0.5 ? $"回航路線：往 {s.Goal}（第 {s.Index} 點）" : lastSkip.TryGetValue(bot, out string why) ? $"回航路線沒接手：{why}" : "回航路線沒接手";

        /// <summary>Dev harness: the bot's way out as if it had just swum it.</summary>
        internal static void TestRoute(Character bot, List<Vector2> points)
        {
            var route = new Route();
            route.Points.AddRange(points.Select(p => new Crumb(p, null)));
            routes[bot] = route;
            steering.Remove(bot);
        }

        /// <summary>Dev harness: the way from our sub to where it was put, as if it had swum it.</summary>
        internal static void TestPrepend(Character c, List<Vector2> points)
        {
            if (!routes.TryGetValue(c, out var route) || !route.Active) { routes[c] = route = new Route(); }
            route.Points.InsertRange(0, points.Select(p => new Crumb(p, null)));
            steering.Remove(c);
        }

        /// <summary>Dev harness: what the bot's route-following is doing.</summary>
        internal static string TestState(Character bot)
        {
            string skip = lastSkip.TryGetValue(bot, out var why) ? $"｜{why}" : "";
            if (!steering.TryGetValue(bot, out var s)) { return "沒在用路線" + skip; }
            string route = s.Route == null ? "沒有路線" : $"路線 {s.Index}/{s.Route.Points.Count}，卡住 {s.Stucks} 次";
            return $"{route}｜{s.Decision}｜目的地 {s.Goal}｜{GameClock.Now - s.LastCall:0.0} 秒前{skip}";
        }
    }
}
