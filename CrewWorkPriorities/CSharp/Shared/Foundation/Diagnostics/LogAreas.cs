// contract 2.22.2 C0 (SPEC-2.22.2-ADDENDUM §9.1): the area list and the tag table's skeleton. Owner after fan-out: K1 (fills
// the table with every existing [CWP <tag>], about 75, and the KeyTags; cwp_log and <Logging detail> name these areas).
namespace CrewWorkPriorities
{
    /// <summary>Which part of CWP a console line belongs to (cwp_log &lt;area&gt; opens or closes its detail).</summary>
    internal enum LogArea
    {
        /// <summary>The work board, leases, the roster, the minds.</summary>
        Board,
        /// <summary>Damage control: leaks, repairs, fires, the reactor, the dispatch.</summary>
        Damage,
        /// <summary>First aid, triage, surgery, medicine.</summary>
        Medical,
        /// <summary>Weapons, turrets, close combat, boarding.</summary>
        Combat,
        /// <summary>Storage, supplies, refuelling, outfits, salvage.</summary>
        Logistics,
        /// <summary>Home port (2.22.1).</summary>
        Home,
        /// <summary>Walking, doors, getting stuck, the helm, escorts.</summary>
        Movement,
        /// <summary>Speech, awareness, the sub alert.</summary>
        Comms,
        /// <summary>Mod safety and compatibility (2.22.2).</summary>
        Safety,
        /// <summary>Round reports, the audit, the self-check.</summary>
        Report,
        /// <summary>Anything not mapped yet.</summary>
        Other,
    }

    /// <summary>The table from a line's [CWP &lt;tag&gt;] to its <see cref="LogArea"/> (C0: the skeleton; K1 fills it).</summary>
    internal static class LogAreas
    {
        /// <summary>The area of a console line by its tag ("[CWP 損管] …" → Damage); C0 answers Other for every line.</summary>
        public static LogArea Of(string line) => LogArea.Other;

        /// <summary>The line's tag is one of the key tags (回合, RESULT, 自檢 summary, 相容 summary, 模組安全, 設定): C0 answers false.</summary>
        public static bool IsKeyTag(string line) => false;
    }
}
