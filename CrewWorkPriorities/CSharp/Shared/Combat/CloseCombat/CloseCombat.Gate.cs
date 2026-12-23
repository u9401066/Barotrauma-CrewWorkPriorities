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

        public static bool RangedUsePrefix(RangedWeapon __instance, Character character, ref bool __result)
        {
            try
            {
                if (!Active || !Settings.Gate || character == null || __instance?.Item == null) { return true; }
                bool managed = Config.IsManagedBot(character);
                bool checkedNow = firing == character && firingAt == GameClock.Now;
                if (__instance.ReloadTimer > 0f) { return true; }
                if (!managed) { return !IsGuest(character) || GuestRound(character, __instance, checkedNow, ref __result); }
                // A round is about to leave: the pause between bursts holds it, whichever way the trigger was pulled.
                if (checkedNow)
                {
                    if (!HoldBurst(character, __instance, ref __result)) { return false; }
                    // 2.22.2 M3: a round on a kept "clear" (CloseCombat.GateCache.cs) is tested again as it leaves.
                    if (StaleClear(character, firingEnemy, __instance))
                    {
                        character.ClearInput(InputType.Shoot);
                        __result = false;
                        return false;
                    }
                    // 2.21.3 review: one record per round that leaves, not per permitted frame (UseWeapon runs every frame).
                    if (firingEnemy != null) { Fired(character, firingEnemy, GameClock.Now, __instance.FindProjectile()?.FriendlyFire == false); }
                    return true;
                }
                var weapon = __instance.Item;
                var combat = FightWith(character, weapon);
                string why = null;
                switch (GateRule(managed, checkedNow, false, combat != null))
                {
                    case "stray":
                        why = "扳機還按著，但已經沒有在打的目標";
                        break;
                    case "check":
                        var enemy = combat.Enemy;
                        why = Settings.FireLine != "off" ? FireLineBlocked(character, enemy, weapon, __instance) : null;
                        why ??= InTheWay(character, enemy, __instance);
                        break;
                }
                if (why == null)
                {
                    if (!HoldBurst(character, __instance, ref __result)) { return false; }
                    Count("按鍵擊發");
                    if (combat?.Enemy != null) { Fired(character, combat.Enemy, GameClock.Now, __instance.FindProjectile()?.FriendlyFire == false); }
                    return true;
                }
                Count("按鍵擊發被擋");
                return Withhold(character, weapon, why, ref __result);
            }
            catch (Exception e)
            {
                ModLog.Error("CloseCombat.RangedUse", e);
                return true;
            }
        }

        /// <summary>The fight this one has with this weapon in hand (null: none, the trigger is only still held).</summary>
        private static AIObjectiveCombat FightWith(Character character, Item weapon)
        {
            if (character.AIController is not HumanAIController hai) { return null; }
            foreach (var o in hai.ObjectiveManager.GetActiveObjectives<AIObjectiveCombat>())
            {
                if (o.Weapon == weapon && o.Enemy != null && !o.Enemy.Removed && !o.Abandon) { return o; }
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
