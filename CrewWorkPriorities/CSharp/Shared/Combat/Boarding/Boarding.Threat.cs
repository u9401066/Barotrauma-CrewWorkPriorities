// 2.23.0 K2 (SPEC-2.23.0 §2): what the open-water publisher and the station's defence share: how much one enemy weighs in armed
// humans (moved out of Boarding.Water.Build, same values) and the nearest outside enemy to a hull.
using Barotrauma;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>One enemy's weight, and the enemies near a hull (shared by the open water and the station's defence).</summary>
    internal static partial class Boarding
    {
        /// <summary>
        /// How much an enemy weighs, in armed humans: a human 1; a monster of CombatStrength ≥ 20 (vanilla's own floor, Ref
        /// R48) min(3, CombatStrength / 100) (APPROX A34); anything weaker 0.
        /// </summary>
        internal static float ThreatUnits(Character c)
        {
            if (c == null) { return 0f; }
            if (c.IsHuman) { return 1f; }
            var w = Weights.Default;
            return c.AIController is EnemyAIController ai && ai.CombatStrength >= MinCombatStrength ? Math.Min(w.WaterMonsterCap, ai.CombatStrength / w.WaterMonsterScale) : 0f;
        }

        internal static partial class Water
        {
            /// <summary>
            /// 2.23.0 (the station's alert): this second's threats in the water within <paramref name="range"/> px of the nearer
            /// of the two hulls, with that distance.
            /// </summary>
            internal static void OutsideInto(List<(Character Who, float Distance)> into, Submarine a, Submarine b, float range)
            {
                into.Clear();
                for (int i = 0; i < threats.Count; i++)
                {
                    if (hullOf[i] != null || threats[i].Removed || threats[i].IsDead) { continue; }
                    float d = Math.Min(a == null ? float.MaxValue : Sides.HullDistance(a, where[i]), b == null ? float.MaxValue : Sides.HullDistance(b, where[i]));
                    if (d <= range) { into.Add((threats[i], d)); }
                }
            }
        }
    }
}
