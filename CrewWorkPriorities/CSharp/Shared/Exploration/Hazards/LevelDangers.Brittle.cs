using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 2.26.1: the shards on a cave's walls (and a mushroom cave's bulbs). They burst once, when somebody swims against them, and what hurts is in
    /// the trigger's explosion, where the scan didn't look: miners came home at half their health. A cave has dozens, many right beside
    /// the ore, so a push back like a vent's would keep a miner from it or shut a narrow passage. One ahead only turns the bot aside, at
    /// the speed it has, and one beside the bot's own goal doesn't count.
    /// </summary>
    internal static partial class LevelDangers
    {
        /// <summary>Half a swimmer (px), and how much farther off it begins to turn aside.</summary>
        private const float SwimmerHalf = 40f, BrittleMargin = 90f;
        /// <summary>This near its edge (px) the bot's goal is beside it: the bot goes there as it always did.</summary>
        private const float BesideGoal = 200f;

        /// <summary>The trigger's status effects hurt people directly, or (<paramref name="bursts"/>) by an explosion of theirs.</summary>
        private static bool Hurts(LevelTrigger trigger, out bool bursts)
        {
            bursts = false;
            if (trigger.attacks.Any(a => a.Afflictions.Keys.Any(x => !x.Prefab.IsBuff)) || trigger.statusEffects.Any(e => e.Afflictions.Any(x => !x.Prefab.IsBuff))) { return true; }
            bursts = trigger.statusEffects.Any(e => e.Explosions.Any(x => x.Attack.Afflictions.Keys.Any(a => !a.Prefab.IsBuff)));
            return bursts;
        }

        /// <summary>Burst or broken already: nothing there hurts any more.</summary>
        private static bool Spent(Spot s) =>
            s.Trigger != null && ((s.Trigger.triggerOnce && s.Trigger.triggeredOnce) || (s.Object.Prefab.TakeLevelWallDamage && s.Object.Health <= 0f));

        /// <summary>What the bot is on its way to (null: nothing named): the ore on its list, else its walk's target.</summary>
        private static Vector2? GoalOf(Character bot)
        {
            if (Haul.Of(bot)?.Target is Item wanted && !wanted.Removed) { return wanted.WorldPosition; }
            return ((bot.AIController as HumanAIController)?.ObjectiveManager.GetActiveObjective() as AIObjectiveGoTo)?.Target?.WorldPosition;
        }

        /// <summary>The spot counts for this bot now: not spent, and no brittle one beside its goal.</summary>
        private static bool Counts(Spot s, Vector2? goal) =>
            s.Trigger == null || (!Spent(s) && !(goal is Vector2 to && Vector2.DistanceSquared(s.At, to) < (s.Radius + BesideGoal) * (s.Radius + BesideGoal)));

        /// <summary>The push of a brittle spot the bot is swimming toward (zero: beside or behind it, or far enough off).</summary>
        private static Vector2 Ahead(Spot s, Vector2 at, Vector2 movement)
        {
            var push = Push(at, s.At, s.Radius + SwimmerHalf, BrittleMargin);
            return Vector2.Dot(push, movement) < 0f ? push : Vector2.Zero;
        }

        /// <summary>
        /// The movement turned aside (pure): only the part of the push across it counts, by half a right angle at most, and the speed stays
        /// what it was. Straight ahead: to the side the push leans to.
        /// </summary>
        internal static Vector2 TurnAside(Vector2 movement, Vector2 push)
        {
            float speed = movement.Length(), strength = push.Length();
            if (speed < 0.01f || strength < 0.001f) { return movement; }
            Vector2 forward = movement / speed, left = new Vector2(-forward.Y, forward.X);
            float across = Vector2.Dot(push, left) < 0f ? -1f : 1f;
            return Vector2.Normalize(forward + left * (across * Math.Min(strength, 1f))) * speed;
        }
    }
}
