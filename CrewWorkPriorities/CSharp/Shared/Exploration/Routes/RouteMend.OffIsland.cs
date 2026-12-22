using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Off an island that could not be joined (&lt;Sites offisland&gt;). A bot in a site with no path for <see cref="NoWayFor"/>
    /// seconds next to a cut-off group of points: for a while its searches do not start there, nor at a point above its reach,
    /// so vanilla starts at the nearest point of the rest it can see and walks or drops to it. The search itself stays vanilla's:
    /// only its start filter gets one more condition.
    /// </summary>
    internal static partial class RouteMend
    {
        private const double NoWayFor = 3.0;
        /// <summary>How long the cut-off points are left out of a bot's searches.</summary>
        private const double LeaveOut = 25.0;
        /// <summary>No search seen for this long: the seconds without a path start again.</summary>
        private const double SeenGap = 5.0;
        /// <summary>A start point is taken within 2 m (sideways plus up): this near to a cut-off point the bot counts as on it.</summary>
        private const float IslandNear = 250f;

        private sealed class Searcher
        {
            public double Since = double.NaN;
            public double Seen;
            public double LeaveOutUntil;
            public WayPoint LastDrop;
        }

        private static readonly Dictionary<Character, Searcher> searchers = new Dictionary<Character, Searcher>();
        private static int excluded, dropsTaken;
        /// <summary>Drops and ladders taken along the leader's trail (Travel.Steps.cs).</summary>
        internal static int stepsDown, stepsLadder;

        private static void ResetOffIsland()
        {
            searchers.Clear();
            excluded = dropsTaken = stepsDown = stepsLadder = 0;
        }

        /// <summary>A bot of ours in a site whose points were looked at.</summary>
        private static bool Concerns(Character bot) =>
            islands.Count > 0 && bot?.Submarine != null && seen.Contains(bot.Submarine) && Config.Enabled && Config.IsManagedBot(bot);

        /// <summary>Prefix of IndoorsSteeringManager.CalculateSteeringSeek: one more condition on the start point while the bot is taken off an island.</summary>
        public static void SeekPrefix(Character ___character, ref Func<PathNode, bool> startNodeFilter)
        {
            try
            {
                if (!Travel.Settings.OffIsland || !Concerns(___character) || !searchers.TryGetValue(___character, out var s) || Timing.TotalTime >= s.LeaveOutUntil) { return; }
                var before = startNodeFilter;
                float feet = Feet(___character);
                bool swims = ___character.AnimController.InWater;
                startNodeFilter = n => (before == null || before(n)) && Usable(n.Waypoint, feet, swims);
            }
            catch (Exception e) { ModLog.Error("RouteMend.Seek", e); }
        }

        private static bool Usable(WayPoint w, float feet, bool swims) =>
            !(islandOf.TryGetValue(w, out var island) && island.Cut) && (swims || w.Ladders != null || w.Stairs != null || w.Position.Y - feet <= FootReach);

        /// <summary>The soles of the bot's feet in its sub's frame.</summary>
        internal static float Feet(Character bot) => FarseerPhysics.ConvertUnits.ToDisplayUnits(bot.AnimController.GetColliderBottom().Y);

        /// <summary>Its postfix: how long the bot has had no path, and the drops it takes.</summary>
        public static void SeekPostfix(IndoorsSteeringManager __instance, Character ___character)
        {
            try
            {
                if (!Concerns(___character)) { return; }
                double now = Timing.TotalTime;
                if (!searchers.TryGetValue(___character, out var s))
                {
                    if (searchers.Count > 64) { searchers.Clear(); }
                    searchers[___character] = s = new Searcher();
                }
                if (now - s.Seen > SeenGap) { s.Since = double.NaN; } // R20 hold: another trip
                s.Seen = now;
                var path = __instance.CurrentPath;
                // Between two searches there is none: neither found nor missing.
                if (path == null) { return; }
                if (!path.Unreachable)
                {
                    s.Since = double.NaN;
                    CountDrop(s, path);
                    return;
                }
                if (double.IsNaN(s.Since)) { s.Since = now; }
                if (!Travel.Settings.OffIsland || now - s.Since < NoWayFor || now < s.LeaveOutUntil) { return; } // R20 hold: no path for 3 s
                if (IslandAt(___character) is not Island island) { return; }
                s.Since = double.NaN;
                s.LeaveOutUntil = now + LeaveOut;
                excluded++;
                __instance.ResetPath();
                Log.Detail(LogArea.Movement, $"[CWP 路網] {___character.Name} 在{Storage.HullName(___character.CurrentHull)}找不到路：腳邊的 {island.Points.Count} 個路點和其他路不相連 → " +
                    $"{LeaveOut:0} 秒內改從看得到的其他路點出發");
            }
            catch (Exception e) { ModLog.Error("RouteMend.Seek", e); }
        }

        private static void CountDrop(Searcher s, SteeringPath path)
        {
            var to = path.CurrentNode;
            var from = path.PrevNode;
            if (to == null || from == null || to == s.LastDrop) { return; }
            s.LastDrop = null;
            foreach (var edge in added)
            {
                if (edge.By != Way.Drop || edge.From != from || edge.To != to) { continue; }
                s.LastDrop = to;
                dropsTaken++;
                return;
            }
        }

        /// <summary>The cut-off group whose point the bot stands at; null: none.</summary>
        private static Island IslandAt(Character bot)
        {
            Island best = null;
            float nearest = IslandNear;
            foreach (var island in islands)
            {
                if (!island.Cut || island.Site != bot.Submarine) { continue; }
                foreach (var w in island.Points)
                {
                    float d = Math.Abs(w.WorldPosition.X - bot.WorldPosition.X) + Math.Abs(w.WorldPosition.Y - bot.WorldPosition.Y);
                    if (d >= nearest) { continue; }
                    nearest = d;
                    best = island;
                }
            }
            return best;
        }

        /// <summary>Why a bot in a site has no way (for the one line that says it instead of the same report every few seconds).</summary>
        internal static string WhyNoWay(Character bot)
        {
            if (bot?.Submarine == null) { return "不在任何船或地點裡"; }
            if (IslandAt(bot) is Island island)
            {
                var near = Nearest(bot, w => !islandOf.ContainsKey(w));
                return $"他腳邊的 {island.Points.Count} 個路點和其他路不相連" + (near == null ? "" : $"，最近一個連得到的在{Offset(bot, near)}");
            }
            var any = Nearest(bot, w => true);
            if (any == null) { return "這個地點沒有路點"; }
            if (Vector2.Distance(any.WorldPosition, bot.WorldPosition) > 600f) { return $"附近沒有路點，最近的在{Offset(bot, any)}"; }
            return "路點是相連的，中間有門打不開，或被水、火擋住";
        }

        private static WayPoint Nearest(Character bot, Func<WayPoint, bool> which) =>
            WayPoint.WayPointList.Where(w => w.Submarine == bot.Submarine && w.SpawnType == SpawnType.Path && w.CurrentHull != null && which(w))
                .OrderBy(w => Vector2.DistanceSquared(w.WorldPosition, bot.WorldPosition)).FirstOrDefault();

        private static string Offset(Character bot, WayPoint w)
        {
            Vector2 d = (w.WorldPosition - bot.WorldPosition) / 100f;
            return $"{Storage.HullName(w.CurrentHull)}（{(d.X < 0f ? "左" : "右")} {Math.Abs(d.X):0.#}、{(d.Y < 0f ? "下" : "上")} {Math.Abs(d.Y):0.#} 公尺）";
        }

        /// <summary>
        /// Where someone in <paramref name="bot"/>'s sub lands who lets go of the platform at <paramref name="x"/> (world): the
        /// first floor no platform gives way to, or the next platform under; false: a wall right under the feet, or nothing within
        /// <paramref name="most"/>.
        /// </summary>
        internal static bool Landing(Character bot, float x, float most, out float y)
        {
            y = 0f;
            var sub = bot.Submarine;
            if (sub == null) { return false; }
            float feet = Feet(bot);
            var at = new Vector2(x - sub.Position.X, feet + 20f);
            // Solid right under the feet: no way down here.
            if (Floor(at, 60f, platforms: false) != null) { return false; }
            // From just under the platform it stands on.
            if (Floor(at - new Vector2(0f, 60f), most) is not float floor || feet - floor < DropLeast) { return false; }
            y = floor + sub.Position.Y;
            return true;
        }
    }
}
