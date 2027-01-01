namespace CrewWorkPriorities
{
    /// <summary>
    /// The self-test's part for 2.20.6's damage control at home and the departure recall: the station gate (the sub first
    /// for the same kind, the cap, the sub watch, the recall), who goes first for a job at home, what a station room's
    /// trouble is and how serious, that the station never raises the sub's crisis, what stays behind when the crew is
    /// called aboard, the recall's states, and who hears which news across the two places. All pure, so they run without
    /// the DLC and without a round.
    /// </summary>
    internal static partial class DevTest
    {
        private static void HomeDamageChecks()
        {
            // The station gate: (life-critical, the sub has the same kind open, on station jobs, cap, aboard, sub watch, sub needs hands, recall, in the station).
            Check("哨站的門檻：船上有同類的工作 → 一般的哨站工作先不做（船先）", HomeScope.StationGate(false, true, 0, 2, 5, 2, false, false, false) != null);
            Check("哨站的門檻：船上沒有同類的、人手夠 → 可以去", HomeScope.StationGate(false, false, 0, 2, 5, 2, false, false, false) == null);
            Check("哨站的門檻：哨站已經 2 人（上限 2）→ 不行；船上要留 2 人、只剩 2 人 → 不行",
                HomeScope.StationGate(false, false, 2, 2, 5, 2, false, false, false) != null && HomeScope.StationGate(false, false, 0, 2, 2, 2, false, false, false) != null);
            Check("哨站的門檻：船上需要人手（危急、登艦、船上起火）→ 一般的不做；救命的照做",
                HomeScope.StationGate(false, false, 0, 2, 5, 2, true, false, false) != null && HomeScope.StationGate(true, true, 9, 2, 0, 2, true, false, false) == null);
            Check("哨站的門檻：召回中，一般的不做；救命的只有已經在哨站的人做",
                HomeScope.StationGate(false, false, 0, 2, 5, 2, false, true, true) != null &&
                HomeScope.StationGate(true, false, 0, 2, 5, 2, false, true, false) != null && HomeScope.StationGate(true, false, 0, 2, 5, 2, false, true, true) == null);

            // Who goes first: (distance, same place, carries what's needed, on the sub where it can fetch, caregiver); lower first.
            Check("誰先去：船上能拿滅火器的（遠）先於哨站裡手上沒有的（近）",
                HomeScope.BotScore(2500f, false, false, true, false) < HomeScope.BotScore(500f, true, false, false, false));
            Check("誰先去：手上有的，在哨站也一樣排前面", HomeScope.BotScore(4000f, false, true, false, false) < HomeScope.BotScore(500f, true, false, false, false));
            Check("誰先去：同一處算近 30 公尺", HomeScope.BotScore(3500f, true, false, true, false) < HomeScope.BotScore(1000f, false, false, true, false));
            Check("誰先去：照護的人排最後", HomeScope.BotScore(10f, true, true, true, true) > HomeScope.BotScore(9000f, false, false, false, false));

            // The station's own assessment: a room's trouble (water %, a known breach, a known fire), and the level (rooms with people, empty ones).
            Check("哨站的狀況：淹水過半、破洞有積水、起火 → 算；空氣差不算（沒有缺氧計數）",
                DamageControl.StationRoomTrouble(60f, false, false) && DamageControl.StationRoomTrouble(10f, true, false) && DamageControl.StationRoomTrouble(0f, false, true) &&
                !DamageControl.StationRoomTrouble(0f, false, false));
            Check("哨站的狀況：破洞還沒積水（3%）→ 不算", !DamageControl.StationRoomTrouble(3f, true, false));
            Check("哨站的等級：有人的房間有狀況 → 救命；只有沒人的 → 一般；都沒有 → 沒事",
                DamageControl.StationLevel(1, 3) == 2 && DamageControl.StationLevel(0, 2) == 1 && DamageControl.StationLevel(0, 0) == 0);
            Check("哨站的狀況從不算船的損管（有人沒人都一樣）",
                !HomeScope.CountsForCrisis(HomePlace.Station, false, HomePlace.Sub) && !HomeScope.CountsForCrisis(HomePlace.Station, true, HomePlace.Sub));

            // What stays behind when called aboard: (origin, worn, has its own to put on).
            Check("回船前：身上哨站的東西放下；船上的、外面撿的帶走",
                HomeScope.MustLeaveBehind(HomePlace.Station, false, false) && !HomeScope.MustLeaveBehind(HomePlace.Sub, false, false) && !HomeScope.MustLeaveBehind(HomePlace.Away, false, false));
            Check("回船前：穿著的哨站潛水衣，用不到了 → 收進哨站的櫃子；還要穿（進水、缺氧）→ 穿著走",
                HomeScope.MustLeaveBehind(HomePlace.Station, true, false) && !HomeScope.MustLeaveBehind(HomePlace.Station, true, true));

            // 2.22.10 (K3, §3.3): the departure machine's event: (state, docked, at the helm for, nobody at the helm for, time into
            // the round, since the last departure ended, the helm taken after it, dwell 8, crew outside).
            var idle = DepartureState.Idle;
            var recalling = DepartureState.Recalling;
            Check("出港召回：導航台 7 秒 → 不叫；9 秒 → 開始檢查",
                Departure.NextEvent(idle, true, 7, 0, 900, 999, true, 8f, 0) == null && Departure.NextEvent(idle, true, 9, 0, 900, 999, true, 8f, 0) == DepartureEvent.HelmHeld);
            Check("出港召回：回合開始的 5 分鐘內不叫；上次結束不到 60 秒不叫；沒停靠不叫；結束後沒重新坐上駕駛台不叫",
                Departure.NextEvent(idle, true, 30, 0, 200, 999, true, 8f, 0) == null && Departure.NextEvent(idle, true, 30, 0, 900, 30, true, 8f, 0) == null &&
                Departure.NextEvent(idle, false, 30, 0, 900, 999, true, 8f, 0) == null && Departure.NextEvent(idle, true, 30, 0, 900, 999, false, 8f, 0) == null);
            Check("出港召回：檢查時有人在船外 → 召回；沒有 → 待命出港",
                Departure.NextEvent(DepartureState.Checking, true, 9, 0, 900, 999, true, 8f, 2) == DepartureEvent.Stepped &&
                Departure.NextEvent(DepartureState.Checking, true, 9, 0, 900, 999, true, 8f, 0) == DepartureEvent.Checked);
            Check("出港召回：落水或失聯仍待點名，只有登船或退出名冊才結清",
                Departure.StillMissing(true, false) && !Departure.StillMissing(true, true) && !Departure.StillMissing(false, false)
                && Departure.NextEvent(recalling, true, 9, 0, 900, 0, true, 8f, Departure.StillMissing(true, false) ? 1 : 0) == null);
            Check("出港召回：導航台沒人 14 秒還在召回；15 秒以上解除；都回船 → 待命出港",
                Departure.NextEvent(recalling, true, 0, 14, 900, 0, true, 8f, 1) == null && Departure.NextEvent(recalling, true, 0, 16, 900, 0, true, 8f, 1) == DepartureEvent.HelmLeft &&
                Departure.NextEvent(recalling, true, 9, 0, 900, 0, true, 8f, 0) == DepartureEvent.AllAboard);
            // 2.22.10 review (departure-1, invariants-2): Missing is held by the helm: it waits while a player sits there and
            // ends when nobody has held the helm for 15 s, even when everyone is back by then (never Ready without the helm).
            Check("出港召回：離港 → 點名；點名後玩家還在駕駛台就繼續等；駕駛台沒人 15 秒結束（大家回來了也不待命）",
                Departure.NextEvent(recalling, false, 9, 0, 900, 0, true, 8f, 1) == DepartureEvent.Undocked &&
                Departure.NextEvent(DepartureState.Missing, true, 200, 0, 900, 0, true, 8f, 1) == null &&
                Departure.NextEvent(DepartureState.Missing, true, 0, 30, 900, 0, true, 8f, 1) == DepartureEvent.HelmLeft &&
                Departure.NextEvent(DepartureState.Missing, true, 0, 30, 900, 0, true, 8f, 0) == DepartureEvent.HelmLeft &&
                Departure.NextEvent(DepartureState.Missing, true, 0, 10, 900, 0, true, 8f, 0) == DepartureEvent.AllAboard);

            // Who hears which news: (away, in our station, the sub's level, the station's level).
            Check("船況通報：在外面 → 船和哨站的都聽", SubAlert.Heard(true, false, 1, 0) == 1 && SubAlert.Heard(true, false, 0, 2) == 2);
            Check("船況通報：在哨站 → 只聽船上嚴重的（快回船）", SubAlert.Heard(false, true, 1, 2) == 0 && SubAlert.Heard(false, true, 2, 0) == 2);
            Check("船況通報：在船上 → 聽哨站有人處的狀況，不聽船自己的", SubAlert.Heard(false, false, 2, 0) == 0 && SubAlert.Heard(false, false, 0, 2) == 2);
        }
    }
}
