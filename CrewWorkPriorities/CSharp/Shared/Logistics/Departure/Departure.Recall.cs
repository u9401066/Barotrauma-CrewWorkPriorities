// 2.22.10 K3 (SPEC-2.22.10 §3.3, D-10.4, V1): the recall is board work. Each crew bot outside the crew sub (in our station,
// a docked outpost or what is connected to it; A-10.8: not in a hull of a crew sub) gets one board job pinned to it (kind
// Job, ErrandSource.Recall, Support class, the bot itself the only candidate, needs Far: the default "aboard" free test
// would refuse a bot that is not aboard), published once a second from BoardJobs.Sources (App wires Departure.Publish).
// The grant puts away the station's things and picks up the sub's lent ones on the way (at our station only), then the walk
// aboard (AIObjectiveGoAboard, added by the actuator: no direct AddObjective, R38; Ref R138, spec R-10.4, idea only:
// v1.15.40.0 AIObjectiveManager.cs :108-131, AddObjective replaces a same-type objective, so only the broker adds one). A player is
// never recalled (named only); a bot under a player's order is not recalled (named 被命令了); a bot on life-critical work
// finishes rescue or hands off. Routine station work still uses CriticalGrace. The objective is allowed in any sub (AllowInAnySub, 2.22.10 audit departure-2: an abandoned
// outpost's TeamID is None and fails every other branch; Ref R147, derived: v1.15.40.0 Characters/AI/Objectives/AIObjective.cs
// :306-338). 2.22.10 audit (departure-1): a wounded or off-duty bot is recalled too (the job's own free test leaves the Unfit
// claim out: the walk aboard is its way to care, as in 2.22.9); only a downed one is not.
using Barotrauma;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>The departure recall's board jobs and who of the crew is outside (2.22.10 §3.3).</summary>
    internal static partial class Departure
    {
        /// <summary>The crew outside the sub as of the last scan (bots and players; no dwellers), in the character list's order.</summary>
        private static List<Character> outside => Mine.outside;
        /// <summary>The same set, for the jobs' Wanted.</summary>
        private static HashSet<Character> outsideSet => Mine.outsideSet;
        /// <summary>Everyone outside at some point of this recall and not back yet (the 回船 count).</summary>
        private static HashSet<Character> recalled => Mine.recalled;
        /// <summary>Scratch: who of <see cref="recalled"/> came back this second (reused).</summary>
        private static readonly List<Character> cameBack = new List<Character>();
        /// <summary>Each bot's recall job of this recall (built once, republished every second).</summary>
        private static Dictionary<Character, BoardJob> recallJobs => Mine.recallJobs;
        /// <summary>Each bot's last walk-aboard lease end this recall: its cause and words (the missing line's 走不到; review departure-5: trips and older recalls' leases are not recorded).</summary>
        private static Dictionary<Character, (EndCause Cause, string Why)> recallEnds => Mine.recallEnds;
        /// <summary>The bots the recall's appraisal found no way for, with the words (the missing line's 走不到).</summary>
        private static Dictionary<Character, string> noWay => Mine.noWay;
        /// <summary>The lease each bot walks aboard under in this recall (its end is the missing line's 走不到).</summary>
        private static Dictionary<Character, BoardLease> walking => Mine.walking;
        /// <summary>A dry room to walk aboard to (made once).</summary>
        private static readonly Func<Hull, bool> dryRoom = h => !h.IsWetRoom && h.WaterPercentage < 30f;
        /// <summary>Recall jobs granted this round to a player or a bot under a player's order (self-check 出港 (b); 0: it held).</summary>
        private static ref int grantedOrdered => ref Mine.grantedOrdered;
        /// <summary>2.22.10 audit (reasons-3): the bots this recall's appraisal found a way aboard for (the self-check's 走得到).</summary>
        private static HashSet<Character> reachable => Mine.reachable;

        /// <summary>
        /// The crew outside the sub now (APPROX A-10.8): living humans of our crew, bots we run and players, never a dweller, in a
        /// connected non-crew hull, and players anywhere off the boat. Once called, a missing bot stays on the roll even
        /// in open water or after losing contact. A roll entry can outlive its walking job. No allocation.
        /// </summary>
        private static void ScanOutside(DepartureState state)
        {
            outside.Clear();
            outsideSet.Clear();
            var main = Submarine.MainSub;
            foreach (var c in Character.CharacterList)
            {
                if (c.Removed || c.IsDead || !c.IsHuman || !c.OnOurTeam() || HomeScope.IsDweller(c) || !(c.IsPlayer || Config.IsManagedBot(c))) { continue; }
                var sub = (c.CurrentHull ?? c.AnimController?.CurrentHull)?.Submarine;
                if (main == null || (sub != null && WorldState.IsCrewSub(sub))) { continue; }
                // An escort already missing when the pilot first takes the helm still belongs on the roll.
                if (!OnDepartureRoll(Escort.ExpectedBack(c), WorldState.Unplaced(c), c.IsPlayer || sub != null && sub.IsConnectedTo(main))) { continue; }
                outside.Add(c);
                outsideSet.Add(c);
            }
            if (state is not (DepartureState.Recalling or DepartureState.Missing)) { return; }
            cameBack.Clear();
            foreach (var c in recalled)
            {
                if (outsideSet.Contains(c)) { continue; }
                bool keep = !c.Removed && !c.IsDead && c.OnOurTeam() && (c.IsPlayer || Config.IsManagedBot(c));
                var hull = keep ? c.CurrentHull ?? c.AnimController?.CurrentHull : null;
                bool aboard = main != null && hull != null && WorldState.IsCrewSub(hull.Submarine);
                if (StillMissing(keep, aboard))
                {
                    outside.Add(c);
                    outsideSet.Add(c);
                    continue;
                }
                cameBack.Add(c);
                if (keep && aboard) { NoteBack(c); }
            }
            foreach (var c in cameBack) { recalled.Remove(c); staying.Remove(c); }
            foreach (var c in outside) { recalled.Add(c); }
        }

        /// <summary>The first departure scan must retain a known escort even after orders or contact ended.</summary>
        internal static bool OnDepartureRoll(bool expected, bool unplaced, bool playerOrConnected) =>
            expected || !unplaced && playerOrConnected;

        /// <summary>The absence of a walkable route never proves a return.</summary>
        internal static bool StillMissing(bool eligible, bool aboard) => eligible && !aboard;

        /// <summary>The medical owner releases its work only when aid ends or is handed off.</summary>
        internal static bool CareTask(WorkKey key) =>
            key.Kind is WorkKind.Treat or WorkKind.Carry or WorkKind.Help or WorkKind.Extract ||
            key.Kind == WorkKind.Job && (ErrandSource)key.Sub is ErrandSource.Surgery or ErrandSource.SurgeryClose or
                ErrandSource.BuddyAid or ErrandSource.OutsideRescue or ErrandSource.StationWounded;

        internal static bool StayOnTask(string reason, double elapsed) =>
            reason is "departure.stay.rescue" or "departure.stay.oxygen" || elapsed < CriticalGrace;

        /// <summary>Only recall walks use this guard. Station evacuation remains under the emergency owner.</summary>
        private static bool WalkAllowed(Character c) =>
            RecallOn && port != null && outsideSet.Contains(c) && Recallable(c) &&
            c.AIController is HumanAIController ai && ai.ObjectiveManager != null &&
            (LifeJob(c, ai.ObjectiveManager, out string id, out _) == null || !StayOnTask(id, GameClock.Now - recallAt));

        /// <summary>A pinned return walk needs a connected hull. Open-water rescue belongs to the retrieval team.</summary>
        private static bool CanWalkBack(Character c)
        {
            var sub = (c.CurrentHull ?? c.AnimController?.CurrentHull)?.Submarine;
            return WorldState.ConnectedForRecall(sub);
        }

        /// <summary>A bot that goes aboard now: ours to recall, there, alive, able, and not under a player's order (2.22.10 audit crash-1: not removed or dead).</summary>
        private static bool Recallable(Character c) =>
            c != null && !c.Removed && !c.IsDead && !c.IsPlayer && c.IsBot && Config.IsManagedBot(c) && !c.IsIncapacitated && !Ordered(c) && !OnSortie(c) && CanWalkBack(c);

        /// <summary>
        /// The bot follows a player's order (an order, or a player's escort order): the player's order wins, it is not recalled.
        /// 2.22.10 audit (reasons-5): the crew's own sortie is no player's order (Escort.HasPlayerOrders, as 2.22.6.1 H7 in Armory).
        /// </summary>
        private static bool Ordered(Character c) =>
            (c?.AIController as HumanAIController)?.ObjectiveManager is AIObjectiveManager m && (m.CurrentOrder != null || Escort.HasPlayerOrders(m));

        /// <summary>
        /// 2.22.10 audit (reasons-5): the bot is on the crew's own sortie (reinforcement or boarding: no player's order). It
        /// stays with its charge as before (not recalled), but is named 在忙別的, never 被命令了.
        /// </summary>
        private static bool OnSortie(Character c) =>
            (c?.AIController as HumanAIController)?.ObjectiveManager is AIObjectiveManager m && m.CurrentOrder == null && !Escort.HasPlayerOrders(m)
            && Escort.HasActiveOrders(m);

        /// <summary>2.22.10 audit (departure-3): the bots outside the recall would send aboard now (a new recall from Ready starts only for them; a check from Checking recalls for anyone outside).</summary>
        private static int Sendable()
        {
            int n = 0;
            for (int i = 0; i < outside.Count; i++)
            {
                if (Recallable(outside[i])) { n++; }
            }
            return n;
        }

        /// <summary>
        /// 2.22.10 audit (crash-1): the sub left during the recall: who was outside is forgotten at once (the jobs' Wanted says no,
        /// no walk is granted toward a sub that left; the missing and left lines were said from the last docked scan).
        /// </summary>
        private static void ForgetOutside()
        {
            outside.Clear();
            outsideSet.Clear();
            walking.Clear();
        }

        /// <summary>2.22.10 audit (crash-2): drops who was removed or died since the last docked scan (never named as left behind).</summary>
        private static void DropGone()
        {
            for (int i = outside.Count - 1; i >= 0; i--)
            {
                var c = outside[i];
                if (c != null && !c.Removed && !c.IsDead) { continue; }
                outside.RemoveAt(i);
                if (c != null) { outsideSet.Remove(c); }
            }
        }

        /// <summary>
        /// The recall starts (Checking or Ready → Recalling): the recall's sets start over, one key line names who is outside
        /// and who is not recalled, the captain (else anyone) says <c>departure.recall</c> once, and at our station what lies
        /// lent in the other place is reported (2.21.0 g5).
        /// </summary>
        private static void StartRecall(double now)
        {
            recallAt = now;
            recalls++;
            leftTried.Clear();
            leftCounted.Clear();
            leftStuck.Clear();
            staying.Clear();
            alongTried.Clear();
            recalled.Clear();
            ClearJobs();
            NewRecall();
            int bots = 0, players = 0, underOrders = 0, down = 0, sortie = 0;
            foreach (var c in outside)
            {
                recalled.Add(c);
                if (c.IsPlayer) { players++; }
                else if (Ordered(c)) { underOrders++; }
                else if (OnSortie(c)) { sortie++; }
                // 2.22.10 audit (reasons-6): a downed bot gets no job (Recallable), so it is not counted as sent.
                else if (c.IsIncapacitated) { down++; }
                else { bots++; }
            }
            Log.Key(LogArea.Home, $"[CWP 出港] 召回（{portName}）：在船外 {outside.Count} 人 → 待核對回船 {bots} 人" +
                $"{(underOrders > 0 ? $"；被命令的 {underOrders} 人不叫" : "")}{(sortie > 0 ? $"；自己出擊支援的 {sortie} 人不叫" : "")}" +
                $"{(down > 0 ? $"；倒下的 {down} 人不叫" : "")}" +
                $"{(players > 0 ? $"；玩家 {players} 人只點名" : "")}；急救與緊急供氧等交接，其他站務最多再做 {CriticalGrace:0} 秒");
            var speaker = Speech.Anyone(c => Speech.IsJob(c, "captain"));
            Speech.Say(speaker, Talk.Report, Topic.Readiness, Lines.Get("departure.recall", "要開船了，在[place]的人回船！", ("place", portName)),
                "cwprecall", 60f, crew: true);
            // 2.21.0 g5: what of one place still lies in the other (a station tank on the sub's shelf, a sub cell in the station).
            if (AtHomePort) { HomeScope.ReportLent(undocked: false); }
        }

        /// <summary>Forgets this recall's jobs and their ends (a new recall, the round's end).</summary>
        private static void ClearJobs()
        {
            recallJobs.Clear();
            recallEnds.Clear();
            noWay.Clear();
            walking.Clear();
            reachable.Clear();
        }

        /// <summary>
        /// Once a second (BoardJobs.Sources, App wires it): while the recall is on, each recallable bot outside gets its pinned
        /// job. Rescue and emergency air wait for handoff. Station work gets <see cref="CriticalGrace"/> s.
        /// </summary>
        internal static void Publish(double now)
        {
            if (!Settings.Recall || !RecallOn || outside.Count == 0) { return; }
            for (int i = 0; i < outside.Count; i++)
            {
                var c = outside[i];
                if (!Recallable(c) || c.AIController is not HumanAIController ai) { staying.Remove(c); continue; }
                if (LifeJob(c, ai.ObjectiveManager, out string stayId, out string stayItem) is string what && StayOnTask(stayId, now - recallAt))
                {
                    bool rescue = stayId is "departure.stay.rescue" or "departure.stay.oxygen";
                    if (!staying.TryGetValue(c, out var old) || old.Rescue != rescue || old.What != what)
                    {
                        staying[c] = (what, rescue);
                        string limit = rescue ? "等完成或交接" : $"最多 {CriticalGrace:0} 秒";
                        Log.Detail(LogArea.Home, $"[CWP 出港] {c.Name} 先做完{what}再上船（{limit}）");
                        // Review experience-8: a line id per kind of work (three languages), the item's name from the game.
                        if (HomeScope.InStation(c)) { Speech.Say(c, Talk.Report, Topic.Readiness, Lines.Get(stayId, $"我在站裡{what}，做完就上船。", ("item", stayItem)), $"cwprecallstay{c.ID}", 60f); }
                    }
                    continue;
                }
                staying.Remove(c);
                if (JobFor(c) is BoardJob job) { BoardJobs.Publish(job); }
            }
        }

        /// <summary>The bot's recall job of this recall, built once (null: no room aboard to walk to).</summary>
        private static BoardJob JobFor(Character c)
        {
            if (recallJobs.TryGetValue(c, out var job)) { return job; }
            var room = Haul.EntryHull(c, dryRoom) ?? Haul.EntryHull(c);
            if (room == null)
            {
                noWay[c] = "找不到船上的房間";
                return null;
            }
            var offer = BoardJobs.ChoreOffer(c.ID, (int)ErrandSource.Recall, "回船", "Departure", RecallPriority(c), WorkClass.Support, room,
                pinnedTo: c.ID, needs: WorkNeeds.Far);
            job = BoardJobs.Pinned(new BoardJob
            {
                Offer = offer,
                Appraise = (bot, o) => Appraise(bot, c, room),
                ActFor = bot => ActFor(bot, c, room),
                Wanted = () => WalkAllowed(c),
                Ended = (lease, end, why) =>
                {
                    if (walking.TryGetValue(c, out var walk) && walk == lease) { recallEnds[c] = (lease.EndCause, why); }
                },
                Priority = () => RecallPriority(c),
                Group = "回船",
                // 2.22.10 audit (departure-1): the free test without the Unfit claim (a wounded or off-duty bot walks aboard too).
                Need = RecallNeed,
            }, c);
            recallJobs[c] = job;
            return job;
        }

        /// <summary>Only the recalled bot: the walk to the room aboard on the chart (no way, or too risky: blocked, remembered for the missing line).</summary>
        private static Appraisal Appraise(Character bot, Character c, Hull room)
        {
            if (bot != c) { return Appraisal.Blocked("叫的是別人"); }
            if (!WalkAllowed(c)) { return Appraisal.Blocked("先完成現場任務或等指令解除"); }
            var a = BoardJobs.ChoreAppraisal(bot, room, 0f, WorkClass.Support);
            if (a.Feasible)
            {
                noWay.Remove(c);
                reachable.Add(c);
            }
            else { noWay[c] = a.Block; }
            return a;
        }

        /// <summary>
        /// 2.22.10 audit (departure-1): the recall job's free test: the offer's default (far, escaping bots out) without the Unfit
        /// claim; a wounded bot's walk aboard is its way to care (2.22.9's SendAboard sent it; a downed one is not Recallable).
        /// </summary>
        private static FreeNeed RecallNeed(WorkOffer offer)
        {
            var need = FreeNeed.For(offer);
            return new FreeNeed(need.Kind, need.Class, need.BusyAbove, need.Site, need.Flags, need.Claims & ~FreeClaims.Unfit);
        }

        /// <summary>
        /// The grant: at our station first the station's things are put away, then the sub's lent ones picked up (one trip
        /// per grant; the job is granted again after each); then the walk aboard. Never for a player or a bot under orders.
        /// </summary>
        private static Actuation ActFor(Character bot, Character c, Hull room)
        {
            if (bot != c || !RecallOn) { return null; }
            if (bot.IsPlayer || Ordered(bot))
            {
                grantedOrdered++;
                Log.Problem(LogArea.Home, $"[CWP 自檢] 出港 (b)：{bot.Name} 是玩家或照命令做事，卻拿到回船的工作");
                return null;
            }
            if (!WalkAllowed(bot) || (bot.AIController as HumanAIController)?.ObjectiveManager is not AIObjectiveManager manager) { return null; }
            double now = GameClock.Now;
            if (AtHomePort && HomeScope.InStation(bot))
            {
                if (LeaveBehind(bot, manager, now) is Actuation put) { return put; }
                if (TryTakeAlong(bot, manager, room, now) is Actuation take) { return take; }
            }
            return new Actuation
            {
                Make = (lease, m) =>
                {
                    if (!WalkAllowed(bot)) { return null; }
                    walking[bot] = lease;
                    // 2.22.10 recheck 2 (r2a-3): a new walk forgets how the last one ended (走不到 only for the walk that failed).
                    recallEnds.Remove(bot);
                    return new AIObjectiveGoAboard(bot, m, room, wanted: () => WalkAllowed(bot));
                },
                Abort = lease => !RecallOn ? "召回結束" : WalkAllowed(bot) || WorldState.IsCrewSub(Escort.RoomSub(bot)) ? null : "召回讓路給現場工作或指令",
            };
        }
    }
}
