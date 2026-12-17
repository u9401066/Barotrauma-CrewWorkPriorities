// contract 2.22.2 C0 (SPEC-2.22.2-ADDENDUM §10). Owner after fan-out: K1 (the overlay, the polling, cwp_config's writes).
using System.Xml.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The host's own settings (2.22.2 §10): ModConfigs/CrewWorkPriorities/settings.xml, holding only what the host changed,
    /// merged over the shipped priorities.xml in memory (the file is never written by CWP). C0 stub: the overlay is off.
    /// </summary>
    internal static class UserSettings
    {
        /// <summary>The shipped root with the host's settings over it (a new element; the shipped one is not changed). C0 stub: the shipped root.</summary>
        public static XElement Merge(XElement shipped) => shipped;
    }
}
