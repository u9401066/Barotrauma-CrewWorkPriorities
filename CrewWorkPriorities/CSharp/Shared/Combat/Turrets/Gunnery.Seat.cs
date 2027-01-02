using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The watch's seat (2.27.0, package W). Who has the watch is ShipWatch's; here only where he sits and that he does: at sea the
    /// turret that looks at what the crew knows of, else ahead (Gunnery.Sector.cs), in port or lying still the usable one nearest the
    /// reactor. At a shift change at sea the one he relieves stays seated until he sits (<see cref="RelievedLimit"/> s at most: he may
    /// walk his round first), unless there is only that one turret: vanilla gives a turret somebody operates no priority, so the old one
    /// gets up first.
    /// </summary>
    internal static partial class Gunnery
    {
        /// <summary>The seat's rank where he only waits: under every chore (the overhaul is 14), over idling.</summary>
        private const float WaitingRank = 12f;
        /// <summary>The relieved one stays seated at most this long (s).</summary>
        private const double RelievedLimit = 240.0;

        /// <summary>The one the watch is relieving, still at his turret, his task there and since when (null: nobody).</summary>
        private static ref Character relieved => ref Mine.relieved;
        private static ref AIObjectiveOperateItem relievedWatch => ref Mine.relievedWatch;
        /// <summary>Last time it was not quiet (a contact, a fight, a crisis, boarders).</summary>
        private static ref double lastAlarm => ref Mine.lastAlarm;

        /// <summary>See <see cref="relieved"/>.</summary>
        internal static Character Relieved => relieved;
        /// <summary>The bot has the watch's seat (or keeps it until the next one sits).</summary>
        internal static bool KeepsSeat(Character bot) => bot != null && (bot == watcher || bot == relieved);
        /// <summary>He only waits there: in port, and battle stations haven't made his seat a post. No gunner for anybody who asks.</summary>
        private static bool OnlyWaits(Character bot) => bot == watcher && WorldState.Docked && !posts.ContainsKey(bot);
        /// <summary>The watch's turret by name (null: none).</summary>
        internal static string SeatName => GunOf(watch)?.Name;

        /// <summary>
        /// A fight, a boss, or a known hostile (2.20.7: any known contact, the lead threat): the watch is for real now. 2.21.1 (6b): the lead seen within the contact memory
        /// (FreshLead); a tracked one out of sight only turns the watch toward it.
        /// </summary>
        private static bool Alarm => WorldState.InCombat || BossActive || FreshLead;

        /// <summary>
        /// Quiet enough for a shift change: no boss and no fresh contact (Gunnery's own terms of <see cref="Alarm"/>), and the ship gate
        /// <see cref="ShipGate.GunRotation"/> (no combat flag, damage control below level 2, not boarded).
        /// </summary>
        private static bool Settled => !BossActive && !FreshLead && ShipMode.Gate(ShipGate.GunRotation);

        /// <summary>Seconds it has been quiet.</summary>
        internal static double QuietFor(double now) => Settled ? now - lastAlarm : 0.0;

        /// <summary>The seat's update while no battle stations are up: the watch seated, moved, taken off; the one he relieves; the second gunner.</summary>
        private static void UpdateSeat(Submarine mainSub, OrderPrefab prefab, double now)
        {
            KeepMate(mainSub, prefab, now);
            var holder = WatchOn ? ShipWatch.Watcher : null;
            if (relieved != null && relieved == holder) { (watcher, watch, relieved, relievedWatch) = (relieved, relievedWatch, null, null); }
            if (watcher != null && watcher != holder) { StepDown(holder, now); }
            if (relieved != null && RelievedEnds(holder, now) is string why) { EndRelieved(why); }
            var next = WatchOn ? ShipWatch.ToSeat : null;
            if (next == null || DefendingPost(next))
            {
                Release(holder == null ? "沒有人值班" : "不在船上");
                return;
            }
            if (watcher == null) { TakeSeat(next, prefab, now); }
            else { KeepSeat(mainSub, prefab, now); }
        }

        /// <summary>The watch passed on: at sea the old one stays at his turret until the next one sits, if he can.</summary>
        private static void StepDown(Character holder, double now)
        {
            if (holder != null && relieved == null && !WorldState.Docked && GunOf(watch) != null && MaySit(watcher))
            {
                (relieved, relievedWatch, Mine.relievedSince) = (watcher, watch, now);
                (watcher, watch, lastNote) = (null, null, null);
            }
            else { Release(null); }
        }

        /// <summary>He may stay at a turret: able, managed, no order, not hurt, no caregiver with a patient waiting.</summary>
        private static bool MaySit(Character bot) => WorldState.IsAvailable(bot) && Config.IsManagedBot(bot) && !Escort.HasActiveOrders(ManagerOf(bot)) &&
            !Casualty.IsWounded(bot) && !Triage.OffDuty(bot) && !(WorldState.IsCaregiver(bot) && SeriousPatient());

        /// <summary>Why the relieved one gets up now (null: he stays).</summary>
        private static string RelievedEnds(Character holder, double now) =>
            watcher != null && GunOf(watch) is Gun gun && watcher.IsAnySelectedItem(gun.Controller.Item) ? $"{watcher.Name} 坐好了"
            : holder == null || WorldState.Docked || !MaySit(relieved) ? "不用等了"
            : relievedWatch.Abandon || ManagerOf(relieved)?.Objectives.Contains(relievedWatch) != true ? "座位沒了"
            : now - Mine.relievedSince > RelievedLimit ? $"{RelievedLimit:0} 秒還沒人坐下" : null; // R20 hold: how long the old one waits for the next

        private static void EndRelieved(string why)
        {
            Log($"[CWP] 值班：{relieved.Name} 從 {GunOf(relievedWatch)?.Name ?? "砲塔"} 下來（{why}）", Color.LightBlue);
            Leave(relieved, relievedWatch);
            relieved = null;
            relievedWatch = null;
        }

        /// <summary>The bot's turret task goes (in a fight his profile's gunnery keeps it), so other work can have him at its next check.</summary>
        private static void Leave(Character bot, AIObjectiveOperateItem task)
        {
            if (task == null || WorldState.InCombat) { return; }
            ManagerOf(bot)?.Objectives.Remove(task);
            foreach (var g in guns.Where(g => g.Gunner == bot)) { (g.Gunner, g.Objective) = (null, null); }
        }

        /// <summary>
        /// While battle stations are up nobody updates the seat: whoever lost the watch meanwhile (wounded, ordered, a medic called to a
        /// patient) isn't kept at the gun by its task once he has no post.
        /// </summary>
        private static void LeaveSeat()
        {
            if (watcher != null && !posts.ContainsKey(watcher) && !ShipWatch.IsWatch(watcher)) { Release("不再值班"); }
        }

        /// <summary>The watch is off his seat.</summary>
        private static void Release(string reason)
        {
            if (watcher == null) { return; }
            Leave(watcher, watch);
            if (reason != null) { Log($"[CWP] 值班：{watcher.Name} 不坐砲塔了（{reason}）", Color.LightGreen); }
            (watcher, watch, lastNote) = (null, null, null);
        }

        /// <summary>The watch goes to his turret; none to be had: said once, and he waits by the reactor (his tether's room).</summary>
        private static void TakeSeat(Character bot, OrderPrefab prefab, double now)
        {
            var gun = PickSeat(bot, now);
            if (gun == null && relieved != null)
            {
                EndRelieved("只有這一座能坐");
                gun = PickSeat(bot, now);
            }
            var manager = ManagerOf(bot);
            if (gun == null || manager == null)
            {
                Note($"[CWP] 值班：沒有能坐的砲塔（沒有、壞了、沒彈藥或有人在用）→ {bot.Name} 在 {HullChart.RoomName(ShipWatch.Post(now))} 等", Color.LightBlue);
                return;
            }
            if (Create(bot, manager, gun, prefab) is not AIObjectiveOperateItem created)
            {
                failed[gun.Item] = now + FailCooldown;
                return;
            }
            DropTurretTasks(bot, manager, created);
            (watcher, watch, lastNote, Mine.seatedDocked) = (bot, created, null, WorldState.Docked);
            string toward = lead != null ? $"（{(CoversLead(gun, Walk(bot, gun)) ? "射界對得到" : "射界對不到")} {LeadText(Submarine.MainSub)}）"
                : gun.Facing >= MinFacing ? $"（{Toward(gun, Submarine.MainSub)}）" : "";
            Journal.Note(Journal.Watch, $"{bot.Name} 坐 {gun.Name}{toward}（離反應爐 {ToReactor(gun, now):0} 秒）");
            if (!WorldState.Docked) { Speech.Say(bot, Talk.Chatter, Topic.Gunnery, $"我去{gun.Name}值班{toward}。", "cwpwatch", 300f); }
        }

        /// <summary>
        /// The watch keeps his seat: a task that fell through is made again at the next update (the turret skipped for a while when it was
        /// given up), no second turret task beside it, and the turret that suits: at sea by the threat, then the way ahead, in port near
        /// the reactor, chosen anew when she docks. A player at his periscope has it.
        /// </summary>
        private static void KeepSeat(Submarine mainSub, OrderPrefab prefab, double now)
        {
            var gun = GunOf(watch);
            var manager = ManagerOf(watcher);
            if (gun == null || manager == null || watch.Abandon || !manager.Objectives.Contains(watch))
            {
                if (gun != null && watch.Abandon) { failed[gun.Item] = now + FailCooldown; }
                Release(gun == null || !watch.Abandon ? null : LostReason(gun, watcher));
                return;
            }
            DropTurretTasks(watcher, manager, watch);
            if (PlayerFor(gun) >= PlayerSeatHold && PickSeat(watcher, now, gun) == null)
            {
                Release($"玩家在用 {gun.Name}");
                return;
            }
            if (!WorldState.Docked)
            {
                Mine.seatedDocked = false;
                Reinforce(prefab, now);
                // 2.20.7: the turret by the lead threat's bearing, then the way ahead when nothing is known out there.
                if (!SteerWatch(mainSub, prefab, now)) { LookAhead(mainSub, prefab, now); }
                return;
            }
            if (Mine.seatedDocked && !gun.Busy && Usable(gun, watcher, now)) { return; }
            Mine.seatedDocked = true;
            if (PickSeat(watcher, now) is Gun to && to != gun) { Move(watcher, watch, to, prefab, now); }
        }

        /// <summary>
        /// The turret for the watch: at sea <see cref="PickGun"/>'s; in port, or lying still with nothing known, of the usable ones that
        /// can aim away from what she is docked to the loaded one nearest the reactor.
        /// </summary>
        private static Gun PickSeat(Character bot, double now, Gun exclude = null)
        {
            if (!WorldState.Docked && (Moving(Submarine.MainSub) || lead != null)) { return PickGun(bot, now, exclude); }
            return guns.Where(g => g != exclude && Free(g, bot, now) && AimsClear(g)).OrderBy(g => TurretAmmo.IsEmpty(g.Item)).ThenBy(g => ToReactor(g, now)).ThenBy(g => Distance(bot, g.Controller.Item)).FirstOrDefault();
        }

        /// <summary>Usable, and nobody else sits there or is on his way there.</summary>
        private static bool Free(Gun g, Character bot, double now) =>
            !g.Busy && (g.Gunner == null || g.Gunner == bot) && g != GunOf(mateWatch) && g != GunOf(relievedWatch) && Usable(g, bot, now);

        /// <summary>Walking seconds from the turret's periscope to the reactor (else the helm).</summary>
        private static float ToReactor(Gun g, double now) => SiteOf(g) is Hull from && ShipWatch.Post(now) is Hull to ? HullChart.Seconds(from, to) : float.PositiveInfinity;

        /// <summary>The turret can aim somewhere away from the outpost she is docked to (at sea: any can).</summary>
        private static bool AimsClear(Gun g)
        {
            if (!WorldState.Docked || Submarine.MainSub.DockedTo.FirstOrDefault(s => !WorldState.IsCrewSub(s)) is not Submarine other) { return true; }
            Vector2 away = Submarine.MainSub.WorldPosition - other.WorldPosition;
            for (int i = 0; i < Bearings.Length; i++)
            {
                double angle = i * Math.PI / 4.0;
                var to = new Vector2((float)Math.Cos(angle), (float)Math.Sin(angle));
                if (Vector2.Dot(to, away) >= 0f && g.Turret.IsWithinAimingRadius(g.Item.WorldPosition + to * 2000f)) { return true; }
            }
            return false;
        }

        /// <summary>Nothing known out there, underway: the watch takes a turret that can aim ahead. True: moved.</summary>
        private static bool LookAhead(Submarine mainSub, OrderPrefab prefab, double now)
        {
            if (WorldState.InCombat || GunOf(watch) is not Gun gun || Ahead(watcher, gun, mainSub, now) is not Gun ahead) { return false; }
            headingMoveAt = now;
            if (!Move(watcher, watch, ahead, prefab, now)) { return false; }
            Log($"[CWP] 砲塔值班：船往{Bearing(mainSub.Velocity)}開、沒有敵蹤 → {watcher.Name} 從 {gun.Name} 改到 {ahead.Name}（看前方）", Color.LightBlue);
            return true;
        }

        /// <summary>
        /// The usable turret nobody else is on: 2.20.7 first one that covers the lead threat
        /// by the time the bot gets there; then facing known hostiles the most, else covering the way ahead, else the closest.
        /// </summary>
        private static Gun PickGun(Character bot, double now, Gun exclude) =>
            guns.Where(g => g != exclude && Free(g, bot, now))
                .OrderByDescending(g => CoversLead(g, Walk(bot, g)))
                .ThenByDescending(g => g.Facing >= MinFacing ? g.Facing : 0f)
                .ThenByDescending(g => Settings.WatchAhead && Submarine.MainSub is Submarine sub && Moving(sub) && CoversHeading(g, sub.Velocity))
                .ThenBy(g => Distance(bot, g.Controller.Item))
                .FirstOrDefault();

        private static bool Moving(Submarine sub) => sub.Velocity.LengthSquared() >= HeadingSpeed * HeadingSpeed;

        /// <summary>The turret can aim along the sub's heading.</summary>
        private static bool CoversHeading(Gun g, Vector2 velocity) =>
            velocity.LengthSquared() > 0.0001f && g.Turret.IsWithinAimingRadius(g.Item.WorldPosition + Vector2.Normalize(velocity) * 2000f);

        /// <summary>
        /// Nothing known out there and the watch's turret can't aim ahead: a free one that can (null = stay). 2.20.7: any
        /// contact known within ContactMemory, whatever its score, means stay (it used to need a score of 0.25 and moved
        /// the watch away from a crawler known on sonar), and the heading has its own clock (a look-ahead move blocked a
        /// move for a threat for 15 s).
        /// </summary>
        private static Gun Ahead(Character bot, Gun gun, Submarine mainSub, double now)
        {
            if (!Settings.WatchAhead || !Moving(mainSub) || lead != null || contacts.Values.Any(c => now - c.Seen <= TrackHorizon)) { return null; }
            // R20 hold: the heading must hold HeadingHold before the watch turns
            if (now - headingMoveAt < HeadingHold) { return null; }
            var v = mainSub.Velocity;
            if (CoversHeading(gun, v)) { return null; }
            var second = GunOf(mateWatch);
            return guns.Where(g => g != gun && g != second && !g.Busy && (g.Gunner == null || g.Gunner == bot) && Usable(g, bot, now) && CoversHeading(g, v))
                .OrderBy(g => Distance(bot, g.Controller.Item))
                .FirstOrDefault();
        }

        internal static string Bearing(Vector2 v) => Bearings[BearingIndex(v)];

        /// <summary>One of the 8 <see cref="Bearings"/> (0 = right, counter-clockwise).</summary>
        private static int BearingIndex(Vector2 v)
        {
            int i = (int)Math.Round(Math.Atan2(v.Y, v.X) / (Math.PI / 4));
            return (i + 8) % 8;
        }

        /// <summary>The barrel points at <paramref name="pos"/> within <see cref="BeamHalf"/>.</summary>
        private static bool InBeam(Gun g, Vector2 pos)
        {
            Vector2 to = pos - g.Item.WorldPosition;
            float angle = (float)Math.Atan2(to.Y, to.X);
            return Math.Abs(MathUtils.GetShortestAngle(angle, -g.Turret.BarrelRotation)) <= BeamHalf;
        }
    }
}
