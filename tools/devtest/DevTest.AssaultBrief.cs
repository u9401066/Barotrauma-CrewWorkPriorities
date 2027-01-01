namespace CrewWorkPriorities
{
    /// <summary>Run the real briefing state machine without assigning a job or changing the current crew.</summary>
    internal static partial class DevTest
    {
        private static void AssaultBriefChecks()
        {
            Check("出擊簡報：明確的指令才可指定站點", Boarding.ParseBrief("prepare station", out bool site, out bool prepare) &&
                site && prepare && !Boarding.ParseBrief("prepare", out _, out _) && !Boarding.ParseBrief("attack", out _, out _) &&
                Boarding.ParseBrief("ship", out site, out prepare) && !site && !prepare);
            Check("出擊簡報：敵艦事件仍在時可私報壓制結果，交火、失聯或站點不得借道",
                Boarding.BriefAfterAction(false, IncidentState.Contained, true, true) &&
                Boarding.BriefAfterAction(false, IncidentState.Recovered, true, true) &&
                !Boarding.BriefAfterAction(false, IncidentState.Working, true, true) &&
                !Boarding.BriefAfterAction(false, IncidentState.Recovered, true, false) &&
                !Boarding.BriefAfterAction(false, IncidentState.Contained, false, true) &&
                !Boarding.BriefAfterAction(true, IncidentState.Contained, true, true));
            var assigned = new Boarding.AssaultPlan(2, 1, 1, 8, false, false, "", "", "");
            Check("出擊簡報：已有武裝護衛不重複領公庫槍", assigned.MissingGuards == 1);
            var w = new Boarding.AssaultWatch();
            w.Select(null, true, 8, 10);
            int ticket = w.Ticket;
            w.WaitingUntil = 30;
            Check("出擊簡報：指定的站點優先於敵船，失去情報後不沿用舊命令", w.Contact(5, 8, null, 11) == 8 &&
                w.Valid(ticket, 12) && w.Contact(5, 9, null, 13) == 0 && !w.Valid(ticket, 13) && !w.Focus);
            w.Select(null, false, 5, 50);
            Check("出擊簡報：指定跟進到期", w.Contact(5, 8, null, 229) == 5 && w.Contact(5, 8, null, 230) == 0 && !w.Focus);
            w.Stop(5, 8);
            Check("出擊簡報：停止後不再追同一批目標，新目標可回報", w.Contact(5, 8, null, 231) == 0 &&
                w.Contact(5, 9, null, 232) == 9);
            w.Said = "hold";
            w.Last = 30;
            w.LastGear = "water.suit";
            Check("出擊簡報：不因離開視線或重複盤點洗頻", !w.Due("hold", "", 90) && !w.Due("hold", "water.suit", 90) &&
                !w.Due("clear", "", 59) && w.Due("clear", "", 60) && w.Due("hold", "water.air", 60));
        }
    }
}
