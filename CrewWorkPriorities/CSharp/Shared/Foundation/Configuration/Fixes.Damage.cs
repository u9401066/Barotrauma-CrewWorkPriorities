// contract 2.21.1 (base commit). Owner after fan-out: Q3 damage control. <DamageFixes> in priorities.xml (written by the base).
namespace CrewWorkPriorities
{
    /// <summary>&lt;DamageFixes&gt;: the 2.21.3 fixes of the damage-control claims (real clocks, the fire's clock, team counts, open offers).</summary>
    internal static partial class Fixes
    {
        /// <summary>fireclockmax: the longest proxy clock of a fire, seconds (a small fire far from anything).</summary>
        public static readonly Number FireClockMax = AddNumber("DamageFixes", "fireclockmax", 120f, 20f, 600f);
    }
}
