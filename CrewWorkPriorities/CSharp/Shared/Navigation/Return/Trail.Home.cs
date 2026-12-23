using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>Steering home along it.</summary>
    internal static partial class Trail
    {
        private static HashSet<AIObjectiveReturn> redirected => Mine.redirected;

        /// <summary>
        /// Prefix of AIObjectiveReturn.FindAirlockHull. Vanilla takes a hull flagged as an airlock over any other way in,
        /// on any friendly sub; many subs (K-01 Nautilus) have none flagged (Hull.IsAirlock is unreliable), so a bot
        /// ordered back out in the water swims to the level's outpost airlock instead, out of radio range, while the
        /// player waits aboard. A managed bot heads for the nearest way in it can open
        /// (<see cref="AIObjectiveLeaveSub.WayThrough"/>) of the sub it was ordered back to.
        /// </summary>
        public static bool FindAirlockPrefix(AIObjectiveReturn __instance, ref Hull __result)
        {
            try
            {
                if (!Settings.Enabled || !Config.Enabled || !Config.IsAuthority) { return true; }
                var bot = __instance.character;
                var target = __instance.Target;
                if (bot == null || !Config.IsManagedBot(bot) || target == null || !WorldState.IsCrewSub(target)) { return true; }
                var unreachable = (bot.AIController as HumanAIController)?.UnreachableHulls;
                Hull best = null;
                float bestScore = float.MaxValue;
                foreach (var hull in Hull.HullList)
                {
                    if (hull.Removed || hull.Submarine == null || !WorldState.IsCrewSub(hull.Submarine) || (unreachable != null && unreachable.Contains(hull))) { continue; }
                    if (!Escort.BySea(hull)) { continue; }
                    // The sub it was ordered back to first; a docked shuttle of ours only if that one has no way in. A door this bot can't open
                    // last, never left to vanilla: it would swim to the level's outpost.
                    float score = Vector2.Distance(hull.WorldPosition, bot.WorldPosition) + (hull.Submarine == target ? 0f : 100000f) +
                        (AIObjectiveLeaveSub.WayThrough(hull, bot) ? 0f : 1000000f);
                    if (score >= bestScore) { continue; }
                    best = hull;
                    bestScore = score;
                }
                if (best == null) { return true; }
                if (redirected.Count > 64) { redirected.Clear(); }
                if (redirected.Add(__instance))
                {
                    Log.Line($"[CWP 回船] {bot.Name} 返回 {target.Info?.Name}：從 {best.DisplayName.Value} 進去（{Where(bot)}；原版會挑「氣閘」標記的房間，常常是前哨站的）", Color.LightBlue);
                }
                __result = best;
                return false;
            }
            catch (Exception e)
            {
                ModLog.Error("Trail.FindAirlock", e);
                return true;
            }
        }

        /// <summary>
        /// From <see cref="Travel.GoToActPrefix"/>: a managed bot out in the water heading for a room of our sub it can't
        /// see (rock in between) swims a recorded route instead; false = handled here, vanilla's pathing skipped this frame.
        /// </summary>
        internal static bool GoToAct(AIObjectiveGoTo goTo, Character bot, float deltaTime)
        {
            if (!Settings.Enabled || bot.CurrentHull != null) { return true; }
            // In the hatch already: the way in is vanilla's.
            if (bot.Submarine != null && HomeScope.IsHome(bot.Submarine)) { return true; }
            if (!Destination(goTo.Target, out Vector2 destination))
            {
                if (lastSkip.Count > 64) { lastSkip.Clear(); }
                lastSkip[bot] = $"目的地不在本船：{Describe(goTo.Target)}";
                return true;
            }
            lastSkip.Remove(bot);
            bool handled = SteerHome(bot, destination, deltaTime);
            if (steering.TryGetValue(bot, out var s))
            {
                s.Goal = Describe(goTo.Target);
                s.LastCall = GameClock.Now;
            }
            return !handled;
        }

        /// <summary>The goal is somewhere in a room of our sub, or of our station joined to it (a hull, an item or a crewmate in one).</summary>
        private static bool Destination(ISpatialEntity target, out Vector2 position)
        {
            position = Vector2.Zero;
            Hull hull = target switch
            {
                Hull h => h,
                Item i => i.CurrentHull,
                Character c => c.CurrentHull,
                _ => null
            };
            if (hull == null || !HomeScope.IsHome(hull.Submarine)) { return false; }
            position = target.WorldPosition;
            return true;
        }

        private static bool SteerHome(Character bot, Vector2 destination, float deltaTime)
        {
            double now = GameClock.Now;
            if (!steering.TryGetValue(bot, out var s))
            {
                s = new Steer();
                steering[bot] = s;
            }
            if (now < s.PauseUntil)
            {
                s.Decision = "暫停中";
                // Vanilla's turn; with no way either it would swim straight at the sub, often back into the ruin.
                if ((bot.AIController as HumanAIController)?.PathSteering?.CurrentPath?.Unreachable != true || now - s.PauseStart < 2.0) { return false; }
                bot.AIController.SteeringManager.Reset();
                return true;
            }
            s.PauseStart = now;
            // Open water to the sub: vanilla manages from here.
            if (Clear(bot, destination))
            {
                s.Route = null;
                s.Decision = "看得到目的地（交給原版）";
                return false;
            }
            if (s.Route == null || s.Index >= s.Route.Points.Count)
            {
                if (now < s.SpentUntil || !PickRoute(bot, s))
                {
                    s.Decision = "附近沒有路線";
                    if (NoWayHome(bot, s, now)) { return true; }
                    s.PauseUntil = now + 2.0;
                    return false;
                }
                s.LostSince = double.NaN;
                s.Started = now;
                s.LastProgress = now;
                s.BestDistance = float.MaxValue;
                s.NextScan = 0.0;
            }
            var points = s.Route.Points;
            // Cut corners: the point nearest home along the route that is in sight from here.
            if (now >= s.NextScan)
            {
                s.NextScan = now + ScanInterval;
                for (int i = 0; i < s.Index; i++)
                {
                    if (points[i].Inside) { continue; }
                    if (Vector2.DistanceSquared(points[i], bot.WorldPosition) > JoinRange * JoinRange * 4f || !Roomy(bot, points[i])) { continue; }
                    s.Index = i;
                    s.BestDistance = float.MaxValue;
                    s.LastProgress = now;
                    break;
                }
            }
            if (points[s.Index].Inside && !SkipInside(bot, s))
            {
                // From here it went through a wreck or a ruin: not back in there.
                s.Route = null;
                s.PauseUntil = now + 10.0;
                s.Decision = "路線接下來在沉船或遺跡裡（交給原版）";
                return false;
            }
            Vector2 goal = points[s.Index];
            float distance = Vector2.Distance(bot.WorldPosition, goal);
            if (distance < ArriveRange)
            {
                if (s.Index == 0)
                {
                    s.Route = null;
                    if (Vector2.DistanceSquared(goal, destination) > AtSub * AtSub)
                    {
                        // The sub isn't where it left it: the route leads nowhere now.
                        s.SpentUntil = now + 60.0;
                        s.Decision = "到路線起點，但船不在那裡了";
                        return false;
                    }
                    // End of the route (just outside the hatch it left by): vanilla takes it in.
                    s.PauseUntil = now + 10.0;
                    s.Decision = "到路線起點（交給原版）";
                    return false;
                }
                if (points[s.Index - 1].Inside)
                {
                    if (SkipInside(bot, s)) { return true; }
                    s.Route = null;
                    s.PauseUntil = now + 10.0;
                    s.Decision = "路線接下來在沉船或遺跡裡（交給原版）";
                    return false;
                }
                s.Index--;
                s.BestDistance = float.MaxValue;
                s.LastProgress = now;
                goal = points[s.Index];
                distance = Vector2.Distance(bot.WorldPosition, goal);
            }
            if (distance < s.BestDistance - StuckProgress)
            {
                s.BestDistance = distance;
                s.LastProgress = now;
            }
            else if (now - s.LastProgress > StuckTime / 2 && s.Around != s.Index && Travel.Settings.Unsnag && LocalPath.Plan(bot, goal) != null)
            {
                // Held up at an edge (once for each point): around it first.
                s.Around = s.Index;
                s.LastProgress = now;
                s.BestDistance = float.MaxValue;
            }
            else if (now - s.LastProgress > StuckTime)
            {
                s.Stucks++;
                if (s.Stucks >= MaxStucks)
                {
                    GiveUp(bot, s, now);
                    return false;
                }
                // Can't get to this point: aim one further along the way home.
                s.Index = Math.Max(0, s.Index - 1);
                s.BestDistance = float.MaxValue;
                s.LastProgress = now;
            }
            if (!s.Announced)
            {
                s.Announced = true;
                guidedTotal++;
                guided.Add(bot);
                float length = 0f;
                for (int i = 1; i <= s.Index && i < points.Count; i++) { length += Vector2.Distance(points[i - 1], points[i]); }
                Log.Line($"[CWP 回船] {bot.Name} 看不到船（{Where(bot)}，中間有岩壁）→ 照出去時的路線游回去（約 {length * Physics.DisplayToRealWorldRatio:0} 公尺）", Color.LightBlue);
                Speech.Say(bot, Talk.Report, Topic.Return, $"我在{Where(bot)}，照原路游回船上。", $"cwptrailstart{bot.ID}", 60f);
                s.LastReport = now;
            }
            else if (Settings.ReportInterval > 0f && now - s.LastReport > Settings.ReportInterval)
            {
                s.LastReport = now;
                Speech.Say(bot, Talk.Report, Topic.Return, $"還在回船的路上，現在在{Where(bot)}。", $"cwptrailon{bot.ID}", Settings.ReportInterval);
            }
            if (bot.AIController is not HumanAIController ai) { return false; }
            s.Decision = $"游向第 {s.Index} 點（{distance / 100f:0} 公尺）";
            Vector2 direction = goal - bot.WorldPosition;
            if (direction.LengthSquared() > 1f) { direction = Vector2.Normalize(direction); }
            Scooters.Drive(bot, goal, distance + s.Index * 300f);
            ai.SteeringManager.SteeringManual(deltaTime, direction);
            // In a gap between a hull and the rock avoiding them pushes it back out: the points were swum, they fit.
            if (distance > AvoidRange) { ai.SteeringManager.SteeringAvoid(deltaTime, 3f, 0.5f); }
            return true;
        }

        private const float AvoidRange = 300f;

        /// <summary>The route went through a wreck or ruin: on from the last point before it that can be seen from here.</summary>
        private static bool SkipInside(Character bot, Steer s)
        {
            var points = s.Route.Points;
            for (int i = s.Index - 1; i >= 0; i--)
            {
                if (points[i].Inside || Vector2.DistanceSquared(points[i], bot.WorldPosition) > JoinRange * JoinRange * 4f || !Clear(bot, points[i])) { continue; }
                s.Index = i;
                s.BestDistance = float.MaxValue;
                s.LastProgress = GameClock.Now;
                s.Decision = "跳過在沉船或遺跡裡的那段";
                return true;
            }
            return false;
        }

        /// <summary>A straight line there with room for a body, not only for a ray (cut corners got them caught on edges).</summary>
        private static bool Roomy(Character bot, Vector2 world) => Clear(bot, world) && LocalPath.Clear(bot, world);

        /// <summary>
        /// No recorded way and vanilla has none either for a while: stays where it is and says so, instead of swimming
        /// against the rock (or back into the wreck) until its air runs out.
        /// </summary>
        private static bool NoWayHome(Character bot, Steer s, double now)
        {
            var steeringNow = (bot.AIController as HumanAIController)?.PathSteering;
            if (steeringNow?.CurrentPath == null || !steeringNow.CurrentPath.Unreachable)
            {
                s.LostSince = double.NaN;
                return false;
            }
            if (double.IsNaN(s.LostSince)) { s.LostSince = now; }
            // R20 hold: lost for LostTime before vanilla gets a look
            if (now - s.LostSince < LostTime) { return false; }
            // Vanilla gets another look every now and then (the sub may have come closer).
            if ((now - s.LostSince) % LostLook < 2.0) { return false; }
            s.Decision = "沒有回船的路，原地等";
            bot.AIController.SteeringManager.Reset();
            if (now - s.LastReport > 60.0)
            {
                s.LastReport = now;
                Log.Line($"[CWP 回船] {bot.Name} 沒有回船的路（{Where(bot)}）→ 留在原地等人帶路", Color.Orange);
                Speech.Say(bot, Talk.Help, Topic.Return, $"我在{Where(bot)}，找不到回船的路！請來帶路，或把船開近一點。", $"cwptraillost{bot.ID}", 60f);
            }
            return true;
        }

        /// <summary>A route that starts farther than this from where the bot is heading isn't a way home any more.</summary>
        private const float AtSub = 4000f;
        private const double LostTime = 8.0;
        private const double LostLook = 20.0;

        /// <summary>Its own route if it is on it; else the crewmate's route with a point nearest to it in sight (players first).</summary>
        private static bool PickRoute(Character bot, Steer s)
        {
            if (routes.TryGetValue(bot, out var own) && own.Active && own.Points.Count > 1 && !own.Points[own.Points.Count - 1].Inside &&
                Vector2.DistanceSquared(own.Points[own.Points.Count - 1], bot.WorldPosition) < JoinRange * JoinRange)
            {
                s.Route = own;
                s.Index = own.Points.Count - 1;
                // The place on it nearest home in sight: its end can be the stretch it just came out of the ruin by.
                for (int i = 0; i < s.Index; i++)
                {
                    if (own.Points[i].Inside || Vector2.DistanceSquared(own.Points[i], bot.WorldPosition) > JoinRange * JoinRange || !Clear(bot, own.Points[i])) { continue; }
                    s.Index = i;
                }
                return true;
            }
            Route best = null;
            int bestIndex = -1;
            float bestScore = float.MaxValue;
            foreach (var pair in routes)
            {
                var points = pair.Value.Points;
                for (int i = 0; i < points.Count; i++)
                {
                    if (points[i].Inside) { continue; }
                    float d = Vector2.DistanceSquared(points[i], bot.WorldPosition);
                    if (d > JoinRange * JoinRange) { continue; }
                    // Nearer home along the route is better; a player's route (they found the way) a little more so.
                    float score = i * Step + (float)Math.Sqrt(d) - (pair.Key.IsBot ? 0f : 200f);
                    if (score >= bestScore || !Clear(bot, points[i])) { continue; }
                    best = pair.Value;
                    bestIndex = i;
                    bestScore = score;
                }
            }
            if (best == null) { return false; }
            s.Route = best;
            s.Index = bestIndex;
            return true;
        }

        private static void GiveUp(Character bot, Steer s, double now)
        {
            stuckTotal++;
            s.Route = null;
            s.Stucks = 0;
            s.PauseUntil = now + PauseAfterGiveUp;
            Log.Line($"[CWP 回船] {bot.Name} 照原路也過不去（{Where(bot)}）→ 交回原版尋路 {PauseAfterGiveUp:0} 秒後再試", Color.Orange);
            Speech.Say(bot, Talk.Help, Topic.Return, $"我卡在外面回不去，在{Where(bot)}，需要人帶路！", $"cwptrailstuck{bot.ID}", 60f);
        }
    }
}
