// contract 2.23.0 (C0); K2: Combat/StationDefence sets it, once a second. Below the features, so that every home chore can ask it.
namespace CrewWorkPriorities
{
    /// <summary>
    /// Our station is under attack or being cleared (2.23.0): home chores, hauls, cleaning and wiring neither start nor go on
    /// while <see cref="On"/>. Written only by the station defence.
    /// </summary>
    internal static partial class StationAlarm
    {
        /// <summary>The station defence is not quiet.</summary>
        internal static bool On { get => Mine.On; private set => Mine.On = value; }

        /// <summary>2.26.2: an enemy is still about (not only the wounded, the fires and the leaks he left): what weapons are drawn for.</summary>
        internal static bool Threat { get => Mine.Threat; private set => Mine.Threat = value; }

        /// <summary>The station defence's state changed (its only writer).</summary>
        internal static void Set(bool on, bool threat)
        {
            On = on;
            Threat = threat;
        }
    }
}
