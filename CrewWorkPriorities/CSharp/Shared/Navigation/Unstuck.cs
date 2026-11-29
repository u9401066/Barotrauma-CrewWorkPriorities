using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Vanilla has no stuck detection: a bot that can't get past a door, ladder or hatch (often missing waypoint links
    /// on custom subs) keeps pushing against it until its task is cancelled. A managed bot that is walking somewhere but
    /// stays within <see cref="Radius"/> of the same spot for <see cref="Window"/> seconds gets its path recalculated;
    /// if that doesn't help, the step is abandoned so the task picks another target (critical ones are retried later).
    /// Repeated stuck events at the same spot escalate through <see cref="SelfRescue"/> (reroute, cut through, call for help).
    /// Player orders are never abandoned. Every case is logged with the room, the target and the next path node.
    /// </summary>
    internal static class Unstuck
    {
        private const double Window = 8.0;
        private const double Grace = 3.0;
        // A stuck bot bounces against the obstacle; a walking one (even slowed by injuries) leaves this radius within seconds.
        private const float Radius = 250f;
        private const float SpotRadius = 300f;
        private const double SpotMemory = 120.0;

        private sealed class State
        {
            public Vector2 Anchor;
            public double LastSeen;
            public double LastWalking;
            public double Walked;
            public int Level;
        }

        private sealed class Spot
        {
            public Vector2 Position;
            public double LastAt;
            public int Count;
        }

        private static readonly Dictionary<Character, State> states = new Dictionary<Character, State>();
        private static readonly Dictionary<Character, Spot> spots = new Dictionary<Character, Spot>();

        /// <summary>
        /// Spots where anyone got stuck, remembered for the whole crew for <see cref="HotMemory"/>: the per-bot memory
        /// (two minutes) never saw that two bots got stuck at the same spot twenty times in twenty minutes.
        /// </summary>
        private sealed class HotSpot
        {
            public Vector2 Position;
            public Hull Hull;
            public double Last;
            public int Count;
            public readonly HashSet<string> Bots = new HashSet<string>();
            public bool Hinted;
            /// <summary>Times a bot got stuck here while carrying off something it had just picked up from the floor here.</summary>
            public int Pickups;
            public bool TrapNoted;
        }

        /// <summary>
        /// A spot where bots get stuck after going in to pick something up (two bots, twenty times in twenty minutes at one
        /// spot in the engine room, each time with the poop or a wrench they had just picked up there): what lies there is
        /// left alone by the floor sweep and vanilla's cleanup for <see cref="HotMemory"/>.
        /// </summary>
        internal static bool IsTrap(Vector2 position)
        {
            if (hotspots.Count == 0) { return false; }
            double now = Timing.TotalTime;
            return hotspots.Any(h => h.Pickups >= TrapAt && now - h.Last < HotMemory && Vector2.DistanceSquared(h.Position, position) <= TrapRadius * TrapRadius);
        }

        /// <summary>Carrying off something picked up a moment ago (a floor sweep or vanilla cleanup trip): the spot may be a trap.</summary>
        private static bool JustPickedUp(AIObjectiveManager manager)
        {
            var current = manager.CurrentObjective;
            if (current == null) { return false; }
            return current is AIObjectiveCleanupItem || current is AIObjectiveCleanupItems ||
                (Managed.TryGet(current, out var info) && info.Kind == GearKind.Stow);
        }

        private const double HotMemory = 900.0;
        private const int HintAt = 3;
        /// <summary>Stuck this often right after picking something up there: a trap (a gap in the floor items fall into).</summary>
        private const int TrapAt = 2;
        private const float TrapRadius = 150f;
        private static readonly List<HotSpot> hotspots = new List<HotSpot>();

        public static void Reset()
        {
            states.Clear();
            spots.Clear();
            hotspots.Clear();
        }

        private static HotSpot RecordHot(Character character, Vector2 position, double now)
        {
            hotspots.RemoveAll(h => now - h.Last > HotMemory);
            var spot = hotspots.FirstOrDefault(h => Vector2.DistanceSquared(h.Position, position) <= SpotRadius * SpotRadius);
            if (spot == null)
            {
                spot = new HotSpot { Position = position, Hull = character.CurrentHull };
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

        public static void Update(AIObjectiveManager manager, Character character)
        {
            if (!Config.Enabled || character == null || !Config.IsManagedBot(character) || character.AIController is not HumanAIController ai) { return; }
            var goTo = manager.GetActiveObjective() as AIObjectiveGoTo;
            bool walking = Walking(manager, ai, goTo);
            double now = Timing.TotalTime;
            var position = character.WorldPosition;
            if (!states.TryGetValue(character, out var state) || Vector2.DistanceSquared(position, state.Anchor) > Radius * Radius)
            {
                if (walking) { states[character] = new State { Anchor = position, LastSeen = now, LastWalking = now }; }
                else { states.Remove(character); }
                return;
            }
            double delta = System.Math.Min(now - state.LastSeen, 1.0);
            state.LastSeen = now;
            // A stuck bot keeps re-picking targets (a new step has no path for a moment), so short gaps don't reset the timer.
            if (!walking)
            {
                if (now - state.LastWalking > Grace) { states.Remove(character); }
                return;
            }
            state.LastWalking = now;
            state.Walked += delta;
            if (state.Walked < Window * (state.Level + 1)) { return; }
            state.Level++;

            int count = CountSpot(character, position, now, state.Level == 1);
            var hot = state.Level == 1 && character.CurrentHull != null ? RecordHot(character, position, now)
                : hotspots.FirstOrDefault(h => Vector2.DistanceSquared(h.Position, position) <= SpotRadius * SpotRadius);
            int crewCount = hot?.Count ?? 0;
            string repeat = count > 1 ? $"（{SpotMemory:0} 秒內第 {count} 次卡在這附近）" : crewCount > 1 ? $"（全船 {HotMemory / 60:0} 分鐘內第 {crewCount} 次有人卡在這裡）" : "";
            string where = Describe(character, ai, goTo, state.Walked);
            bool ordered = manager.IsOrder(manager.CurrentObjective);
            bool special = OutsideRescue.IsRescuer(character) || Escort.IsOut(character);
            if (state.Level == 1)
            {
                // Reads the current path, so before it is reset.
                // Something lying in the way: carried off (nothing else to do then).
                string clear = special ? null : SelfRescue.ClearObstacle(character, ai);
                // A rescuer in the water must not cut its way back in with the patient out there; nor an escort out with its charge.
                string action = clear ?? (special ? null : SelfRescue.OnStuck(character, ai, count, crewCount, goTo.Target));
                ai.PathSteering?.ResetPath();
                ai.SteeringManager?.Reset();
                Log($"{where}｜處理：{action ?? "重新規劃路線"}{repeat}");
                if (hot != null) { Hint(character, ai, hot); }
                return;
            }
            // Rerouting didn't help at a spot that already caught someone: a short push past the snag instead of giving up.
            if (!special && (count >= 2 || crewCount >= 2) && SelfRescue.TryNudge(character, ai) is string nudged)
            {
                Log($"{where}｜重新規劃路線仍無效 → {nudged}");
                states.Remove(character);
                return;
            }
            if (ordered)
            {
                ai.PathSteering?.ResetPath();
                ai.SteeringManager?.Reset();
                Log($"{where}｜重新規劃路線仍無效（玩家指令，不放棄；請改下別的指令或移動它）");
            }
            else
            {
                goTo.Abandon = true;
                Log($"{where}｜重新規劃路線仍無效 → 放棄這個目標，改做別的（重要目標稍後重試）");
            }
            states.Remove(character);
        }

        private static bool Walking(AIObjectiveManager manager, HumanAIController ai, AIObjectiveGoTo goTo)
        {
            if (goTo == null || goTo.Abandon || goTo.IsFollowOrder || goTo.IsWaitOrder || goTo.Target == null || goTo.IsCloseEnough) { return false; }
            var character = ai.Character;
            if (character.IsIncapacitated || character.IsRagdolled || character.Stun > 0f) { return false; }
            // Combat moves the bot on its own terms (taking cover, holding position to shoot).
            if (manager.CurrentObjective is AIObjectiveCombat) { return false; }
            if (ai.SteeringManager != ai.PathSteering) { return false; }
            var path = ai.PathSteering.CurrentPath;
            // Unreachable / arrived: vanilla handles those (except outside, where a bot without a way in just drifts).
            // No path at all while the bot isn't moving counts as stuck too.
            return path == null || (!path.Unreachable && !path.Finished) || (path.Unreachable && character.CurrentHull == null);
        }

        private static int CountSpot(Character character, Vector2 position, double now, bool record)
        {
            if (!spots.TryGetValue(character, out var spot) || now - spot.LastAt > SpotMemory ||
                Vector2.DistanceSquared(position, spot.Position) > SpotRadius * SpotRadius)
            {
                spot = new Spot { Position = position };
                spots[character] = spot;
            }
            if (record)
            {
                spot.Count++;
                spot.LastAt = now;
            }
            return spot.Count;
        }

        private static void Log(string text) => DebugConsole.NewMessage($"[CWP 卡住] {text}", Color.Orange);

        private static string Describe(Character character, HumanAIController ai, AIObjectiveGoTo goTo, double seconds)
        {
            var manager = ai.ObjectiveManager;
            var target = goTo.Target;
            string name = target switch
            {
                Item item => $"{item.Name}#{item.ID}",
                Character c => c.Name,
                Hull hull => hull.DisplayName.Value,
                Gap => "破洞/開口",
                WayPoint => "路點",
                _ => target.GetType().Name
            };
            var targetHull = target as Hull ?? Hull.FindHull(target.WorldPosition, null, true, true);
            float distance = Vector2.Distance(character.WorldPosition, target.WorldPosition) / 100f;
            var path = ai.PathSteering.CurrentPath;
            string job = character.Info?.Job?.Prefab?.Identifier.Value ?? "?";
            string route = path == null
                ? "沒有路線（找不到可走的路點）"
                : $"路線第 {path.CurrentIndex + 1}/{path.Nodes.Count} 點：" +
                  (path.CurrentIndex > 0 ? $"上一點 {Node(path.Nodes[path.CurrentIndex - 1])}，" : "") +
                  $"目前 {Node(path.CurrentNode)}，下一點 {Node(path.NextNode)}" + (path.Unreachable ? "（走不到）" : "");
            return $"{character.Name}[{job}] @{Place(character.CurrentHull)}（{character.WorldPosition.X:0},{character.WorldPosition.Y:0}）" +
                $" {seconds:0} 秒沒前進｜在做 {Reports.Describe(manager.CurrentObjective)}" +
                $"，要去 {name}@{Place(targetHull)}（{distance:0.#} m）｜{route}" +
                (character.IsClimbing ? "｜在梯子上" : "") + (character.InWater ? "｜在水中" : "");
        }

        private static string Place(Hull hull) => hull?.DisplayName.Value ?? "艙外";

        private static string Node(WayPoint node)
        {
            if (node == null) { return "無"; }
            var parts = new List<string>();
            if (node.ConnectedDoor is Door door)
            {
                string state = door.IsBroken ? "壞了" : door.Stuck > 0f ? $"焊住 {door.Stuck:0}%" : door.IsJammed ? "卡死" : door.IsOpen ? "開著" : "關著";
                parts.Add($"{door.Item.Name}#{door.Item.ID} {state}");
            }
            else if (node.ConnectedGap != null) { parts.Add("開口"); }
            if (node.Ladders != null) { parts.Add("梯子"); }
            if (node.Stairs != null) { parts.Add("樓梯"); }
            if (node.ObstructedConnections.Count > 0) { parts.Add("被擋住"); }
            return $"#{node.ID}@{Place(node.CurrentHull)}" + (parts.Count > 0 ? $"（{string.Join("、", parts)}）" : "");
        }
    }
}
