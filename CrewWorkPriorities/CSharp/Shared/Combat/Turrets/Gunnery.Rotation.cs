using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The watch as a rotation (輪值): the bot with the least watch time this round for its profile's share takes the next
    /// shift and stands in when the watcher is called away, and a contact or a fight brings the best gunner at once.
    /// The old skill pick sat the security officer at the turret for the whole voyage: the assistants never stood a
    /// turn and the one bot that should keep the weapons and the ammunition never did, because a gunner is never asked.
    /// </summary>
    internal static partial class Gunnery
    {
        /// <summary>Whoever takes the watch keeps it at least this long, so a shift setting below it is raised to it.</summary>
        internal const double MinOnWatch = 60.0;
        /// <summary>No shift change before it has been quiet this long: a monster circling in and out of view must not start a handover each time.</summary>
        internal const double QuietBeforeChange = 60.0;
        /// <summary>A shift change that found nobody free is tried again after this long instead of every update.</summary>
        internal const double ChangeRetry = 30.0;
        /// <summary>Weighted watch times this close count as level, so the bot off watch longest and then the nearest decide.</summary>
        internal const double LevelTime = 1.0;
        /// <summary>Longer gaps between two updates (a paused game) are not counted as time on watch.</summary>
        private const double MaxTally = 5.0;

        /// <summary>One bot the watch could pass to, reduced to what the rotation rule looks at.</summary>
        internal readonly struct WatchHand
        {
            /// <summary>The profile's share of the watch (watch="1"); 0 stands only when nobody with a share can.</summary>
            public readonly float Share;
            /// <summary>Seconds on watch this round.</summary>
            public readonly double Stood;
            /// <summary>Seconds since it last came off watch; infinity when it never stood one.</summary>
            public readonly double OffFor;
            /// <summary>How far it is to the turret it would take (the tie-break after the time off).</summary>
            public readonly float Distance;
            /// <summary>On work at or above the watch's priority: skipped at this change, asked again at the next.</summary>
            public readonly bool Busy;

            /// <summary>Builds the rule's view of one bot.</summary>
            public WatchHand(float share, double stood, double offFor, float distance, bool busy)
            {
                Share = share;
                Stood = stood;
                OffFor = offFor;
                Distance = distance;
                Busy = busy;
            }

            /// <summary>The same bot taken as free: the first watch of a voyage goes to a busy bot rather than to nobody.</summary>
            public WatchHand AsFree() => new WatchHand(Share, Stood, OffFor, Distance, false);
        }

        /// <summary>Seconds each bot has stood watch this round; every bot ever eligible is listed (the roster).</summary>
        private static readonly Dictionary<Character, double> stood = new Dictionary<Character, double>();
        /// <summary>When each bot last came off watch.</summary>
        private static readonly Dictionary<Character, double> offAt = new Dictionary<Character, double>();
        /// <summary>Seconds the current watcher has stood since it took the watch (its shift so far).</summary>
        private static double stint;
        private static double lastTally = double.NaN;
        /// <summary>Last time it was not quiet (a contact, a fight, a crisis, boarders).</summary>
        private static double lastAlarm = double.NegativeInfinity;
        private static double lastChangeTry = double.NegativeInfinity;
        /// <summary>The watcher's shift time at the last "nobody can take over" line (NaN: not said this shift).</summary>
        private static double stayNoted = double.NaN;

        private static void ResetRotation()
        {
            stood.Clear();
            offAt.Clear();
            stint = 0.0;
            lastTally = double.NaN;
            lastAlarm = double.NegativeInfinity;
            lastChangeTry = double.NegativeInfinity;
            stayNoted = double.NaN;
        }

        /// <summary>
        /// Who takes the watch next: of the free hands with a share, the least watch time divided by the share; level ones
        /// by the longest off watch, then the nearest. A zero share only when no free hand has one. -1: nobody (the
        /// watcher stays). Checked by cwp:selftest.
        /// </summary>
        internal static int NextOnWatch(IReadOnlyList<WatchHand> hands)
        {
            bool shared = hands.Any(h => !h.Busy && h.Share > 0f);
            int best = -1;
            for (int i = 0; i < hands.Count; i++)
            {
                var h = hands[i];
                if (h.Busy || (shared && h.Share <= 0f)) { continue; }
                if (best < 0 || Before(h, hands[best])) { best = i; }
            }
            return best;
        }

        private static double Weighted(WatchHand h) => h.Share > 0f ? h.Stood / h.Share : h.Stood;

        private static bool Before(WatchHand a, WatchHand b)
        {
            double wa = Weighted(a), wb = Weighted(b);
            if (Math.Abs(wa - wb) > LevelTime) { return wa < wb; }
            if (a.OffFor != b.OffFor) { return a.OffFor > b.OffFor; }
            return a.Distance < b.Distance;
        }

        /// <summary>
        /// The shift is up and the watch may pass now: rotation on, at least the shift (and never under MinOnWatch) stood,
        /// quiet for QuietBeforeChange, and the last attempt ChangeRetry ago. Checked by cwp:selftest.
        /// </summary>
        internal static bool ShiftDue(double stint, double shift, double quietFor, double sinceTry) =>
            shift > 0.0 && stint >= Math.Max(shift, MinOnWatch) && quietFor >= QuietBeforeChange && sinceTry >= ChangeRetry;

        /// <summary>
        /// What a shift counts on the roster when a stand-in had to take over: the whole shift (<paramref name="shift"/>),
        /// or what was stood if that is more. Counting only the time at the turret kept the bot called away most (the
        /// engineer: reactor and electrical work outrank the watch) at the head of the roster, so every second shift
        /// ended in a gap. Checked by cwp:selftest.
        /// </summary>
        internal static double ChargedShift(double stint, double shift) => Math.Max(stint, shift);

        /// <summary>
        /// The pick by skill (shift="0", as before the rotation): weapons skill, 15 for gunnery in the profile, minus a
        /// point per metre to the turret (at most 25) and 30 for a busy bot. Checked by cwp:selftest.
        /// </summary>
        internal static float SkillScore(float skill, bool gunnery, float distance, bool busy) =>
            skill + (gunnery ? 15f : 0f) - Math.Min(distance / 100f, 25f) - (busy ? 30f : 0f);

        /// <summary>
        /// A contact or a fight needs the best gunner, not whoever's turn it is: a free crewmate better by at least the
        /// margin (swapskill) takes over. Skill only goes up this way, so it can't flip back. Checked by cwp:selftest.
        /// </summary>
        internal static bool BetterGunnerTakes(bool alarm, float watcherSkill, float bestSkill, float margin) =>
            alarm && bestSkill > watcherSkill && bestSkill - watcherSkill >= margin;

        /// <summary>
        /// A fight, a boss, or a known hostile (2.20.7: any known contact, the lead threat; plan="false": one in a turret's
        /// arc scoring MinFacing): the watch is for real now. 2.21.1 (6b): the lead seen within the contact memory
        /// (FreshLead); a tracked one out of sight only turns the watch toward it.
        /// </summary>
        private static bool Alarm => WorldState.InCombat || BossActive || (Settings.Plan ? FreshLead : guns.Any(g => g.Facing >= MinFacing));

        /// <summary>
        /// The watch may rotate: no boss and no gun facing a contact (Gunnery's own terms of <see cref="Alarm"/>), and the ship
        /// gate <see cref="ShipGate.GunRotation"/> (2.22.10, §3.6, D-10.6: no combat flag, damage control below level 2, not
        /// boarded, the old private Quiet's ship part, read from ShipMode once a second; A-10.2).
        /// </summary>
        private static bool Settled => !BossActive && !(Settings.Plan ? FreshLead : guns.Any(g => g.Facing >= MinFacing)) && ShipMode.Gate(ShipGate.GunRotation);

        /// <summary>Counts the time the watcher spends on the watch (not while called away) and when it was last not quiet.</summary>
        private static void Tally(double now)
        {
            double dt = double.IsNaN(lastTally) ? 0.0 : now - lastTally;
            lastTally = now;
            if (!Settled) { lastAlarm = now; }
            if (watcher == null || dt <= 0.0 || dt > MaxTally || ManagerOf(watcher)?.CurrentObjective != watch) { return; }
            stood[watcher] = (stood.TryGetValue(watcher, out double s) ? s : 0.0) + dt;
            stint += dt;
        }

        /// <summary>Who could take the watch now: what the old skill pick required (minus the ranking), the medics apart.</summary>
        private static List<(Character Bot, Gun Gun, WatchHand Hand)> Hands(Submarine mainSub, double now, Character exclude, bool medics)
        {
            var list = new List<(Character, Gun, WatchHand)>();
            foreach (var c in Character.CharacterList)
            {
                if (c == exclude || c == mate || c == incoming || !Config.IsManagedBot(c) || !WorldState.IsAvailable(c) || !WorldState.IsAboard(c, mainSub)) { continue; }
                if (WorldState.IsCaregiver(c) != medics) { continue; }
                if (c.AIController is not HumanAIController ai || Casualty.IsWounded(c) || Triage.OffDuty(c)) { continue; }
                var manager = ai.ObjectiveManager;
                var profile = Config.GetProfile(c);
                if (profile == null || Escort.HasActiveOrders(manager)) { continue; }
                // The watch's own turret counts as free: on a sub with one usable turret the next one takes over that one.
                var gun = PickGun(c, now, exclude: null) ?? (GunOf(watch) is Gun mine && !mine.Busy && Usable(mine, c, now) ? mine : null);
                if (gun == null) { continue; }
                // 2.21.0: a bot that wouldn't take the watch a moment ago isn't asked again until its next scan.
                if (watchRefused.TryGetValue(c, out double refusedUntil) && now < refusedUntil) { continue; }
                if (!stood.ContainsKey(c)) { stood[c] = 0.0; }
                var current = manager.CurrentObjective;
                bool claimed = (current != null && current is not AIObjectiveIdle && current.Priority >= Settings.WatchPriority) ||
                    FireFighting.IsAssigned(c) || BuddyAid.IsHelping(c) || SelfRescue.IsBreaching(c) || OutsideRescue.IsRescuer(c);
                // 2.21.0: the roster's free test too (Life/Ship leases, a tether, a reflex); 2.22.9: the watch runs only with
                // the Watch kind on (WatchKept), so it is always asked, without the old verdict beside it.
                bool busy = posts.ContainsKey(c) || claimed || !Roster.Free(c, WatchNeed, "Gunnery.Hands");
                double off = offAt.TryGetValue(c, out double t) ? now - t : double.PositiveInfinity;
                list.Add((c, gun, new WatchHand(profile.Watch ?? 1f, stood[c], off, Distance(c, gun.Controller.Item), busy)));
            }
            return list;
        }

        /// <summary>
        /// The next on the roster (not <paramref name="exclude"/>). The medic only on a crew with no other hands and no
        /// serious patient (as for the posts); <paramref name="anyBusy"/>: a busy bot rather than nobody (the first watch).
        /// </summary>
        private static (Character bot, Gun gun) PickHand(Submarine mainSub, double now, Character exclude, bool anyBusy)
        {
            var pick = Choose(Hands(mainSub, now, exclude, medics: false), anyBusy);
            if (pick.bot != null) { return pick; }
            int others = Character.CharacterList.Count(c => c != exclude && Config.IsManagedBot(c) && WorldState.IsAvailable(c) && WorldState.IsAboard(c, mainSub) && !WorldState.IsCaregiver(c));
            return MedicMayMan(others, SeriousPatient()) ? Choose(Hands(mainSub, now, exclude, medics: true), anyBusy) : (null, null);
        }

        private static (Character bot, Gun gun) Choose(List<(Character Bot, Gun Gun, WatchHand Hand)> hands, bool anyBusy)
        {
            if (Settings.Shift <= 0f) { return BySkill(hands, anyBusy); }
            int i = NextOnWatch(hands.Select(h => h.Hand).ToList());
            if (i < 0 && anyBusy) { i = NextOnWatch(hands.Select(h => h.Hand.AsFree()).ToList()); }
            return i < 0 ? (null, null) : (hands[i].Bot, hands[i].Gun);
        }

        /// <summary>
        /// shift="0": one watcher until called away, picked as before the rotation (<see cref="SkillScore"/>); a share of
        /// the watch still comes first, a busy bot only when <paramref name="anyBusy"/>.
        /// </summary>
        private static (Character bot, Gun gun) BySkill(List<(Character Bot, Gun Gun, WatchHand Hand)> hands, bool anyBusy)
        {
            var pool = hands.Where(h => !h.Hand.Busy).ToList();
            if (pool.Count == 0 && anyBusy) { pool = hands; }
            if (pool.Any(h => h.Hand.Share > 0f)) { pool = pool.Where(h => h.Hand.Share > 0f).ToList(); }
            var best = pool.OrderByDescending(h => SkillScore(h.Bot.GetSkillLevel(WeaponsSkill), Config.GetProfile(h.Bot)?.Tasks.Any(t => t.Order == OperateWeapons) == true,
                h.Hand.Distance, h.Hand.Busy)).FirstOrDefault();
            return best.Bot == null ? (null, null) : (best.Bot, best.Gun);
        }

        /// <summary>The best free gunner with a share of the watch, not the medic (null: none).</summary>
        private static (Character bot, Gun gun) BestGunner(Submarine mainSub, double now, Character exclude) =>
            Hands(mainSub, now, exclude, medics: false).Where(h => !h.Hand.Busy && h.Hand.Share > 0f)
                .OrderByDescending(h => h.Bot.GetSkillLevel(WeaponsSkill)).ThenBy(h => h.Hand.Distance)
                .Select(h => (h.Bot, h.Gun)).FirstOrDefault();

        /// <summary>
        /// A contact in an arc with a weaker gunner on watch: the best free gunner takes over at once. Never in a fight,
        /// nor when battle stations are manned or go up this update (the posts are updated after the watch, so on the
        /// update a hostile comes into range none are manned yet): the posts put the best gunners on the threatened
        /// turrets, and the watcher stays at its turret.
        /// </summary>
        private static bool ContactRelief(Submarine mainSub, OrderPrefab prefab, double now)
        {
            if (!Alarm || posts.Count > 0 || WorldState.InCombat || StationsComing(now)) { return false; }
            var (bot, _) = BestGunner(mainSub, now, watcher);
            if (bot == null) { return false; }
            float mine = watcher.GetSkillLevel(WeaponsSkill), best = bot.GetSkillLevel(WeaponsSkill);
            if (!BetterGunnerTakes(true, mine, best, Settings.SwapSkill)) { return false; }
            var old = watcher;
            var gun = HandOver(bot, prefab, now, keepSeat: false);
            if (gun == null) { return true; }
            Log($"[CWP] 值班交接：敵蹤 → 換上 {bot.Name}（武器 {best:0}），{old.Name}（武器 {mine:0}）下來｜{gun.Name}", Color.Orange);
            Speech.Say(bot, Talk.Report, Topic.Gunnery, $"有敵蹤，{gun.Name}換我來！", "cwpwatchcontact", 30f);
            return true;
        }

        /// <summary>The shift is up and it is quiet: the next on the roster takes over, or the watcher stays (said once a shift).</summary>
        private static void Rotate(Submarine mainSub, OrderPrefab prefab, double now)
        {
            double quietFor = Settled ? now - lastAlarm : 0.0;
            // 2.21.0 with the Watch kind on: the shift as the watcher's mind takes it (strength 0: the setting exactly).
            float shift = WatchOn && Settings.Shift > 0f ? Minds.Shift(watcher, MindDial.WatchShift, Settings.Shift) : Settings.Shift;
            if (!ShiftDue(stint, shift, quietFor, now - lastChangeTry)) { return; }
            lastChangeTry = now;
            var (bot, _) = PickHand(mainSub, now, watcher, anyBusy: false);
            double served = stint;
            if (bot == null)
            {
                if (double.IsNaN(stayNoted) || served - stayNoted >= ShiftLength)
                {
                    stayNoted = served;
                    Log($"[CWP] 砲塔換班：{watcher.Name} 已值班 {served / 60.0:0} 分鐘，沒有人能接（其他人都在忙、有指令、受傷或沒有砲塔可用），繼續值班，{ChangeRetry:0} 秒後再試", Color.Orange);
                }
                return;
            }
            var old = watcher;
            var gun = HandOver(bot, prefab, now, keepSeat: true);
            if (gun == null) { return; }
            string wait = incoming == bot ? $"，{old.Name} 等他坐好再下來" : "";
            Log($"[CWP] 值班交接：換班，{old.Name} 值了 {served / 60.0:0.#} 分鐘 → {bot.Name}（武器 {bot.GetSkillLevel(WeaponsSkill):0}，本回合值班 {Minutes(bot)} 分）接手 {gun.Name}{wait}", Color.LightBlue);
            Speech.Say(bot, Talk.Chatter, Topic.Gunnery, $"換我值班，{old.DisplayName}去休息吧。", "cwpwatchshift", 120f);
        }

        /// <summary>
        /// Battle stations go up this update (the posts are updated after the watch): a fight, a boss, a call for cover,
        /// or a known hostile within a turret's range (or lately, the alert's hold). Only with combat gunners on.
        /// </summary>
        private static bool StationsComing(double now) =>
            PostsOn && (BossActive || FieldsOfFire.CoverAsked(now) || guns.Any(g => g.Threat >= MinThreat) || now < alertUntil);

        /// <summary>The shift as set, never under MinOnWatch (0: no rotation).</summary>
        private static double ShiftLength => Settings.Shift <= 0f ? 0.0 : Math.Max(Settings.Shift, MinOnWatch);

        private static int Minutes(Character c) => (int)Math.Round((stood.TryGetValue(c, out double s) ? s : 0.0) / 60.0);

        /// <summary>For cwp_status: minutes left in the shift and each roster member's minutes this round.</summary>
        private static string RosterText()
        {
            string left = watcher == null || ShiftLength <= 0.0 ? "" : $"（換班還有 {Math.Max(0.0, ShiftLength - stint) / 60.0:0.#} 分）";
            var members = stood.Where(p => !p.Key.Removed && !p.Key.IsDead).OrderByDescending(p => p.Value).Select(p => $"{p.Key.Name} {Minutes(p.Key)}").ToList();
            string rota = ShiftLength <= 0.0 ? "不輪班" : $"每班 {ShiftLength / 60.0:0.#} 分";
            return $"{left}｜輪值（{rota}）：{(members.Count == 0 ? "還沒有人" : string.Join("、", members) + " 分")}";
        }
    }
}
