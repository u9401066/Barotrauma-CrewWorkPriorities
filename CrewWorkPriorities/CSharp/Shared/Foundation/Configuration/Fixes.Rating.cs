// 2.21.3 C (SPEC v2 4, 5; package R3): the rating switches of <GearFixes>. The element itself (Fixes.Sections, the module's
// SettingsSection, the round-start words) and its priorities.xml line are the integrator's (P0); B's numbers are in Fixes.Gear.cs.
namespace CrewWorkPriorities
{
    /// <summary>&lt;GearFixes&gt; rating, firstpick: how armour is rated for a fight and who gets the best of it in peace.</summary>
    internal static partial class Fixes
    {
        /// <summary>
        /// rating (C 4.1-4.3): a combat score weighs protection by the fight's known hostiles (boarders: gunshots and blades;
        /// husks: bites and the infection; monsters: bites and lacerations) and, for a mod item whose protection depends on its
        /// condition, scales it by the condition. Off and in a legacy round: every combat score uses Outfit's everyday weights
        /// and condition 1 (2.21.2's ratings).
        /// </summary>
        public static readonly Switch Rating = Add("GearFixes", "rating", true, "護甲照敵人加權");

        /// <summary>
        /// firstpick (C 4.5): in peace, the best armour for a fight (each fighter's top pick per slot against boarders) is
        /// not put on by a crewmate who never fights. Off and in a legacy round: nothing is kept for the fighters.
        /// </summary>
        public static readonly Switch FirstPick = Add("GearFixes", "firstpick", true, "最好的戰甲留給前線");
    }
}
