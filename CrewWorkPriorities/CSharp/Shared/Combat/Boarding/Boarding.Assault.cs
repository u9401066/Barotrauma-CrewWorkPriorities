using Barotrauma;
using System;

namespace CrewWorkPriorities
{
    /// <summary>One security briefing for the human in command. A plan never creates an escort or changes allegiance.</summary>
    internal static partial class Boarding
    {
        internal static Module Register() => new Module("安全官出擊簡報") { Tick = (m, c) => BriefTick() };

        private const string BriefUsage = "cwp_board assault [ship|station|prepare ship|prepare station|stop]";
        private static bool BriefOn => Config.IsAuthority && Config.Enabled && Fixes.AssaultBrief.On &&
            GameMain.GameSession != null && !PlayMode.LeftAlone && WorkBoard.IsOn(WorkKind.Boarding);

        /// <summary>One watch per crew. A new commander, an expired visit or a vanished contact invalidates callbacks.</summary>
        internal sealed class AssaultWatch
        {
            public readonly GearMemory Memory = new GearMemory();
            public double Next, Recheck, WaitingUntil, SelectedUntil;
            public int Ticket, Target, MutedShip, MutedStation;
            public bool Station, Focus;
            public Character Leader, Officer;
            public string Said, LastGear;
            public double Last = double.NegativeInfinity;

            public void Clear()
            {
                Ticket++;
                WaitingUntil = Recheck = SelectedUntil = 0;
                Focus = false;
                Target = 0;
                Leader = Officer = null;
                Said = LastGear = null;
            }

            public void Select(Character leader, bool station, int id, double now)
            {
                Clear();
                Leader = leader;
                Target = id;
                Station = station;
                Focus = true;
                SelectedUntil = now + 180;
                if (station) { MutedStation = 0; } else { MutedShip = 0; }
            }

            public bool Valid(int ticket, double now) => ticket == Ticket && Target != 0 &&
                now < WaitingUntil && (!Focus || now < SelectedUntil);

            public bool ReadyToSpeak(double now) => now - Last >= 30.0;

            public bool Due(string state, string gearKey, double now) =>
                ReadyToSpeak(now) && (state != Said || (!string.IsNullOrEmpty(gearKey) && gearKey != LastGear));

            /// <summary>A tracked contact never silently turns into a different mission.</summary>
            public int Contact(int ship, int station, Character leader, double now)
            {
                if (MutedShip != ship) { MutedShip = 0; }
                if (MutedStation != station) { MutedStation = 0; }
                if (Focus && (leader != Leader || now >= SelectedUntil || Target != (Station ? station : ship)))
                {
                    Clear();
                    return 0;
                }
                if (ship == MutedShip) { ship = 0; }
                if (station == MutedStation) { station = 0; }
                bool site = Focus ? Station : ship == 0;
                int id = site ? station : ship;
                if (Target != id || Station != site || Leader != leader)
                {
                    Clear();
                    Leader = leader;
                    Station = site;
                    Target = id;
                }
                return id;
            }

            public void Stop(int ship, int station)
            {
                Clear();
                MutedShip = ship;
                MutedStation = station;
            }
        }

        internal static bool ParseBrief(string command, out bool station, out bool prepare)
        {
            station = command == "station" || command == "prepare station";
            prepare = command == "prepare ship" || command == "prepare station";
            return station || prepare || command == "" || command == "ship";
        }

        private static int ShipContact() => Fixes.IncidentEnemyVessel.On ? KnownAssaultTarget(false) : 0;

        /// <summary>Only a leader's explicit, unexpired selection is a goal. Suggestions never count as orders.</summary>
        internal static void AddGoals(GoalView view)
        {
            var watch = Mine.brief;
            if (!watch.Focus || !BriefOn || GameClock.Now >= watch.SelectedUntil || !Players.Able(watch.Leader) ||
                watch.Leader != Speech.Listener?.Invoke() || (!watch.Station && !Fixes.IncidentEnemyVessel.On)) { return; }
            var plan = PlanAssault(watch.Officer, watch.Leader, watch.Station);
            if (!plan.TargetKnown || plan.TargetId != watch.Target) { return; }
            string status = $"{plan.Target}｜{plan.Risk}｜已編護衛 {plan.Escorts}/{plan.Fighters}";
            if (plan.MissingGuards > 0) { status += $"，待下令 {plan.MissingGuards}"; }
            if (plan.Assembled) { status += "，請領隊點名"; }
            view.Add(GoalKind.Sortie, watch.Leader.ID, "出擊評估", status, null, false);
        }

        private static bool OfficerOnWatch(Character c) => c != null && Config.IsManagedBot(c) && c.IsHuman &&
            c.Enabled && CombatRoles.IsSecurityJob(c) && WorldState.IsAvailable(c) &&
            c.CurrentHull != null && WorldState.IsCrewSub(c.Submarine) && !Casualty.IsWounded(c) &&
            Escort.Of(c) == null && !Facts.Unavailable(c);

        /// <summary>Keep the same officer for continuity. The conversation board decides whether it can leave its post.</summary>
        private static Character OfficerFor(Character leader, Character current)
        {
            if (OfficerOnWatch(current) && Speech.CanSpeak(current)) { return current; }
            Character best = null;
            int score = int.MinValue;
            foreach (var c in Character.CharacterList)
            {
                if (!OfficerOnWatch(c) || !Speech.CanSpeak(c)) { continue; }
                int value = c.CurrentHull == leader.CurrentHull ? 2 : Speech.Hears(c, leader) ? 1 : 0;
                if (value > score || (value == score && c.ID < best.ID)) { best = c; score = value; }
            }
            return best;
        }

        /// <summary>The query displays a snapshot. Only prepare and stop change which contact is being followed.</summary>
        internal static string AssaultReport(string args)
        {
            if (!BriefOn) { return "安全官簡報未啟用。請確認出擊簡報、工作板與登艦支援已開啟，且正在回合中。"; }
            string command = (args ?? "").Trim().ToLowerInvariant();
            var watch = Mine.brief;
            if (command == "stop")
            {
                watch.Stop(ShipContact(), KnownAssaultTarget(true));
                return "已停止跟進目前接觸的目標。既有的陪同、救援和警報不變。";
            }
            if (!ParseBrief(command, out bool station, out bool prepare)) { return BriefUsage; }
            var leader = Speech.Listener?.Invoke();
            if (!Players.Able(leader)) { return "暫無可以聽取簡報的真人領隊。"; }
            double now = GameClock.Now;
            if (command == "")
            {
                station = watch.Focus && watch.Leader == leader && now < watch.SelectedUntil
                    ? watch.Station : ShipContact() == 0 && KnownAssaultTarget(true) != 0;
            }
            if (!station && !Fixes.IncidentEnemyVessel.On) { return "敵船事故偵測已關閉。"; }
            var officer = OfficerFor(leader, watch.Officer);
            if (officer == null) { return "目前沒有能在船上主持簡報的安全官。請先用 cwp_board team 查看自己的陪同隊。"; }
            var plan = PlanAssault(officer, leader, station);
            if (prepare && (!plan.TargetKnown || plan.TargetId <= 0))
            {
                return "沒有已確認的敵對目標，未建立出擊計畫。原有命令不變。";
            }
            if (prepare)
            {
                watch.Select(leader, station, plan.TargetId, now);
                watch.Officer = officer;
            }
            var stock = Armory.AssaultStock(officer, plan.MissingGuards);
            string supplies = plan.MissingGuards > 0 ? stock.Advice : "已有足額武裝護衛，請各自確認備彈及返航用氧。";
            var gear = watch.Memory.Observe(officer, leader, station, now);
            string mode = prepare ? "已指定跟進 180 秒" : watch.Focus && watch.Leader == leader && now < watch.SelectedUntil &&
                watch.Target == plan.TargetId && watch.Station == station ? "跟進中" : "評估";
            string stage = !plan.TargetKnown ? "未確認目標" : plan.Firing ? "交火中，暫緩" : plan.Blocked ? "暫緩出發" :
                plan.Escorts < plan.Fighters ? "等待護衛集合" : "已有足額護衛，請領隊點名";
            return $"出擊簡報｜{mode}｜{stage}\n安全官 {officer.Name} 留船統籌，真人領隊 {leader.Name}\n" +
                $"目標　{plan.Target}\n風險　{plan.Risk}\n編組　{plan.Roles}\n" +
                $"公庫　{stock.Detail}\n補給　{supplies}\n目視　{gear.Detail}" +
                (string.IsNullOrWhiteSpace(gear.Advice) ? "" : $"\n建議　{gear.Advice}") +
                "\n領隊確認後再以「陪同出艙」指定人員。用 cwp_board team 點名。撤回時確認全員進艙。";
        }
    }
}
