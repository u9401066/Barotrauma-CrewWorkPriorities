using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 開火閘門 (2.20.2): every round that leaves a managed bot's gun is checked in the frame it is fired. Vanilla's
    /// AIObjectiveCombat.UseWeapon holds the Shoot key down as well as calling Use, and the character's own update fires
    /// the held gun from that key before the AI runs again: most rounds of an automatic weapon left by that path, a frame
    /// after the check, and a bot knocked out of its AI update (stunned by a bite) kept the key until it came to and
    /// fired a round wherever the gun then pointed. In play the escort put a burst into the player's head 1.4 m beside
    /// it. Here a shot from the key is checked like the first one (line of fire, crewmates in the cone, the blast), and a
    /// held key with no fight behind it fires nothing.
    /// </summary>
    internal static partial class CloseCombat
    {
        /// <summary>The bot whose UseWeapon is running this frame: its Use was just checked.</summary>
        private static ref Character firing => ref Mine.firing;
        private static ref double firingAt => ref Mine.firingAt;
        /// <summary>The target of the checked UseWeapon (the round's record).</summary>
        private static ref Character firingEnemy => ref Mine.firingEnemy;
        private static Dictionary<Character, double> gateLog => Mine.gateLog;

        public static bool UseWeaponPrefix(AIObjectiveCombat __instance)
        {
            // 2.22.2 review (spec-10, SPEC C1/M2): sampled timing of the per-shot gate.
            long sampled = Perf.SampleBegin(UseWeaponSlot);
            try
            {
                firingFromMemo = false;
                bool fire = MayUse(__instance);
                firing = fire ? __instance.character : null;
                firingEnemy = fire ? __instance.Enemy : null;
                firingAt = GameClock.Now;
                return fire;
            }
            finally { Perf.SampleEnd(UseWeaponSlot, sampled); }
        }

        /// <summary>The weapon gate's sampled time (cwp_perf, the round's perf line).</summary>
        private static readonly Perf.Slot UseWeaponSlot = Perf.Sampled("開火判斷（補丁，抽樣）");

        public static void UseWeaponPostfix() => firing = null;

        /// <summary>
        /// What the gate does with a shot that didn't come from a checked UseWeapon: "pass" (not ours to judge, or
        /// nothing leaves the barrel), "stray" (no fight with this gun: nothing is fired), or "check". Checked by cwp:selftest.
        /// </summary>
        internal static string GateRule(bool managed, bool checkedNow, bool reloading, bool fighting) =>
            !managed || checkedNow || reloading ? "pass" : fighting ? "check" : "stray";

        /// <summary>A dispenser used outside combat must not be mistaken for a gun with its trigger stuck.</summary>
        internal static bool MedicalUse(bool fighting, float combatPriority, bool medical) =>
            !fighting && combatPriority <= 0f && medical;

        /// <summary>Only a live target and a freshly clear lane and impact zone permit a round.</summary>
        internal static bool HoldRound(bool liveTarget, bool laneBlocked, bool blast) => !liveTarget || laneBlocked || blast;

        /// <summary>An order to clear a firing line cannot solve a blast hazard.</summary>
        internal static bool CanRequestLane(float combatPriority, bool blast, bool home, bool hostile, bool crewMate) =>
            combatPriority > 0f && !blast && home && hostile && crewMate;

        public static bool RangedUsePrefix(RangedWeapon __instance, Character character, ref bool __result)
        {
            bool guarding = false;
            try
            {
                if (!Active || !Settings.Gate || character == null || __instance?.Item == null) { return true; }
                bool managed = Config.IsManagedBot(character);
                bool checkedNow = firing == character && firingAt == GameClock.Now;
                if (__instance.ReloadTimer > 0f) { return true; }
                if (!managed) { return !IsGuest(character) || GuestRound(character, __instance, checkedNow, ref __result); }

                var weapon = __instance.Item;
                var combat = checkedNow ? null : FightWith(character, weapon);
                if (MedicalUse(checkedNow || combat != null, __instance.CombatPriority, weapon.Prefab.Category.HasFlag(MapEntityCategory.Medical))) { return true; }
                guarding = true;
                var enemy = checkedNow ? firingEnemy : combat?.Enemy;
                bool live = GateRule(managed, checkedNow, false, combat != null) != "stray" &&
                    enemy is { Removed: false, IsDead: false } && !Sides.Friendly(character, enemy);
                if (!checkedNow && live && Settings.FireLine != "off" &&
                    FireLineBlocked(character, enemy, weapon, __instance) is string why)
                {
                    Count("按鍵擊發被擋");
                    return Withhold(character, weapon, why, ref __result);
                }

                // A clear result from the previous AI update, or a response to a request, grants no shot.
                // Read the actual limb positions, muzzle and payload at the instant of use, including held-key rounds.
                bool duck = false;
                var blast = live ? InBlast(character, enemy, BlastRadius(__instance)) : null;
                var lane = live && blast == null ? LaneBlocked(character, enemy, weapon, __instance, 0f, out duck) : null;
                if (HoldRound(live, lane != null, blast != null))
                {
                    ForgetGate(character);
                    if (!checkedNow) { Count("按鍵擊發被擋"); }
                    else if (firingFromMemo) { Count("快取過期擋下"); }
                    if (!live) { return Withhold(character, weapon, "扳機還按著，但已經沒有在打的目標", ref __result); }
                    if (combat != null) { HoldAim(combat, character, GameClock.Now); }
                    HoldGunLane(character, lane ?? blast, enemy, __instance, LaneReason(character, enemy, blast != null), duck, GameClock.Now);
                    return CancelRound(character, ref __result);
                }
                if (ShiftingShot(character)) { return CancelRound(character, ref __result); }
                if (!checkedNow && ShooterHeld(character, enemy, GameClock.Now) is string held)
                {
                    HoldShooter(character, enemy, held, GameClock.Now);
                    return CancelRound(character, ref __result);
                }
                if (!HoldBurst(character, __instance, ref __result)) { return false; }
                if (!checkedNow) { Count("按鍵擊發"); }
                Fired(character, enemy, GameClock.Now, __instance.FindProjectile()?.FriendlyFire == false);
                return true;
            }
            catch (Exception e)
            {
                ModLog.Error("CloseCombat.RangedUse", e);
                return !guarding || CancelRound(character, ref __result);
            }
        }

        private static bool CancelRound(Character character, ref bool result)
        {
            result = false;
            character.ClearInput(InputType.Shoot);
            return false;
        }

        /// <summary>Run the same response for aim holds and late obstructions, without moving a player.</summary>
        private static void HoldGunLane(Character bot, Character friend, Character enemy, RangedWeapon gun, string reason, bool duck, double now, bool fresh = true)
        {
            try
            {
                Hold(bot, friend, enemy, "開火", reason, duck, now);
                if (gun == null || !fresh) { return; }
                // Make the slot available to a teammate with a clear angle while this shooter is waiting.
                if (shooters.TryGetValue(enemy, out var holders)) { holders.Remove(bot); }
                if (friend == bot || friend.Removed || friend.IsDead || bot.IsIncapacitated) { return; }
                bool crewMate = friend.IsHuman && Sides.IsCrew(friend) && (Config.IsManagedBot(friend) || Players.Is(friend));
                bool home = CombatRoles.Inside(bot) && CombatRoles.Inside(enemy) && CombatRoles.Inside(friend);
                if (CanRequestLane(gun.CombatPriority, reason == BlastHeld, home, HomeScope.HostileHere(enemy), crewMate))
                {
                    RequestWay(bot, friend, enemy, gun, duck, now);
                }
            }
            catch (Exception e) { ModLog.Error("CloseCombat.HoldGunLane", e); }
        }

        /// <summary>The fight this one has with this weapon in hand (null: none, the trigger is only still held).</summary>
        private static AIObjectiveCombat FightWith(Character character, Item weapon)
        {
            if (character.AIController is not HumanAIController hai) { return null; }
            foreach (var o in hai.ObjectiveManager.GetActiveObjectives<AIObjectiveCombat>())
            {
                if (o.Weapon == weapon && o.Enemy != null && !o.Enemy.Removed && !o.Enemy.IsDead && !o.Abandon) { return o; }
            }
            return null;
        }

        /// <summary>Who of ours this round would go past or blow up, in words (null: nobody).</summary>
        private static string InTheWay(Character character, Character enemy, RangedWeapon gun)
        {
            var blocker = LaneBlocked(character, enemy, gun.Item, gun, 0f, out _) ?? InBlast(character, enemy, BlastRadius(gun));
            return blocker == null ? null : $"{(blocker == character ? "自己" : blocker.Name)} 在射線上或爆炸範圍內";
        }

        /// <summary>The round stays in the barrel: the key is let go, and F3 says why (at most every <see cref="LogRepeat"/> s per shooter). Always false.</summary>
        private static bool Withhold(Character character, Item weapon, string why, ref bool result)
        {
            character.ClearInput(InputType.Shoot);
            result = false;
            double now = GameClock.Now;
            if (!gateLog.TryGetValue(character, out double last) || now - last >= LogRepeat)
            {
                if (gateLog.Count > 64) { gateLog.Clear(); }
                gateLog[character] = now;
                Log.Line($"[CWP 友傷] {character.Name} 的 {weapon.Name} 沒有擊發：{why}", Color.Yellow);
            }
            return false;
        }

        /// <summary>True: the round may go. False: between two bursts (the key is let go, nothing is fired).</summary>
        private static bool HoldBurst(Character character, RangedWeapon gun, ref bool result)
        {
            if (BurstAllows(character, gun, GameClock.Now)) { return true; }
            character.ClearInput(InputType.Shoot);
            result = false;
            return false;
        }

        /// <summary>
        /// No chance of a hit is accepted for this crewmate in the cone (the accepted risk is for able bots at a distance):
        /// a player (<see cref="Settings.PlayerRisk"/> 0), whoever the shooter escorts, someone down or badly hurt who
        /// can't move aside, or anyone within <see cref="Settings.CloseRange"/> of the muzzle. Checked by cwp:selftest.
        /// </summary>
        internal static bool NoRisk(bool player, bool charge, bool down, float gap, float playerRisk, float closeRange) =>
            (player && playerRisk <= 0f) || charge || down || gap < closeRange;

        private static bool NoRisk(Character bot, Character friend, Vector2 muzzle)
        {
            float gap = float.MaxValue;
            foreach (var (p, r) in Parts(friend)) { gap = Math.Min(gap, Vector2.Distance(p, muzzle) - r); }
            return NoRisk(!friend.IsBot, Escort.Of(bot)?.Charge == friend, friend.IsIncapacitated || Casualty.IsWounded(friend), gap, Settings.PlayerRisk, Settings.CloseRange);
        }

        /// <summary>
        /// A crewmate in the cone counts unless a wall stands between. Close to the muzzle there is no asking: vanilla's
        /// sight check keeps its answer for a second, and a second of "can't be hit" is nine rounds of a submachine gun.
        /// </summary>
        private static bool CanReach(Character bot, Character friend, Item weapon, Vector2 muzzle) =>
            Vector2.DistanceSquared(friend.WorldPosition, muzzle) < SureRange * SureRange || bot.CanSeeTarget(friend, weapon);

        private const float SureRange = 500f;
        /// <summary>Out in open water a round that misses is followed this far at most (px).</summary>
        private const float OpenReach = 6000f;
        private const float OpenOvershoot = 3000f;

        /// <summary>
        /// How far along the barrel crewmates are looked for. Inside, walls end a round's flight: the enemy's distance and
        /// a bit. Out in open water nothing does: a hitscan round goes its whole range, a slower one some way past the
        /// enemy (2.20.2: the guard's rounds that missed hit a crewmate 34 m off, with 15 m checked). Checked by cwp:selftest.
        /// </summary>
        internal static float ShotReach(float toEnemy, bool hitscan, float hitscanRange, bool openWater) =>
            !openWater ? toEnemy + Overshoot : Math.Max(toEnemy + Overshoot, Math.Min(hitscan ? hitscanRange : toEnemy + OpenOvershoot, OpenReach));
    }
}
