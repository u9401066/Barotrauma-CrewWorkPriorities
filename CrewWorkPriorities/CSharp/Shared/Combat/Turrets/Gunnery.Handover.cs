using Barotrauma;
using Microsoft.Xna.Framework;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Handing the watch over (2.20.5). At a shift change the old watcher stays seated until the next one has sat down at
    /// another free turret (releasing it first left the turret silent for the 15-30 s the next one walked, every shift).
    /// When the watch's own turret is the only usable one the old watcher has to get up first: vanilla gives a turret that
    /// someone at least as able is operating no priority, so the next one would never walk over. A stand-in and a contact
    /// relief hand over at once: the watcher is away then, or no hostile is in range yet.
    /// </summary>
    internal static partial class Gunnery
    {
        /// <summary>The next watcher sits down within this long, or the handover is called off and the old one stays.</summary>
        private const double IncomingTimeout = 90.0;

        /// <summary>The next watcher on the way to its turret while the old one keeps the watch (null: no handover under way).</summary>
        private static ref Character incoming => ref Mine.incoming;
        private static ref AIObjectiveOperateItem incomingWatch => ref Mine.incomingWatch;
        private static ref Gun incomingGun => ref Mine.incomingGun;
        private static ref double incomingSince => ref Mine.incomingSince;

        /// <summary>Nobody is on the way any more.</summary>
        private static void EndHandover()
        {
            incoming = null;
            incomingWatch = null;
            incomingGun = null;
        }

        /// <summary>
        /// Hands the watch to <paramref name="bot"/>. <paramref name="keepSeat"/> (a shift change) and another usable free
        /// turret: the bot goes there and the old watcher stays until it is seated (<see cref="FollowIncoming"/>).
        /// Otherwise the watch ends now and the bot takes the best turret, the one just left included. Null: failed.
        /// <paramref name="to"/> (2.20.7, a contact): that turret, and never the fallback that stands the watcher up first.
        /// </summary>
        private static Gun HandOver(Character bot, OrderPrefab prefab, double now, bool keepSeat, Gun to = null)
        {
            CancelIncoming(null);
            var own = GunOf(watch);
            if (keepSeat && watcher != null && own != null && (to ?? PickGun(bot, now, exclude: own, other: GunOf(mateWatch))) is Gun other && other != own &&
                ManagerOf(bot) is AIObjectiveManager manager && Create(bot, manager, other, prefab) is AIObjectiveOperateItem created)
            {
                (incoming, incomingWatch, incomingGun, incomingSince) = (bot, created, other, now);
                other.Gunner = bot;
                other.Objective = created;
                Drafted(bot, now);
                return other;
            }
            if (to != null) { return null; }
            Release(null);
            var gun = PickGun(bot, now, exclude: null);
            return gun != null && Assign(bot, gun, prefab, now) ? gun : null;
        }

        /// <summary>
        /// A handover under way (true: nothing else for the watch this update): seated, the old watcher is released and
        /// the new one takes the watch; unable, unable to get there or too slow, it is called off and the old one stays.
        /// </summary>
        private static bool FollowIncoming(OrderPrefab prefab, double now)
        {
            if (incoming == null) { return false; }
            var manager = ManagerOf(incoming);
            bool able = manager != null && WorldState.IsAvailable(incoming);
            string fail = !able ? "無法行動"
                : incomingWatch.Abandon || !manager.Objectives.Contains(incomingWatch) ? "到不了砲塔"
                : now - incomingSince > IncomingTimeout ? $"{IncomingTimeout:0} 秒還沒到" : null;
            if (fail != null)
            {
                if (able) { failed[incomingGun.Item] = now + FailCooldown; }
                CancelIncoming($"{incoming.Name} {fail}，{watcher?.Name} 繼續值班");
                return true;
            }
            if (!incoming.IsAnySelectedItem(incomingGun.Controller.Item)) { return true; }
            var (bot, gun, old) = (incoming, incomingGun, watcher);
            double took = now - incomingSince;
            // 2.21.0: the next watcher's lease ends here (seated), before the watch's own is asked for it after the update;
            // two live Watch leases on one bot could get the new one refused and the finished hand-over undone.
            Drop(ref incomingLease, LeaseEnd.Released, "接班完成");
            EndHandover();
            Release(null);
            if (Assign(bot, gun, prefab, now))
            {
                Log($"[CWP] 值班交接完成：{bot.Name} 在 {gun.Name} 坐好了，{old?.Name} 下來休息", Color.LightBlue);
                if (WatchOn) { Journal.Note(Journal.Handover, $"值班：{old?.Name} → {bot.Name}（交接 {took:0} 秒，沒有空窗）"); }
            }
            return true;
        }

        /// <summary>
        /// Calls a handover under way off: the next one drops its turret task (kept only when it already sits at the turret
        /// in a fight, where the profiles man the turrets), the old watcher keeps the watch.
        /// </summary>
        private static void CancelIncoming(string reason)
        {
            if (incoming == null) { return; }
            Drop(ref incomingLease, LeaseEnd.Released, reason ?? "交接取消");
            bool seated = incomingGun != null && incoming.IsAnySelectedItem(incomingGun.Controller.Item);
            if (!(WorldState.InCombat && seated))
            {
                if (incomingWatch != null) { ManagerOf(incoming)?.Objectives.Remove(incomingWatch); }
                if (incomingGun != null && incomingGun.Gunner == incoming)
                {
                    incomingGun.Gunner = null;
                    incomingGun.Objective = null;
                }
            }
            if (reason != null) { Log($"[CWP] 值班交接取消：{reason}", Color.LightBlue); }
            EndHandover();
        }
    }
}
