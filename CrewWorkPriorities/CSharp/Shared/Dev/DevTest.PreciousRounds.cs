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
            var reports = PreciousRounds.Reports;
            if (reports.Total > 0)
            {
                Check("好彈：報送彈時已拿到足量彈箱", reports.Wrong == 0, $"通報 {reports.Total} 次，未持有或餘量不足 {reports.Wrong} 次");
            }
            foreach (var gun in Gunnery.Guns) { CheckGunTraffic(gun); }
        }

        /// <summary>Compare the decision with vanilla's send timestamps, independently of the line's admission flag.</summary>
        private static void CheckGunTraffic(Gunnery.Gun gun)
        {
            if (TurretAmmo.Traffic(gun.Item) is not { } traffic || !traffic.Changed) { return; }
            if (traffic.Silent)
            {
                Check("好彈：無聲決策限直達，未當作已經通話", traffic.Direct && traffic.Call == 0d && traffic.Relay == 0d);
                return;
            }
            Check("好彈：改單前原版已送出命令，間接轉達也已送出第二句",
                traffic.Call > 0d && (traffic.Direct || traffic.Relay >= traffic.Call),
                $"{gun.Name}，直達 {traffic.Direct}，發話 {traffic.Call}，轉述 {traffic.Relay}");
        }
    }
}
