// contract 2.21.1 (base commit). Owner after fan-out: Q5 stations, fuel, logistics, perf. <StationFixes> in priorities.xml.
namespace CrewWorkPriorities
{
    /// <summary>&lt;StationFixes&gt;: the 2.21.3 fixes of the stations, the suits, the recall's empties and the restock's cost.</summary>
    internal static partial class Fixes
    {
        /// <summary>trackseconds: how long a contact tells where to look.</summary>
        public static readonly Number TrackSeconds = AddNumber("StationFixes", "trackseconds", 60f, 15f, 300f);
    }
}
