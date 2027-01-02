namespace CrewWorkPriorities
{
    /// <summary>Exit hatch regressions for the live water checks. No controls are touched.</summary>
    internal static partial class DevTest
    {
        /// <summary>Two levers share an interlock. A teammate used the hatch first, then our press was accepted.</summary>
        private static void ExitDoorChecks()
        {
            var refused = new AIObjectiveLeaveSub.ExitPress(1, 10.0, pressed: false);
            Check("出艙：退讓後可再按原開關", refused.Waiting(10.25) && !refused.Waiting(10.5) &&
                !refused.Unanswered(1, 12.0), "按壓遭拒卻換了開關，或未在短暫退讓後再試");

            var sent = new AIObjectiveLeaveSub.ExitPress(1, 10.5, pressed: true).WhileShut(true);
            Check("出艙：等待艙門反應，只排除已按過的開關", sent.Waiting(11.99) && !sent.Unanswered(1, 11.99) &&
                !sent.Waiting(12.0) && sent.Unanswered(1, 12.0) && !sent.Unanswered(2, 12.0),
                "尚未等滿 1.5 秒就換開關，或排除了另一支控制杆");

            var reopened = sent.WhileShut(false).WhileShut(true);
            Check("出艙：開門後重新關上可使用同一支控制杆", !reopened.Waiting(11.0) && !reopened.Unanswered(1, 13.0),
                "艙門曾經開過，卻仍在等待或把上次操作當成失敗");

            Check("站內護衛：空路線視同無路，有路或非同站護衛不介入", Travel.ProbeCrossing(true, true, false, 0) &&
                Travel.ProbeCrossing(true, false, false, 0) && Travel.ProbeCrossing(true, false, true, 1) &&
                !Travel.ProbeCrossing(true, false, false, 1) && !Travel.ProbeCrossing(false, true, true, 0), "誤接管有路的護衛或非同站的任務");
            Check("站內護衛：只朝隊長方向通過內門", Travel.TowardsLeader(true, false, true, 90f, 250f) &&
                Travel.TowardsLeader(true, false, false, 490f, 150f) && !Travel.TowardsLeader(true, false, false, 90f, 250f) &&
                !Travel.TowardsLeader(true, false, true, -20f, 0f) && !Travel.TowardsLeader(false, false, true, 90f, 0f) &&
                !Travel.TowardsLeader(true, true, true, 90f, 0f), "誤入側房、反向走、穿外門或硬闖卡死的門");
            Check("站內護衛：任務站、連動門、積水、無權與封鎖均不得開門", Travel.RoomButton(false, true, true, true, false, 0.0) &&
                !Travel.RoomButton(true, true, true, true, false, 0.0) && !Travel.RoomButton(false, false, true, true, false, 0.0) &&
                !Travel.RoomButton(false, true, false, true, false, 0.0) && !Travel.RoomButton(false, true, true, false, false, 0.0) &&
                !Travel.RoomButton(false, true, true, true, true, 0.0) && !Travel.RoomButton(false, true, true, true, false, 0.1),
                "只可在乾燥、未封鎖且有權限時操作內門本身，並遵守按鍵冷卻");
            Check("站內護衛：卡住先退讓，持續前進仍有時限", !Travel.CrossingExpired(12.9, 10.0, 22.0) &&
                Travel.CrossingExpired(13.0, 10.0, 22.0) && Travel.CrossingExpired(22.0, 21.9, 22.0), "追近開口時超時仍反覆硬闖");
        }
    }
}
