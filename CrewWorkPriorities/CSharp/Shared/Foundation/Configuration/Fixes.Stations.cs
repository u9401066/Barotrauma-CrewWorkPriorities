// contract 2.21.1 (base commit). Owner after fan-out: Q5 stations, fuel, logistics, perf. <StationFixes> in priorities.xml.
namespace CrewWorkPriorities
{
    /// <summary>&lt;StationFixes&gt;: the 2.21.3 fixes of the stations, the suits, the recall's empties and the restock's cost.</summary>
    internal static partial class Fixes
    {
        /// <summary>suitlead (G-03): a seated gunner's suit is put on in time by the bot's own route time to the suit (instead of a fixed 90 s), checked again after a new breach.</summary>
        public static readonly Switch SuitLead = Add("StationFixes", "suitlead", true, "潛水衣照路程提前");
        /// <summary>gunpost (7d): a parked gun lease isn't "at a post" for the other features (Gunnery.HoldsPost / IsGunner).</summary>
        public static readonly Switch GunPost = Add("StationFixes", "gunpost", true, "暫停的砲位不算崗位");
        /// <summary>recall (7e/E-01): the 2.21.0 recall's empties rules (no crossing over to refill, taking the sub's along, the console line). Off and in a legacy round: 2.20.7.</summary>
        public static readonly Switch Recall = Add("StationFixes", "recall", true, "召回時的空罐規則");
        /// <summary>contentcache (E-06): the content caches kept for the whole run (the battery cells, the ammunition's spawned items, the fuel rods' recycling) are built again every round (a mod change without a restart is seen).</summary>
        public static readonly Switch ContentCache = Add("StationFixes", "contentcache", true, "內容快取每回合重建");
        /// <summary>perf (P2): the restock pass's whole-item scans are cached or spread over seconds (the 47–165 ms hitches).</summary>
        public static readonly Switch RestockPerf = Add("StationFixes", "perf", true, "補貨不卡頓");
        /// <summary>track (6b): a sonar contact keeps telling where to look for trackseconds; firing, the alarm, a second gunner and the battle watch still need a contact seen within 15 s.</summary>
        public static readonly Switch Track = Add("StationFixes", "track", true, "聲納接觸記久一點");
        /// <summary>trackseconds: how long a contact tells where to look.</summary>
        public static readonly Number TrackSeconds = AddNumber("StationFixes", "trackseconds", 60f, 15f, 300f);
        /// <summary>sonarhide (6c): a creature vanilla hides from the sonar (HideInSonar) is never "seen on the sonar".</summary>
        public static readonly Switch SonarHide = Add("StationFixes", "sonarhide", true, "聲納看不到的不算");
        /// <summary>stowfire (D-03): an extinguisher isn't stowed while its bot's room or fire team still burns.</summary>
        public static readonly Switch StowFire = Add("StationFixes", "stowfire", true, "燒的時候不收滅火器");
    }
}
