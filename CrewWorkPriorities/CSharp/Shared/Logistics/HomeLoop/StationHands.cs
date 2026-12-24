// contract 2.23.0 (C0). Owner after fan-out: K4. 2.26.2 (play 12-22 and 12-24: no resident ever got a chore, because a workstation is
// an order that never ends and every one of them had one): residents are hands like the crew for whatever lies in their
// station. A job says how a resident does it (HandPart, Board/Jobs/BoardJobs.Hands.cs); this file keeps what is different about
// them: who can be spared, what they may touch and where, and when they stop. What a resident does by itself (its job's
// autonomous objectives, its workstation) is in Ref R244: nothing of it is changed here.
using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 哨站的居民幫忙 (2.23.0, &lt;HomeFixes stationhands&gt;; 2.26.2: for real): the people of our own station take the station's jobs
    /// before the crew is asked, each at most one, as many at once as there is work and people to spare. A resident's chore ranks
    /// just above his workstation, whose order is never taken from him, and below everything else of his own. Never aboard
    /// the sub, never a player's things, medicine or weapons (<see cref="MayTouch"/>). He stops for an intruder, his own duty or
    /// an order, and for a player who talks to him.
    /// </summary>
    internal static partial class StationHands
    {
        /// <summary>The module: once a second the chores given out are started, followed and taken back.</summary>
        internal static Module Register()
        {
            Household.Register("居民", 90, Row);
            return new Module("哨站幫手") { Tick = (m, c) => Update() };
        }

        /// <summary>One job in a resident's hands.</summary>
        private sealed class Hand
        {
            /// <summary>The job.</summary>
            public WorkOffer Offer;
            /// <summary>How he does it.</summary>
            public HandPart Part;
            /// <summary>Who.</summary>
            public Character Who;
            /// <summary>His objective (null: not started yet).</summary>
            public AIObjective Run;
            /// <summary>When it was given.</summary>
            public double Since;
            /// <summary>When it was last his current work.</summary>
            public double BusyAt;
        }

        /// <summary>Something else of his came first for this long: the job is taken back (seconds).</summary>
        private const double AwayFor = 20.0;
        /// <summary>One job lasts this long at most.</summary>
        private const double Limit = 1200.0;
        /// <summary>After a job done he stays at his own place this long (a farmer waters, a diver may go out), after one given back longer.</summary>
        private const double BreakFor = 15.0, RestFor = 60.0;
        /// <summary>A job nobody of them could take is asked about again after this long; one that couldn't start waits <see cref="RestFor"/>.</summary>
        private const double AskAgain = 4.0;
        /// <summary>Seconds added for one who knows none of the job's skills (<see cref="HandPart.Skills"/>), and the level that counts.</summary>
        private const float Unskilled = 40f, SkillFrom = 30f;

        /// <summary>
        /// A chore's rank without a workstation: above vanilla's idling (1) and the residents' own tidying (about 3), so a chore begun
        /// is finished. With one: <see cref="AboveDesk"/> over the workstation's order (Home &amp; Harbor gives it 10). Everything
        /// else of theirs goes first: <see cref="Rank"/>.
        /// </summary>
        private const float ChoreRank = 3.5f, AboveDesk = 2f;
        /// <summary>Something of his own up to this calls him to nothing (a plain dweller's wish to refuel is about 1.5, Ref R244); with a workstation: up to its order, which it never outranks.</summary>
        private const float Idly = 2f;

        /// <summary>The jobs given out.</summary>
        private static List<Hand> hands => Mine.hands;
        /// <summary>Who rests until when.</summary>
        private static Dictionary<Character, double> resting => Mine.resting;
        /// <summary>Jobs not asked about again until then.</summary>
        private static Dictionary<WorkKey, double> waits => Mine.waits;
        /// <summary>The residents to spare this second, and when they were looked at.</summary>
        private static List<Character> spare => Mine.spare;
        private static ref double spareAt => ref Mine.spareAt;
        /// <summary>When the step is due.</summary>
        private static ref double nextStep => ref Mine.nextStep;
        /// <summary>Jobs taken and finished this round.</summary>
        private static ref int taken => ref Mine.taken;
        private static ref int finished => ref Mine.finished;
        /// <summary>The stay whose count of people was written down (0: none).</summary>
        private static ref int saidStay => ref Mine.saidStay;

        // ---------------------------------------------------------------- the offer

        /// <summary>
        /// BoardJobs.HandTakes and HomeJobs: a resident has this job, or takes it now: the quickest of those to spare by the job's own
        /// appraisal (the walk, the way's danger, his tools), one who knows its skill first. He starts at the next safe point,
        /// within about a second. False: off, danger, not at home, or nobody to spare who could.
        /// </summary>
        internal static bool Takes(WorkOffer offer, HandPart part)
        {
            if (part?.Make == null || offer.Key.IsEmpty || WhyNot() != null) { return false; }
            if (HolderOf(offer.Key) != null) { return true; }
            double now = GameClock.Now;
            if (waits.TryGetValue(offer.Key, out double until) && now < until) { return false; }
            LookForSpare(now);
            fit.Clear();
            bool open = spare.Count > 0 && (part.Open == null || part.Open());
            foreach (var c in spare)
            {
                if (!open || HolderOf(c) != null) { continue; }
                var a = part.Appraise != null ? part.Appraise(c, offer) : BoardJobs.ChoreAppraisal(c, Leases.HullOf(offer.SiteHull), Weights.Default.DefaultWork, offer.Class);
                if (!a.Feasible) { continue; }
                fit.Add((c, a.Seconds + (Knows(c, part.Skills) ? 0f : Unskilled)));
            }
            fit.Sort((x, y) => x.Seconds.CompareTo(y.Seconds));
            Character best = null;
            foreach (var (c, _) in fit) { if (part.Able == null || part.Able(c)) { best = c; break; } }
            if (best == null)
            {
                Wait(offer.Key, now + (part.Able != null && fit.Count > 0 ? RestFor : AskAgain));
                return false;
            }
            hands.Add(new Hand { Offer = offer, Part = part, Who = best, Since = now, BusyAt = now });
            return true;
        }

        /// <summary>Scratch: those who could do the job being asked about, with their seconds.</summary>
        private static readonly List<(Character Who, float Seconds)> fit = new List<(Character, float)>();

        /// <summary>The residents aren't asked about this job until then: it is the crew's meanwhile.</summary>
        private static void Wait(WorkKey key, double until)
        {
            if (waits.Count > 256) { waits.Clear(); }
            waits[key] = until;
        }

        /// <summary>He knows one of the skills (none asked: yes).</summary>
        private static bool Knows(Character c, Identifier[] skills)
        {
            if (skills == null || skills.Length == 0) { return true; }
            foreach (var skill in skills) { if (c.GetSkillLevel(skill) >= SkillFrom) { return true; } }
            return false;
        }

        /// <summary>The resident on this job (null: none).</summary>
        internal static Character HolderOf(WorkKey key)
        {
            foreach (var h in hands) { if (h.Offer.Key.Equals(key)) { return h.Who; } }
            return null;
        }

        /// <summary>What this resident is on.</summary>
        private static Hand HolderOf(Character c)
        {
            foreach (var h in hands) { if (h.Who == c) { return h; } }
            return null;
        }

        /// <summary>He has a job of ours in hand (the features' own following asks: he is no managed bot).</summary>
        internal static bool Has(Character c) => c != null && HolderOf(c) != null;

        /// <summary>The job is off: whoever has it is let go.</summary>
        internal static void Withdraw(WorkKey key, string why)
        {
            for (int i = hands.Count - 1; i >= 0; i--) { if (hands[i].Offer.Key.Equals(key)) { TakeBack(hands[i], done: false, why); } }
        }

        // ---------------------------------------------------------------- who, and what they may touch

        /// <summary>
        /// A resident may handle it: a plain thing of the station (not the sub's, not a player's, not medicine, a weapon, ammunition
        /// or a treasure), lying or stored in the station.
        /// </summary>
        internal static bool MayTouch(Item item) => MayUse(item) && (item.Prefab.Category & MapEntityCategory.Medical) == 0;

        /// <summary>As <see cref="MayTouch"/> for a thing the job itself picked by what it does (the generators' ethanol counts as a medicine).</summary>
        internal static bool MayUse(Item item) =>
            item != null && !item.Removed && item.Submarine == HomeScope.Station && HomeScope.Origin(item, quiet: true) != HomePlace.Sub &&
            (item.Prefab.Category & (MapEntityCategory.Weapon | MapEntityCategory.Alien)) == 0 && !Weapons.IsWeapon(item) &&
            ItemCatalog.Of(item)?.TurretAmmo != true && !Ownership.PlayerTouched(item) && !Precious.IsPrecious(item) && !Precious.HasHome(item);

        /// <summary>
        /// Why nobody of them helps now (null: they may): the switch, away, an intruder in the station, about to leave. Trouble on
        /// the sub is no reason: that is when the crew needs its hands. The station's alarm is asked job by job (<see cref="WhyStop"/>).
        /// </summary>
        private static string WhyNot() =>
            !Fixes.StationHands.On || !Config.Enabled || !Config.IsAuthority ? "stationhands 關了"
            : !HomeScope.Joined || HomeScope.Station == null || !HomeScope.IsHome(HomeScope.Station) ? "不在家"
            : IntruderInside() ? "哨站裡有敵人"
            : HomeScope.Recall ? "要出港了" : null;

        /// <summary>Someone hostile is known in the station (no vent pest: the crew burns the nests).</summary>
        private static bool IntruderInside()
        {
            if (HomeScope.StationIntruders.Count > 0) { return true; }
            foreach (var c in WorldState.Intruders) { if (HomeScope.InStation(c) && !HomeFacts.IsPest(c)) { return true; } }
            return false;
        }

        /// <summary>The residents to spare, looked at once a second.</summary>
        private static void LookForSpare(double now)
        {
            if (now - spareAt < 1.0 && now >= spareAt) { return; } // R20 hold: asked per job, looked at once a second
            spareAt = now;
            spare.Clear();
            foreach (var c in Character.CharacterList) { if (HomeScope.IsDweller(c) && WhyBusy(c, now) == null) { spare.Add(c); } }
        }

        /// <summary>
        /// Why a resident can't be spared now (null: he can): not on his feet or hurt; the ones players come to with a menu, and desk
        /// jobs (<see cref="HomeFacts.IsDeskJob"/>); somebody talking to him; an order other than his workstation's; his own duty.
        /// </summary>
        private static string WhyBusy(Character c, double now)
        {
            if (c.IsPlayer || c.IsIncapacitated || c.IsEscorted || c.InWater || c.CurrentHull == null || c.LockHands || c.Vitality < c.MaxVitality * 0.8f) { return "走不開"; }
            if (c.CampaignInteractionType is not (CampaignMode.InteractionType.None or CampaignMode.InteractionType.Talk)) { return CounterWords; }
            if (c.SelectedCharacter != null || c.AIController is not HumanAIController ai) { return "走不開"; }
            if (resting.TryGetValue(c, out double until) && now < until) { return RestWords; }
            return OwnWork(c, ai.ObjectiveManager, null);
        }

        /// <summary>The words of <see cref="WhyBusy"/> the household row counts by.</summary>
        private const string CounterWords = "顧櫃台", RestWords = "休息一下";

        /// <summary>
        /// What of his own keeps him (null: nothing): a player talking to him, an order that isn't his workstation, the
        /// workstation's work under way (a plant to water, a trip outside), or anything on his list but tidying and
        /// <paramref name="chore"/> that would take him from his place (<see cref="Idly"/>, or his workstation's order). No allocation: asked at every sort of a resident with a chore.
        /// </summary>
        private static string OwnWork(Character c, AIObjectiveManager manager, AIObjective chore)
        {
            // Vanilla makes him turn to whoever talks to him by a forced order (ConversationAction.TryStartConversation).
            if (manager.ForcedOrder != null) { return "有人在跟他說話"; }
            if (c.SelectedBy != null) { return "有人在照顧他"; }
            float place = Idly;
            foreach (var order in manager.CurrentOrders)
            {
                if (order?.Objective == null) { continue; }
                place = Math.Max(place, order.Objective.Priority);
                if (order.Objective is not AIObjectiveOperateItem { Component.Item: Item desk } post || !HomeFacts.IsResidentMachine(desk)) { return "有命令在身"; }
                if (HomeFacts.IsDeskJob(desk)) { return CounterWords; }
                foreach (var step in post.subObjectives)
                {
                    // A step that has a step of its own is under way; one without only waits for something to do.
                    if (step is not AIObjectiveGoTo && !step.IsCompleted && !step.Abandon && step.CurrentSubObjective != null) { return "在忙自己的工作"; }
                }
            }
            foreach (var own in manager.Objectives)
            {
                if (own != chore && own.Priority > place && own is not (AIObjectiveIdle or AIObjectiveCleanupItems or AIObjectiveCleanupItem)) { return "在忙自己的工作"; }
            }
            return null;
        }

        // ---------------------------------------------------------------- the chores under way

        /// <summary>Once a second (the per-bot hook, a safe point for another character's list): start, follow, take back.</summary>
        private static void Update()
        {
            double now = GameClock.Now;
            if (!Cadence.Due(ref nextStep, now, 1.0)) { return; }
            NoteStay(now);
            for (int i = hands.Count - 1; i >= 0; i--)
            {
                if (i >= hands.Count) { continue; }
                var h = hands[i];
                try { Follow(h, now); }
                catch (Exception e)
                {
                    ModLog.Error("StationHands.Update", e);
                    TakeBack(h, done: false, "出錯");
                }
            }
        }

        /// <summary>
        /// A chore's priority in place of what its objective says (PriorityRules' postfix on vanilla's CalculatePriority): 0 while
        /// anything of his own asks for him (<see cref="OwnWork"/>: a fire, someone hurt, a leak, his safety, a fight), else
        /// just above his workstation's order. False: not a chore. No allocation.
        /// </summary>
        internal static bool Rank(AIObjective objective, out float priority)
        {
            priority = 0f;
            if (hands.Count == 0 || objective == null) { return false; }
            foreach (var h in hands)
            {
                if (h.Run != objective) { continue; }
                // Vanilla's own 0 stands: where the objective isn't allowed.
                if (objective.Abandon || !objective.IsAllowed || WhyStop(h) != null) { return true; }
                var manager = objective.objectiveManager;
                if (OwnWork(h.Who, manager, objective) != null) { return true; }
                priority = ChoreRank;
                foreach (var order in manager.CurrentOrders) { if (order?.Objective != null) { priority = Math.Max(priority, order.Objective.Priority + AboveDesk); } }
                return true;
            }
            return false;
        }

        /// <summary>Why this chore stops (null: it goes on): nobody helps now, or the station's alarm and it isn't what goes on then.</summary>
        private static string WhyStop(Hand h) =>
            WhyNot() ?? (StationAlarm.On && (h.Offer.Key.Kind != WorkKind.Job || BoardJobs.Suspended(h.Offer) != null) ? "哨站警報" : null);

        /// <summary>One chore's second.</summary>
        private static void Follow(Hand h, double now)
        {
            var manager = (h.Who.AIController as HumanAIController)?.ObjectiveManager;
            string why = WhyStop(h);
            if (why == null && (manager == null || !HomeScope.IsDweller(h.Who) || h.Who.IsIncapacitated)) { why = "幫不了忙了"; }
            if (why == null && h.Run?.IsCompleted != true && now - h.Since > Limit) { why = "做太久"; }
            if (why != null) { TakeBack(h, done: h.Run?.IsCompleted == true, why); return; }
            if (h.Run == null) { Begin(h, manager, now); return; }
            // Vanilla rebuilds the whole list when an order ends (CreateAutonomousObjectives): then the chore is gone too.
            if (h.Run.IsCompleted) { TakeBack(h, done: true, "做完了"); return; }
            if (h.Run.Abandon || !manager.Objectives.Contains(h.Run)) { TakeBack(h, done: false, HomeJobs.GaveUpWords); return; }
            if (manager.CurrentObjective == h.Run) { h.BusyAt = now; }
            else if (now - h.BusyAt > AwayFor) { TakeBack(h, done: false, OwnWork(h.Who, manager, h.Run) ?? "在忙自己的事"); }
        }

        /// <summary>The objective made and added to his own list; none: the job waits before it is asked about again.</summary>
        private static void Begin(Hand h, AIObjectiveManager manager, double now)
        {
            h.Run = h.Part.Make(h.Who, manager);
            if (h.Run == null)
            {
                hands.Remove(h);
                Wait(h.Offer.Key, now + RestFor);
                return;
            }
            // He gets up from his desk; the order stays his.
            if (h.Who.SelectedItem != null) { h.Who.SelectedItem = null; }
            // V1 grant: a resident's chore (off the board while he has it)
            if (!manager.Objectives.Contains(h.Run)) { manager.AddObjective(h.Run); }
            WorkBoard.Rerank(h.Who);
            taken++;
            h.BusyAt = now;
            Journal.Note("哨站", $"居民 {h.Who.Name} 去做：{h.Offer.Label}");
        }

        /// <summary>The chore leaves him; the feature that offered it hears how it ended and looks after what he held.</summary>
        private static void TakeBack(Hand h, bool done, string why)
        {
            if (!hands.Remove(h)) { return; }
            double now = GameClock.Now;
            if (resting.Count > 64) { resting.Clear(); }
            resting[h.Who] = now + (done ? BreakFor : RestFor);
            spareAt = double.NegativeInfinity;
            if (h.Run == null) { return; }
            if (!done)
            {
                h.Run.Abandon = true;
                // The crew's turn: without this the next resident went for the same thing, one after the other (a locked room, a dry spare).
                Wait(h.Offer.Key, now + RestFor);
            }
            var manager = (h.Who.AIController as HumanAIController)?.ObjectiveManager;
            if (manager != null && manager.Objectives.Contains(h.Run))
            {
                manager.Objectives.Remove(h.Run);
                WorkBoard.Rerank(h.Who);
            }
            if (done) { finished++; }
            Journal.Note("哨站", $"居民 {h.Who.Name} {(done ? "做完了" : "先不做")}：{h.Offer.Label}{(done ? "" : $"（{why}）")}");
            try { h.Part.Ended?.Invoke(h.Who, h.Run, done, why); }
            catch (Exception e) { ModLog.Error($"居民的工作結束（{h.Offer.Label}）", e); }
        }
    }
}
