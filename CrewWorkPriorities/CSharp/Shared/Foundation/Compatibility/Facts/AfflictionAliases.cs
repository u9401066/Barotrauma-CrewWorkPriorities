// contract 2.22.2 C0 (SPEC-2.22.2-ADDENDUM §24.2). Owner after fan-out: K1 (Neurotrauma declares its afflictions' concepts).
using Barotrauma;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>Another mod's affliction id → the concept CWP reasons with ("bleeding", "fracture"), as its adapter declares it. Empty: none.</summary>
    internal static class AfflictionAliases
    {
        /// <summary>The declared concepts by affliction id.</summary>
        private static readonly Dictionary<Identifier, Identifier> concepts = new Dictionary<Identifier, Identifier>();

        /// <summary>The concept of the affliction (Empty: none declared).</summary>
        public static Identifier ConceptOf(Identifier affliction) => concepts.TryGetValue(affliction, out var c) ? c : Identifier.Empty;

        /// <summary>How many are declared.</summary>
        public static int Count => concepts.Count;

        /// <summary>Declares an alias.</summary>
        internal static void Declare(Identifier affliction, Identifier concept) => concepts[affliction] = concept;

        /// <summary>Forgets every declaration.</summary>
        internal static void Clear() => concepts.Clear();
    }
}
