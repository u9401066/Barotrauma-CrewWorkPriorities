using Barotrauma;
using Barotrauma.Items.Components;
using FarseerPhysics;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>A brief local response to an obstructed shot. It never arms the shooter or decides a round may leave.</summary>
    internal static partial class CloseCombat
    {
        /// <summary>One shooter and one blocker share the same claim so two armed bots cannot order each other about.</summary>
        private sealed class LaneMove
        {
            public Character Shooter, Friend, Enemy;
            public RangedWeapon Gun;
            public Hull Room;
            public bool Duck, Shift, Done;
            public float Goal, Best, Start;
            public double Began, Since, Checked, LastSeen, Progress, Retry;
            public Character Mover => Shift ? Shooter : Friend;
            public bool Live(double now) => !Done && now - Began < 3.2 && now - LastSeen < 0.7;
            public bool Busy(double now) => Done ? now < Retry : Live(now);
        }

        private static Dictionary<Character, LaneMove> moves => Mine.laneMoves;

        /// <summary>Neither participant takes a risk with the other during a crossing.</summary>
        internal static bool LaneRequested(Character shooter) =>
            shooter != null && moves.TryGetValue(shooter, out var m) && m.Live(GameClock.Now);

        /// <summary>A moving gun doesn't fire until settled. The real muzzle test is still required afterwards.</summary>
        internal static bool ShiftingShot(Character shooter) =>
            shooter != null && moves.TryGetValue(shooter, out var m) && m.Live(GameClock.Now) &&
            m.Mover == shooter && !m.Duck && Math.Abs(shooter.Position.X - m.Goal) > 16f;

        /// <summary>A queued call is only meaningful for the pair and manoeuvre it was about.</summary>
        internal static bool ClearingFor(Character shooter, Character friend, Character enemy, bool duck, bool shiftShooter) =>
            shooter != null && moves.TryGetValue(shooter, out var m) && m.Shooter == shooter && m.Friend == friend &&
            m.Enemy == enemy && m.Duck == duck && m.Shift == shiftShooter && m.Live(GameClock.Now);

        /// <summary>Called on a real line obstruction, including a held trigger. Never request a player to move by code.</summary>
        internal static void RequestWay(Character shooter, Character friend, Character enemy, RangedWeapon gun, bool duck, double now)
        {
            if (!Active || shooter == null || friend == null || friend == shooter || enemy == null || gun?.Item == null) { return; }
            if (moves.TryGetValue(shooter, out var held) && held.Busy(now))
            {
                if (held.Shooter == shooter && held.Friend == friend && held.Enemy == enemy && held.Gun == gun) { held.LastSeen = now; }
                return;
            }
            if (moves.TryGetValue(friend, out held) && held.Busy(now)) { return; }
            if (!Config.IsManagedBot(shooter) || !Sides.IsCrew(friend) || !WorldState.IsAble(shooter) ||
                shooter.CurrentHull is not Hull room || friend.CurrentHull != room || !WorldState.IsCrewSub(room.Submarine) ||
                enemy.CurrentHull?.Submarine != room.Submarine || !RoomSafe(room)) { return; }

            var move = new LaneMove { Shooter = shooter, Friend = friend, Enemy = enemy, Gun = gun, Room = room,
                Began = now, LastSeen = now };
            // Reserve before speaking. A second shooter, or the blocker returning the request, waits its turn.
            moves[shooter] = moves[friend] = move;
            bool frontFiring = shooters.TryGetValue(enemy, out var active) && active.TryGetValue(friend, out double at) && now - at < 0.65;
            bool sees = !friend.IsPlayer && Config.IsManagedBot(friend) && WorldState.IsAble(friend);
            if (sees && !frontFiring && StartLane(move, false, duck, now)) { return; }
            if (!StartLane(move, true, false, now)) { EndLane(move, now, false); }
        }

        private static bool StartLane(LaneMove move, bool shift, bool duck, double now)
        {
            var mover = shift ? move.Shooter : move.Friend;
            if (!MayYield(mover, move.Enemy, shift || Speech.HandoffNear(move.Shooter, mover) || mover.CanSeeTarget(move.Shooter))) { return false; }
            float goal = mover.Position.X;
            if (!duck && (!RetreatStep(move.Shooter.Position.X, move.Friend.Position.X, move.Enemy.Position.X, shift, out goal) ||
                !LevelStep(mover, move.Room, goal))) { return false; }
            move.Duck = duck;
            move.Shift = shift;
            move.Goal = goal;
            move.Start = mover.Position.X;
            move.Best = Math.Abs(move.Start - goal);
            move.Checked = move.Since = move.Progress = now;
            laneMemo.Remove(move.Shooter);
            if (!move.Friend.IsPlayer) { AskForLane(move.Shooter, move.Friend, move.Enemy, duck, shift); }
            return true;
        }

        private static void EndLane(LaneMove m, double now, bool clear)
        {
            m.Done = true;
            m.Retry = now + (clear ? 0.5 : 1.0);
            laneMemo.Remove(m.Shooter);
            if (clear) { LaneCleared(m.Shooter, m.Friend, m.Enemy, m.Duck, m.Shift); }
        }

        /// <summary>Existing bot-frame patch, after vanilla has chosen its crouch and applied its movement limits.</summary>
        internal static void ClearLanePostfix(HumanAIController ai)
        {
            if (!Active || moves.Count == 0 || ai?.Character is not Character bot || !moves.TryGetValue(bot, out var m)) { return; }
            double now = GameClock.Now;
            if (!m.Busy(now))
            {
                moves.Remove(bot);
                var other = bot == m.Shooter ? m.Friend : m.Shooter;
                if (moves.TryGetValue(other, out var pair) && pair == m) { moves.Remove(other); }
                return;
            }
            if (m.Done || m.Mover != bot) { return; }
            if (!WorldState.IsAble(m.Shooter) || m.Friend.Removed || m.Friend.IsDead || m.Enemy.Removed || m.Enemy.IsDead ||
                m.Shooter.CurrentHull != m.Room || m.Friend.CurrentHull != m.Room || m.Enemy.CurrentHull?.Submarine != m.Room.Submarine ||
                m.Gun.Item.Removed || !RoomSafe(m.Room) || !MayYield(bot, m.Enemy, true))
            {
                EndLane(m, now, false);
                return;
            }
            float dx = m.Goal - bot.Position.X;
            float left = Math.Abs(dx);
            var h = (HumanoidAnimController)bot.AnimController;
            if (now - m.Checked >= 0.12)
            {
                m.Checked = now;
                if (FightWith(m.Shooter, m.Gun.Item)?.Enemy != m.Enemy ||
                    (!m.Shift && !Speech.HandoffNear(m.Shooter, bot) && !bot.CanSeeTarget(m.Shooter)))
                {
                    EndLane(m, now, false);
                    return;
                }
                if (left < m.Best - 12f) { m.Best = left; m.Progress = now; }
                bool moved = m.Duck ? h.Crouching && now - m.Since >= 0.25 : Math.Abs(bot.Position.X - m.Start) >= 15f;
                if (moved && ClearToTarget(m))
                {
                    EndLane(m, now, true);
                    return;
                }
                bool failed = m.Duck ? now - m.Since >= 0.55 :
                    left < 16f || now - m.Progress >= 0.6 || !LevelStep(bot, m.Room, m.Goal);
                if (failed)
                {
                    if (m.Duck && StartLane(m, false, false, now)) { return; }
                    if (!m.Shift && StartLane(m, true, false, now)) { return; }
                    EndLane(m, now, false);
                    return;
                }
            }
            if (m.Duck)
            {
                h.Crouch();
                h.TargetMovement = Vector2.Zero;
            }
            else if (left > 16f)
            {
                // Vanilla already consumed this frame's movement multipliers. Reapplying them would erase an injury slowdown.
                float speed = bot.ApplyTemporarySpeedLimits(h.GetCurrentSpeed(false)) * Math.Clamp(bot.SpeedMultiplier, 0f, 1f);
                h.IgnorePlatforms = false;
                h.TargetMovement = new Vector2(Math.Sign(dx) * speed, 0f);
            }
        }

        /// <summary>Success is a physical clearance with the real muzzle aimed at the enemy, not the end of a timer.</summary>
        private static bool ClearToTarget(LaneMove m)
        {
            var gun = m.Gun;
            var item = gun.Item;
            Vector2 muzzle = item.WorldPosition + ConvertUnits.ToDisplayUnits(gun.TransformedBarrelPos);
            Vector2 towards = m.Enemy.WorldPosition - muzzle;
            float length = towards.Length();
            if (length < 1f) { return false; }
            towards /= length;
            float angle = item.body?.Rotation ?? item.RotationRad;
            var aim = new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * (item.body?.Dir ?? 1f);
            if (Vector2.Dot(towards, aim) < 0.96f || (Settings.TooClose && TooClose(m.Friend, m.Enemy, muzzle, towards))) { return false; }
            float spread = gun.GetSpread(m.Shooter) / 2f + ProjectileSpread(gun.FindProjectile());
            return !InCone(m.Friend, muzzle, towards, spread, length + Overshoot, out _) &&
                LaneBlocked(m.Shooter, m.Enemy, item, gun, 0f, out _) == null;
        }
    }
}
