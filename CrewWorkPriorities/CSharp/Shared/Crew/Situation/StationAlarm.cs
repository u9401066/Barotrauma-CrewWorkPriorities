// contract 2.23.0 (C0); K2: Combat/StationDefence sets it, once a second. Below the features, so that every home chore can ask it.
namespace CrewWorkPriorities
{
    /// <summary>
    /// Our station is under attack or being cleared (2.23.0): home chores, hauls, cleaning and wiring neither start nor go on
    /// while <see cref="On"/>. Written only by the station defence.
    /// </summary>
    internal static partial class StationAlarm
    {
        /// <summary>The station may remain under guard after the ship leaves.</summary>
        internal static bool AtStation { get => Mine.AtStation; private set => Mine.AtStation = value; }
        private static bool EnemyAtStation { get => Mine.EnemyAtStation; set => Mine.EnemyAtStation = value; }

        /// <summary>Only a shared home extends a station alarm to the ship's own work.</summary>
        internal static bool Applies(bool active, bool shared, bool stationWork) => active && (shared || stationWork);

        /// <summary>The ship's general alarm for chores and equipment.</summary>
        internal static bool On => Applies(AtStation, HomeScope.IsHome(HomeScope.Station), false);

        /// <summary>Station-side work also stops for a local alarm after undocking.</summary>
        internal static bool At(Barotrauma.Submarine sub) =>
            Applies(AtStation, HomeScope.IsHome(HomeScope.Station), sub != null && sub == HomeScope.Station);

        /// <summary>2.26.2: an enemy is still about (not only the wounded, the fires and the leaks he left): what weapons are drawn for.</summary>
        internal static bool Threat => EnemyAtStation && On;

        /// <summary>The station defence's state changed (its only writer).</summary>
        internal static void Set(bool on, bool threat)
        {
            AtStation = on;
            EnemyAtStation = threat;
        }
    }
}
