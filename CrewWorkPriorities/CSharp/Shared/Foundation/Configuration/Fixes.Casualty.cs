// contract 2.22.0 (base commit). Owner after fan-out: P4 behaviour. Three attributes of <CareFixes> in priorities.xml (written
// by the base, with their note; P4 owns them).
namespace CrewWorkPriorities
{
    /// <summary>&lt;CareFixes casualtymachine casualtysettle casualtymargin&gt;: the 2.22.0 casualty state machine (design §3.3: no more flipping within a second).</summary>
    internal static partial class Fixes
    {
        /// <summary>casualtymachine: a wounded bot's retreat is a state machine with a timeout per state and hysteresis on both paths (vitality and Neurotrauma's signs).</summary>
        public static readonly Switch CasualtyMachine = Add("CareFixes", "casualtymachine", true, "傷兵狀態機（不再一秒內來回）");
        /// <summary>casualtysettle: seconds a recovered bot must stay recovered before it goes back to work.</summary>
        public static readonly Number CasualtySettle = AddNumber("CareFixes", "casualtysettle", 20f, 5f, 120f);
        /// <summary>casualtymargin: vitality points above the wounded threshold a bot must reach to count as recovered.</summary>
        public static readonly Number CasualtyMargin = AddNumber("CareFixes", "casualtymargin", 10f, 0f, 40f);
    }
}
