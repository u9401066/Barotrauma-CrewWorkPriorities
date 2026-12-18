// contract 2.22.5 C0 (SPEC-2.22.5 §3.1 W1/W3, §4.3). Owner after fan-out: K1 (the bodies: the threat cache, the charge scan,
// the stake, the water covers with Vessel 0 and their own sweep, Danger, the water.nobody line; Boarding.WaterWay.cs for the
// feasibility). Frozen surface: every member's name and signature below. Wiring: Tick in phase 4 after ShipMode.Tick
// (App/Wiring.cs IncidentsAndShipMode, both slicer modes), Danger as HazardMap.HostileOutside (App/RiskSources.cs).
// Only while <IncidentFixes waterparty> is on (K1); it does not depend on enemyvessel. C0 body: neutral (no threat, no offer).
using Barotrauma;
using Microsoft.Xna.Framework;

namespace CrewWorkPriorities
{
    /// <summary>The Boarding kind's second publisher (2.22.5 W1): anyone in trouble outside the sub but not on an enemy vessel.</summary>
    internal static partial class Boarding
    {
        /// <summary>
        /// 開放水域 (2.22.5 §3.1): the per-second threat cache (humans, and monsters of CombatStrength ≥ 20 as vanilla's
        /// EventManager counts them, Ref R48) and the water charges' Boarding offers (a conscious player, or any crew member
        /// down, away from the sub and not on an enemy vessel), solved by the board like the enemy vessel's.
        /// </summary>
        internal static class Water
        {
            /// <summary>Charges covered by a water offer this round (the round line's 有人去).</summary>
            public static int Covered { get; private set; }
            /// <summary>Water offers that went dead-letter this round (死信).</summary>
            public static int DeadLetters { get; private set; }
            /// <summary>Disagreements of the old HelpRule shadow with the board this round (舊規則不同; Escort.ShadowHelp adds them through K1).</summary>
            public static int Diff { get; private set; }

            /// <summary>Once a second (phase 4): build the threat cache, then publish the water offers. C0: nothing.</summary>
            public static void Tick(double now)
            {
            }

            /// <summary>The outside hostile danger at <paramref name="p"/> from the cached threats within Weights.HostileReach, 0..1 (HazardMap.HostileOutside).</summary>
            public static float Danger(Vector2 p) => 0f;

            /// <summary>A live water offer or a dead letter exists for <paramref name="charge"/> now (the shadow comparison and the self-check).</summary>
            public static bool Covers(Character charge) => false;

            /// <summary>Round start: forgets the cache, the covers and the counts (Boarding.Reset calls it, K1).</summary>
            public static void Reset()
            {
                Covered = 0;
                DeadLetters = 0;
                Diff = 0;
            }
        }

        /// <summary>2.22.5 (C0): carries a ranged weapon with rounds (the kit reading, at most a second old).</summary>
        internal static bool Armed(Character c) => c != null && KitOf(c).Armed;
    }
}
