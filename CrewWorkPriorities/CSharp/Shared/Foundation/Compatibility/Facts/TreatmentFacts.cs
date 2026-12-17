// contract 2.22.2 C0 (SPEC-2.22.2-ADDENDUM §21.5, §24.2). Owner after fan-out: K1 (HaloWeapons declares SelfOnly(foam); the
// medical choice reads it). Empty: every treatment answers as on the base.
using Barotrauma;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>Corrections to what another mod's treatment is for, as its adapter declares them (bots only; players unaffected).</summary>
    internal static class TreatmentFacts
    {
        /// <summary>Items a bot uses only on itself.</summary>
        private static readonly HashSet<Identifier> selfOnly = new HashSet<Identifier>();
        /// <summary>(item, affliction) pairs a bot never uses the item for.</summary>
        private static readonly HashSet<(Identifier, Identifier)> notFor = new HashSet<(Identifier, Identifier)>();
        /// <summary>Items bots don't use at all.</summary>
        private static readonly HashSet<Identifier> avoid = new HashSet<Identifier>();

        /// <summary>A bot uses the item only on itself.</summary>
        public static bool SelfOnly(Identifier item) => selfOnly.Contains(item);

        /// <summary>A bot never uses the item for the affliction.</summary>
        public static bool NotFor(Identifier item, Identifier affliction) => notFor.Contains((item, affliction));

        /// <summary>Bots don't use the item.</summary>
        public static bool Avoid(Identifier item) => avoid.Contains(item);

        /// <summary>How many facts are declared.</summary>
        public static int Count => selfOnly.Count + notFor.Count + avoid.Count;

        /// <summary>Declares: only on oneself.</summary>
        internal static void DeclareSelfOnly(Identifier item) => selfOnly.Add(item);

        /// <summary>Declares: never for this affliction.</summary>
        internal static void DeclareNotFor(Identifier item, Identifier affliction) => notFor.Add((item, affliction));

        /// <summary>Declares: not at all.</summary>
        internal static void DeclareAvoid(Identifier item) => avoid.Add(item);

        /// <summary>Forgets every declaration.</summary>
        internal static void Clear()
        {
            selfOnly.Clear();
            notFor.Clear();
            avoid.Clear();
        }
    }
}
