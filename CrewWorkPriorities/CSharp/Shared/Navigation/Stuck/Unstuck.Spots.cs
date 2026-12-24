using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>The stuck detection's memory: each bot's own spots, the crew's (with what lies there), and what was said about places without a way.</summary>
    internal static partial class Unstuck
    {
        private const float SpotRadius = 300f;
        private const double SpotMemory = 120.0;

        private sealed class Spot
        {
            public Trail.Crumb Position;
            public double LastAt;
            public int Count;
        }

        private static Dictionary<Character, Spot> spots => Mine.spots;

        /// <summary>
        /// Spots where anyone got stuck, remembered for the whole crew for <see cref="HotMemory"/>: the per-bot memory
        /// (two minutes) never saw that two bots got stuck at the same spot twenty times in twenty minutes.
        /// </summary>
        private sealed class HotSpot
        {
            /// <summary>2.23.1: in its sub's frame. In the world's, the memory was lost as soon as the sub moved on.</summary>
            public Trail.Crumb Place;
            public Vector2 Position => Place;
            public Hull Hull;
            public double Last;
            public int Count;
            public readonly HashSet<string> Bots = new HashSet<string>();
            public bool Hinted;
            /// <summary>Times a bot got stuck here while carrying off something it had just picked up from the floor here.</summary>
            public int Pickups;
            public bool TrapNoted;
            /// <summary>2.23.1: a push freed someone here before: the next one gets it at once.</summary>
            public bool Pushed;
            /// <summary>Pushed this round (the others came from the route book).</summary>
            public bool Fresh;
        }

        /// <summary>
        /// A spot where bots get stuck after going in to pick something up (two bots, twenty times in twenty minutes at one
        /// spot in the engine room, each time with the poop or a wrench they had just picked up there): what lies there is
        /// left alone by the floor sweep and vanilla's cleanup for <see cref="HotMemory"/>.
        /// </summary>
        internal static bool IsTrap(Vector2 position)
        {
            if (hotspots.Count == 0) { return false; }
            double now = GameClock.Now;
            return hotspots.Any(h => h.Pickups >= TrapAt && now - h.Last < HotMemory && Vector2.DistanceSquared(h.Position, position) <= TrapRadius * TrapRadius);
        }

        /// <summary>Carrying off something picked up a moment ago (a floor sweep or vanilla cleanup trip): the spot may be a trap.</summary>
        private static bool JustPickedUp(AIObjectiveManager manager)
        {
            var current = manager.CurrentObjective;
            if (current == null) { return false; }
            return current is AIObjectiveCleanupItem || current is AIObjectiveCleanupItems ||
                (Executor.Trips.TryGet(current, out var info) && info.Kind == GearKind.Stow);
        }

        private const double HotMemory = 900.0;
        private const int HintAt = 3;
        /// <summary>Stuck this often right after picking something up there: a trap (a gap in the floor items fall into).</summary>
        private const int TrapAt = 2;
        private const float TrapRadius = 150f;
        private static List<HotSpot> hotspots => Mine.hotspots;

        private static HotSpot HotAt(Vector2 position) => hotspots.FirstOrDefault(h => Vector2.DistanceSquared(h.Position, position) <= SpotRadius * SpotRadius);

        private static HotSpot RecordHot(Character character, Vector2 position, double now)
        {
            hotspots.RemoveAll(h => !h.Pushed && now - h.Last > HotMemory);
            var spot = HotAt(position);
            if (spot == null)
            {
                spot = new HotSpot { Place = new Trail.Crumb(position, character.Submarine), Hull = character.CurrentHull };
                hotspots.Add(spot);
            }
            spot.Count++;
            spot.Last = now;
            spot.Bots.Add(character.Name);
            if (character.AIController is HumanAIController ai && JustPickedUp(ai.ObjectiveManager)) { spot.Pickups++; }
            if (spot.Pickups >= TrapAt && !spot.TrapNoted)
            {
                spot.TrapNoted = true;
                Log($"{Place(spot.Hull)}（{spot.Position.X:0},{spot.Position.Y:0}）是陷阱：去那裡撿東西的人第 {spot.Pickups} 次出不來 → " +
                    $"{HotMemory / 60:0} 分鐘內那裡的東西不派人撿（地板巡查與原版清理都一樣）");
            }
            return spot;
        }

        /// <summary>The third time at one spot: say what is there (loose items, doors, ladders), once.</summary>
        private static void Hint(Character character, HumanAIController ai, HotSpot spot)
        {
            if (spot.Hinted || spot.Count < HintAt) { return; }
            spot.Hinted = true;
            var near = Item.ItemList
                .Where(i => !i.Removed && i.ParentInventory == null && i.body != null && i.body.Enabled && !i.NonInteractable &&
                    Vector2.DistanceSquared(i.WorldPosition, spot.Position) < 250f * 250f &&
                    i.GetComponents<Pickable>().Any(p => p is not Door && p.CanBePicked))
                .OrderBy(i => Vector2.DistanceSquared(i.WorldPosition, spot.Position)).Take(4)
                .Select(i => $"{i.Name}（{Vector2.Distance(i.WorldPosition, spot.Position) / 100f:0.#} m）").ToList();
            var doors = Door.DoorList.Where(d => d?.Item != null && !d.IsOpen && Vector2.DistanceSquared(d.Item.WorldPosition, spot.Position) < 300f * 300f)
                .Select(d => $"{d.Item.Name}（關著）").Take(2).ToList();
            string around = near.Count + doors.Count == 0 ? "附近沒有看得到的雜物或關著的門（可能是路點或樓梯的問題）" : $"附近：{string.Join("、", near.Concat(doors))}";
            Log($"{Place(spot.Hull)}（{spot.Position.X:0},{spot.Position.Y:0}）{HotMemory / 60:0} 分鐘內第 {spot.Count} 次有人卡住（{string.Join("、", spot.Bots)}）→ {around}");
            Speech.Say(character, Talk.Help, Topic.SelfRescue, $"{Place(spot.Hull)}這裡一直有人卡住，{(near.Count > 0 ? "好像有東西擋在路上" : "路好像不通")}！", "cwphotspot", 300f, crew: true);
        }

        /// <summary>
        /// From the route book at the round start: a place on our sub (in its frame) where a push helped, or picking up trapped bots, in
        /// earlier rounds. A trap starts open, one short of the count (2.26.2: closed for the first 15 minutes of each of ten rounds,
        /// nothing there was ever tidied in a short one, and nobody said so): the next one caught there closes it at once.
        /// </summary>
        internal static void Recall(Submarine sub, Vector2 place, bool pushed, int pickups) =>
            hotspots.Add(new HotSpot { Place = new Trail.Crumb(place + sub.Position, sub), Hull = Hull.FindHull(place + sub.Position), Last = GameClock.Now, Pushed = pushed, Pickups = System.Math.Min(pickups, TrapAt - 1) });

        /// <summary>For the route book at the round's end: this round's places aboard our subs worth keeping (in the sub's frame).</summary>
        internal static IEnumerable<(Submarine Sub, Vector2 Place, bool Pushed, int Pickups)> Remembered() =>
            hotspots.Where(h => h.Place.Sub != null && !h.Place.Sub.Removed && WorldState.IsCrewSub(h.Place.Sub) && (h.Fresh || (h.Count > 0 && h.Pickups >= TrapAt)))
                .Select(h => (h.Place.Sub, h.Position - h.Place.Sub.Position, h.Pushed, h.Pickups)).ToList();

        /// <summary>cwp_route clear.</summary>
        internal static void ForgetPushes()
        {
            foreach (var h in hotspots)
            {
                h.Pushed = h.Fresh = false;
                h.Pickups = 0;
            }
        }

        /// <summary>2.25.0: a bot gets the early push this often at one spot (<see cref="SpotMemory"/>); then the usual steps again.</summary>
        private const int EarlyPushes = 2;

        /// <summary>How often this bot got stuck around here lately.</summary>
        private static int Times(Character character, Vector2 position, double now) =>
            spots.TryGetValue(character, out var spot) && now - spot.LastAt <= SpotMemory && Vector2.DistanceSquared(position, spot.Position) <= SpotRadius * SpotRadius ? spot.Count : 0;

        private static int CountSpot(Character character, Vector2 position, double now, bool record)
        {
            if (!spots.TryGetValue(character, out var spot) || now - spot.LastAt > SpotMemory ||
                Vector2.DistanceSquared(position, spot.Position) > SpotRadius * SpotRadius)
            {
                spot = new Spot { Position = new Trail.Crumb(position, character.Submarine) };
                spots[character] = spot;
            }
            if (record)
            {
                spot.Count++;
                spot.LastAt = now;
            }
            return spot.Count;
        }

        /// <summary>A bot in a site without any path, stuck at one spot again and again: when it was last reported, and the wait to the next time.</summary>
        private sealed class Silence
        {
            public double Until;
            public double Wait;
        }

        private static Dictionary<Character, Silence> silences => Mine.silences;
        /// <summary>From the third time at one spot on (two minutes' memory) the report is the reason, once, then after 60, 120, 240… s.</summary>
        private const int NoWayTimes = 3;
        private const double NoWayWait = 60.0;
        private const double NoWayWaitMost = 480.0;

        /// <summary>
        /// 2.23.1 (&lt;Sites offisland&gt;): in a site with no path at all. The two lines per 9 s for three minutes (12-22) said each
        /// time that there was no path, never why. True: said already, this one stays quiet (what is done goes on).
        /// </summary>
        private static bool NoWayHere(Character character, HumanAIController ai, int count, double now)
        {
            if (!Travel.Settings.OffIsland || character.CurrentHull == null || !WorldState.IsSite(character.Submarine) || !(ai.PathSteering?.CurrentPath?.Unreachable ?? true)) { return false; }
            if (count < NoWayTimes)
            {
                if (count <= 1) { silences.Remove(character); }
                return false;
            }
            if (!silences.TryGetValue(character, out var silence)) { silences[character] = silence = new Silence(); }
            // R20 instance: one bot's report
            if (now < silence.Until) { return true; }
            silence.Wait = silence.Wait <= 0.0 ? NoWayWait : System.Math.Min(silence.Wait * 2.0, NoWayWaitMost);
            silence.Until = now + silence.Wait;
            Log($"{character.Name} 在{character.Submarine.Info?.Name}的{Place(character.CurrentHull)}第 {count} 次沒有路：{RouteMend.WhyNoWay(character)}（下次最快 {silence.Wait:0} 秒後再報）");
            return true;
        }
    }
}
