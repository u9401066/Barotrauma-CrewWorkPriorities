using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>The turret watch while under way.</summary>
    internal static partial class Gunnery
    {
        private static void UpdateWatch(Submarine mainSub, OrderPrefab prefab, double now)
        {
            Tally(now);
            string off = WorldState.Docked ? "停靠中" : WorldState.AtOutpost ? "在前哨站" : guns.Count == 0 ? "船上沒有可操作的砲塔" : null;
            if (off != null || WorldState.UndockedFor < UndockDelay)
            {
                PublishWatch(false);
                Release(off ?? "剛離港");
                return;
            }
            // A bot the player ordered to a turret already keeps watch.
            var ordered = OrderedGunner();
            if (ordered != null)
            {
                PublishWatch(false);
                Release($"{ordered.Name} 奉命操砲");
                return;
            }
            // 2.21.0: the watch on the work board (computed and logged; with the Watch kind on its watcher holds the lease).
            PublishWatch(true);
            if (watcher != null && !WorldState.IsAvailable(watcher)) { Release($"{watcher.Name} 無法行動"); }
            if (watcher != null && !Config.IsManagedBot(watcher)) { Release($"{watcher.Name} 不再由本模組管理"); }
            if (watcher != null && WorldState.IsCaregiver(watcher) && SeriousPatient()) { Release($"{watcher.Name} 是醫官，有傷患要看"); }
            if (watcher != null && (Casualty.IsWounded(watcher) || Triage.OffDuty(watcher))) { Release($"{watcher.Name} 傷勢嚴重（{Triage.SignsText(watcher) ?? "重傷"}），先去治療"); }
            if (watcher != null)
            {
                // 2.20.7: a contact never stands the seated watcher up (Reinforce); the old relief only with plan="false".
                bool handed = FollowIncoming(prefab, now) || (Settings.Plan ? Reinforce(mainSub, prefab, now) : ContactRelief(mainSub, prefab, now));
                if (!handed) { Maintain(mainSub, prefab, now); }
                return;
            }
            // In combat the profiles man the turrets; the watch only fills in when nobody does.
            if (WorldState.InCombat && guns.Any(g => g.Gunner != null)) { return; }
            // A contact out there: the best free gunner; otherwise whoever's turn it is (a busy bot rather than nobody).
            var (bot, gun) = Alarm && posts.Count == 0 ? BestGunner(mainSub, now, exclude: null) : (null, null);
            if (bot == null) { (bot, gun) = PickHand(mainSub, now, exclude: null, anyBusy: true); }
            if (bot == null)
            {
                Note("[CWP] 砲塔值班：目前沒有可以站崗的 bot（都有玩家指令、無法行動或沒有可用砲塔）", Color.Orange);
                return;
            }
            // 2.21.0 with the Watch kind on: the lease is asked for first, so a bot the board refuses never gets the task (nor
            // says it goes) only to be taken off it again; it isn't picked for a while and the next update picks another.
            BoardLease asked = null;
            if (WatchOn)
            {
                asked = AskWatch(mainSub, bot, gun, null, now, out string why);
                if (asked == null && why != null) { return; }
            }
            if (!Assign(bot, gun, prefab, now)) { Drop(ref asked, LeaseEnd.Released, "到不了砲塔"); }
            else
            {
                if (asked != null)
                {
                    watchLease = asked;
                    BindTo(asked, watch);
                }
                string toward = Settings.Plan && lead != null ? $"（{(CoversLead(gun, Walk(bot, gun)) ? "射界對得到" : "射界對不到")} {LeadText(mainSub)}）"
                    : gun.Facing >= MinFacing ? $"（{Toward(gun, mainSub)}）" : "";
                Log($"[CWP] 砲塔值班：{bot.Name}（武器 {bot.GetSkillLevel(WeaponsSkill):0}）→ {gun.Name}{toward}", Color.LightBlue);
                Speech.Say(bot, Talk.Chatter, Topic.Gunnery, $"我去{gun.Name}值班{toward}。", "cwpwatch", 300f);
            }
        }

        private static void Maintain(Submarine mainSub, OrderPrefab prefab, double now)
        {
            var manager = ManagerOf(watcher);
            var gun = GunOf(watch);
            if (manager == null) { return; }
            // The watch fell through (unreachable, abandoned): skip that turret for a while and set it up again.
            if (watch == null || watch.Abandon || !manager.Objectives.Contains(watch))
            {
                if (gun != null) { failed[gun.Item] = now + FailCooldown; }
                string why = gun == null ? "到不了砲塔" : LostReason(gun, watcher);
                Log($"[CWP] 砲塔值班：{watcher.Name} @ {gun?.Name ?? "砲塔"} 值不了班（{why}），重新安排", Color.LightBlue);
                // Off watch like any other end: when it came off counts for the roster, the turret's marks are cleared.
                Release(null);
                return;
            }
            // 2.20.7: the turret by the lead threat's bearing, then the way ahead when nothing is known out there.
            if (Settings.Plan ? SteerWatch(mainSub, prefab, now) || LookAhead(mainSub, prefab, now) : OldSteer(mainSub, prefab, now, gun)) { return; }

            var current = manager.CurrentObjective;
            if (current == watch)
            {
                awaySince = double.NaN;
                Rotate(mainSub, prefab, now);
                return;
            }
            // In combat the profiles and the gunner placement decide; a crisis needs every hand.
            if (WorldState.InCombat || DamageControl.Level >= 2) { return; }
            if (double.IsNaN(awaySince))
            {
                awaySince = now;
                return;
            }
            // 2.21.0: with the watch on the work board its lease's park (20 s away while someone could stand in) hands it
            // over (WatchParked, Gunnery.Board.cs); this away clock only runs without a lease (2.20.7).
            if (WatchOn && Live(watchLease)) { return; }
            // R20 hold: the watcher's absence before a stand-in
            if (now - awaySince < HandoverDelay) { return; }
            // A stand-in (代班) by the roster; with a contact out there the best free gunner (else the contact rule
            // would replace a weak stand-in at the next update).
            StandIn(mainSub, prefab, now, keepSeat: false, Executor.Trips.Describe(current));
        }

        /// <summary>
        /// The 2.20.6 steering (plan="false"): another turret when the watch's is taken or dry, the turret facing the known
        /// hostiles most by score, the way ahead. True: moved, nothing else this update.
        /// </summary>
        private static bool OldSteer(Submarine mainSub, OrderPrefab prefab, double now, Gun gun)
        {
            // Someone else took the turret (a player at the periscope, a better gunner), or it ran dry: watch from a free one nearby.
            bool dry = gun != null && TurretAmmo.IsDry(gun.Item);
            if (gun != null && (dry || gun.Busy || (gun.Gunner != null && gun.Gunner != watcher)))
            {
                var other = PickGun(watcher, now, exclude: gun);
                if (other != null && Retarget(watcher, watch, other, prefab))
                {
                    Log($"[CWP] 砲塔值班：{gun.Name} {(dry ? "沒彈藥了" : "有人使用")}，{watcher.Name} 改到 {other.Name}", Color.LightBlue);
                }
                return true;
            }
            // Peace: the crew knows where hostiles are -> the watch moves to the turret facing them.
            if (!WorldState.InCombat && gun != null && Facing(watcher, gun, now) is Gun better)
            {
                lastMove[watcher] = now;
                if (Retarget(watcher, watch, better, prefab))
                {
                    Log($"[CWP] 砲塔值班：{Toward(better, mainSub)} → {watcher.Name} 從 {gun.Name} 改到 {better.Name}", Color.LightBlue);
                    return true;
                }
            }
            // Peace, nothing known out there, underway: watch the way ahead (that's where new trouble comes from).
            if (!WorldState.InCombat && gun != null && Ahead(watcher, gun, mainSub, now) is Gun ahead)
            {
                headingMoveAt = now;
                if (Retarget(watcher, watch, ahead, prefab))
                {
                    Log($"[CWP] 砲塔值班：船往{Bearing(mainSub.Velocity)}開、沒有敵蹤 → {watcher.Name} 從 {gun.Name} 改到 {ahead.Name}（看前方）", Color.LightBlue);
                    return true;
                }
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
        /// The usable turret nobody else is on (not <paramref name="other"/>): 2.20.7 first one that covers the lead threat
        /// by the time the bot gets there; then facing known hostiles the most, else covering the way ahead, else the closest.
        /// </summary>
        private static Gun PickGun(Character bot, double now, Gun exclude, Gun other = null) =>
            guns.Where(g => g != exclude && g != other && !g.Busy && (g.Gunner == null || g.Gunner == bot) && Usable(g, bot, now))
                .OrderByDescending(g => Settings.Plan && CoversLead(g, Walk(bot, g)))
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
        /// move for a threat for SwapHold).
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
