using Barotrauma;
using Barotrauma.Items.Components;
using FarseerPhysics;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;
using Voronoi2;

namespace CrewWorkPriorities
{
    /// <summary>Shots that can't land: terrain, hulls and rocks in the way.</summary>
    internal static partial class CloseCombat
    {
        private const string NotAimed = "沒瞄準";
        // Blocked this long: vanilla's answer to a blocked shot (close in for a clear line).
        private const double LineGrace = 1.5;
        // The check runs every frame while a shot is held: reuse it this long.
        private const double LineCacheTime = 0.15;
        private static readonly Dictionary<Character, (double Time, Character Enemy, string Result)> lineCache = new Dictionary<Character, (double Time, Character Enemy, string Result)>();

        /// <summary>
        /// Vanilla shoots once any limb of the enemy is in sight and the gun points within 45° of its centre, so out in
        /// the open a big monster half behind a rock (a destructible one not yet cleared too) or a wide miss eats the
        /// magazine. Here the barrel, as held now and within the spread, has to point at a limb of the enemy, and no
        /// rock, seabed or hull may stand between the muzzle and that limb. Null when the shot can land, else why not.
        /// <see cref="Settings.FireLine"/>: "outside" (the bot or the enemy out in the water), "all", "off".
        /// </summary>
        private static string FireLineBlocked(Character bot, Character enemy, Item weapon, RangedWeapon gun)
        {
            bool open = bot.CurrentHull == null || enemy.CurrentHull == null;
            if (Settings.FireLine != "all" && !open) { return null; }
            if (enemy.AnimController?.Limbs == null) { return null; }
            // Latched on: shoot back whatever the geometry says.
            if (EnemyAIController.IsLatchedTo(enemy, bot)) { return null; }
            double now = Timing.TotalTime;
            if (lineCache.TryGetValue(bot, out var cached) && cached.Enemy == enemy && now - cached.Time < LineCacheTime) { return cached.Result; }
            string result = Evaluate();
            lineCache[bot] = (now, enemy, result);
            return result;

            string Evaluate()
            {
                Vector2 muzzle = weapon.WorldPosition + ConvertUnits.ToDisplayUnits(gun.TransformedBarrelPos);
                float rotation = weapon.body?.Rotation ?? weapon.RotationRad;
                float dir = weapon.body?.Dir ?? 1f;
                float spread = gun.GetSpread(bot) / 2f + ProjectileSpread(gun.FindProjectile());
                // Real limb sizes here (a Moloch's shell is far bigger than the friendly-fire cap).
                var shapes = Shapes(enemy, capRadius: false).ToList();
                float reach = Vector2.Distance(muzzle, enemy.WorldPosition) + Size(enemy) + shapes.Select(s => s.Radius).DefaultIfEmpty(0f).Max();
                string blocked = null;
                bool aimed = false;
                // The centre line and both edges of the spread: the shot goes if any of them reaches a limb in the clear
                // (terrain in front of a ray's nearest limb blocks everything behind it on that ray too).
                foreach (float offset in spread > 0.005f ? new[] { 0f, -spread, spread } : new[] { 0f })
                {
                    Vector2 d = new Vector2((float)Math.Cos(rotation + offset), (float)Math.Sin(rotation + offset)) * dir;
                    float nearest = float.MaxValue;
                    foreach (var (_, a, b, r) in shapes)
                    {
                        if (RayHit(a - muzzle, b - muzzle, r + LaneWidth, d, reach, out float at)) { nearest = Math.Min(nearest, at); }
                    }
                    if (nearest == float.MaxValue) { continue; }
                    aimed = true;
                    string why = TerrainBetween(bot, enemy, muzzle, muzzle + d * nearest);
                    if (why == null) { return null; }
                    blocked ??= why;
                }
                return aimed ? blocked : NotAimed;
            }
        }

        /// <summary>
        /// A rock, the seabed or a hull between the muzzle and a point on the enemy; null when the way is clear.
        /// Walls of a sub are checked in that sub's own frame (broken sections let shots through), as vanilla checks sight.
        /// </summary>
        private static string TerrainBetween(Character bot, Character enemy, Vector2 from, Vector2 to)
        {
            var sub = bot.Submarine;
            var enemySub = enemy.Submarine;
            if (sub != null)
            {
                var wall = Submarine.CheckVisibility(ConvertUnits.ToSimUnits(from - sub.Position), ConvertUnits.ToSimUnits(to - sub.Position),
                    ignoreLevel: true, ignoreSubs: true, ignoreSensors: true);
                if (wall != null) { return "被船艙牆壁擋住"; }
            }
            if (enemySub != null && enemySub != sub)
            {
                // Out in the water shooting at something inside a sub: only through a breach or an open hatch.
                var wall = Submarine.CheckVisibility(ConvertUnits.ToSimUnits(to - enemySub.Position), ConvertUnits.ToSimUnits(from - enemySub.Position),
                    ignoreLevel: true, ignoreSubs: true, ignoreSensors: true);
                if (wall != null) { return "被船殼擋住"; }
            }
            var body = Submarine.CheckVisibility(ConvertUnits.ToSimUnits(from), ConvertUnits.ToSimUnits(to),
                ignoreLevel: false, ignoreSubs: sub != null || enemySub != null, ignoreSensors: true);
            if (body == null) { return null; }
            return body.UserData switch
            {
                VoronoiCell cell when cell.IsDestructible => "前面有還沒清掉的可破壞岩石",
                VoronoiCell => "被岩壁擋住",
                Submarine or Structure => "被船殼擋住",
                _ => "被障礙物擋住"
            };
        }

        private static void HoldLine(AIObjectiveCombat combat, Character bot, Character enemy, string why, double now)
        {
            // Still turning onto the target: just wait for the shot.
            if (why == NotAimed) { return; }
            if (!lineBlocked.TryGetValue(bot, out var since) || now - since.Last > StandGrace) { since.Since = now; }
            lineBlocked[bot] = (since.Since, now);
            if (now - since.Since >= LineGrace) { combat.isAimBlocked = true; }
            if (lineLog.TryGetValue(bot, out double last) && now - last < LogRepeat) { return; }
            lineLog[bot] = now;
            Log.Line($"[CWP 射線] {bot.Name} 暫停開火（{enemy.DisplayName}）：{why}，打不到就不浪費彈藥", Color.Yellow);
            Speech.Say(bot, Talk.Report, Topic.FireLine, $"{why}，打不到{enemy.DisplayName}，先不開槍。", "cwpfireline", 60f, fresh: true);
        }

        /// <summary>
        /// Whether a point is within <paramref name="margin"/> of the shot from <paramref name="from"/> to
        /// <paramref name="to"/> (the line, a little past the target, and the landing point). Checked by cwp:selftest.
        /// </summary>
        internal static bool NearShot(Vector2 point, Vector2 from, Vector2 to, float margin)
        {
            Vector2 d = to - from;
            float length = d.Length();
            if (length < 1f) { return Vector2.Distance(point, to) < margin; }
            d /= length;
            float along = MathHelper.Clamp(Vector2.Dot(point - from, d), 0f, length + margin);
            return Vector2.Distance(point, from + d * along) < margin;
        }

        /// <summary>
        /// Someone of ours (not the gunner) too close to the shot: out in the water, or (2.22.2 review, combat-1) aboard a
        /// vessel that is the enemy's (<see cref="FiringLanes.InReach"/>: a boarder in the enemy sub the turret aims at).
        /// </summary>
        private static Character CrewNearShot(Character gunner, Vector2 from, Vector2 to, float margin)
        {
            foreach (var c in Character.CharacterList)
            {
                if (c == gunner || c.Removed || c.IsDead || !c.IsHuman || c.TeamID != gunner.TeamID || !FiringLanes.InReach(c, gunner)) { continue; }
                if (NearShot(c.WorldPosition, from, to, margin)) { return c; }
            }
            return null;
        }

        /// <summary>
        /// Postfix of <see cref="Turret.CanShoot"/> (vanilla checks the first thing along the barrel, up to the AI range,
        /// before every shot). Our bot gunners aiming at a target hold fire when that first thing is
        /// - a destructible rock that doesn't hurt the sub (vanilla fires: it can be shot down; the monster behind takes
        ///   nothing) unless <see cref="Gunnery.Settings.ShootRocks"/>; an ice spire in the sub's way (vanilla aims at it when
        ///   there's no target, or it does damage) is still cleared;
        /// - a creature vanilla never targets (turret priority 0, a harmless fish) that isn't the target, swimming in front.
        /// 2.22.2 M2: the far-fire branch (2.21.0 g1, a call whose AI range far fire raised) is gone with far fire.
        /// </summary>
        public static void TurretCanShootPostfix(Turret __instance, FarseerPhysics.Dynamics.Body targetBody, ref bool __result)
        {
            try
            {
                // 1.15: CanShoot no longer gets the user; the turret knows who is operating it.
                var user = __instance.IsBeingActivelyUsed ? __instance.User : null;
                if (!__result || !Config.Enabled || !Config.IsAuthority || user == null || !Config.IsManagedBot(user)) { return; }
                var target = __instance.currentTarget;
                if (target == null || targetBody == null) { return; }
                // One of ours out in the water next to the line or to where the round lands (2.20.2: a pulse laser
                // covering an escort burned the guard beside its target; vanilla only looks at the first thing on the line).
                // 2.22.6.1 H5 (muzzlefrom): the launch's lane from the muzzle (FiringLanes.GateNear), not a circle round the pivot.
                bool muzzle = Fixes.MuzzleFrom.On;
                float along = 0f;
                if (Settings.TurretMargin > 0f && target is ISpatialEntity aim0 && (muzzle
                    ? FiringLanes.GateNear(__instance, user, aim0.WorldPosition, Settings.TurretMargin, out along)
                    : CrewNearShot(user, __instance.Item.WorldPosition, aim0.WorldPosition, Settings.TurretMargin)) is Character near)
                {
                    __result = false;
                    Count("砲塔停火：自己人太近");
                    double at = Timing.TotalTime;
                    if (rockLog.TryGetValue(__instance.Item, out double said) && at - said < 30.0) { return; }
                    rockLog[__instance.Item] = at;
                    Log.Line(muzzle
                        ? $"[CWP 友傷] {user.Name} @ {__instance.Item.Name}：{near.Name} 在射線或落點上（{FiringLanes.Where(along)}）→ 不開砲（muzzlefrom）"
                        : $"[CWP 友傷] {user.Name} @ {__instance.Item.Name}：{near.Name} 離射線或落點不到 {Settings.TurretMargin / 100f:0.#} 公尺 → 不開砲", Color.Yellow);
                    return;
                }
                string why = null;
                if (targetBody.UserData is VoronoiCell cell)
                {
                    if (!Gunnery.Settings.ShootRocks && cell.IsDestructible && !cell.DoesDamage) { why = "射線上是還沒清掉的可破壞岩石"; }
                }
                else if ((targetBody.UserData as Character ?? (targetBody.UserData as Limb)?.character) is Character c &&
                    c != target && !c.IsDead && c.AITurretPriority <= 0f && !c.IsHuman)
                {
                    why = $"{c.DisplayName} 擋在前面（不是目標的生物）";
                }
                if (why == null) { return; }
                __result = false;
                var turret = __instance.Item;
                double now = Timing.TotalTime;
                if (rockLog.TryGetValue(turret, out double last) && now - last < 30.0) { return; }
                rockLog[turret] = now;
                string aim = target is Character t ? t.DisplayName : target is Item i ? i.Name : "目標";
                Log.Line($"[CWP 射線] {user.Name} @ {turret.Name}：{why}，打不到 {aim} → 不開砲（省砲彈）", Color.Yellow);
                Speech.Say(user, Talk.Report, Topic.FireLine, $"{turret.Name}打不到{aim}：{why}，先不開砲。", $"cwpturretline{turret.ID}", 60f, fresh: true);
            }
            catch (Exception e) { ModLog.Error("CloseCombat.TurretCanShoot", e); }
        }
    }
}
