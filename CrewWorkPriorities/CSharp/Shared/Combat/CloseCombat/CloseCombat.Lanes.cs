using Barotrauma;
using Barotrauma.Items.Components;
using FarseerPhysics;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>Crewmates in the swing or in the line of fire.</summary>
    internal static partial class CloseCombat
    {
        private static IEnumerable<Character> Friends(Character bot, Character enemy, Vector2 near, float range)
        {
            float r2 = range * range;
            foreach (var c in Character.CharacterList)
            {
                if (c == bot || c == enemy || c.Removed || c.IsDead || c.AnimController == null) { continue; }
                if (Vector2.DistanceSquared(c.WorldPosition, near) > r2) { continue; }
                if (!HumanAIController.IsFriendly(bot, c)) { continue; }
                yield return c;
            }
        }

        /// <summary>
        /// A crewmate a gun may not fire past at all (2.21.2): within <see cref="TangledWith"/> of the target (fighting it
        /// hand to hand: spread and the target's moves put them in the line), or within <see cref="Settings.CloseRange"/>
        /// in front of the muzzle (about 37° either side). The shooter holds and moves instead.
        /// </summary>
        private static bool TooClose(Character c, Character enemy, Vector2 muzzle, Vector2 heading)
        {
            if (Vector2.DistanceSquared(c.WorldPosition, enemy.WorldPosition) < TangledWith * TangledWith) { return true; }
            // Close in front: within about 37° either side of the barrel (an SMG's real spread, unskilled, sways that far up close).
            var d = c.WorldPosition - muzzle;
            float len = d.Length();
            return len < Settings.CloseRange && len > 1f && Vector2.Dot(d / len, heading) > 0.8f;
        }

        /// <summary>A crewmate this close to the target (px) is taken as fighting it hand to hand.</summary>
        private const float TangledWith = 160f;

        /// <summary>Every limb where it is right now (standing, crouched, climbing, lying down) with its size.</summary>
        private static IEnumerable<(Vector2 Pos, float Radius)> Parts(Character c)
        {
            var limbs = c.AnimController.Limbs;
            if (limbs == null || limbs.Length == 0)
            {
                yield return (c.WorldPosition, 30f);
                yield break;
            }
            foreach (var limb in limbs)
            {
                if (limb == null || limb.IsSevered || limb.Removed || limb.body == null) { continue; }
                yield return (limb.WorldPosition, Math.Min(ConvertUnits.ToDisplayUnits(limb.body.GetMaxExtent()), MaxLimbRadius));
            }
        }

        private static float Size(Character c) =>
            c.AnimController?.Collider == null ? 0f : Math.Min(ConvertUnits.ToDisplayUnits(c.AnimController.Collider.GetMaxExtent()), 300f);

        /// <summary>
        /// 2.21.3 F1 (S-CC 7): how far the body reaches up or down from its centre (px), from its limbs where they are now (at
        /// least <see cref="Size"/>): the collider alone (about 42 px for a human) leaves out the head and the feet.
        /// </summary>
        private static float HalfHeight(Character c)
        {
            float h = Size(c);
            foreach (var (p, r) in Parts(c)) { h = Math.Max(h, Math.Abs(p.Y - c.WorldPosition.Y) + r); }
            return h;
        }

        /// <summary>
        /// The arc swept from the shoulder in front of the bot, or wrapped up with the enemy on the bot's side. An assist's
        /// (<paramref name="assist"/>, review fix 2) stops at the enemy: what is beyond it is behind its body.
        /// </summary>
        private static Character SwingBlocked(Character bot, Character enemy, MeleeWeapon melee, bool assist) =>
            SwingBlockedFrom(bot, enemy, melee, bot.AnimController.AimSourceWorldPos, bot.AnimController.Dir, assist);

        /// <summary>
        /// 2.21.3 review: <see cref="SwingBlocked"/> as if the bot stood where it would swing from (<paramref name="shoulder"/>,
        /// facing <paramref name="facing"/>): an assist starts only when its swings could go (else every swing was refused).
        /// </summary>
        private static Character SwingBlockedFrom(Character bot, Character enemy, MeleeWeapon melee, Vector2 shoulder, float facing, bool assist)
        {
            float itemLength = melee.Item.body == null ? 30f : ConvertUnits.ToDisplayUnits(melee.Item.body.GetMaxExtent()) * 2f;
            float reach = SwingReach(itemLength, melee.Range);
            Vector2 to = enemy.WorldPosition;
            float search = Math.Max(reach, Vector2.Distance(shoulder, to) + TangleRange + Size(enemy)) + MaxLimbRadius;
            foreach (var c in Friends(bot, enemy, shoulder, search))
            {
                if (SwingHits(shoulder, facing, to, Size(enemy), HalfHeight(enemy), reach, Parts(c), assist)) { return c; }
            }
            return null;
        }

        /// <summary>How far a swing reaches from the shoulder (px): the arm and the item's length, or the weapon's range, and a margin.</summary>
        internal static float SwingReach(float itemLength, float range) => Math.Max(ArmReach + itemLength, range) + SwingMargin;

        /// <summary>
        /// The swing's geometry on one crewmate's limbs (<paramref name="parts"/>): a limb ahead of the shoulder within
        /// <paramref name="reach"/>, or wrapped up with the enemy (within its size + 90 px) on the swinger's side or right above
        /// or below it. Review fix 2 (MELEE_ASSIST almost never started): for an <paramref name="assist"/>, a limb on the far
        /// side of the enemy's centre and within its height (<paramref name="enemyHalfHeight"/>, head to feet: vanilla's swing
        /// stops at the first character it touches) is behind the enemy's body (the swing hits the enemy first), so a crewmate
        /// fighting it hand to hand from the other side no longer blocks the helper. Also the live check's input (S-CC 7).
        /// </summary>
        internal static bool SwingHits(Vector2 shoulder, float facing, Vector2 to, float enemySize, float enemyHalfHeight, float reach, IEnumerable<(Vector2 Pos, float Radius)> parts, bool assist)
        {
            float side = Math.Sign(to.X - shoulder.X);
            if (side == 0f) { side = facing; }
            float tangle = TangleRange + enemySize;
            foreach (var (p, r) in parts)
            {
                Vector2 e = p - to;
                if (assist && e.X * side >= -ShieldSlack && Math.Abs(e.Y) < enemyHalfHeight + r) { continue; }
                Vector2 d = p - shoulder;
                bool ahead = d.X * facing > -(BehindTolerance + r) || d.X * side > -(BehindTolerance + r);
                if (ahead && d.Length() - r < reach) { return true; }
                if (e.Length() - r < tangle && (e.X * side < 0f || Math.Abs(e.X) < 40f + r)) { return true; }
            }
            return false;
        }

        /// <summary>An assist's limb up to this far (px) on its own side of the enemy's centre still counts as behind the enemy.</summary>
        private const float ShieldSlack = 10f;

        /// <summary>A crewmate's limbs (the live check's layout: placed relative to <paramref name="at"/>).</summary>
        internal static List<(Vector2 Pos, float Radius)> PartsAt(Character c, Vector2 at) =>
            Parts(c).Select(p => (p.Pos - c.WorldPosition + at, p.Radius)).ToList();

        /// <summary>The character's size (px) for the swing's geometry (the live check).</summary>
        internal static float SizeOf(Character c) => Size(c);

        /// <summary>The character's half height (px) for the assist's shield (the live check).</summary>
        internal static float HalfHeightOf(Character c) => HalfHeight(c);

        /// <summary>
        /// A crewmate the shot can reach: the cone along the barrel as held at the moment of firing, widened by the
        /// weapon and projectile spread, running past the enemy, and only where no wall stands between them.
        /// <paramref name="drop"/> tests the same aim point from a muzzle that much lower (as if crouched).
        /// <paramref name="duck"/> is set when only the upper body of a standing crewmate is in the way.
        /// </summary>
        private static Character LaneBlocked(Character bot, Character enemy, Item weapon, ItemComponent component, float drop, out bool duck)
        {
            duck = false;
            Vector2 muzzle = weapon.WorldPosition, to = enemy.WorldPosition;
            float rotation = weapon.body?.Rotation ?? weapon.RotationRad;
            float dir = weapon.body?.Dir ?? 1f;
            Vector2 heading;
            float spread, length;
            switch (component)
            {
                case RangedWeapon ranged:
                    muzzle += ConvertUnits.ToDisplayUnits(ranged.TransformedBarrelPos);
                    heading = new Vector2((float)Math.Cos(rotation), (float)Math.Sin(rotation)) * dir;
                    spread = ranged.GetSpread(bot) / 2f + ProjectileSpread(ranged.FindProjectile());
                    var round = ranged.FindProjectile();
                    length = ShotReach(Vector2.Distance(muzzle, to), round != null && round.Hitscan, round?.HitScanMaxRange ?? 0f, bot.CurrentHull == null);
                    break;
                case RepairTool tool:
                    muzzle += tool.TransformedBarrelPos;
                    float angle = rotation + MathHelper.ToRadians(tool.BarrelRotation);
                    heading = new Vector2((float)Math.Cos(angle), (float)Math.Sin(angle)) * dir;
                    spread = MathHelper.ToRadians(Math.Abs(MathHelper.Lerp(tool.UnskilledSpread, tool.Spread, tool.DegreeOfSuccess(bot)))) / 2f + ToolCone;
                    length = tool.Range + ToolOvershoot;
                    break;
                default:
                    // No barrel: vanilla turns toward the enemy with some sway.
                    heading = to - muzzle;
                    float len = heading.Length();
                    if (len < 1f) { return null; }
                    heading /= len;
                    float accuracy = bot.AIController is HumanAIController ai ? ai.AimAccuracy : 1f;
                    float sway = Math.Max(0f, 1f - accuracy) * 500f * MathHelper.Clamp(len * len / 1000000f, 0f, 1f);
                    spread = (float)Math.Atan2(sway, len);
                    length = len + ToolOvershoot;
                    break;
            }
            if (drop > 0f)
            {
                Vector2 aimPoint = muzzle + heading * Vector2.Distance(muzzle, to);
                muzzle.Y -= drop;
                heading = aimPoint - muzzle;
                if (heading.LengthSquared() < 1f) { return null; }
                heading.Normalize();
            }
            var projectile = (component as RangedWeapon)?.FindProjectile();
            var inLane = new List<(Character C, bool Lower)>();
            // In a crowded room: crewmates on the move get a wider berth, less risk is accepted, no rounds through anyone.
            bool crowd = Crowded(bot, enemy);
            bool tangled = false;
            foreach (var c in Friends(bot, enemy, muzzle, length + MaxLimbRadius))
            {
                // friendlyfire="false" rounds fly through teammates.
                if (projectile != null && !projectile.FriendlyFire && c.IsFriendly(bot)) { continue; }
                // 2.21.2: wrapped up with the target, or close in front of the muzzle: never fired past, cone or not (12-10: a
                // guard emptied an SMG into a boarder 1.6 m away while an assistant fought it hand to hand; 15 hits, dead).
                if (component is RangedWeapon && Settings.TooClose && TooClose(c, enemy, muzzle, heading))
                {
                    inLane.Add((c, false));
                    tangled = true;
                    continue;
                }
                if (!InCone(c, muzzle, heading, spread, length, out bool lower, Drift(bot, c, crowd)) || !CanReach(bot, c, weapon, muzzle)) { continue; }
                inLane.Add((c, lower));
            }
            if (inLane.Count == 0) { return null; }
            float accepted = AcceptedRisk(crowd, Settings.FriendlyRisk, Settings.CrowdRisk);
            // A player, the one escorted, someone down, anyone next to the muzzle or the target: no chance at all is taken (2.20.2).
            if (tangled || (accepted > 0f && inLane.Any(f => NoRisk(bot, f.C, muzzle)))) { accepted = 0f; }
            if (component is RangedWeapon gun && accepted > 0f &&
                Risk(bot, enemy, inLane.Select(f => f.C), muzzle, heading, gun, projectile, length, crowd) <= RiskPerShot(gun, accepted))
            {
                return null;
            }
            var (friend, low) = inLane.OrderBy(f => f.C.IsBot).First();
            duck = !low && friend.AnimController is HumanoidAnimController h && !h.Crouching && !h.InWater && !h.IsClimbing;
            return friend;
        }
    }
}
