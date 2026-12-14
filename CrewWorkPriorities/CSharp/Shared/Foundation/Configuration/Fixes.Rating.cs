// 2.21.3 (R3, C smarter ratings). Owner: R3. <GearFixes rating firstpick wornslot> (the element is registered in Fixes.cs by R0;
// combatgear … brokenat are R2's, in Fixes.Gear.cs).
namespace CrewWorkPriorities
{
    /// <summary>&lt;GearFixes&gt;: the 2.21.3 armour ratings (threat-weighted combat scores, the best vest kept for the fighters, vests also carried in hand counted as clothes).</summary>
    internal static partial class Fixes
    {
        /// <summary>
        /// rating (C): a combat score weighs protection by the fight's known hostiles (boarders: guns and blades; husks: bites
        /// and the infection; monsters: bites and lacerations), and an item whose protection depends on its condition (a
        /// mod's) counts it by its condition. Off: every combat score uses the everyday mix and condition 1 (2.21.2's ratings).
        /// </summary>
        public static readonly Switch Rating = Add("GearFixes", "rating", true, "評分照敵人");

        /// <summary>firstpick (C): in peace, a crewmate who isn't an armour candidate leaves alone the vest or helmet that is a fighter's best combat pick. Off: nothing is kept for fighters.</summary>
        public static readonly Switch FirstPick = Add("GearFixes", "firstpick", true, "好護甲留給前線");

        /// <summary>
        /// wornslot (C, found by the S-WR sweep): an item worn in one slot that can also be carried in both hands (Enhanced
        /// Armaments' vests and rigs have a Holdable) is rated as clothing of that slot. Off: 2.21.2, where the hand slot made
        /// it "several slots" and Outfit, and so the combat loadout, never considered it.
        /// </summary>
        public static readonly Switch WornSlot = Add("GearFixes", "wornslot", true, "可手持的護甲也算衣服");
    }
}
