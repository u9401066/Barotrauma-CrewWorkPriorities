using Barotrauma;
using Barotrauma.Items.Components;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 2.22.2 M3 (SPEC-2.22.2 §4 M3): the one weapon-choice postfix. Before 2.22.2 three modules patched
    /// AIObjectiveCombat.GetWeaponPriority: Husks (priority First), CloseCombat (Middle) and Armory (Last). Harmony ran
    /// them in that order, each seeing the score the one before it left; here they run in the same order on the same score,
    /// each in its own try (their bodies keep their own ModLog sites and switches).
    /// </summary>
    internal static partial class CloseCombat
    {
        /// <summary>
        /// Postfix of AIObjectiveCombat.GetWeaponPriority (vanilla ds_all.cs 79297 @ v1.15.40.0): the husk rules, then the
        /// melee slots and blasts, then the empty-gun rule.
        /// </summary>
        public static void WeaponChoicePostfix(AIObjectiveCombat __instance, ItemComponent weapon, ref float __result)
        {
            Husks.HuskWeapon(__instance, weapon, ref __result);
            CrewWeapon(__instance, weapon, ref __result);
            Armory.EmptyWeapon(__instance, weapon, ref __result);
        }
    }
}
