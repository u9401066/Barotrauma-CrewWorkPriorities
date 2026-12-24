// 2.22.2 C0 (SPEC-2.22.2-ADDENDUM §24.2, §24.5). Empty: every capability is absent, as without the mod. 2.27.0 (M20): declared from
// the gives="…" of the table's rows (Integrations.Load), whatever the mod's switch says; the settings window greys what needs one.
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>What the loaded medical content can do, beyond vanilla (what NtBridge.Present branches really ask).</summary>
    internal enum Capability
    {
        /// <summary>Surgery (operating tables, incisions).</summary>
        Surgery = 0,
        /// <summary>Blood types and transfusions.</summary>
        BloodTypes,
        /// <summary>Fractures and splints.</summary>
        Fractures,
        /// <summary>Organ damage and its signs.</summary>
        Organs,
        /// <summary>Pain and consciousness signs.</summary>
        Consciousness,
        /// <summary>A station of the crew's own.</summary>
        Station,
    }

    /// <summary>The capabilities the adapters declared (2.22.2 §24.2).</summary>
    internal static class Capabilities
    {
        /// <summary>The declared capabilities.</summary>
        private static readonly HashSet<Capability> declared = new HashSet<Capability>();

        /// <summary>The capability was declared by an enabled adapter.</summary>
        public static bool Has(Capability c) => declared.Contains(c);

        /// <summary>How many are declared.</summary>
        public static int Count => declared.Count;

        /// <summary>Declares a capability.</summary>
        internal static void Declare(Capability c) => declared.Add(c);

        /// <summary>Forgets every declaration.</summary>
        internal static void Clear() => declared.Clear();
    }
}
