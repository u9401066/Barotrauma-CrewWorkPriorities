// contract 2.22.2 C0 (SPEC-2.22.2.md §2.7, M5, M7; ADDENDUM §14). Frozen after C0 (integrator); K4 reads it. <ActuatorFixes> in
// priorities.xml (written by C0 with its note). cwp_board legacy turns every switch off for the round (Fixes.LegacyRound).
namespace CrewWorkPriorities
{
    /// <summary>&lt;ActuatorFixes&gt; (2.22.2): damage-control duties executed by vanilla objectives, and the crew-list labels.</summary>
    internal static partial class Fixes
    {
        /// <summary>damage (K4, M5): a dispatched seal, repair or pump duty runs as vanilla's own objective (the actuator); off: 2.22.1's Dispatch.Rank path (also forces damageboard off).</summary>
        public static readonly Switch ActuatorDamage = Add("ActuatorFixes", "damage", true, "損管交給原版目標執行");
        /// <summary>labels (K4, M7): CWP's objectives and actuated work carry a vanilla order icon in the crew list (no real order is given).</summary>
        public static readonly Switch ActuatorLabels = Add("ActuatorFixes", "labels", true, "船員列表圖示");
    }
}
