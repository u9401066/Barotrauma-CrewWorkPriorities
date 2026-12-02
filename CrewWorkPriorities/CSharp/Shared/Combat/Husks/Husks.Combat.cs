using Barotrauma;
using Barotrauma.Items.Components;
using System;

namespace CrewWorkPriorities
{
    /// <summary>Fighting them: from a distance, and until they stay down.</summary>
    internal static partial class Husks
    {
        /// <summary>A downed husk regenerates: bots with a gun keep shooting until it is dead.</summary>
        public static void TargetEliminatedPostfix(AIObjectiveCombat __instance, ref bool __result)
        {
            try
            {
                if (!__result || !Active || !Settings.Finish) { return; }
                var enemy = __instance.Enemy;
                var bot = __instance.character;
                if (!IsDown(enemy) || __instance.Mode is not (AIObjectiveCombat.CombatMode.Offensive or AIObjectiveCombat.CombatMode.Defensive)) { return; }
                if (!Config.IsManagedBot(bot) || StaleDown(enemy) || Submarine.MainSub is not Submarine mainSub || !WorldState.IsInside(enemy, mainSub)) { return; }
                if (!HasGun(bot)) { return; }
                __result = false;
            }
            catch (Exception e) { ModLog.Error("Combat.TargetEliminated", e); }
        }

        /// <summary>Vanilla drops unconscious intruders as targets; a downed husk aboard stays one for bots with a gun.</summary>
        public static void FightIntrudersValidPostfix(Character target, Character character, ref bool __result)
        {
            try
            {
                if (__result || !Active || !Settings.Finish || target == null || character == null) { return; }
                if (!IsDown(target) || target.InDetectable || target.IsHandcuffed || StaleDown(target)) { return; }
                if (Submarine.MainSub is not Submarine mainSub || !WorldState.IsInside(target, mainSub) || !WorldState.IsCrewSub(character.Submarine)) { return; }
                if (!Config.IsManagedBot(character) || HumanAIController.IsFriendly(character, target) || !HasGun(character)) { return; }
                __result = true;
            }
            catch (Exception e) { ModLog.Error("FightIntruders.IsValidTarget", e); }
        }

        /// <summary>
        /// Weapon choice: an empty gun with ammo in the pocket beats a screwdriver (vanilla scores it 0 up close), and
        /// against husks melee only counts in self-defence: no gun and the husk right on top of the bot.
        /// </summary>
        public static void WeaponPriorityPostfix(AIObjectiveCombat __instance, ItemComponent weapon, ref float __result)
        {
            try
            {
                if (!Config.Enabled || !Config.IsAuthority || weapon?.Item == null) { return; }
                var bot = __instance.character;
                if (!Config.IsManagedBot(bot)) { return; }
                if (weapon is RangedWeapon)
                {
                    if (__result > 0f) { return; }
                    var info = Weapons.Get(weapon.Item);
                    if (info != null && info.Ranged && !Armory.IsLoaded(weapon.Item, bot, info) && Armory.SpareAmmo(bot, info) > 0f)
                    {
                        __result = weapon.CombatPriority * 0.75f;
                    }
                    return;
                }
                if (__result <= 0f || weapon is not MeleeWeapon || !Settings.Enabled || !Settings.MeleeGuard) { return; }
                var enemy = __instance.Enemy;
                if (!IsHusk(enemy)) { return; }
                bool latched = EnemyAIController.IsLatchedTo(enemy, bot);
                if (IsDown(enemy) || HasGun(bot) || (!latched && !__instance.IsEnemyClose(SelfDefenceRange))) { __result = 0f; }
            }
            catch (Exception e) { ModLog.Error("Combat.GetWeaponPriority", e); }
        }

        /// <summary>Vanilla shouts "target down" at an unconscious husk; say it isn't dead instead (same id, so vanilla's is dropped).</summary>
        public static void CombatCompletedPrefix(AIObjectiveCombat __instance)
        {
            try
            {
                if (!Active || !Settings.Announce) { return; }
                var enemy = __instance.Enemy;
                var bot = __instance.character;
                if (!IsDown(enemy) || !Speaks(bot) || Submarine.MainSub is not Submarine mainSub || !WorldState.IsInside(enemy, mainSub)) { return; }
                double now = Timing.TotalTime;
                bot.DisableLine("targetdown");
                if (lastDownCall.TryGetValue(enemy, out double last) && now - last < DownRepeat)
                {
                    // Vanilla's own id: its "target down" line for this kill stays quiet too.
                    Say(bot, Talk.Alert, $"{enemy.DisplayName}還沒死，別靠近！", "targetdown", 30f);
                    return;
                }
                AnnounceDown(enemy, bot, now, "targetdown");
            }
            catch (Exception e) { ModLog.Error("Combat.OnCompleted", e); }
        }
    }
}
