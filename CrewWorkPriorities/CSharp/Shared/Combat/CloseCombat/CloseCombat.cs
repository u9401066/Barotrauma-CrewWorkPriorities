using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Friendly fire in close quarters. Vanilla swings melee weapons without looking and checks a single ray to the
    /// enemy's centre before shooting. Managed bots test the real swing arc and shot cone, taken from the shoulder and
    /// muzzle as currently held (standing, crouched, climbing or swimming), against the real shape of every limb of
    /// every crewmate, so a standing back rank still fires over a crouched front rank when the shot clears it.
    /// Explosive rounds are kept away from crewmates, and players are told to move or duck.
    /// Only <see cref="CloseCombat.Settings.MeleeSlots"/> fighters (bots or players) take an enemy in melee at a time, and
    /// only <see cref="CloseCombat.Settings.RoomShooters"/> bots fire at one hostile inside the sub (CloseCombat.Shooters.cs).
    /// Line of fire (<see cref="CloseCombat.Settings.FireLine"/>): out in the water a shot is only taken when it can land, and bot
    /// gunners don't spend turret ammo on a destructible rock in front of the target (<see cref="Gunnery.Settings.ShootRocks"/>).
    /// 2.21.3 近身協同 (&lt;CombatFixes&gt;): when a crewmate is wrapped up with the target, held shooters assist hand to hand
    /// from the far side, keep their distance or back off, go round to another door, or take another intruder first;
    /// non-fighters step aside from armed boarders (CloseCombat.Holds/Tangle/StandAside/SelfDefence/Assist/Engage/Flank/Retarget/Rules.cs).
    /// </summary>
    internal static partial class CloseCombat
    {
        internal static Module Register() => new Module("近身戰與射線")
        {
            Reset = Reset,
            // 2.21.3: the coordination's tick (tangles, stand-aside latches, flank and assist exits), once a second.
            Tick = CoordTick,
            // Also switches the rear aid (rearaid attribute).
            Sections = new[] { new SettingsSection("CloseCombat", Settings.Load) },
            Patches = p =>
            {
                // 2.21.3 (近身協同): vanilla's own held shots seen (A-H), the stand-aside latch (A-N), standoff, back-off and
                // flank (A-S), a capped shooter's other target first (RETARGET, after every other priority patch).
                p.Patch(typeof(AIObjectiveCombat), "Attack", typeof(CloseCombat), postfix: nameof(AttackPostfix), args: new[] { typeof(float) });
                p.Patch(typeof(AIObjectiveCombat), "Act", typeof(CloseCombat), prefix: nameof(ActPrefix), args: new[] { typeof(float) });
                p.Patch(typeof(AIObjectiveCombat), "Engage", typeof(CloseCombat), prefix: nameof(EngagePrefix), postfix: nameof(EngagePostfix), args: new[] { typeof(float) });
                p.Patch(typeof(AIObjectiveCombat), "GetPriority", typeof(CloseCombat), postfix: nameof(CombatPriorityPostfix), args: Type.EmptyTypes, priority: Patcher.Last);
                // No swings or shots through crewmates, one melee bot per enemy, no shots that can't land.
                p.Patch(typeof(AIObjectiveCombat), "UseWeapon", typeof(CloseCombat), prefix: nameof(UseWeaponPrefix), postfix: nameof(UseWeaponPostfix));
                // Every round is checked as it is fired, the ones the held Shoot key fires too (CloseCombat.Gate.cs).
                p.Patch(typeof(RangedWeapon), nameof(RangedWeapon.Use), typeof(CloseCombat), prefix: nameof(RangedUsePrefix), args: new[] { typeof(float), typeof(Character) });
                p.Patch(typeof(AIObjectiveCombat), "GetWeaponPriority", typeof(CloseCombat), postfix: nameof(WeaponPriorityPostfix), priority: Patcher.Middle);
                // Bot gunners don't spend turret ammo on a destructible rock in front of the target.
                p.Patch(typeof(Turret), "CanShoot", typeof(CloseCombat), postfix: nameof(TurretCanShootPostfix),
                    args: new[] { typeof(FarseerPhysics.Dynamics.Body), typeof(Identifier), typeof(bool), typeof(bool), typeof(bool) });
            }
        };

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
            gateLog.Clear();
            ResetDiscipline();
            firing = null;
            ResetShooters();
            ResetHolds();
            ResetCoord();
            CombatRoles.Reset();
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
                    // 2.21.3 NO_MELEE: a non-fighter has no melee weapon against an armed boarder someone else shoots at (IA2).
                    if (MeleeForbidden(bot, enemy)) { __result = 0f; }
                    else if (!EnemyAIController.IsLatchedTo(enemy, bot) && SlotTaken(bot, enemy, Timing.TotalTime, IsAssist(bot, enemy))) { __result = 0f; }
                }
                else if (weapon is RangedWeapon ranged && InBlast(bot, enemy, BlastRadius(ranged)) != null)
                {
                    __result = 0f;
                }
                // 2.21.3 MELEE_ASSIST: the gun is put away for the melee weapon while the assist lasts (IA4).
                else if (weapon is RangedWeapon && IsAssist(bot, enemy))
                {
                    __result *= AssistGunFactor;
                }
                // A welder or cutter isn't a weapon with crewmates in the room: an unarmed repairer backs away (vanilla, with nothing to fight with).
                else if (ToolDown(bot, enemy, weapon))
                {
                    __result = 0f;
                }
            }
            catch (Exception e) { ModLog.Error("CloseCombat.GetWeaponPriority", e); }
        }

        /// <summary>Whether vanilla's UseWeapon may run now (the prefix itself is in CloseCombat.Gate.cs).</summary>
        private static bool MayUse(AIObjectiveCombat __instance)
        {
            try
            {
                if (!Config.Enabled || !Config.IsAuthority) { return true; }
                var bot = __instance.character;
                var enemy = __instance.Enemy;
                var weapon = __instance.Weapon;
                if (enemy == null || weapon == null || !Config.IsManagedBot(bot)) { return true; }
                double now = Timing.TotalTime;
                mayUseAt[bot] = now;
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
                    // 2.21.3 NO_MELEE (A-N): a non-fighter doesn't swing at an armed boarder while someone else shoots it.
                    if (MeleeForbidden(bot, enemy))
                    {
                        NoMeleeHeld(bot, enemy, now);
                        return false;
                    }
                    bool assist = IsAssist(bot, enemy);
                    if (!EnemyAIController.IsLatchedTo(enemy, bot) && SlotTaken(bot, enemy, now, assist))
                    {
                        if (assist) { AssistRefused(bot); }
                        return false;
                    }
                    var friend = SwingBlocked(bot, enemy, melee, assist);
                    if (friend != null)
                    {
                        if (assist) { AssistRefused(bot); }
                        Hold(bot, friend, enemy, "揮擊", "在揮擊範圍內", false, now);
                        return false;
                    }
                    Claim(bot, enemy, now, assist);
                    Swung(bot, enemy, assist, now);
                    return true;
                }
                string reason = Crowded(bot, enemy) ? "在射線上（房間裡人多，從嚴）" : "在射線上";
                var blocker = LaneBlocked(bot, enemy, weapon, component, 0f, out bool duck);
                if (blocker == null && component is RangedWeapon ranged)
                {
                    blocker = InBlast(bot, enemy, BlastRadius(ranged));
                    reason = "在爆炸範圍內";
                }
                // A clear shot, but enough others are firing at this one inside the sub (or this bot just hit a crewmate): hold.
                string held = blocker == null && component is RangedWeapon ? ShooterHeld(bot, enemy, now) : null;
                Count(held != null ? "射手已滿" : blocker == null ? "開火" : $"隊友{reason}");
                if (held != null)
                {
                    blocked.Remove(bot);
                    NoteHeld(bot, enemy, HoldKind.Cap, now, vanilla: false);
                    HoldShooter(bot, enemy, held, now);
                    return false;
                }
                if (blocker == null)
                {
                    blocked.Remove(bot);
                    // Nobody in the way: still only a shot that is likely to land (CloseCombat.Discipline.cs).
                    if (component is RangedWeapon aimed && Undisciplined(bot, enemy, weapon, aimed, now) is string wait)
                    {
                        Count(wait);
                        return false;
                    }
                    // Back rank: stay up while crouching would bring the front rank into the shot.
                    if (__instance.standUpTimer > 0f && LaneBlocked(bot, enemy, weapon, component, CrouchDrop, out _) != null)
                    {
                        __instance.allowCrouching = false;
                        __instance.standUpTimer = Math.Max(__instance.standUpTimer, 1f);
                    }
                    // A permitted frame ends the hold; the round itself is recorded where it leaves (RangedUsePrefix, review fix).
                    CloseCombat.held.Remove(bot);
                    return true;
                }
                if (!blocked.TryGetValue(bot, out var since) || now - since.Last > StandGrace) { since.Since = now; }
                blocked[bot] = (since.Since, now);
                var kind = KindOf(bot, enemy);
                NoteHeld(bot, enemy, kind, now, vanilla: false);
                // Vanilla's blocked-shot handling, but stand up first: once up the shot may clear a crouched crewmate.
                // 2.21.3 STANDOFF: not for a tangle (vanilla would walk the shooter in to 3 m of the fight, V1).
                if (now - since.Since >= StandGrace && !(kind == HoldKind.Tangled && KeepsOff(bot, enemy))) { __instance.isAimBlocked = true; }
                __instance.allowCrouching = false;
                __instance.standUpTimer = 5f;
                Hold(bot, blocker, enemy, "開火", reason, duck, now);
                return false;
            }
            catch (Exception e)
            {
                ModLog.Error("CloseCombat.UseWeapon", e);
                return true;
            }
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
