// 2.22.10 K3 (SPEC-2.22.10 §3.3, D-10.4, V1): the recall is board work. Each crew bot outside the crew sub (in our station,
// a docked outpost or what is connected to it; A-10.8: not in a hull of a crew sub) gets one board job pinned to it (kind
// Job, ErrandSource.Recall, Support class, the bot itself the only candidate, needs Far: the default "aboard" free test
// would refuse a bot that is not aboard), published once a second from BoardJobs.Sources (App wires Departure.Publish).
// The grant puts away the station's things and picks up the sub's lent ones on the way (at our station only), then the walk
// aboard (AIObjectiveGoAboard, added by the actuator: no direct AddObjective, R38; Ref R138, spec R-10.4, idea only:
// v1.15.40.0 AIObjectiveManager.cs :108-131, AddObjective replaces a same-type objective, so only the broker adds one). A player is
// never recalled (named only); a bot under a player's order is not recalled (named 被命令了); a bot on life-critical work
// finishes it for CriticalGrace. The objective is allowed in an NPC outpost (AllowInFriendlySubs; Ref R147, derived: v1.15.40.0
// Characters/AI/Objectives/AIObjective.cs :306-338, the outpost's TeamID is FriendlyNPC) and in our own station (its TeamID is the crew's).
using Barotrauma;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>The departure recall's board jobs and who of the crew is outside (2.22.10 §3.3).</summary>
    internal static partial class Departure
    {
        /// <summary>The crew outside the sub as of the last scan (bots and players; no dwellers), in the character list's order.</summary>
        private static readonly List<Character> outside = new List<Character>();
        /// <summary>The same set, for the jobs' Wanted.</summary>
        private static readonly HashSet<Character> outsideSet = new HashSet<Character>();
        /// <summary>Everyone outside at some point of this recall and not back yet (the 回船 count).</summary>
        private static readonly HashSet<Character> recalled = new HashSet<Character>();
        /// <summary>Scratch: who of <see cref="recalled"/> came back this second (reused).</summary>
        private static readonly List<Character> cameBack = new List<Character>();
        /// <summary>Each bot's recall job of this recall (built once, republished every second).</summary>
        private static readonly Dictionary<Character, BoardJob> recallJobs = new Dictionary<Character, BoardJob>();
        /// <summary>Each bot's last walk-aboard lease end this recall: its cause and words (the missing line's 走不到; review departure-5: trips and older recalls' leases are not recorded).</summary>
        private static readonly Dictionary<Character, (EndCause Cause, string Why)> recallEnds = new Dictionary<Character, (EndCause, string)>();
        /// <summary>The bots the recall's appraisal found no way for, with the words (the missing line's 走不到).</summary>
        private static readonly Dictionary<Character, string> noWay = new Dictionary<Character, string>();
        /// <summary>The lease each bot walks aboard under in this recall (its end is the missing line's 走不到).</summary>
        private static readonly Dictionary<Character, BoardLease> walking = new Dictionary<Character, BoardLease>();
        /// <summary>A dry room to walk aboard to (made once).</summary>
        private static readonly Func<Hull, bool> dryRoom = h => !h.IsWetRoom && h.WaterPercentage < 30f;
        /// <summary>Recall jobs granted this round to a player or a bot under a player's order (self-check 出港 (b); 0: it held).</summary>
        private static int grantedOrdered;

        /// <summary>
        /// The crew outside the sub now (APPROX A-10.8): living humans of our crew, bots we run and players, never a dweller, in a
        /// hull of a sub that is not a crew sub but is connected to the main sub (our station, the docked outpost and what is
        /// docked to it). In the water is not "outside the sub" here. Also counts who of this recall came back. No allocation.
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
                if (sub == null || WorldState.IsCrewSub(sub) || main == null || !sub.IsConnectedTo(main)) { continue; }
                outside.Add(c);
                outsideSet.Add(c);
            }
            if (state is not (DepartureState.Recalling or DepartureState.Missing)) { return; }
            cameBack.Clear();
            foreach (var c in recalled)
            {
                if (!outsideSet.Contains(c)) { cameBack.Add(c); }
            }
            foreach (var c in cameBack)
            {
                recalled.Remove(c);
                if (!c.Removed && !c.IsDead) { NoteBack(c); }
            }
            foreach (var c in outside) { recalled.Add(c); }
        }

        /// <summary>A bot that goes aboard now: ours to recall, able, and not under a player's order.</summary>
        private static bool Recallable(Character c) =>
            c != null && !c.IsPlayer && c.IsBot && Config.IsManagedBot(c) && !c.IsIncapacitated && !Ordered(c);

        /// <summary>The bot follows a player's order (an order, or the escort's): the player's order wins, it is not recalled.</summary>
        private static bool Ordered(Character c) =>
            (c?.AIController as HumanAIController)?.ObjectiveManager is AIObjectiveManager m && (m.CurrentOrder != null || Escort.HasActiveOrders(m));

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
            int bots = 0, players = 0, underOrders = 0;
            foreach (var c in outside)
            {
                recalled.Add(c);
                if (c.IsPlayer) { players++; }
                else if (Ordered(c)) { underOrders++; }
                else { bots++; }
            }
            Log.Key(LogArea.Home, $"[CWP 出港] 召回（{portName}）：在船外 {outside.Count} 人 → 工作板派回船 {bots} 人" +
                $"{(underOrders > 0 ? $"；被命令的 {underOrders} 人不叫" : "")}{(players > 0 ? $"；玩家 {players} 人只點名" : "")}；救命的工作最多再做 {CriticalGrace:0} 秒");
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
        }

        /// <summary>
        /// Once a second (BoardJobs.Sources, App wires it): while the recall is on, each recallable bot outside gets its pinned
        /// job; one on life-critical work finishes it first for <see cref="CriticalGrace"/> s (said once).
        /// </summary>
        internal static void Publish(double now)
        {
            if (!Settings.Recall || !RecallOn || outside.Count == 0) { return; }
            for (int i = 0; i < outside.Count; i++)
            {
                var c = outside[i];
                if (!Recallable(c) || c.AIController is not HumanAIController ai) { continue; }
                if (now - recallAt < CriticalGrace && LifeJob(c, ai.ObjectiveManager, out string stayId, out string stayItem) is string what)
                {
                    if (staying.Add(c))
                    {
                        Log.Detail(LogArea.Home, $"[CWP 出港] {c.Name} 先做完{what}再上船（最多 {CriticalGrace:0} 秒）");
                        // Review experience-8: a line id per kind of work (three languages), the item's name from the game.
                        if (HomeScope.InStation(c)) { Speech.Say(c, Talk.Report, Topic.Readiness, Lines.Get(stayId, $"我在站裡{what}，做完就上船。", ("item", stayItem)), $"cwprecallstay{c.ID}", 60f); }
                    }
                    continue;
                }
                if (JobFor(c) is BoardJob job) { BoardJobs.Publish(job); }
            }
        }

        /// <summary>The bot's recall job of this recall, built once (null: no room aboard to walk to).</summary>
        private static BoardJob JobFor(Character c)
        {
            if (recallJobs.TryGetValue(c, out var job)) { return job; }
            var room = Haul.EntryHull(c.WorldPosition, dryRoom) ?? Haul.EntryHull(c.WorldPosition);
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
                Wanted = () => RecallOn && outsideSet.Contains(c) && Recallable(c),
                Ended = (lease, end, why) =>
                {
                    if (walking.TryGetValue(c, out var walk) && walk == lease) { recallEnds[c] = (lease.EndCause, why); }
                },
                Priority = () => RecallPriority(c),
                Group = "回船",
            }, c);
            recallJobs[c] = job;
            return job;
        }

        /// <summary>Only the recalled bot: the walk to the room aboard on the chart (no way, or too risky: blocked, remembered for the missing line).</summary>
        private static Appraisal Appraise(Character bot, Character c, Hull room)
        {
            if (bot != c) { return Appraisal.Blocked("叫的是別人"); }
            var a = BoardJobs.ChoreAppraisal(bot, room, 0f, WorkClass.Support);
            if (a.Feasible) { noWay.Remove(c); }
            else { noWay[c] = a.Block; }
            return a;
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
            if ((bot.AIController as HumanAIController)?.ObjectiveManager is not AIObjectiveManager manager) { return null; }
            double now = Timing.TotalTime;
            if (AtHomePort && HomeScope.InStation(bot))
            {
                if (LeaveBehind(bot, manager, now) is Actuation put) { return put; }
                if (TryTakeAlong(bot, manager, room, now) is Actuation take) { return take; }
            }
            return new Actuation
            {
                Make = (lease, m) =>
                {
                    walking[bot] = lease;
                    // 2.22.10 recheck 2 (r2a-3): a new walk forgets how the last one ended (走不到 only for the walk that failed).
                    recallEnds.Remove(bot);
                    return new AIObjectiveGoAboard(bot, m, room);
                },
                Abort = lease => RecallOn ? null : "召回結束",
            };
        }

        /// <summary>Self-check 出港 (b): recall grants to a player or a bot under orders this round (0: it held).</summary>
        internal static int GrantedOrdered => grantedOrdered;
    }
}
