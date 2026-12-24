using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The watch's sector and its second gunner (2.20.7). The watch turns by the lead threat's bearing at once (stay while
    /// its turret covers it, else the closest free one that does, with a hold), not by a distance score. On a contact a
    /// seated watcher is never stood up: if its turret covers the threat it stays and a better gunner takes a second
    /// turret that covers it; if not, the watch changes sector, or the better gunner, being closer, takes over while the
    /// old watcher keeps its seat until the new one has sat down. Battle stations take them over as posts (<see cref="StandTo"/>)
    /// and give the watch back when they stand down.
    /// </summary>
    internal static partial class Gunnery
    {
        /// <summary>The second gunner keeps its turret this long after the last known contact.</summary>
        private const double MateLinger = 30.0;

        /// <summary>
        /// When the watch is expected at the turret of its last sector change (the order plus the walk: the sectorhold
        /// counts from there, a hold shorter than the walk turned it round in the corridor), and for how many updates its
        /// turret hasn't covered the lead.
        /// </summary>
        private static ref double sectorMoveAt => ref Mine.sectorMoveAt;
        private static ref int sectorOut => ref Mine.sectorOut;
        /// <summary>When the watch last moved to look ahead (its own clock: it never blocks a move for a threat).</summary>
        private static ref double headingMoveAt => ref Mine.headingMoveAt;
        /// <summary>The second gunner on a contact, its turret task (at the watch's priority), its own sector clock (arrival, as for the watch) and since when it has been working at something else (NaN: at its turret).</summary>
        private static ref Character mate => ref Mine.mate;
        private static ref AIObjectiveOperateItem mateWatch => ref Mine.mateWatch;
        private static ref double mateMoveAt => ref Mine.mateMoveAt;
        private static ref int mateOut => ref Mine.mateOut;
        private static ref double mateAway => ref Mine.mateAway;
        /// <summary>
        /// 2.22.8 K5 (FIXPLAN-1218 8C-8, &lt;CombatFixes gunnergrace&gt;): seconds after a second gunner came off before another
        /// is picked, unless it came off for a hard reason (<see cref="mateEndFree"/>); 12-18 picked 9 in 16 s.
        /// </summary>
        private const double MateGrace = 10.0;
        /// <summary>8C-8: when the last second gunner came off, and whether a new one may start at once (down, ordered, a player took the seat).</summary>
        private static ref double mateEndAt => ref Mine.mateEndAt;
        private static ref bool mateEndFree => ref Mine.mateEndFree;
        /// <summary>8C-8: second gunners picked this round (the round line and the live check read it).</summary>
        internal static int MatePicks { get => Mine.MatePicks; private set => Mine.MatePicks = value; }
        /// <summary>8C-8: waits the grace held a new pick back this round, once per wait (review combat-5).</summary>
        internal static int MateHeld { get => Mine.MateHeld; private set => Mine.MateHeld = value; }
        /// <summary>8C-8: the mate end the last held wait was counted for.</summary>
        private static ref double mateHeldFor => ref Mine.mateHeldFor;
        /// <summary>B3 (2.26.0): a hand the board refused as second gunner of a turret, until when that pair isn't asked again (its own list: a post at the same turret stays open to him).</summary>
        private static Dictionary<(Character Bot, Item Gun), double> mateRefused => Mine.mateRefused;
        /// <summary>8C-8: when the last second gunner was picked.</summary>
        private static ref double lastMatePick => ref Mine.lastMatePick;
        /// <summary>8C-8 (review combat-6): picks within 10 s of the previous one after a soft end (self-check 戰鬥協助 (a); 0: the rule held).</summary>
        internal static int MateTooSoon { get => Mine.MateTooSoon; private set => Mine.MateTooSoon = value; }
        /// <summary>8C-8: the shortest time between two second-gunner picks this round (s; +∞ under two picks).</summary>
        internal static double MateShortest { get => Mine.MateShortest; private set => Mine.MateShortest = value; }
        /// <summary>The watcher battle stations took over as a post, and its shift so far (it gets the watch back).</summary>
        private static ref Character stoodDown => ref Mine.stoodDown;
        private static ref double stoodStint => ref Mine.stoodStint;

        /// <summary>The guns as the sector rule sees them for <paramref name="bot"/>: free (not the other watch gunner's), covering the lead after the walk, the walk.</summary>
        private static List<SectorGun> SectorView(Character bot, double now, Gun other)
        {
            var view = new List<SectorGun>(guns.Count);
            foreach (var g in guns)
            {
                bool free = g != other && g != incomingGun && !g.Busy && (g.Gunner == null || g.Gunner == bot) && Usable(g, bot, now);
                float walk = Walk(bot, g);
                view.Add(new SectorGun(free, CoversLead(g, walk), walk));
            }
            return view;
        }

        /// <summary>
        /// The watch's turret for this update (2.20.7): its own gone (taken, dry, given up on) → another; a lead threat
        /// its turret doesn't cover → the closest free one that does (<see cref="WatchSector"/>). True: moved.
        /// </summary>
        private static bool SteerWatch(Submarine mainSub, OrderPrefab prefab, double now)
        {
            var gun = GunOf(watch);
            int cur = gun == null ? -1 : guns.IndexOf(gun);
            var view = SectorView(watcher, now, GunOf(mateWatch));
            bool known = lead != null;
            Share(view, cur, gun, mate, GunOf(mateWatch));
            sectorOut = known && cur >= 0 && !view[cur].Covers ? sectorOut + 1 : 0;
            bool lost = cur < 0 || !view[cur].Free;
            int to = lost && !known ? IndexOf(PickGun(watcher, now, exclude: gun, other: GunOf(mateWatch)))
                : WatchSector(view, cur, known, now - sectorMoveAt, sectorOut, Settings.SectorHold);
            if (to < 0 || to == cur) { return false; }
            var target = guns[to];
            if (!Move(watcher, watch, target, prefab, now)) { return false; }
            if (lost)
            {
                bool dry = gun != null && TurretAmmo.IsDry(gun.Item);
                Log($"[CWP] 砲塔值班：{gun?.Name ?? "砲塔"} {(dry ? "沒彈藥了" : "有人使用或不能用")}，{watcher.Name} 改到 {target.Name}" +
                    (known ? $"（{(view[to].Covers ? "射界對得到" : "射界對不到")} {LeadText(mainSub)}）" : ""), Color.LightBlue);
                return true;
            }
            sectorMoveAt = now + view[to].Walk;
            sectorOut = 0;
            Log($"[CWP 射界] 值班轉向 {target.Name}：{LeadText(mainSub)}｜{watcher.Name} 從 {gun.Name}（射界對不到）走過去約 {view[to].Walk:0} 秒", Color.LightBlue);
            return true;
        }

        private static int IndexOf(Gun g) => g == null ? -1 : guns.IndexOf(g);

        /// <summary>
        /// The other watch gunner's turret covers the lead threat and this one's still aims at some known hostile: this one
        /// counts as covering too (two gunners split two threats instead of both chasing the lead to one side).
        /// </summary>
        private static void Share(List<SectorGun> view, int cur, Gun own, Character partner, Gun theirs)
        {
            if (lead == null || cur < 0 || view[cur].Covers || partner == null || theirs == null || !Aims(own)) { return; }
            if (CoversLead(theirs, Walk(partner, theirs))) { view[cur] = new SectorGun(view[cur].Free, true, view[cur].Walk); }
        }

        /// <summary>
        /// A contact and a better free gunner (by swapskill): never stands the seated watcher up. Its turret covers the
        /// threat → the better one takes a second turret that does. It doesn't → the better one takes over only if it gets
        /// to a covering turret sooner (by more than the switch cost), the old watcher seated until then; else the watch
        /// changes sector itself. True: a handover was started (nothing else for the watch this update).
        /// </summary>
        private static bool Reinforce(Submarine mainSub, OrderPrefab prefab, double now)
        {
            KeepMate(mainSub, prefab, now);
            if (!FreshLead || WorldState.InCombat || incoming != null || mate != null || watch == null) { return false; }
            var (bot, _) = BestGunner(mainSub, now, watcher);
            if (bot == null) { return false; }
            float mine = watcher.GetSkillLevel(WeaponsSkill), best = bot.GetSkillLevel(WeaponsSkill);
            if (!BetterGunnerTakes(true, mine, best, Settings.SwapSkill)) { return false; }
            var own = GunOf(watch);
            if (own != null && CoversLead(own, Walk(watcher, own)))
            {
                // 2.22.9 K3 (D1): the second gunner is a Gun seat: none with the Gun kind off.
                if (!Settings.Second || !GunOn) { return false; }
                var second = Covering(bot, now, own);
                if (second == null)
                {
                    Note($"[CWP 射界] 敵蹤：{watcher.Name} 在 {own.Name} 射界對得到 {LeadText(mainSub)}；沒有第二座對得到的空砲塔給 {bot.Name}", Color.LightBlue);
                    return false;
                }
                if (!WorthMate(second) || MateResting(bot, now) || (mateRefused.TryGetValue((bot, second.Item), out double until) && now < until)) { return false; }
                StartMate(bot, second, prefab, now, $"{watcher.Name} 留在 {own.Name}（射界對得到）");
                return false;
            }
            var target = Covering(watcher, now, GunOf(mateWatch));
            if (target == null || Walk(bot, target) + Settings.SwitchCost >= Walk(watcher, target)) { return false; }
            // 2.26.0: the board first, then the task and the sentence, as for the second gunner (StartMate).
            var lease = AskNextWatch(bot, target, null, now, out string refusal);
            if (lease == null && refusal != null)
            {
                Journal.Note(Journal.Handover, $"值班：{bot.Name} 沒接（{refusal}），{watcher.Name} 繼續值班");
                return false;
            }
            var old = watcher;
            var gun = HandOver(bot, prefab, now, keepSeat: true, to: target);
            if (gun == null) { Drop(ref lease, LeaseEnd.Released, "到不了砲塔"); return false; }
            incomingLease = lease;
            BindTo(lease, incomingWatch);
            Log($"[CWP 射界] 值班交接：敵蹤（{LeadText(mainSub)}）→ {bot.Name}（武器 {best:0}）去 {gun.Name}，" +
                $"{old.Name}（武器 {mine:0}）在 {own?.Name ?? "砲塔"} 等他坐好再下來", Color.LightBlue);
            Speech.Say(bot, Talk.Report, Topic.Gunnery, $"有敵蹤，我去{gun.Name}！", "cwpwatchcontact", 30f, fresh: true);
            return incoming != null;
        }

        /// <summary>The free turret (not <paramref name="other"/>) closest to <paramref name="bot"/> that covers the lead after its walk.</summary>
        private static Gun Covering(Character bot, double now, Gun other)
        {
            var view = SectorView(bot, now, other);
            int i = -1;
            for (int k = 0; k < view.Count; k++)
            {
                if (view[k].Free && view[k].Covers && guns[k] != GunOf(watch) && (i < 0 || view[k].Walk < view[i].Walk)) { i = k; }
            }
            return i < 0 ? null : guns[i];
        }

        /// <summary>
        /// 8C-8: the last second gunner came off less than <see cref="MateGrace"/> seconds ago for a soft reason (a lease ask
        /// refused, the contact gone, other work): no new one yet (said once per wait). Off → never.
        /// </summary>
        private static bool MateResting(Character bot, double now)
        {
            if (!Fixes.CombatGunnerGrace.On || mateEndFree || now - mateEndAt >= MateGrace) { return false; }
            if (mateHeldFor != mateEndAt)
            {
                mateHeldFor = mateEndAt;
                MateHeld++;
            }
            Note($"[CWP 射界] 第二砲手剛下來（未滿 {MateGrace:0} 秒）→ 先不換 {bot.Name} 上去（gunnergrace）", Color.LightBlue);
            return true;
        }

        /// <summary>B5 (2.26.0): seconds until the lead threat reaches the hull within which it is worth a second gunner (a guess: one that isn't closing in counts at 1 m/s).</summary>
        private const float MateArrival = 45f;

        /// <summary>
        /// B5: a second gunner is called for a lead threat that comes in, or that this turret can hit already. On 12-23 two were
        /// taken off their work for creatures that swam away, at 162 and 113 m.
        /// </summary>
        private static bool WorthMate(Gun gun) =>
            leadArrival <= MateArrival || Vector2.Distance(leadPos, gun.Item.WorldPosition) <= Math.Max(gun.Turret.AIRange, 1000f) * ThreatReach;

        /// <summary>
        /// The second gunner: the board is asked before anybody is told, as for a post (<see cref="Seat"/>). Refused: no task, no
        /// sentence, no grace, one journal line, and the pair isn't asked for <see cref="MateGrace"/> seconds (on 12-23 two said
        /// "I'm on my way" in the instant they were refused). No answer (the board failed): seated without a lease.
        /// </summary>
        private static void StartMate(Character bot, Gun gun, OrderPrefab prefab, double now, string why)
        {
            var offer = OfferFor(gun, 1, WatchValue(gun));
            Publish(offer);
            var lease = Ask(WorkKind.Gun, bot, offer, GunNeed(SiteOf(gun)), $"第二砲手：{gun.Name}", null, draft: false, out string refusal);
            if (lease == null && refusal != null)
            {
                if (mateRefused.Count > 32) { mateRefused.Clear(); }
                mateRefused[(bot, gun.Item)] = now + MateGrace;
                Resolve(GunKey(gun, 1), "座位空了");
                Journal.Note(Journal.Handover, $"砲位 {gun.Name}：{bot.Name} 沒接第二砲手（{refusal}）");
                return;
            }
            var manager = ManagerOf(bot);
            if (manager == null || Create(bot, manager, gun, prefab) is not AIObjectiveOperateItem created)
            {
                failed[gun.Item] = now + FailCooldown;
                Drop(ref lease, LeaseEnd.Released, "到不了砲塔");
                return;
            }
            mateLease = lease;
            BindTo(lease, created);
            DropTurretTasks(bot, manager, created);
            MatePicks++;
            double since = now - lastMatePick;
            if (since < MateShortest) { MateShortest = since; }
            if (Fixes.CombatGunnerGrace.On && since < MateGrace && !mateEndFree) { MateTooSoon++; }
            lastMatePick = now;
            mate = bot;
            mateWatch = created;
            mateMoveAt = now + Walk(bot, gun);
            mateOut = 0;
            mateAway = double.NaN;
            gun.Gunner = bot;
            gun.Objective = created;
            Drafted(bot, now);
            Log($"[CWP 射界] 敵蹤：{why}，第二砲手 {bot.Name}（武器 {bot.GetSkillLevel(WeaponsSkill):0}）去 {gun.Name}｜{LeadText(Submarine.MainSub)}", Color.LightBlue);
            Speech.Say(bot, Talk.Report, Topic.Gunnery, $"有敵蹤，我去{gun.Name}幫忙！", "cwpwatchcontact", 30f, fresh: true);
        }

        /// <summary>
        /// The second gunner: off when it can't stay, the contact is gone a while, or other work (the helm, a repair) has
        /// kept it from its turret for <see cref="HandoverDelay"/> seconds (it held that turret and the second-gunner slot
        /// meanwhile; a turret task vanilla zeroed then puts that turret on cooldown); otherwise it follows the threat like the watch.
        /// </summary>
        private static void KeepMate(Submarine mainSub, OrderPrefab prefab, double now)
        {
            if (mate == null) { return; }
            // 2.22.9 K3 (D1): the Gun kind off (or struck out): the second gunner's seat is vanilla's.
            if (!GunOn)
            {
                ReleaseMate("砲位交給原版（工作板的砲位沒開）");
                return;
            }
            var manager = ManagerOf(mate);
            var current = manager?.CurrentObjective;
            if (current == null || current == mateWatch) { mateAway = double.NaN; }
            else if (double.IsNaN(mateAway)) { mateAway = now; }
            string why = manager == null || !WorldState.IsAvailable(mate) || !Config.IsManagedBot(mate) ? "無法行動"
                : Escort.HasActiveOrders(manager) ? "收到玩家指令"
                : Casualty.IsWounded(mate) || Triage.OffDuty(mate) ? "傷勢嚴重，先去治療"
                : WorldState.IsCaregiver(mate) && SeriousPatient() ? "有傷患要醫官看"
                : mateWatch == null || mateWatch.Abandon || !manager.Objectives.Contains(mateWatch) ? "到不了砲塔"
                : now - lastLead > MateLinger ? $"{MateLinger:0} 秒沒有敵蹤"
                // 2.22.8 K5 (8C-8, gunnergrace): NaN means at its turret (set above); a NaN compare is false, so the chain
                // fell through to 「被叫去做別的（operateweapons）」 and released a seated mate at every update (12-18 r1).
                : (Fixes.CombatGunnerGrace.On && double.IsNaN(mateAway)) || now - mateAway < HandoverDelay ? null
                // Vanilla zeroes the turret task when its room is unsafe (fire, water, no air) or the turret is ignored or
                // claimed by ballast flora: the turret goes on cooldown so the next draft doesn't send it straight back.
                : mateWatch.Priority <= 0f ? "砲塔暫時不能用（起火、進水或缺氧）"
                : $"被叫去做別的（{Executor.Trips.Describe(current)}）";
            if (why != null)
            {
                bool blocked = why == "到不了砲塔" || why.StartsWith("砲塔暫時不能用", StringComparison.Ordinal);
                if (blocked && GunOf(mateWatch) is Gun lost) { failed[lost.Item] = now + FailCooldown; }
                ReleaseMate(why);
                return;
            }
            var gun = GunOf(mateWatch);
            int cur = IndexOf(gun);
            var view = SectorView(mate, now, GunOf(watch));
            Share(view, cur, gun, watcher, GunOf(watch));
            mateOut = lead != null && cur >= 0 && !view[cur].Covers ? mateOut + 1 : 0;
            int to = WatchSector(view, cur, lead != null, now - mateMoveAt, mateOut, Settings.SectorHold);
            if (to < 0 || to == cur || !Move(mate, mateWatch, guns[to], prefab, now)) { return; }
            mateMoveAt = now + view[to].Walk;
            mateOut = 0;
            Log($"[CWP 射界] 第二砲手轉向 {guns[to].Name}：{LeadText(mainSub)}｜{mate.Name} 從 {gun?.Name ?? "砲塔"} 過去", Color.LightBlue);
        }

        /// <summary>
        /// 8C-8: a release after which the next second gunner may start at once: it can't act or is hurt, a player ordered it,
        /// a player took the seat, a patient needs the medic, or the turret is lost (not a refused ask, a lapsed lease or other work).
        /// </summary>
        private static bool HardRelease(string reason) =>
            reason == "無法行動" || reason == "收到玩家指令" || reason == "有傷患要醫官看" || reason == "到不了砲塔" ||
            reason.StartsWith("傷勢嚴重", StringComparison.Ordinal) || reason.StartsWith("玩家在用", StringComparison.Ordinal) ||
            reason.StartsWith("砲塔暫時不能用", StringComparison.Ordinal);

        /// <summary>The second gunner lost its seat: the board ended or refused its lease, or the turret can't be reached or used.</summary>
        private static bool SeatLost(string reason) =>
            reason == "租約結束" || reason == "到不了砲塔" || reason.StartsWith("沒接", StringComparison.Ordinal) || reason.StartsWith("砲塔暫時不能用", StringComparison.Ordinal);

        /// <summary>The second gunner comes off (in peace its turret task goes, so other work can have it at once).</summary>
        private static void ReleaseMate(string reason)
        {
            if (mate == null) { return; }
            Drop(ref mateLease, LeaseEnd.Released, reason ?? "第二砲手下來");
            var gun = GunOf(mateWatch);
            if (mateWatch != null && !WorldState.InCombat) { ManagerOf(mate)?.Objectives.Remove(mateWatch); }
            if (gun != null && gun.Gunner == mate)
            {
                gun.Gunner = null;
                gun.Objective = null;
            }
            if (reason != null)
            {
                string line = $"[CWP 射界] 第二砲手 {mate.Name} 從 {gun?.Name ?? "砲塔"} 下來（{reason}）";
                // 8C-8: a seat lost, or not granted, is a problem; a contact gone or other work is an ordinary end.
                if (Fixes.CombatGunnerGrace.On && SeatLost(reason)) { CrewWorkPriorities.Log.Problem(LogArea.Combat, line, Color.Orange); }
                else { Log(line, Color.LightGreen); }
            }
            mateEndAt = GameClock.Now;
            mateEndFree = reason == null || HardRelease(reason);
            mate = null;
            mateWatch = null;
            mateAway = double.NaN;
        }

        /// <summary>
        /// Battle stations go up: the watcher, the next watcher on its way and the second gunner keep their turrets as
        /// posts (no walk, no new pick); the watch itself pauses until the stations stand down.
        /// </summary>
        private static void StandTo(double now)
        {
            var turned = new List<string>();
            void Keep(Character bot, AIObjectiveOperateItem objective, Gun gun)
            {
                if (bot == null || objective == null || gun == null || posts.ContainsKey(bot)) { return; }
                if (ManagerOf(bot) is not AIObjectiveManager m || !m.Objectives.Contains(objective) || objective.Abandon) { return; }
                posts[bot] = new Post { Gun = gun, Objective = objective };
                postObjectives.Add(objective);
                turned.Add($"{bot.Name}@{gun.Name}");
            }
            if (watcher != null)
            {
                stoodDown = watcher;
                stoodStint = stint;
            }
            Keep(watcher, watch, GunOf(watch));
            Keep(incoming, incomingWatch, incomingGun);
            Keep(mate, mateWatch, GunOf(mateWatch));
            if (watcher == null && incoming == null && mate == null) { return; }
            EndHandover();
            // 2.21.0: the second gunner's seat lease (Gun sub 1) goes now, as ReturnToWatch drops a post's: left live, it would
            // be the "current" lease that refuses the post's own Gun lease ("剛接手") and pulls the seated gunner off its turret.
            Drop(ref mateLease, LeaseEnd.Released, "轉為戰鬥崗位");
            mate = null;
            mateWatch = null;
            watcher = null;
            watch = null;
            awaySince = double.NaN;
            lastNote = null;
            if (turned.Count > 0) { Log($"[CWP 射界] 戰鬥崗位：值班的人留在原來的砲塔，轉為崗位（{string.Join("、", turned)}）", Color.LightBlue); }
        }

        /// <summary>Battle stations stand down: the watcher they took over gets the watch back where it sits (its shift goes on).</summary>
        private static void ReturnToWatch()
        {
            var bot = stoodDown;
            stoodDown = null;
            if (bot == null || !WatchKept || watcher != null || !posts.TryGetValue(bot, out var post)) { return; }
            if (ManagerOf(bot) is not AIObjectiveManager m || !m.Objectives.Contains(post.Objective) || post.Objective.Abandon) { return; }
            posts.Remove(bot);
            postObjectives.Remove(post.Objective);
            // 2.21.0: the seat's Gun lease goes, its Watch lease is asked for after the update (SyncLeases), bound to the same task.
            Drop(ref post.Lease, LeaseEnd.Released, "崗位轉回值班");
            watcher = bot;
            watch = post.Objective;
            stint = stoodStint;
            awaySince = double.NaN;
            lastNote = null;
            Log($"[CWP 射界] 戰鬥崗位解除：{bot.Name} 留在 {post.Gun.Name} 繼續值班", Color.LightGreen);
        }
    }
}
