// 2.26.0: the self-check group 好彈: what went into the guns in this round, not what the rule would answer.
using Barotrauma;

namespace CrewWorkPriorities
{
    /// <summary>Group 好彈 (2.26.0): with nothing worth them out there and plain rounds at hand, no bot put a precious round into a gun.</summary>
    internal static partial class DevTest
    {
        private static void PreciousSmoke()
        {
            if (!PreciousRounds.On || Gunnery.Guns.Count == 0) { return; }
            Check("好彈：沒有 BOSS 和敵船、船上有普通彈時，沒有人把好彈裝進砲塔", PreciousRounds.Wasted == 0, $"{PreciousRounds.Wasted} 次，最後 {PreciousRounds.WastedLast}");
        }
    }
}
