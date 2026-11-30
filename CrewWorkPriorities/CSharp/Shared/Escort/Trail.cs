using Barotrauma;
using FarseerPhysics;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 回航路線 (the way back). Out in the water vanilla finds its way with the level's waypoints, which don't reach into
    /// side caves, mining pockets or a maze level's passages: a bot ordered back (vanilla "return", find safety, CWP's
    /// come-aboard, an escort heading in after its charge) swims against the rock, retries, and stays out there until
    /// its air runs out while the player waits aboard. Here every crewmate's way out (players and bots) is recorded as
    /// they swim — a point every metre or so, loops cut out — and a bot heading for a room of our sub that the rock hides
    /// swims the recorded route back: its own, else a crewmate's route it can see from where it is. As soon as the way
    /// to the sub is open water, vanilla takes over again. On the way it radios where it is; stuck, it says so.
    /// </summary>
    internal static class Trail
    {
        /// <summary>&lt;Trail&gt;: bots out in the water swim the recorded way back when the sub is out of sight.</summary>
        internal static class Settings
        {
            public static bool Enabled = true;
            /// <summary>Seconds between "still on my way" radio reports (0 = only when stuck or back).</summary>
            public static float ReportInterval = 60f;

            public static void Load(SectionReader r)
            {
                Enabled = r.Bool("enabled", true);
                ReportInterval = r.Float("report", 60f, 0f, 600f);
            }
        }

        private const double RecordInterval = 0.5;
        /// <summary>Spacing of the recorded points.</summary>
        private const float Step = 100f;
        /// <summary>Back within this of an earlier point: the detour since then is cut out.</summary>
        private const float LoopCut = 90f;
        private const int MaxPoints = 2000;
        /// <summary>A route stays usable this long after its owner is back aboard (bots still out can use the player's).</summary>
        private const double KeepAfterReturn = 900.0;
        /// <summary>Another crewmate's route counts if one of its points is this close and in sight.</summary>
        private const float JoinRange = 600f;
        private const float ArriveRange = 70f;
        private const double ScanInterval = 0.5;
        private const double StuckTime = 6.0;
        private const float StuckProgress = 40f;
        private const int MaxStucks = 4;
        private const double PauseAfterGiveUp = 20.0;
        private static readonly string[] Bearings = { "右", "右上", "上", "左上", "左", "左下", "下", "右下" };

        private sealed class Route
        {
            public readonly List<Vector2> Points = new List<Vector2>();
            public bool Active = true;
            public double Ended;
        }

        private sealed class Steer
        {
            public Route Route;
            public int Index;
            public double NextScan;
            public float BestDistance = float.MaxValue;
            public double LastProgress;
            public int Stucks;
            public double PauseUntil;
            public double Started;
            public bool Announced;
            public double LastReport;
            /// <summary>Last decision and goal, for the dev harness and cwp_status.</summary>
            public string Decision = "";
            public string Goal = "";
            public double LastCall;
        }

        private static readonly Dictionary<Character, string> lastSkip = new Dictionary<Character, string>();

        private static readonly Dictionary<Character, Route> routes = new Dictionary<Character, Route>();
        private static readonly Dictionary<Character, Steer> steering = new Dictionary<Character, Steer>();
        /// <summary>Bots that used a route this trip (a "back aboard" line when they make it).</summary>
        private static readonly HashSet<Character> guided = new HashSet<Character>();
        private static double nextRecord;
        private static int guidedTotal, arrivedTotal, stuckTotal;

        public static void Reset()
        {
            routes.Clear();
            steering.Clear();
            chase.Clear();
            guided.Clear();
            redirected.Clear();
            lastSkip.Clear();
            nextRecord = 0.0;
            guidedTotal = arrivedTotal = stuckTotal = 0;
        }

        // ---------------------------------------------------------------- recording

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
                Add(route, c.WorldPosition);
            }
            foreach (var c in routes.Keys.Where(c => c.Removed || c.IsDead || (!routes[c].Active && now - routes[c].Ended > KeepAfterReturn)).ToList())
            {
                routes.Remove(c);
            }
            foreach (var c in steering.Keys.Where(c => c.Removed || c.IsDead).ToList()) { steering.Remove(c); }
            guided.RemoveWhere(c => c.Removed || c.IsDead);
        }

        private static void Add(Route route, Vector2 position)
        {
            var points = route.Points;
            if (points.Count > 0 && Vector2.DistanceSquared(points[points.Count - 1], position) < Step * Step) { return; }
            // Came back to where it was before: the way out is the shorter one, without the detour.
            for (int i = 0; i < points.Count - 2; i++)
            {
                if (Vector2.DistanceSquared(points[i], position) < LoopCut * LoopCut)
                {
                    points.RemoveRange(i + 1, points.Count - i - 1);
                    break;
                }
            }
            if (points.Count < MaxPoints) { points.Add(position); }
        }

        // ---------------------------------------------------------------- steering

        private static readonly HashSet<AIObjectiveReturn> redirected = new HashSet<AIObjectiveReturn>();

        /// <summary>
        /// Prefix of AIObjectiveReturn.FindAirlockHull. Vanilla takes a hull flagged as an airlock over any other way in,
        /// on any friendly sub; many subs (K-01 Nautilus) have none flagged (Hull.IsAirlock is unreliable), so a bot
        /// ordered back out in the water swims to the level's outpost airlock instead, out of radio range, while the
        /// player waits aboard. A managed bot heads for the nearest way in (a room with a door or hatch to the sea, or
        /// one named an airlock) of the sub it was ordered back to.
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
                    if (hull.Removed || hull.Submarine == null || !WorldState.IsCrewSub(hull.Submarine) || !Escort.IsExit(hull)) { continue; }
                    if (unreachable != null && unreachable.Contains(hull)) { continue; }
                    // The sub it was ordered back to first; a docked shuttle of ours only if that one has no way in.
                    float score = Vector2.Distance(hull.WorldPosition, bot.WorldPosition) + (hull.Submarine == target ? 0f : 100000f);
                    if (score >= bestScore) { continue; }
                    best = hull;
                    bestScore = score;
                }
                if (best == null) { return true; }
                if (redirected.Count > 64) { redirected.Clear(); }
                if (redirected.Add(__instance))
                {
                    DebugConsole.NewMessage($"[CWP 回船] {bot.Name} 返回 {target.Info?.Name}：從 {best.DisplayName.Value} 進去（{Where(bot)}；原版會挑「氣閘」標記的房間，常常是前哨站的）", Color.LightBlue);
                }
                __result = best;
                return false;
            }
            catch (Exception e)
            {
                Patches.Log("Trail.FindAirlock", e);
                return true;
            }
        }

        /// <summary>
        /// Prefix of AIObjectiveGoTo.Act: a managed bot out in the water heading for a room of our sub it can't see
        /// (rock in between) swims a recorded route instead; false = handled here, vanilla's pathing skipped this frame.
        /// </summary>
        public static bool GoToActPrefix(AIObjectiveGoTo __instance, float deltaTime)
        {
            try
            {
                if (!Settings.Enabled || !Config.Enabled || !Config.IsAuthority) { return true; }
                var bot = __instance.character;
                if (bot == null || !bot.IsBot || bot.IsIncapacitated || bot.CurrentHull != null || !Config.IsManagedBot(bot)) { return true; }
                // In the hatch already: the way in is vanilla's.
                if (bot.Submarine != null && WorldState.IsCrewSub(bot.Submarine)) { return true; }
                if (!Destination(__instance.Target, out Vector2 destination))
                {
                    if (lastSkip.Count > 64) { lastSkip.Clear(); }
                    lastSkip[bot] = $"目的地不在本船：{Describe(__instance.Target)}";
                    return true;
                }
                lastSkip.Remove(bot);
                bool handled = SteerHome(bot, destination, deltaTime);
                if (steering.TryGetValue(bot, out var s))
                {
                    s.Goal = Describe(__instance.Target);
                    s.LastCall = Timing.TotalTime;
                }
                return !handled;
            }
            catch (Exception e)
            {
                Patches.Log("Trail.GoToAct", e);
                return true;
            }
        }

        /// <summary>Tests: whether this module is steering the bot home right now, else why it isn't.</summary>
        internal static string DebugState(Character bot) =>
            steering.TryGetValue(bot, out var s) && Timing.TotalTime - s.LastCall < 0.5 ? $"回航路線：往 {s.Goal}（第 {s.Index} 點）" : lastSkip.TryGetValue(bot, out string why) ? $"回航路線沒接手：{why}" : "回航路線沒接手";

        private static string Describe(ISpatialEntity target) => target switch
        {
            Hull h => $"{h.DisplayName?.Value}@{h.Submarine?.Info?.Name}",
            Item i => $"{i.Name}@{i.Submarine?.Info?.Name}",
            Character c => $"{c.Name}@{c.Submarine?.Info?.Name ?? "船外"}",
            null => "無",
            _ => target.GetType().Name
        };

        /// <summary>The goal is somewhere in a room of our sub (a hull, an item or a crewmate in one).</summary>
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
            if (hull == null || !WorldState.IsCrewSub(hull.Submarine)) { return false; }
            position = target.WorldPosition;
            return true;
        }

        private static bool SteerHome(Character bot, Vector2 destination, float deltaTime)
        {
            double now = Timing.TotalTime;
            if (!steering.TryGetValue(bot, out var s))
            {
                s = new Steer();
                steering[bot] = s;
            }
            if (now < s.PauseUntil) { s.Decision = "暫停中"; return false; }
            // Open water to the sub: vanilla manages from here.
            if (Clear(bot, destination))
            {
                s.Route = null;
                s.Decision = "看得到目的地（交給原版）";
                return false;
            }
            if (s.Route == null || s.Index >= s.Route.Points.Count)
            {
                if (!PickRoute(bot, s))
                {
                    s.PauseUntil = now + 5.0;
                    s.Decision = "附近沒有路線";
                    return false;
                }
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
                    if (Vector2.DistanceSquared(points[i], bot.WorldPosition) > JoinRange * JoinRange * 4f || !Clear(bot, points[i])) { continue; }
                    s.Index = i;
                    s.BestDistance = float.MaxValue;
                    s.LastProgress = now;
                    break;
                }
            }
            Vector2 goal = points[s.Index];
            float distance = Vector2.Distance(bot.WorldPosition, goal);
            if (distance < ArriveRange)
            {
                if (s.Index == 0)
                {
                    // End of the route (just outside the hatch it left by): vanilla takes it in.
                    s.Route = null;
                    s.PauseUntil = now + 10.0;
                    s.Decision = "到路線起點（交給原版）";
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
                DebugConsole.NewMessage($"[CWP 回船] {bot.Name} 看不到船（{Where(bot)}，中間有岩壁）→ 照出去時的路線游回去（約 {length * Physics.DisplayToRealWorldRatio:0} 公尺）", Color.LightBlue);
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
            ai.SteeringManager.SteeringAvoid(deltaTime, 3f, 0.5f);
            return true;
        }

        /// <summary>Its own route if it is on it; else the crewmate's route with a point nearest to it in sight (players first).</summary>
        private static bool PickRoute(Character bot, Steer s)
        {
            if (routes.TryGetValue(bot, out var own) && own.Active && own.Points.Count > 1 &&
                Vector2.DistanceSquared(own.Points[own.Points.Count - 1], bot.WorldPosition) < JoinRange * JoinRange)
            {
                s.Route = own;
                s.Index = own.Points.Count - 1;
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
            DebugConsole.NewMessage($"[CWP 回船] {bot.Name} 照原路也過不去（{Where(bot)}）→ 交回原版尋路 {PauseAfterGiveUp:0} 秒後再試", Color.Orange);
            Speech.Say(bot, Talk.Help, Topic.Return, $"我卡在外面回不去，在{Where(bot)}，需要人帶路！", $"cwptrailstuck{bot.ID}", 60f);
        }

        private static readonly Dictionary<Character, (int Index, double NextScan)> chase = new Dictionary<Character, (int, double)>();

        /// <summary>
        /// An escort out in the water with its charge out of sight (rock in between): swims the charge's own route after
        /// them, aiming at the farthest point along it that it can see. False: no usable route (vanilla follows).
        /// </summary>
        internal static bool SteerAfter(Character bot, Character charge, float deltaTime)
        {
            if (!Settings.Enabled || bot?.AIController is not HumanAIController ai) { return false; }
            if (!routes.TryGetValue(charge, out var route) || !route.Active || route.Points.Count < 2) { return false; }
            var points = route.Points;
            double now = Timing.TotalTime;
            chase.TryGetValue(bot, out var state);
            if (now >= state.NextScan || state.Index >= points.Count)
            {
                int best = -1;
                for (int i = points.Count - 1; i >= 0; i--)
                {
                    if (Vector2.DistanceSquared(points[i], bot.WorldPosition) > JoinRange * JoinRange * 4f || !Clear(bot, points[i])) { continue; }
                    best = i;
                    break;
                }
                if (chase.Count > 64) { chase.Clear(); }
                state = (best, now + ScanInterval);
                chase[bot] = state;
            }
            if (state.Index < 0) { return false; }
            Scooters.Drive(bot, points[state.Index], Vector2.Distance(bot.WorldPosition, charge.WorldPosition));
            Vector2 direction = points[state.Index] - bot.WorldPosition;
            if (direction.LengthSquared() < ArriveRange * ArriveRange && state.Index < points.Count - 1)
            {
                state = (state.Index + 1, state.NextScan);
                chase[bot] = state;
                direction = points[state.Index] - bot.WorldPosition;
            }
            if (direction.LengthSquared() > 1f) { direction = Vector2.Normalize(direction); }
            ai.SteeringManager.SteeringManual(deltaTime, direction);
            ai.SteeringManager.SteeringAvoid(deltaTime, 3f, 0.5f);
            return true;
        }

        /// <summary>Nothing but water between the bot and the character (for the escort's follow).</summary>
        internal static bool InSight(Character bot, Character other) => Clear(bot, other.WorldPosition);

        /// <summary>No level rock between the bot and the point (subs and wrecks don't count: the way in is through them).</summary>
        private static bool Clear(Character bot, Vector2 worldPosition)
        {
            // World coordinates: half through a hatch the bot already counts as aboard (no room yet), and its SimPosition
            // is the sub's. The ray started elsewhere, "hit rock", and the bot was sent back out of the hatch, again and again.
            return Submarine.CheckVisibility(ConvertUnits.ToSimUnits(bot.WorldPosition), ConvertUnits.ToSimUnits(worldPosition),
                ignoreLevel: false, ignoreSubs: true, ignoreSensors: true) == null;
        }

        /// <summary>"船的左下方 45 公尺" (from our main sub).</summary>
        private static string Where(Character bot)
        {
            var sub = Submarine.MainSub;
            if (sub == null) { return "船外"; }
            Vector2 d = bot.WorldPosition - sub.WorldPosition;
            int i = (int)Math.Round(Math.Atan2(d.Y, d.X) / (Math.PI / 4));
            return $"船的{Bearings[(i + 8) % 8]}方 {d.Length() * Physics.DisplayToRealWorldRatio:0} 公尺";
        }

        /// <summary>Dev harness: the bot's way out as if it had just swum it.</summary>
        internal static void TestRoute(Character bot, List<Vector2> points)
        {
            var route = new Route();
            route.Points.AddRange(points);
            routes[bot] = route;
            steering.Remove(bot);
        }

        /// <summary>Dev harness: what the bot's route-following is doing.</summary>
        internal static string TestState(Character bot)
        {
            string skip = lastSkip.TryGetValue(bot, out var why) ? $"｜{why}" : "";
            if (!steering.TryGetValue(bot, out var s)) { return "沒在用路線" + skip; }
            string route = s.Route == null ? "沒有路線" : $"路線 {s.Index}/{s.Route.Points.Count}，卡住 {s.Stucks} 次";
            return $"{route}｜{s.Decision}｜目的地 {s.Goal}｜{Timing.TotalTime - s.LastCall:0.0} 秒前{skip}";
        }

        public static string Summary()
        {
            if (!Settings.Enabled) { return "回航路線：關閉"; }
            int out_ = routes.Count(p => p.Value.Active);
            return $"回航路線：船外 {out_} 人有記錄｜照原路回船 {guidedTotal} 次（回到 {arrivedTotal}、卡住 {stuckTotal}）";
        }
    }
}
