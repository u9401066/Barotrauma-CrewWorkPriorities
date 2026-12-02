using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>Things lying in the way, and a push past a snag.</summary>
    internal static partial class SelfRescue
    {
        /// <summary>What was done (for the log), or null to just re-plan. <paramref name="count"/> = stuck events at this spot.</summary>
        private const float ObstacleReach = 180f;
        private const float LaneWidth = 90f;
        private const float NudgeReach = 260f;
        private const float NudgeRise = 150f;

        /// <summary>
        /// A loose item in the bot's way that really stops it: its body collides with the bot's collider (vanilla items
        /// don't, only those made "itemblocking", which mods use for barricades, cover and furniture), within reach of the
        /// bot or on the stretch to the node it's walking to (ahead, not behind). The heaviest, nearest one is carried off
        /// by the stuck bot (<see cref="FloorSweep.Clear"/>) or a crewmate.
        /// </summary>
        internal static Item FindObstacle(Character character, HumanAIController ai, out float distance)
        {
            distance = 0f;
            var hull = character.CurrentHull;
            if (hull == null) { return null; }
            Vector2 from = character.WorldPosition;
            var path = ai.PathSteering?.CurrentPath;
            Vector2? to = path?.CurrentNode?.WorldPosition;
            var collider = character.AnimController?.Collider;
            if (collider == null) { return null; }
            Item best = null;
            float bestScore = 0f;
            foreach (var item in Item.ItemList)
            {
                if (item.Removed || item.ParentInventory != null || item.body == null || !item.body.Enabled) { continue; }
                if ((item.body.CollisionCategories & collider.CollidesWith) == 0 || (collider.CollisionCategories & item.body.CollidesWith) == 0) { continue; }
                Vector2 pos = item.WorldPosition;
                if (Math.Abs(pos.X - from.X) > ObstacleReach + NudgeReach || Math.Abs(pos.Y - from.Y) > ObstacleReach) { continue; }
                float d = Vector2.Distance(pos, from);
                float lane = to is Vector2 t ? SegmentDistance(pos, from, t) : float.MaxValue;
                // Behind the bot doesn't block it.
                if (to is Vector2 ahead && Vector2.Dot(pos - from, ahead - from) < 0f && d > 60f) { continue; }
                if (d > ObstacleReach && lane > LaneWidth) { continue; }
                if (item.NonInteractable || item.HiddenInGame || item.Illegitimate || item.GetComponent<Door>() != null) { continue; }
                if (item.GetComponent<Holdable>() is Holdable holdable && holdable.Attached) { continue; }
                if (!item.GetComponents<Pickable>().Any(p => p is not Door && p.CanBePicked)) { continue; }
                if (item.GetComponent<Wire>() is Wire wire && wire.Connections.Any(c => c != null)) { continue; }
                float score = (1f + item.body.Mass) / (1f + Math.Min(d, lane) / 50f);
                if (score > bestScore)
                {
                    bestScore = score;
                    best = item;
                    distance = d;
                }
            }
            return best;
        }

        private static float SegmentDistance(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 ab = b - a;
            float len = ab.LengthSquared();
            if (len < 1f) { return Vector2.Distance(p, a); }
            float t = MathHelper.Clamp(Vector2.Dot(p - a, ab) / len, 0f, 1f);
            return Vector2.Distance(p, a + ab * t);
        }

        /// <summary>First thing tried when a bot is stuck: something lying in its way is carried off. Null: nothing found.</summary>
        internal static string ClearObstacle(Character character, HumanAIController ai)
        {
            if (!Config.Enabled || !Settings.Enabled || !Settings.ClearItems || IsBreaching(character)) { return null; }
            var item = FindObstacle(character, ai, out _);
            if (item == null) { return null; }
            // Can't pick it up itself (hands full, no room): a crewmate comes and carries it off.
            return FloorSweep.Clear(character, item, Timing.TotalTime) ?? Teamwork.RequestClear(character, item);
        }

        /// <summary>
        /// Last resort at a spot that keeps catching bots (rerouting didn't help, nothing to carry off): the bot is put on
        /// the node it can't reach, if that's close (a step or two), on its floor or a ladder, in the same room or one
        /// behind an open gap, with no wall or closed door between. A physics snag (a ragdoll caught on a railing, a
        /// bot wedged against a cabinet) costs nothing but this; vanilla would push against it until the task is dropped.
        /// </summary>
        internal static string TryNudge(Character character, HumanAIController ai)
        {
            if (!Config.Enabled || !Settings.Enabled || !Settings.Nudge || IsBreaching(character)) { return null; }
            var hull = character.CurrentHull;
            if (hull == null || character.IsIncapacitated) { return null; }
            var path = ai.PathSteering?.CurrentPath;
            if (path == null || path.Unreachable) { return null; }
            var node = path.CurrentNode;
            if (node != null && Vector2.Distance(node.WorldPosition, character.WorldPosition) < 60f) { node = path.NextNode; }
            if (node == null || node.CurrentHull == null || node.Submarine != character.Submarine) { return null; }
            Vector2 delta = node.WorldPosition - character.WorldPosition;
            float rise = node.Ladders != null ? NudgeReach : NudgeRise;
            if (delta.Length() > NudgeReach || Math.Abs(delta.Y) > rise) { return null; }
            if (node.ConnectedDoor is Door door && !door.IsOpen && !door.IsBroken) { return null; }
            if (node.CurrentHull != hull && !hull.ConnectedGaps.Any(g => g.Open >= 0.9f && g.linkedTo.Contains(node.CurrentHull))) { return null; }
            if (node.CurrentHull.WaterPercentage > 80f || node.CurrentHull.FireSources.Count > 0) { return null; }
            // No wall between (doors and hatches are walls to the physics too).
            if (Submarine.PickBody(character.SimPosition, node.SimPosition, collisionCategory: Physics.CollisionWall) != null) { return null; }
            character.TeleportTo(node.WorldPosition + new Vector2(0f, 30f));
            ai.PathSteering?.ResetPath();
            ai.SteeringManager?.Reset();
            return $"推到下一個路點 #{node.ID}（{delta.Length() / 100f:0.#} m，中間沒有牆，物理卡住）";
        }
    }
}
