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
    internal static partial class Trail
    {
        internal static Module Register() => new Module("回航路線")
        {
            Tick = (m, c) => Update(),
            Reset = Reset,
            Sections = new[] { new SettingsSection("Trail", Settings.Load) },
            // Ordered back: our sub's way in, not the outpost's airlock.
            Patches = p => p.Patch(typeof(AIObjectiveReturn), "FindAirlockHull", typeof(Trail), prefix: nameof(FindAirlockPrefix), args: Type.EmptyTypes)
        };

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

        /// <summary>A place someone has been: in a sub (or wreck, ruin) it stays there when that sub moves.</summary>
        internal readonly struct Crumb
        {
            public readonly Submarine Sub;
            /// <summary>In a room (between a ruin's modules, or halfway through a hatch, it's the sub's but in none).</summary>
            public readonly bool Inside;
            private readonly Vector2 local;

            public Crumb(Vector2 world, Submarine sub, bool inside = false)
            {
                Sub = sub;
                Inside = inside;
                local = sub == null ? world : world - sub.Position;
            }

            public Vector2 World => Sub == null ? local : local + Sub.Position;
            public static implicit operator Vector2(Crumb c) => c.World;
        }

        private sealed class Route
        {
            public readonly List<Crumb> Points = new List<Crumb>();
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
            public double LostSince = double.NaN;
            public double SpentUntil;
            public int Stucks;
            public int Around = -1;
            public double PauseUntil;
            public double PauseStart;
            public double Started;
            public bool Announced;
            public double LastReport;
            /// <summary>Last decision and goal, for the dev harness and cwp_status.</summary>
            public string Decision = "";
            public string Goal = "";
            public double LastCall;
        }

        private static Dictionary<Character, string> lastSkip => Mine.lastSkip;

        private static Dictionary<Character, Route> routes => Mine.routes;
        private static Dictionary<Character, Steer> steering => Mine.steering;
        /// <summary>Bots that used a route this trip (a "back aboard" line when they make it).</summary>
        private static HashSet<Character> guided => Mine.guided;
        private static ref double nextRecord => ref Mine.nextRecord;
        private static ref int guidedTotal => ref Mine.guidedTotal;
        private static ref int arrivedTotal => ref Mine.arrivedTotal;
        private static ref int stuckTotal => ref Mine.stuckTotal;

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

        /// <summary>Tests: whether this module is steering the bot home right now, else why it isn't.</summary>
        internal static string DebugState(Character bot) =>
            steering.TryGetValue(bot, out var s) && GameClock.Now - s.LastCall < 0.5 ? $"回航路線：往 {s.Goal}（第 {s.Index} 點）" : lastSkip.TryGetValue(bot, out string why) ? $"回航路線沒接手：{why}" : "回航路線沒接手";

        private static string Describe(ISpatialEntity target) => target switch
        {
            Hull h => $"{h.DisplayName?.Value}@{h.Submarine?.Info?.Name}",
            Item i => $"{i.Name}@{i.Submarine?.Info?.Name}",
            Character c => $"{c.Name}@{c.Submarine?.Info?.Name ?? "船外"}",
            null => "無",
            _ => target.GetType().Name
        };

        /// <summary>Nothing but water between the bot and the character (for the escort's follow).</summary>
        internal static bool InSight(Character bot, Character other) => Clear(bot, other.WorldPosition);

        /// <summary>No level rock and no wreck, ruin or other sub than ours between the bot and the point (ours, and our station joined to it, don't count: the way in is through them).</summary>
        private static bool Clear(Character bot, Vector2 worldPosition)
        {
            // World coordinates: half through a hatch the bot already counts as aboard (no room yet), and its SimPosition
            // is the sub's. The ray started elsewhere, "hit rock", and the bot was sent back out of the hatch, again and again.
            Vector2 from = ConvertUnits.ToSimUnits(bot.WorldPosition), to = ConvertUnits.ToSimUnits(worldPosition);
            if (Submarine.CheckVisibility(from, to, ignoreLevel: false, ignoreSubs: true, ignoreSensors: true) != null) { return false; }
            // Out of a wreck with our sub on the other side of it, "nothing in between" had the bot swim against the wreck.
            return bot.Submarine != null || Submarine.PickBody(from, to, collisionCategory: Physics.CollisionWall,
                customPredicate: f => f.Body?.UserData is Submarine sub && !HomeScope.IsHome(sub)) == null;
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

        public static string Summary()
        {
            if (!Settings.Enabled) { return "回航路線：關閉"; }
            int out_ = routes.Count(p => p.Value.Active);
            return $"回航路線：船外 {out_} 人有記錄｜照原路回船 {guidedTotal} 次（回到 {arrivedTotal}、卡住 {stuckTotal}）";
        }
    }
}
