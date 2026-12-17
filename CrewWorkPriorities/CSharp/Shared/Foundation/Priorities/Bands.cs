// contract 2.22.0 (base commit). Owner after fan-out: P2 bands (the full table from the compiled IL, the declarations that
// use it, CWP100). The values below are the 2.21.3 literals found in the source; nothing uses them yet, so the build's IL is
// unchanged. P4 may add constants only in its marked section at the end.
namespace CrewWorkPriorities
{
    /// <summary>
    /// 優先度表 (2.22 design §3.7): every value CWP writes into vanilla's objective priorities, by name, in the order they
    /// pre-empt each other. 2.22.0 only names them (the values stay 2.21.3's; inspect compare proves the IL equal). Automatic
    /// work stays below 60 (player orders), and vanilla's emergencies at 90 and up are never touched.
    /// </summary>
    internal static class Bands
    {
        /// <summary>The cover band: going with a crewmate into a room with a hostile (Minds.Cover.CoverBand).</summary>
        public const float Cover = 59.3f;
        /// <summary>The battle stations' default combat priority (Gunnery.Settings.CombatPriority).</summary>
        public const float Guns = 59.2f;
        /// <summary>The combat loadout trip's default (Fixes.GearPriority's default).</summary>
        public const float GearTrip = 59.5f;
        /// <summary>The reactor warden called back (AIObjectiveFuelWatch.RecallPriority).</summary>
        public const float FuelRecall = 59.7f;
        /// <summary>The life-saver run during CPR (Teamwork.LifeSaverPriority).</summary>
        public const float LifeSaver = 59.75f;
        /// <summary>The executor's ceiling for any leased objective (Executor.Ceiling).</summary>
        public const float Ceiling = 59.9f;

        // ---- 2.22.0 P4 (behaviour): constants the ascend or the casualty machine need, appended here only.
    }
}
