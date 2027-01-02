using Barotrauma;
using Barotrauma.Items.Components;
using FarseerPhysics;
using Microsoft.Xna.Framework;
using System;

namespace CrewWorkPriorities
{
    /// <summary>Only short, level steps within a known room. There is no fallback through a hatch or another deck.</summary>
    internal static partial class CloseCombat
    {
        /// <summary>A movement request is local cooperation. Never take direct control of a player or interrupt critical work.</summary>
        internal static bool CanYieldLane(bool humanPlayer, bool critical, bool onDuty, bool perceived) =>
            !humanPlayer && !critical && !onDuty && perceived;

        private static bool MayYield(Character bot, Character enemy, bool perceived)
        {
            if (!WorldState.IsAble(bot) || !Config.IsManagedBot(bot) || bot.AIController is not HumanAIController ai ||
                bot.AnimController is not HumanoidAnimController h || !h.OnGround || h.InWater || h.IsClimbing ||
                bot.SelectedCharacter != null || bot.SelectedBy != null || bot.IsLowInOxygen || bot.LockHands ||
                bot.SelectedItem?.GetComponent<Controller>() != null || bot.SelectedSecondaryItem?.GetComponent<Controller>() != null ||
                EnemyAIController.IsLatchedTo(enemy, bot)) { return false; }
            if (ai.ObjectiveManager == null || Facts.Reserved(bot)) { return false; }
            bool critical = Roster.InReflex(bot) || Casualty.Retreating(bot) || Hazards.MustLeave(bot) ||
                BuddyAid.IsHelping(bot) || OutsideRescue.IsRescuer(bot) || FireFighting.IsAssigned(bot);
            var lease = Leases.Of(bot);
            bool sameEnemy = lease?.Objective is AIObjectiveCombat fight && !fight.Abandon && fight.Enemy == enemy;
            bool ordered = Escort.HasOrdersBesidesFight(ai.ObjectiveManager);
            bool onDuty = LaneDutyBlocks(lease?.Class == WorkClass.Life, lease?.Key ?? default, sameEnemy, ordered,
                ordered && OnlyPausedGuns(bot, ai.ObjectiveManager));
            return CanYieldLane(bot.IsPlayer || Players.Is(bot), critical, onDuty, perceived);
        }

        /// <summary>A local step can be part of covering this same enemy. It cannot interrupt any other life task.</summary>
        internal static bool LaneDutyBlocks(bool life, WorkKey key, bool sameEnemy, bool ordered, bool pausedOnly) =>
            (ordered && !pausedOnly) || (life && !(sameEnemy && key.Kind == WorkKind.Job && key.Sub == (int)ErrandSource.PostDefence));

        /// <summary>Keep the player's orders intact. A gunner already withdrawn from the controls can step aside in self-defence.</summary>
        private static bool OnlyPausedGuns(Character bot, AIObjectiveManager manager)
        {
            if (!Gunnery.DefendingPost(bot) || manager.ForcedOrder != null || Escort.AutoOf(bot) is { OnStandby: false }) { return false; }
            bool paused = false;
            foreach (var order in manager.CurrentOrders)
            {
                if (order?.Objective is AIObjectiveFightIntruders) { continue; }
                if (!Gunnery.PausesGun(order?.Objective)) { return false; }
                paused = true;
            }
            return paused;
        }

        private static bool RoomSafe(Hull room) => !room.Removed && room.Submarine != null && room.FireSources.Count == 0 &&
            room.LethalPressure <= 0f && room.WaterPercentage < 35f && room.OxygenPercentage >= 30f;

        /// <summary>
        /// Step behind the shooter's shoulder. When the blocker cannot move, the shooter can walk past on a clear
        /// floor, but only if the new firing position still leaves three metres to the hostile.
        /// </summary>
        internal static bool RetreatStep(float shooterX, float friendX, float enemyX, bool shiftShooter, out float goalX)
        {
            goalX = shooterX;
            if (!float.IsFinite(shooterX) || !float.IsFinite(friendX) || !float.IsFinite(enemyX)) { return false; }
            int direction = Math.Sign(enemyX - shooterX);
            if (direction == 0 || (friendX - shooterX) * direction < -65f || (enemyX - friendX) * direction <= 0f) { return false; }
            goalX = shiftShooter ? friendX + direction * 95f : shooterX - direction * 95f;
            float distance = Math.Abs(goalX - (shiftShooter ? shooterX : friendX));
            return distance <= (shiftShooter ? 260f : 440f) && (!shiftShooter || (enemyX - goalX) * direction >= 300f);
        }

        /// <summary>Probe the walker, the floor and the known danger map in the moving sub's frame before steering.</summary>
        private static bool LevelStep(Character bot, Hull room, float goal)
        {
            var from = bot.Position;
            if (goal < room.Rect.Left + 28f || goal > room.Rect.Right - 28f || bot.Submarine != room.Submarine) { return false; }
            var to = new Vector2(goal, from.Y);
            if (Vector2.DistanceSquared(from, to) < 1f) { return false; }
            var simFrom = ConvertUnits.ToSimUnits(from);
            var simTo = ConvertUnits.ToSimUnits(to);
            var shoulder = ConvertUnits.ToSimUnits(new Vector2(0f, 35f));
            if (Submarine.PickBody(simFrom, simTo, collisionCategory: Physics.CollisionWall) != null ||
                Submarine.PickBody(simFrom + shoulder, simTo + shoulder, collisionCategory: Physics.CollisionWall) != null) { return false; }

            float feet = RouteMend.Feet(bot);
            int count = Math.Max(1, (int)Math.Ceiling(Math.Abs(from.X - goal) / 40f));
            for (int i = 1; i <= count; i++)
            {
                var point = Vector2.Lerp(from, to, (float)i / count);
                if (Hazards.KeepsOut(bot, point + room.Submarine.Position, room)) { return false; }
                var a = new Vector2(point.X, feet + 25f);
                var b = new Vector2(point.X, feet - 35f);
                if (Submarine.PickBody(ConvertUnits.ToSimUnits(a), ConvertUnits.ToSimUnits(b),
                    collisionCategory: Physics.CollisionWall | Physics.CollisionPlatform | Physics.CollisionStairs) == null) { return false; }
            }
            return true;
        }
    }
}
