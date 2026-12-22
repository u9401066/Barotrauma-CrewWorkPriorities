// 2.23.0 K3 (SPEC-2.23.0 §3): the switches of the cleaning and of the vent nests, on <HomeFixes> (Logistics tab, Features:
// SchemaLayout.cs). Both need content that declares an infestation rule (VentFacts); without it nothing runs.
namespace CrewWorkPriorities
{
    /// <summary>&lt;HomeFixes cleaning nests&gt; (2.23.0): dirty rooms are cleaned and vent nests burned out.</summary>
    internal static partial class Fixes
    {
        /// <summary>
        /// cleaning: docked at our own station, rooms dirty enough for a vent nest are cleaned with a sprayer and its cleaning
        /// liquid (never below what the generators and the medicine keep). Off: vanilla, nobody cleans.
        /// </summary>
        public static readonly Switch HomeCleaning = Add("HomeFixes", "cleaning", true, "打掃房間");
        /// <summary>
        /// nests: an infested vent the crew has seen is burned out by a bot with a flame tool while an armed crewmate covers it.
        /// Off: vanilla, the nest is the players'.
        /// </summary>
        public static readonly Switch HomeNests = Add("HomeFixes", "nests", true, "清除通風口蟲巢");
    }
}
