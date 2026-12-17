namespace CrewWorkPriorities
{
    /// <summary>
    /// The cheap counts the 2.22.0 adapters report as a cell's "produced" number: only what the board already keeps (its
    /// lease table), read without a copy and without touching the game's item or character lists.
    /// </summary>
    internal static class DomainCount
    {
        /// <summary>Live leases of up to four kinds (O(leases), no allocation; <see cref="WorkKind.None"/> fills the unused ones).</summary>
        internal static int Held(WorkKind a, WorkKind b = WorkKind.None, WorkKind c = WorkKind.None, WorkKind d = WorkKind.None)
        {
            int n = 0;
            var table = Leases.Table;
            for (int i = 0; i < table.Count; i++)
            {
                var kind = table[i].Kind;
                if (kind != WorkKind.None && (kind == a || kind == b || kind == c || kind == d)) { n++; }
            }
            return n;
        }
    }
}
