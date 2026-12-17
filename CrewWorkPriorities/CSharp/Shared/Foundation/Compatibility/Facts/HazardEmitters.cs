// contract 2.22.2 C0 (SPEC-2.22.2-ADDENDUM §24.2). Owner after fan-out: K1 (declared by adapters; K2's HazardMap reads Of).
using Barotrauma;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>Items or afflictions of another mod that hurt whoever is near (2.22.2 §24.2), with the hazard's word. Empty: none.</summary>
    internal static class HazardEmitters
    {
        /// <summary>The declared emitters by identifier, with the hazard ("輻射", "火").</summary>
        private static readonly Dictionary<Identifier, string> emitters = new Dictionary<Identifier, string>();

        /// <summary>The hazard the identifier emits (null: none declared).</summary>
        public static string Of(Identifier id) => emitters.TryGetValue(id, out var w) ? w : null;

        /// <summary>How many are declared.</summary>
        public static int Count => emitters.Count;

        /// <summary>Declares an emitter.</summary>
        internal static void Declare(Identifier id, string hazard) => emitters[id] = hazard ?? "";

        /// <summary>Forgets every declaration.</summary>
        internal static void Clear() => emitters.Clear();
    }
}
