using Barotrauma;
using Barotrauma.Items.Components;
using FarseerPhysics;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Voronoi2;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Friendly fire in close quarters. Vanilla swings melee weapons without looking and checks a single ray to the
    /// enemy's centre before shooting. Managed bots test the real swing arc and shot cone, taken from the shoulder and
    /// muzzle as currently held (standing, crouched, climbing or swimming), against the real shape of every limb of
    /// every crewmate, so a standing back rank still fires over a crouched front rank when the shot clears it.
    /// Explosive rounds are kept away from crewmates, and players are told to move or duck.
    /// Only <see cref="CloseCombat.Settings.MeleeSlots"/> fighters (bots or players) take an enemy in melee at a time.
    /// Line of fire (<see cref="CloseCombat.Settings.FireLine"/>): out in the water a shot is only taken when it can land, and bot
    /// gunners don't spend turret ammo on a destructible rock in front of the target (<see cref="Gunnery.Settings.ShootRocks"/>).
    /// </summary>
    internal static class CloseCombat
    {
        /// <summary>
        /// &lt;CloseCombat&gt;: hold swings/shots while a crewmate is in the way, limit melee bots per enemy, hold fire that
        /// can't land (rearaid on the same element: <see cref="RearAid.Settings"/>).
        /// </summary>
        internal static class Settings
        {
            public static bool Enabled = true;
            public static bool Warn = true;
            /// <summary>Melee bots per enemy (0 = no limit).</summary>
            public static int MeleeSlots = 1;
            public static float FriendlyRisk = 0.1f;
            public static bool PierceFriends = true;
            /// <summary>Hold fire unless the round can land: "outside" (bot or enemy in open water), "all", "off".</summary>
            public static string FireLine = "outside";

            public static void Load(SectionReader r)
            {
                Enabled = r.Bool("enabled", true);
                Warn = r.Bool("warn", true);
                MeleeSlots = r.Int("meleeslots", 1, 0, 5);
                FriendlyRisk = r.Float("risk", 0.1f, 0f, 1f);
                PierceFriends = r.Bool("pierce", true);
                FireLine = r.Choice("fireline", "outside", "outside", "all", "off");
                RearAid.Settings.Enabled = r.Bool("rearaid", true);
            }
        }

        private const float TangleRange = 90f;
        private const float ArmReach = 70f;
        private const float SwingMargin = 40f;
        private const float BehindTolerance = 25f;
        // Round size plus a little drift of the target limb before the round gets there.
        private const float LaneWidth = 6f;
        private const float MaxLimbRadius = 60f;
        // How far the muzzle drops when a standing human crouches (head and torso move down about this much).
        private const float CrouchDrop = 50f;
        // Time to stand up before walking off to find another line.
        private const double StandGrace = 0.75;
        // Out in the water people drift: their lane grows by how far they get before the next check, up to this much.
        private const float DriftTime = 0.2f;
        private const float MaxDrift = 60f;
        // Rays per pellet when weighing the spread.
        private const int Samples = 41;
        // Hitscan rounds and missed or piercing projectiles fly on until a wall.
        private const float Overshoot = 1500f;
        private const float ToolOvershoot = 50f;
        // Flamer and cutter particles fan out wider than the tool's own spread.
        private const float ToolCone = 0.2f;
        private const float BlastMargin = 50f;
        private const float SlotRange = 300f;
        private const double SlotHold = 2.0;
        private const double LogRepeat = 10.0;
        private const double WarnRepeat = 10.0;

        private static readonly Dictionary<Character, Dictionary<Character, double>> slots = new Dictionary<Character, Dictionary<Character, double>>();
        private static readonly Dictionary<Character, double> lastLog = new Dictionary<Character, double>();
        private static readonly Dictionary<Character, double> lastWarn = new Dictionary<Character, double>();
        private static readonly Dictionary<ItemPrefab, float> blastRadius = new Dictionary<ItemPrefab, float>();
        private static readonly Dictionary<Character, (double Since, double Last)> blocked = new Dictionary<Character, (double Since, double Last)>();
        private static readonly Dictionary<Character, (double Since, double Last)> lineBlocked = new Dictionary<Character, (double Since, double Last)>();
        private static readonly Dictionary<Character, double> lineLog = new Dictionary<Character, double>();
        private static readonly Dictionary<Item, double> rockLog = new Dictionary<Item, double>();

        public static void Reset()
        {
            slots.Clear();
            lastLog.Clear();
            lastWarn.Clear();
            blastRadius.Clear();
            blocked.Clear();
            lineBlocked.Clear();
            lineLog.Clear();
            rockLog.Clear();
            lineCache.Clear();
        }

        /// <summary>Tests: how often the trigger was let go or pulled, and why (null: not counting).</summary>
        internal static Dictionary<string, int> Trace;

        private static void Count(string what)
        {
            if (Trace != null) { Trace[what] = Trace.TryGetValue(what, out int n) ? n + 1 : 1; }
        }

        /// <summary>A crewmate is (or just was) in its way.</summary>
        internal static bool HeldUp(Character bot, double now) => blocked.TryGetValue(bot, out var b) && now - b.Last < 0.5;

        private static bool Active => Config.Enabled && Settings.Enabled && Config.IsAuthority;

        /// <summary>Melee only while a melee slot on this enemy is free (self-defence when latched on is always allowed);
        /// explosive rounds only while nobody of ours is inside the blast.</summary>
        public static void WeaponPriorityPostfix(AIObjectiveCombat __instance, ItemComponent weapon, ref float __result)
        {
            try
            {
                if (__result <= 0f || !Active) { return; }
                var bot = __instance.character;
                var enemy = __instance.Enemy;
                if (enemy == null || !Config.IsManagedBot(bot)) { return; }
                if (weapon is MeleeWeapon)
                {
                    if (!EnemyAIController.IsLatchedTo(enemy, bot) && SlotTaken(bot, enemy, Timing.TotalTime)) { __result = 0f; }
                }
                else if (weapon is RangedWeapon ranged && InBlast(bot, enemy, BlastRadius(ranged)) != null)
                {
                    __result = 0f;
                }
            }
            catch (Exception e) { Patches.Log("CloseCombat.GetWeaponPriority", e); }
        }

        public static bool UseWeaponPrefix(AIObjectiveCombat __instance)
        {
            try
            {
                if (!Config.Enabled || !Config.IsAuthority) { return true; }
                var bot = __instance.character;
                var enemy = __instance.Enemy;
                var weapon = __instance.Weapon;
                if (enemy == null || weapon == null || !Config.IsManagedBot(bot)) { return true; }
                double now = Timing.TotalTime;
                var component = __instance.WeaponComponent;
                // A round that can't reach the enemy is ammo thrown away (out in the open water by default).
                if (component is RangedWeapon gun && Settings.FireLine != "off")
                {
                    string why = FireLineBlocked(bot, enemy, weapon, gun);
                    if (why != null)
                    {
                        Count(why);
                        HoldLine(__instance, bot, enemy, why, now);
                        return false;
                    }
                    lineBlocked.Remove(bot);
                }
                if (!Active) { return true; }
                if (component is MeleeWeapon melee)
                {
                    if (!EnemyAIController.IsLatchedTo(enemy, bot) && SlotTaken(bot, enemy, now)) { return false; }
                    var friend = SwingBlocked(bot, enemy, melee);
                    if (friend != null)
                    {
                        Hold(bot, friend, enemy, "揮擊", "在揮擊範圍內", false, now);
                        return false;
                    }
                    Claim(bot, enemy, now);
                    return true;
                }
                string reason = "在射線上";
                var blocker = LaneBlocked(bot, enemy, weapon, component, 0f, out bool duck);
                if (blocker == null && component is RangedWeapon ranged)
                {
                    blocker = InBlast(bot, enemy, BlastRadius(ranged));
                    reason = "在爆炸範圍內";
                }
                Count(blocker == null ? "開火" : $"隊友{reason}");
                if (blocker == null)
                {
                    blocked.Remove(bot);
                    // Back rank: stay up while crouching would bring the front rank into the shot.
                    if (__instance.standUpTimer > 0f && LaneBlocked(bot, enemy, weapon, component, CrouchDrop, out _) != null)
                    {
                        __instance.allowCrouching = false;
                        __instance.standUpTimer = Math.Max(__instance.standUpTimer, 1f);
                    }
                    return true;
                }
                if (!blocked.TryGetValue(bot, out var since) || now - since.Last > StandGrace) { since.Since = now; }
                blocked[bot] = (since.Since, now);
                // Vanilla's blocked-shot handling, but stand up first: once up the shot may clear a crouched crewmate.
                if (now - since.Since >= StandGrace) { __instance.isAimBlocked = true; }
                __instance.allowCrouching = false;
                __instance.standUpTimer = 5f;
                Hold(bot, blocker, enemy, "開火", reason, duck, now);
                return false;
            }
            catch (Exception e)
            {
                Patches.Log("CloseCombat.UseWeapon", e);
                return true;
            }
        }

        // ---------- line of fire ----------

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
            DebugConsole.NewMessage($"[CWP 射線] {bot.Name} 暫停開火（{enemy.DisplayName}）：{why}，打不到就不浪費彈藥", Color.Yellow);
            Speech.Say(bot, Talk.Report, Topic.FireLine, $"{why}，打不到{enemy.DisplayName}，先不開槍。", "cwpfireline", 60f, fresh: true);
        }

        /// <summary>
        /// Postfix of <see cref="Turret.CanShoot"/> (vanilla checks the first thing along the barrel, up to the AI range,
        /// before every shot). Our bot gunners aiming at a target hold fire when that first thing is
        /// - a destructible rock that doesn't hurt the sub (vanilla fires: it can be shot down; the monster behind takes
        ///   nothing) unless <see cref="Gunnery.Settings.ShootRocks"/>; an ice spire in the sub's way (vanilla aims at it when
        ///   there's no target, or it does damage) is still cleared;
        /// - a creature vanilla never targets (turret priority 0, a harmless fish) that isn't the target, swimming in front.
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
                DebugConsole.NewMessage($"[CWP 射線] {user.Name} @ {turret.Name}：{why}，打不到 {aim} → 不開砲（省砲彈）", Color.Yellow);
                Speech.Say(user, Talk.Report, Topic.FireLine, $"{turret.Name}打不到{aim}：{why}，先不開砲。", $"cwpturretline{turret.ID}", 60f, fresh: true);
            }
            catch (Exception e) { Patches.Log("CloseCombat.TurretCanShoot", e); }
        }

        // ---------- melee slots ----------

        /// <summary>Bots holding a slot plus players already wrapped up with the enemy (they are in melee whatever they hold).</summary>
        private static bool SlotTaken(Character bot, Character enemy, double now)
        {
            if (Settings.MeleeSlots <= 0) { return false; }
            int others = 0;
            bool mine = false;
            if (slots.TryGetValue(enemy, out var holders))
            {
                foreach (var kv in holders.ToList())
                {
                    var holder = kv.Key;
                    if (holder.Removed || holder.IsDead || holder.IsIncapacitated || now - kv.Value > SlotHold ||
                        Vector2.DistanceSquared(holder.WorldPosition, enemy.WorldPosition) > SlotRange * SlotRange)
                    {
                        holders.Remove(holder);
                        continue;
                    }
                    if (holder == bot) { mine = true; }
                    else { others++; }
                }
                if (holders.Count == 0) { slots.Remove(enemy); }
            }
            if (mine) { return false; }
            float tangle = TangleRange + Size(enemy);
            foreach (var c in Friends(bot, enemy, enemy.WorldPosition, tangle + MaxLimbRadius * 2f))
            {
                if (c.IsBot || c.IsIncapacitated) { continue; }
                if (Parts(c).Any(p => Vector2.Distance(p.Pos, enemy.WorldPosition) - p.Radius < tangle)) { others++; }
            }
            return others >= Settings.MeleeSlots;
        }

        private static void Claim(Character bot, Character enemy, double now)
        {
            if (Settings.MeleeSlots <= 0) { return; }
            if (!slots.TryGetValue(enemy, out var holders))
            {
                foreach (var gone in slots.Keys.Where(k => k.Removed || k.IsDead).ToList()) { slots.Remove(gone); }
                slots[enemy] = holders = new Dictionary<Character, double>();
            }
            holders[bot] = now;
        }

        // ---------- geometry ----------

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

        /// <summary>The arc swept from the shoulder in front of the bot (up to the enemy), or wrapped up with the enemy on the bot's side.</summary>
        private static Character SwingBlocked(Character bot, Character enemy, MeleeWeapon melee)
        {
            Vector2 shoulder = bot.AnimController.AimSourceWorldPos, to = enemy.WorldPosition;
            float facing = bot.AnimController.Dir;
            float side = Math.Sign(to.X - shoulder.X);
            if (side == 0f) { side = facing; }
            float itemLength = melee.Item.body == null ? 30f : ConvertUnits.ToDisplayUnits(melee.Item.body.GetMaxExtent()) * 2f;
            float reach = Math.Max(ArmReach + itemLength, melee.Range) + SwingMargin;
            float tangle = TangleRange + Size(enemy);
            float search = Math.Max(reach, Vector2.Distance(shoulder, to) + tangle) + MaxLimbRadius;
            foreach (var c in Friends(bot, enemy, shoulder, search))
            {
                foreach (var (p, r) in Parts(c))
                {
                    Vector2 d = p - shoulder;
                    bool ahead = d.X * facing > -(BehindTolerance + r) || d.X * side > -(BehindTolerance + r);
                    if (ahead && d.Length() - r < reach) { return c; }
                    Vector2 e = p - to;
                    if (e.Length() - r < tangle && (e.X * side < 0f || Math.Abs(e.X) < 40f + r)) { return c; }
                }
            }
            return null;
        }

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
                    length = Vector2.Distance(muzzle, to) + Overshoot;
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
            foreach (var c in Friends(bot, enemy, muzzle, length + MaxLimbRadius))
            {
                // friendlyfire="false" rounds fly through teammates.
                if (projectile != null && !projectile.FriendlyFire && c.IsFriendly(bot)) { continue; }
                if (!InCone(c, muzzle, heading, spread, length, out bool lower, Drift(bot, c)) || !bot.CanSeeTarget(c, weapon)) { continue; }
                inLane.Add((c, lower));
            }
            if (inLane.Count == 0) { return null; }
            if (component is RangedWeapon gun && Settings.FriendlyRisk > 0f &&
                Risk(bot, enemy, inLane.Select(f => f.C), muzzle, heading, gun, projectile, length) <= RiskPerShot(gun))
            {
                return null;
            }
            var (friend, low) = inLane.OrderBy(f => f.C.IsBot).First();
            duck = !low && friend.AnimController is HumanoidAnimController h && !h.Crouching && !h.InWater && !h.IsClimbing;
            return friend;
        }

        /// <summary>
        /// The accepted risk holds for a second of firing, not for each round of it: 10 % a shot was as good as a hit
        /// every second with a submachine gun.
        /// </summary>
        private static float RiskPerShot(RangedWeapon gun)
        {
            float shots = MathHelper.Clamp(1f / Math.Max(gun.Reload, 0.02f), 1f, 50f);
            return 1f - MathF.Pow(1f - MathHelper.Clamp(Settings.FriendlyRisk, 0f, 0.99f), 1f / shots);
        }

        private static float Drift(Character bot, Character friend)
        {
            if (bot.CurrentHull != null || friend.AnimController?.Collider == null) { return 0f; }
            return Math.Min(ConvertUnits.ToDisplayUnits(friend.AnimController.Collider.LinearVelocity.Length()) * DriftTime, MaxDrift);
        }

        /// <summary>
        /// Chance that pulling the trigger now puts a round into a crewmate for nothing, using vanilla's spread
        /// (weapon and round spread each uniform, per pellet).
        /// </summary>
        private static float Risk(Character bot, Character enemy, IEnumerable<Character> friends, Vector2 muzzle, Vector2 heading,
            RangedWeapon gun, Projectile projectile, float length)
        {
            var foes = Shapes(enemy).Select(s => (s.Limb, s.A - muzzle, s.B - muzzle, s.Radius)).ToList();
            var mates = friends.SelectMany(f => Shapes(f).Select(s => (s.Limb, s.A - muzzle, s.B - muzzle, s.Radius + LaneWidth + Drift(bot, f)))).ToList();
            // Out in the water, or in a flooded room out there, there is room to move aside: never through a crewmate.
            bool through = Settings.PierceFriends && bot.CurrentHull != null && !(bot.AnimController.InWater && WorldState.IsSite(bot.Submarine));
            int pierce = Math.Max(projectile?.MaxTargetsToHit ?? 1, 1);
            float weaponHalf = gun.GetSpread(bot) / 2f;
            float roundSpread = MathHelper.ToRadians(projectile?.Spread ?? 0f);
            int pellets = projectile != null && projectile.Hitscan ? Math.Max(projectile.HitScanCount, 1) : 1;
            int shots = Math.Max(gun.ProjectileCount, 1);
            float centre = (float)Math.Atan2(heading.Y, heading.X);
            double safe = 1.0;
            if (projectile != null && projectile.StaticSpread && pellets > 1)
            {
                for (int i = 0; i < pellets; i++)
                {
                    float offset = (i - (pellets - 1) / 2f) * roundSpread;
                    safe *= 1.0 - Wasted(centre + offset, weaponHalf, 0f, foes, mates, pierce, length, through);
                }
                safe = Math.Pow(safe, shots);
            }
            else
            {
                safe = Math.Pow(1.0 - Wasted(centre, weaponHalf, Math.Abs(roundSpread) / 2f, foes, mates, pierce, length, through), pellets * shots);
            }
            return (float)(1.0 - safe);
        }

        /// <summary>Share of rounds fired around <paramref name="centre"/> (±a uniform plus ±b uniform) that are wasted on crewmates.</summary>
        private static float Wasted(float centre, float a, float b, List<(Limb, Vector2, Vector2, float)> foes,
            List<(Limb, Vector2, Vector2, float)> mates, int pierce, float length, bool through)
        {
            float half = a + b, wide = Math.Max(a, b), narrow = Math.Min(a, b);
            if (half < 0.0005f) { return Wastes(centre, foes, mates, pierce, length, through) ? 1f : 0f; }
            float total = 0f, bad = 0f;
            for (int i = 0; i < Samples; i++)
            {
                float x = -half + 2f * half * (i + 0.5f) / Samples;
                // Sum of two uniform offsets: flat in the middle, falling to zero at the edges.
                float w = Math.Abs(x) <= wide - narrow ? 1f : (half - Math.Abs(x)) / (2f * narrow);
                total += w;
                if (Wastes(centre + x, foes, mates, pierce, length, through)) { bad += w; }
            }
            return total > 0f ? bad / total : 0f;
        }

        /// <summary>
        /// One round along <paramref name="angle"/>: wasted if it misses the enemy and hits a crewmate, stops inside
        /// crewmates (each limb is a target, <paramref name="pierce"/> targets at most), or passes through a crewmate
        /// when piercing is not accepted or it is their head.
        /// </summary>
        private static bool Wastes(float angle, List<(Limb, Vector2, Vector2, float)> foes, List<(Limb, Vector2, Vector2, float)> mates,
            int pierce, float length, bool through)
        {
            var d = new Vector2((float)Math.Cos(angle), (float)Math.Sin(angle));
            float enemyAt = float.MaxValue;
            foreach (var (_, a, b, r) in foes)
            {
                if (RayHit(a, b, r, d, length, out float at)) { enemyAt = Math.Min(enemyAt, at); }
            }
            int before = 0;
            bool headBefore = false, behind = false, headBehind = false;
            foreach (var (limb, a, b, r) in mates)
            {
                if (!RayHit(a, b, r, d, length, out float at)) { continue; }
                bool head = limb != null && limb.type == LimbType.Head;
                if (at < enemyAt)
                {
                    before++;
                    headBefore |= head;
                }
                else
                {
                    behind = true;
                    headBehind |= head;
                }
            }
            if (enemyAt == float.MaxValue) { return before > 0; }
            if (before >= pierce) { return true; }
            bool throughBehind = behind && pierce - before > 1;
            if (before == 0 && !throughBehind) { return false; }
            return !through || headBefore || (throughBehind && headBehind);
        }

        /// <summary>Whether a ray from the origin along <paramref name="d"/> enters the capsule AB within <paramref name="length"/>, and roughly where.</summary>
        private static bool RayHit(Vector2 a, Vector2 b, float r, Vector2 d, float length, out float at)
        {
            float ca = d.X * a.Y - d.Y * a.X, cb = d.X * b.Y - d.Y * b.X;
            float ta = Vector2.Dot(d, a), tb = Vector2.Dot(d, b);
            float best = float.MaxValue;
            void Try(float s)
            {
                if (s < 0f || s > 1f) { return; }
                float c = ca + (cb - ca) * s;
                if (Math.Abs(c) >= r) { return; }
                float t = ta + (tb - ta) * s, h = (float)Math.Sqrt(r * r - c * c);
                if (t + h < 0f || t - h > length) { return; }
                best = Math.Min(best, Math.Max(t - h, 0f));
            }
            Try(0f);
            Try(1f);
            if (Math.Abs(cb - ca) > 0.0001f) { Try(ca / (ca - cb)); }
            at = best;
            return best < float.MaxValue;
        }

        /// <summary>Half-angle of the projectile's own spread (pellets of a static-spread shotgun fan out evenly).</summary>
        private static float ProjectileSpread(Projectile projectile)
        {
            if (projectile == null) { return 0f; }
            float spread = Math.Abs(projectile.Spread);
            return projectile.StaticSpread && projectile.HitScanCount > 1
                ? MathHelper.ToRadians((projectile.HitScanCount - 1) / 2f) * spread
                : MathHelper.ToRadians(spread) / 2f;
        }

        /// <summary>Whether any limb, by its real shape, enters the cone; <paramref name="lower"/> if a waist, leg or foot does.</summary>
        private static bool InCone(Character c, Vector2 from, Vector2 dir, float halfAngle, float length, out bool lower, float drift = 0f)
        {
            lower = false;
            bool hit = false;
            float a = MathHelper.Clamp(halfAngle, 0f, 1.2f);
            float tan = (float)Math.Tan(a), sec = 1f / (float)Math.Cos(a);
            foreach (var (limb, p, q, r) in Shapes(c))
            {
                if (!Touches(p - from, q - from, dir, tan, LaneWidth + drift + r * sec, length + r, -r)) { continue; }
                hit = true;
                if (limb == null || IsLower(limb.type))
                {
                    lower = true;
                    return true;
                }
            }
            return hit;
        }

        /// <summary>
        /// Whether segment AB (relative to the muzzle) comes within <paramref name="width"/> + t·tan of the axis for some
        /// t in [min, max]. The clearance is piecewise linear along AB, so checking the ends and where AB crosses the
        /// axis or the muzzle plane is exact.
        /// </summary>
        private static bool Touches(Vector2 a, Vector2 b, Vector2 u, float tan, float width, float max, float min)
        {
            float ta = Vector2.Dot(a, u), tb = Vector2.Dot(b, u);
            float ca = a.X * u.Y - a.Y * u.X, cb = b.X * u.Y - b.Y * u.X;
            float s0 = 0f, s1 = 1f;
            if (Math.Abs(tb - ta) < 0.001f)
            {
                if (ta < min || ta > max) { return false; }
            }
            else
            {
                float sMin = (min - ta) / (tb - ta), sMax = (max - ta) / (tb - ta);
                s0 = Math.Max(s0, Math.Min(sMin, sMax));
                s1 = Math.Min(s1, Math.Max(sMin, sMax));
                if (s0 > s1) { return false; }
            }
            bool Inside(float s)
            {
                if (s < s0 || s > s1) { return false; }
                float t = ta + (tb - ta) * s, cross = ca + (cb - ca) * s;
                return Math.Abs(cross) < width + Math.Max(t, 0f) * tan;
            }
            return Inside(s0) || Inside(s1) ||
                (Math.Abs(cb - ca) > 0.001f && Inside(ca / (ca - cb))) ||
                (Math.Abs(tb - ta) > 0.001f && Inside(ta / (ta - tb)));
        }

        /// <summary>Every limb as a capsule (segment and radius) in display units, as it lies right now.</summary>
        private static IEnumerable<(Limb Limb, Vector2 A, Vector2 B, float Radius)> Shapes(Character c, bool capRadius = true)
        {
            var limbs = c.AnimController.Limbs;
            if (limbs == null || limbs.Length == 0)
            {
                yield return (null, c.WorldPosition, c.WorldPosition, 30f);
                yield break;
            }
            foreach (var limb in limbs)
            {
                if (limb == null || limb.IsSevered || limb.Removed || limb.body == null) { continue; }
                var body = limb.body;
                float sin = (float)Math.Sin(body.Rotation), cos = (float)Math.Cos(body.Rotation);
                Vector2 up = new Vector2(-sin, cos), side = new Vector2(cos, sin);
                Vector2 axis;
                float half, radius;
                switch (body.BodyShape)
                {
                    case PhysicsBody.Shape.Capsule:
                        axis = up; half = body.Height / 2f; radius = body.Radius;
                        break;
                    case PhysicsBody.Shape.HorizontalCapsule:
                        axis = side; half = body.Width / 2f; radius = body.Radius;
                        break;
                    case PhysicsBody.Shape.Rectangle:
                        // A capsule along the long side, as thick as the short side, covers the corners.
                        axis = body.Height >= body.Width ? up : side;
                        half = Math.Max(body.Width, body.Height) / 2f;
                        radius = Math.Min(body.Width, body.Height) / 2f;
                        break;
                    default:
                        axis = Vector2.Zero; half = 0f; radius = body.Radius;
                        break;
                }
                Vector2 offset = axis * ConvertUnits.ToDisplayUnits(half);
                Vector2 p = limb.WorldPosition;
                float r = ConvertUnits.ToDisplayUnits(radius);
                yield return (limb, p + offset, p - offset, capRadius ? Math.Min(r, MaxLimbRadius) : r);
            }
        }

        private static bool IsLower(LimbType type)
        {
            switch (type)
            {
                case LimbType.Waist:
                case LimbType.Legs:
                case LimbType.LeftThigh:
                case LimbType.RightThigh:
                case LimbType.LeftLeg:
                case LimbType.RightLeg:
                case LimbType.LeftFoot:
                case LimbType.RightFoot:
                    return true;
                default:
                    return false;
            }
        }

        /// <summary>Largest damaging explosion of the loaded round (cosmetic muzzle flashes carry no afflictions).</summary>
        private static float BlastRadius(RangedWeapon ranged)
        {
            var prefab = ranged.FindProjectile()?.Item?.Prefab;
            if (prefab == null) { return 0f; }
            if (blastRadius.TryGetValue(prefab, out float radius)) { return radius; }
            radius = 0f;
            var root = prefab.ConfigElement?.Element;
            if (root != null)
            {
                foreach (var e in root.Descendants().Where(e => e.Name.LocalName.Equals("Explosion", StringComparison.OrdinalIgnoreCase)))
                {
                    if (!e.Elements().Any(a => a.Name.LocalName.Equals("Affliction", StringComparison.OrdinalIgnoreCase))) { continue; }
                    var range = e.Attributes().FirstOrDefault(a => a.Name.LocalName.Equals("range", StringComparison.OrdinalIgnoreCase));
                    if (range != null && float.TryParse(range.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out float v)) { radius = Math.Max(radius, v); }
                }
            }
            blastRadius[prefab] = radius;
            return radius;
        }

        /// <summary>Anyone of ours (the shooter included) inside the blast around the enemy.</summary>
        private static Character InBlast(Character bot, Character enemy, float radius)
        {
            if (radius <= 0f) { return null; }
            float reach = radius + BlastMargin;
            Vector2 at = enemy.WorldPosition;
            if (Vector2.Distance(bot.WorldPosition, at) < reach) { return bot; }
            foreach (var c in Friends(bot, enemy, at, reach + MaxLimbRadius * 2f))
            {
                if (Parts(c).Any(p => Vector2.Distance(p.Pos, at) - p.Radius < reach)) { return c; }
            }
            return null;
        }

        // ---------- feedback ----------

        private static void Hold(Character bot, Character friend, Character enemy, string action, string reason, bool duck, double now)
        {
            if (!lastLog.TryGetValue(bot, out double last) || now - last >= LogRepeat)
            {
                lastLog[bot] = now;
                string who = friend == bot ? "自己" : friend.Name;
                DebugConsole.NewMessage($"[CWP 友傷] {bot.Name} 暫停{action}（{enemy.DisplayName}）：{who} {reason}", Color.Yellow);
            }
            if (!Settings.Warn || friend == bot || friend.IsBot || !friend.IsHuman) { return; }
            if (bot.IsIncapacitated || !bot.CanSpeak) { return; }
            // One bot warns a given player at a time, however many are held up by them.
            if (lastWarn.TryGetValue(friend, out double warned) && now - warned < WarnRepeat) { return; }
            string text = action == "揮擊"
                ? $"{friend.Name}，閃開！你擋在我和{enemy.DisplayName}中間，我揮下去會砍到你。"
                : reason == "在爆炸範圍內"
                    ? $"{friend.Name}，離{enemy.DisplayName}遠一點！我這發會爆炸，會炸到你。"
                    : duck
                        ? $"{friend.Name}，蹲下！你擋到我的射線，蹲低我就能從你頭上開槍。"
                        : $"{friend.Name}，你在我的射線上！往旁邊閃，我才能開槍。";
            if (Speech.Say(bot, Talk.Alert, Topic.FriendlyFire, text, $"cwpclear{friend.ID}", (float)WarnRepeat, type: null)) { lastWarn[friend] = now; }
        }
    }
}
