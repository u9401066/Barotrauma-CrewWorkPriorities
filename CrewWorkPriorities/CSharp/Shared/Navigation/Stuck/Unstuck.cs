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
    internal static partial class Unstuck
    {
        internal static Module Register() => new Module("卡住偵測") { Tick = Update };

        private const double Window = 8.0;
        private const double FollowWindow = 4.0;
        /// <summary>Out in the water with no path at all: nothing to be done each time, logged this often.</summary>
        private const double NoPathInterval = 60.0;
        private static Dictionary<Character, double> noPathLogged => Mine.noPathLogged;
        private const double Grace = 3.0;
        // A stuck bot bounces against the obstacle; a walking one (even slowed by injuries) leaves this radius within seconds.
        private const float Radius = 250f;

        private sealed class State
        {
            /// <summary>In the frame of the sub it is in: aboard a moving sub a bot that hangs somewhere still moves through the world.</summary>
            public Trail.Crumb Anchor;
            public double LastSeen;
            public double LastWalking;
            public double Walked;
            public int Level;
            public double NextHatchCheck = 2.5;
        }

        private static Dictionary<Character, State> states => Mine.states;

        public static void Update(AIObjectiveManager manager, Character character)
        {
            if (!Config.Enabled || character == null || !Config.IsManagedBot(character) || character.AIController is not HumanAIController ai) { return; }
            var goTo = manager.GetActiveObjective() as AIObjectiveGoTo;
            bool walking = Walking(manager, ai, goTo);
            double now = GameClock.Now;
            var position = character.WorldPosition;
            if (!states.TryGetValue(character, out var state) || Vector2.DistanceSquared(position, state.Anchor) > Radius * Radius)
            {
                if (walking) { states[character] = new State { Anchor = new Trail.Crumb(position, character.Submarine), LastSeen = now, LastWalking = now }; }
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
            if (state.Level == 0 && state.Walked >= state.NextHatchCheck && character.IsClimbing)
            {
                // A door may still be opening at the first check. Advance at most once per stall.
                state.NextHatchCheck = state.Walked + 0.75;
                if (AdvanceHatch(character, ai)) { state.NextHatchCheck = double.PositiveInfinity; return; }
            }
            // Following someone: they're getting away. Where a push has freed someone before, there is nothing to find out; but
            // who keeps snagging there all the same goes the long way (what lies there, a way round, cutting through).
            bool known = state.Level == 0 && hotspots.Count > 0 && character.CurrentHull != null && HotAt(position)?.Pushed == true && Times(character, position, now) < EarlyPushes;
            if (state.Walked < (goTo.IsFollowOrder || known ? FollowWindow : Window) * (state.Level + 1)) { return; }
            state.Level++;

            int count = CountSpot(character, position, now, state.Level == 1);
            var hot = state.Level == 1 && character.CurrentHull != null ? RecordHot(character, position, now)
                : HotAt(position);
            int crewCount = hot?.Count ?? 0;
            string repeat = count > 1 ? $"（{SpotMemory:0} 秒內第 {count} 次卡在這附近）" : crewCount > 1 ? $"（全船 {HotMemory / 60:0} 分鐘內第 {crewCount} 次有人卡在這裡）" : "";
            string where = Describe(character, ai, goTo, state.Walked);
            bool noPath = character.CurrentHull == null && (ai.PathSteering?.CurrentPath?.Unreachable ?? true);
            bool quiet = noPath && noPathLogged.TryGetValue(character, out double last) && now - last < NoPathInterval;
            if (noPath && !quiet) { noPathLogged[character] = now; }
            bool ordered = manager.IsOrder(manager.CurrentObjective);
            bool special = OutsideRescue.IsRescuer(character) || Escort.IsOut(character);
            bool outside = character.CurrentHull == null;
            var lead = goTo.IsFollowOrder ? goTo.Target as Character : null;
            // 2.23.1: which stretch it was, kept for the rounds to come (aboard our own sub only). 2.25.0: also when a push frees it.
            if (state.Level == 1 && !outside) { RouteBook.Stuck(character, ai.PathSteering?.CurrentPath); }
            // 2.23.1: the same snag again (the engine room's #1138/#1139 → #1140 on 12-22, eight reports, each 16 s until the push).
            if (state.Level == 1 && known && MayPush(character, special, outside) && SelfRescue.TryNudge(character, ai) is string pushed)
            {
                hot.Fresh = true;
                Log($"{where}｜這裡推過一次就過了 → {pushed}{repeat}");
                states.Remove(character);
                return;
            }
            // 2.23.1: the same place with no way at all: the reason once, then ever more seldom.
            quiet |= NoWayHere(character, ai, count, now);
            if (state.Level == 1)
            {
                // Reads the current path, so before it is reset.
                // Something lying in the way: carried off (nothing else to do then).
                string clear = special ? null : SelfRescue.ClearObstacle(character, ai);
                // Swimming with its body against an edge (vanilla turns before it's through the opening): around it.
                string around = clear == null ? Around(character, ai, goTo.Target) : null;
                // A rescuer in the water must not cut its way back in with the patient out there; nor an escort out with its charge.
                string action = clear ?? around ?? (lead != null && count >= 2 && Travel.TakeTrail(character, lead) ? $"沿 {lead.Name} 走過的路跟上" : null) ??
                    (special ? (count >= 2 && !outside ? SelfRescue.Detour(character, ai) : null) : SelfRescue.OnStuck(character, ai, count, crewCount, goTo.Target));
                if (around == null)
                {
                    ai.PathSteering?.ResetPath();
                    ai.SteeringManager?.Reset();
                }
                if (!quiet) { Log($"{where}｜處理：{action ?? "重新規劃路線"}{repeat}"); }
                if (hot != null) { Hint(character, ai, hot); }
                return;
            }
            // 2.22.0.2 (outsideedge): rerouting didn't help out in the water: everyone's next path avoids this edge for a while.
            if (outside) { OutsideEdges.GaveUp(character, ai.PathSteering?.CurrentPath, state.Walked); }
            // Rerouting didn't help at a spot that already caught someone: a short push past the snag instead of giving up.
            if (lead != null) { AskToWait(character, lead); }
            if (MayPush(character, special, outside) && (count >= 2 || crewCount >= 2) && SelfRescue.TryNudge(character, ai) is string nudged)
            {
                if (hot != null) { hot.Pushed = hot.Fresh = true; }
                Log($"{where}｜重新規劃路線仍無效 → {nudged}");
                states.Remove(character);
                return;
            }
            if (lead != null && Travel.TakeTrail(character, lead))
            {
                Log($"{where}｜重新規劃路線仍無效 → 沿 {lead.Name} 走過的路跟上");
            }
            else if (ordered)
            {
                ai.PathSteering?.ResetPath();
                ai.SteeringManager?.Reset();
                if (!quiet) { Log($"{where}｜重新規劃路線仍無效（玩家指令，不放棄；請改下別的指令或移動它）"); }
            }
            else
            {
                goTo.Abandon = true;
                Log($"{where}｜重新規劃路線仍無效 → 放棄這個目標，改做別的（重要目標稍後重試）");
            }
            states.Remove(character);
        }

        /// <summary>A stalled climber within a metre of the open hatch can aim at the next rung on the same ladder.</summary>
        internal static bool CanPassHatch(bool open, bool sameLadder, bool safe, float side, float height, float rise) =>
            open && sameLadder && safe && System.Math.Abs(side) <= 30f && System.Math.Abs(height) <= 100f &&
            (height * rise >= 0f || System.Math.Abs(height) <= 35f) && System.Math.Abs(height + rise) <= 260f &&
            System.Math.Abs(rise) >= 65f && System.Math.Abs(rise) <= 240f;

        private static bool AdvanceHatch(Character bot, HumanAIController ai)
        {
            if (!Travel.Settings.Unsnag || !bot.IsClimbing || bot.InWater || bot.SelectedCharacter != null ||
                bot.SelectedBy != null || bot.CurrentHull == null || !WorldState.IsCrewSub(bot.Submarine)) { return false; }
            var path = ai.PathSteering?.CurrentPath;
            if (path == null || path.Unreachable || path.Finished) { return false; }
            var node = path.CurrentNode;
            var next = path.NextNode;
            if (node?.ConnectedDoor is not Door hatch || node.Ladders == null || next?.CurrentHull is not Hull to ||
                node.Submarine != bot.Submarine || next.Submarine != bot.Submarine || next.ConnectedDoor != null ||
                System.Math.Abs(next.Position.X - node.Position.X) > 25f) { return false; }
            var offset = node.WorldPosition - bot.WorldPosition;
            bool clear = to.FireSources.Count == 0 && to.LethalPressure <= 0f && to.WaterPercentage < 35f &&
                to.OxygenPercentage >= 30f && !ai.UnsafeHulls.Contains(to);
            if (!CanPassHatch(hatch.IsOpen && node.ConnectedGap?.Open >= 0.9f, node.Ladders == next.Ladders, clear,
                offset.X, offset.Y, next.Position.Y - node.Position.Y) || !bot.CanSeeTarget(next)) { return false; }
            // Do not move the character or open a door. Vanilla retains the path and controls the climb.
            path.SkipToNextNode();
            return true;
        }

        /// <summary>A way around whatever its body is pressed against: to its target when that is right here, else to the node it is heading for.</summary>
        private static string Around(Character character, HumanAIController ai, ISpatialEntity target)
        {
            if (!Travel.Settings.Unsnag) { return null; }
            // 2.23.1: out in the water with the goal itself in reach, the node is a detour (a miner hung 16 s at our hull's own
            // points with the ore 2.7 m away).
            if (character.Submarine == null && target != null && target.Submarine == null && LocalPath.InReach(character, target.WorldPosition) &&
                LocalPath.Plan(character, target.WorldPosition, LocalPath.NearTarget) is string straight) { return straight; }
            var path = ai.PathSteering?.CurrentPath;
            if (path == null || path.Unreachable || path.Finished) { return null; }
            var node = path.CurrentNode;
            if (node != null && path.NextNode != null && Vector2.Distance(node.WorldPosition, character.WorldPosition) < 80f) { node = path.NextNode; }
            // 2.23.1: the points around a sub's hull are that sub's but in no room; a swimmer beside it is in no sub. "Another
            // sub's" refused every one of them, so out there nobody was ever steered round anything on the way to them.
            bool sameWater = node != null && (node.Submarine == character.Submarine || (character.Submarine == null && node.CurrentHull == null));
            return sameWater ? LocalPath.Plan(character, node.WorldPosition) : null;
        }

        private static bool MayPush(Character character, bool special, bool outside) => !special || (!outside && WorldState.IsSite(character.Submarine));

        private static void AskToWait(Character character, Character lead) =>
            Speech.Say(character, Talk.Help, Topic.Escort, $"{lead.DisplayName}，我卡在{Place(character.CurrentHull)}跟不上，等我一下，或回來帶路！", $"cwpfollowstuck{character.ID}", 60f);

        /// <summary>
        /// Following someone in a site or the water and not with them (next to them it just stands there). Aboard our sub
        /// the escort's own watch takes care of the way out.
        /// </summary>
        private static bool Apart(Character character, AIObjectiveGoTo goTo)
        {
            if (!Travel.Settings.WatchFollow || goTo.Target is not Character lead || (character.CurrentHull != null && !WorldState.IsSite(character.Submarine))) { return false; }
            float distance = Vector2.Distance(character.WorldPosition, lead.WorldPosition);
            return distance > ApartFar || (distance > ApartNear && !character.CanSeeTarget(lead));
        }

        private const float ApartFar = 700f;
        private const float ApartNear = 250f;

        private static bool Walking(AIObjectiveManager manager, HumanAIController ai, AIObjectiveGoTo goTo)
        {
            if (goTo == null || goTo.Abandon || goTo.IsWaitOrder || goTo.Target == null || goTo.IsCloseEnough) { return false; }
            var character = ai.Character;
            if (goTo.IsFollowOrder && !Apart(character, goTo)) { return false; }
            // Already on its way around something, or waiting at the edge of a fire or a trap.
            if (LocalPath.Active(character) || Hazards.IsHolding(character)) { return false; }
            if (character.IsIncapacitated || character.IsRagdolled || character.Stun > 0f) { return false; }
            // Combat moves the bot on its own terms (taking cover, holding position to shoot).
            if (manager.CurrentObjective is AIObjectiveCombat) { return false; }
            if (ai.SteeringManager != ai.PathSteering) { return false; }
            var path = ai.PathSteering.CurrentPath;
            // Unreachable / arrived: vanilla handles those (except outside, where a bot without a way in just drifts).
            // No path at all while the bot isn't moving counts as stuck too.
            return path == null || (!path.Unreachable && !path.Finished) || (path.Unreachable && (character.CurrentHull == null || goTo.IsFollowOrder));
        }

        private static void Log(string text) => CrewWorkPriorities.Log.Line($"[CWP 卡住] {text}", Color.Orange);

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
                $" {seconds:0} 秒沒前進｜在做 {Executor.Trips.Describe(manager.CurrentObjective)}" +
                $"，要去 {name}@{Place(targetHull)}（{distance:0.#} m）｜{route}" +
                (character.IsClimbing ? "｜在梯子上" : "") + (character.InWater ? "｜在水中" : "") + AIObjectiveOutsideRescue.TowState(character);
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
