namespace CrewWorkPriorities
{
    /// <summary>Orders and offers are not evidence of a manned, powered post or of an assembled assault team.</summary>
    internal static partial class DevTest
    {
        internal static void BattleGoalChecks()
        {
            Check("整備：未遇敵先上砲，危急損管先停演練，撤銷演練不解除真警戒",
                Gunnery.NeedStations(false, true, 0) && !Gunnery.NeedStations(false, true, 2) &&
                !Gunnery.NeedStations(false, false, 0) && Gunnery.NeedStations(true, false, 2));

            var fetch = new TripInfo(GearKind.Load, "整備送彈", 42f, TurretAmmo.RunnerCondition(true, true));
            Check("整備：未開火時也保留送彈優先度，只有派工板整備能免交戰條件",
                fetch.When == Cond.None && Executor.Trips.PriorityFor(fetch) == 42f &&
                TurretAmmo.RunnerCondition(false, true) == Cond.Combat && TurretAmmo.RunnerCondition(true, false) == Cond.Combat);
            Check("整備：解除、關閉派工板、危急損管都會撤回演練送彈，真正交火仍由戰鬥規則接管",
                TurretAmmo.RunnerEnabled(true, false, true, true, false) && !TurretAmmo.RunnerEnabled(true, false, false, true, false) &&
                !TurretAmmo.RunnerEnabled(true, false, true, false, false) && !TurretAmmo.RunnerEnabled(true, false, true, true, true) &&
                !TurretAmmo.RunnerEnabled(false, true, true, true, false) && TurretAmmo.RunnerEnabled(true, true, false, true, false));

            var post = new BoardLease { Key = new WorkKey(WorkKind.Gun, 7), Live = true };
            Leases.SetState(post, LeaseState.Travelling, "前往砲位");
            bool canSend = Gunnery.ActivePost(post);
            Leases.SetState(post, LeaseState.Parked, "整備測試");
            bool paused = Gunnery.ActivePost(post);
            Leases.SetState(post, LeaseState.Relieving, "整備測試");
            bool incoming = Gunnery.ActivePost(post);
            Leases.SetState(post, LeaseState.Working, "整備測試");
            post.Live = false;
            Check("整備：砲手趕路時即可同步送彈，暫停、尚未交接與撤回的砲位不派人",
                canSend && !paused && !incoming && !Gunnery.ActivePost(post) && !Gunnery.ActivePost(null));

            var count = new Gunnery.StationCount();
            count.Add(working: false, seated: true, onPost: true);
            count.Add(working: true, seated: false, onPost: true);
            count.Add(working: true, seated: true, onPost: false);
            Check("整備：電彈未齊、仍在路上、別人佔位與尚未定下目標均非就緒",
                !count.AtStrength(1) && !count.AtStrength(0) && !count.AtStrength(null));
            count.Add(working: true, seated: true, onPost: true);
            Check("整備：以真正可射擊且有人值守的任務砲位判定就緒", count.AtStrength(1) && !count.AtStrength(2));

            Check("出擊：已有登艦、增援或救援派工的陪同只更新原工作，其他差事不混入",
                Escort.EscortKey(new WorkKey(WorkKind.Boarding, 19, 1)) && Escort.EscortKey(new WorkKey(WorkKind.Extract, 19)) &&
                Escort.EscortKey(new WorkKey(WorkKind.Job, 19 + (8 << 16), (int)ErrandSource.Sortie)) &&
                !Escort.EscortKey(new WorkKey(WorkKind.Job, 19, (int)ErrandSource.TurretAmmo)) &&
                !Escort.EscortKey(new WorkKey(WorkKind.Errand, 19, (int)ErrandSource.Sortie)));
            Boarding.AssaultPlan Plan(int target, int joined, bool blocked, bool firing) =>
                new Boarding.AssaultPlan(2, joined, 3, target, blocked, firing, "", "", "", "建議護衛");
            Check("出擊：建議人選不抵實際護衛，無目標、尚在交火或風險未解均不算成隊",
                !Plan(11, 1, false, false).Assembled && !Plan(0, 2, false, false).Assembled &&
                !Plan(11, 2, true, false).Assembled && !Plan(11, 2, false, true).Assembled && Plan(11, 2, false, false).Assembled);
        }
    }
}
