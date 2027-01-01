namespace CrewWorkPriorities
{
    /// <summary>Departure space and the limits of a helper carrying a medic's spare dose.</summary>
    internal static partial class DevTest
    {
        internal static void EscortBagChecks()
        {
            Check("隨行準備：領隊已出發，首次整備不能繼續拖滿九十秒。在船上和增援另有時限",
                AIObjectiveEscort.FirstKitWindow(false, true, 55, 29) && !AIObjectiveEscort.FirstKitWindow(false, true, 55, 30) &&
                AIObjectiveEscort.FirstKitWindow(false, false, 89, double.NaN) && !AIObjectiveEscort.FirstKitWindow(false, false, 90, double.NaN) &&
                AIObjectiveEscort.FirstKitWindow(true, true, 39, 39) && !AIObjectiveEscort.FirstKitWindow(true, true, 40, 40));
            Check("隨行備藥：兩份自用藥備齊才接第三份，取到後若用掉一份不得交出最後的自用量",
                !AIObjectiveEscort.CanSpareDose(1, 2, false) && AIObjectiveEscort.CanSpareDose(2, 2, false) &&
                AIObjectiveEscort.CanSpareDose(3, 2, true) && !AIObjectiveEscort.CanSpareDose(2, 2, true));
            Check("隨行收納：專用格無法放推進器，即使紙面還有空格也會尋找背包",
                AIObjectiveEscort.NeedDepartureBag(6, 1, true) && !AIObjectiveEscort.NeedDepartureBag(6, 1, false) &&
                AIObjectiveEscort.NeedDepartureBag(1, 1, false) && !AIObjectiveEscort.NeedDepartureBag(0, 0, false));
            Check("隨行收納：同艙可見的醫官可以請助手分擔，交接必須走到伸手可及",
                AIObjectiveEscort.ReserveContact(true, true, true, 350f * 350f, false) &&
                !AIObjectiveEscort.ReserveContact(true, true, true, 350f * 350f, true) &&
                AIObjectiveEscort.ReserveContact(true, true, true, 110f * 110f, true));
            Check("隨行收納：不同隊、隔艙或隔牆都不能交接，遠處不能讀取醫官缺藥",
                !AIObjectiveEscort.ReserveContact(false, true, true, 2f, true) &&
                !AIObjectiveEscort.ReserveContact(true, false, true, 2f, true) &&
                !AIObjectiveEscort.ReserveContact(true, true, false, 2f, true) &&
                !AIObjectiveEscort.ReserveContact(true, true, true, 900f * 900f, false));
        }
    }
}
