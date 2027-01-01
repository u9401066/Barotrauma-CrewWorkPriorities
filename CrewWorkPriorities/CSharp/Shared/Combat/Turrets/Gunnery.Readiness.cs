using Barotrauma;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>One temporary, crew-local order. Use the existing planners and leases for all work.</summary>
    internal static partial class Gunnery
    {
        private const double MusterSeconds = 60.0;
        private static bool Mustering(double now) => now < Mine.musterUntil;
        internal static bool MusteringNow => PostsOn && Mustering(GameClock.Now);

        /// <summary>An exercise alone must not keep its previous posts once the crew is needed for urgent repairs.</summary>
        internal static bool NeedStations(bool alert, bool muster, int damage) => alert || (muster && damage < 2);

        /// <summary>After losing a lease the planner keeps the old seat briefly. It cannot promise that hand to a runner.</summary>
        internal static bool ActivePost(BoardLease lease) => lease != null && lease.Live && lease.Kind == WorkKind.Gun &&
            lease.Key.Sub == 0 && lease.State is LeaseState.Travelling or LeaseState.Working;

        internal static bool SupplyPost(Gun g) => g != null && (g.Gunner != null || g.Busy ||
            posts.Values.Any(p => p.Gun == g && ActivePost(p.Lease)));

        /// <summary>Working equipment, a gun in someone's hands and a battle post filled are three different counts.</summary>
        internal struct StationCount
        {
            internal int Total, Working, Ready, Posted;
            internal int Damaged, Unpowered, PowerUnknown, Unloaded;

            internal bool Add(bool working, bool seated, bool onPost)
            {
                Total++;
                if (!working) { return false; }
                Working++;
                if (!seated) { return false; }
                Ready++;
                if (onPost) { Posted++; }
                return true;
            }

            /// <summary>One observation for both the aggregate readiness and the individual post.</summary>
            internal bool Observe(bool intact, bool? powered, bool loaded, bool seated, bool onPost)
            {
                if (!intact) { Damaged++; }
                if (powered == false) { Unpowered++; }
                if (powered == null) { PowerUnknown++; }
                if (!loaded) { Unloaded++; }
                return Add(intact && powered == true && loaded, seated, onPost);
            }

            internal int Filled(int target) => Math.Min(Posted, target);
            internal bool AtStrength(int? target) => target is int n && n > 0 && Posted >= n;
        }

        /// <summary>One observation, independent of the offers and leases. A grant alone proves neither power nor ammunition.</summary>
        internal static void AddGoals(GoalView view)
        {
            if (!PostsOn || (!atStations && !MusteringNow)) { return; }
            var count = InspectStations(null, view);
            int? target = Mine.stationGoal;
            string duty = target is int n ? (n > 0 ? $"任務砲位就緒 {count.Filled(n)}/{n}" : "目前無需增派砲手")
                : DamageControl.Level >= 2 ? "危急損管，暫緩整備" : "任務砲位待規劃";
            string state = $"{duty}｜全船設備可用 {count.Working}/{count.Total}";
            if (count.Damaged > 0) { state += $"｜設備需檢修 {count.Damaged}"; }
            if (count.Unpowered > 0) { state += $"｜電力不足 {count.Unpowered}"; }
            if (count.PowerUnknown > 0) { state += $"｜供電未知 {count.PowerUnknown}"; }
            if (count.Unloaded > 0) { state += $"｜供彈未確認 {count.Unloaded}"; }
            view.Add(GoalKind.Battle, 0, "實際戰備", state, null, count.AtStrength(target));
        }

        /// <summary>The console is authority-only. Cancelling the order cannot cancel a real alert.</summary>
        internal static string BattleReport(string action)
        {
            if (!Config.IsAuthority || !Config.Enabled || GameMain.GameSession == null || PlayMode.LeftAlone) { return "目前沒有可整備的船"; }
            double now = GameClock.Now;
            switch (action.ToLowerInvariant())
            {
                case "start":
                    if (!PostsOn) { return PostsOffWhy; }
                    Mine.musterUntil = now + MusterSeconds;
                    return $"已下令戰鬥整備 {MusterSeconds:0} 秒，下一次值勤更新開始分派。";
                case "stop":
                    Mine.musterUntil = double.NegativeInfinity;
                    return "已解除臨時整備，遇敵與掩護需求仍照常處理。";
                case "": break;
                default: return "cwp_board battle [start|stop]";
            }
            if (Settings.Off) { return "砲塔值班已關閉"; }
            var rows = new List<string>();
            var count = InspectStations(rows);
            string order = Mustering(now) ? $"臨時整備剩 {Math.Ceiling(Mine.musterUntil - now):0} 秒" : atStations && PostsOn ? "警戒" : "例行值勤";
            string head = order;
            if (PostsOn && Mine.stationGoal is int target)
            {
                head += target > 0 ? $"｜任務砲位就緒 {count.Filled(target)}/{target}" : "｜目前無需增派砲手";
            }
            else if (Mustering(now)) { head += DamageControl.Level >= 2 ? "｜危急損管，暫緩整備" : "｜任務砲位待規劃"; }
            head += $"｜全船砲位就緒 {count.Ready}/{count.Total}｜設備可用 {count.Working}/{count.Total}";
            if (reserveKeys > 0 && StandbyOn)
            {
                int staffed = Enumerable.Range(1, reserveKeys).Count(i => OnDamageReserve(Leases.Holder(new WorkKey(WorkKind.Standby, i, 1))));
                head += $"｜損管待命 {staffed}/{reserveKeys}";
            }
            return rows.Count == 0 ? head + "（尚無砲位資料）" : head + "\n" + string.Join("\n", rows);
        }

        /// <summary>Use the same observation for the roll call and the detailed battle report.</summary>
        private static StationCount InspectStations(List<string> rows, GoalView view = null)
        {
            var count = new StationCount();
            foreach (var g in guns)
            {
                if (g.Item.Removed || g.Turret == null) { continue; }
                var seated = Seated(g);
                bool? powered;
                try { powered = g.Turret.HasPowerToShoot(); }
                catch (Exception) { powered = null; }
                bool intact = g.Item.Condition > 0f && g.Controller?.Item is Item controls && !controls.Removed && controls.Condition > 0f;
                var supply = TurretAmmo.SupplyAt(g.Item);
                bool onPost = seated != null && posts.TryGetValue(seated, out var assignment) && assignment.Gun == g &&
                    ActivePost(assignment.Lease) && assignment.Lease.Bot == seated;
                bool usable = count.Observe(intact, powered, supply.Loaded, seated != null, onPost);
                if (onPost && view != null)
                {
                    string status = !intact ? "在位，設備需檢修" : powered == null ? "在位，供電未知" :
                        !powered.Value ? "在位，電力不足" : !supply.Loaded ? $"在位，{supply.Detail}" : "已就緒";
                    view.Note(GoalKind.Battle, 0, "砲位", $"{g.Name}｜{status}", seated, usable, GunKey(g));
                }
                if (rows == null) { continue; }
                string post = seated != null ? $"{seated.Name} 在位" : Coming(g) ? "已安排，未就位" : "無人";
                string power = powered == null ? "供電未知" : powered.Value ? "有電" : "電力不足";
                rows.Add($"  #{g.Item.ID} {g.Name}｜{(usable ? "就緒" : "未就緒")}｜{post}｜{(intact ? "設備正常" : "設備需檢修")}｜{power}｜{supply.Detail}");
            }
            return count;
        }
    }
}
