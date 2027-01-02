// 2.22.6 K1 (SPEC-2.22.6 §3.1–§3.3): the Treat tasks' publish helpers of the plan (CarePlan.Tick), without LINQ; the stated
// stake (explicitstakes); the board pass that replaced the owner's order (a player treating a patient who isn't urgent holds the
// task: the offer is advisory, never granted and never a dead letter, F7; the holder's ask-cover; the skill mode's basic-care
// note). 2.22.9 (D1): careplan, explicitstakes and rescueboard are retired (always on); the 2.22.5 loop and the owner's order
// are deleted.
using Barotrauma;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>The Treat tasks' publish helpers and the board pass (2.22.6 §3.1–§3.3).</summary>
    internal static partial class Patients
    {
        /// <summary>The board pass's patients this second (reused: a release may run callbacks).</summary>
        private static readonly List<(Character Patient, WorkOffer Offer)> boardPass = new List<(Character, WorkOffer)>();

        /// <summary>
        /// The patient's stake (§3.2): CareStakes.Of from Triage's outlook (the death forecast, from the trend or the rules,
        /// else unconscious, else an acute Neurotrauma sign) and the offer's points for the Rest layer. <paramref name="clock"/>:
        /// the stake's clock (+infinity: none).
        /// </summary>
        internal static Stake StakeOf(Character p, bool life, Triage.Outlook outlook, float points, out float clock, double deadline = double.PositiveInfinity) =>
            DispatchStake(p.IsIncapacitated, life, outlook, Triage.VitalsOf(p).Acute, points, deadline, out clock);

        /// <summary>
        /// Forecasting still records loss of consciousness in the first simulation step for a paralysed patient.
        /// Once down, that event is past. Death, expiring aid, the round deadline and acute signs still count.
        /// Keep a forecast on a lower class offer even when its stake uses points.
        /// </summary>
        internal static Stake DispatchStake(bool down, bool life, Triage.Outlook outlook, bool acute, float points, double deadline, out float clock)
        {
            double faint = down ? double.PositiveInfinity : outlook.Unconscious;
            var o = new CareOutlook(life, Math.Min(outlook.Death, deadline), faint, outlook.Trend, acute, points);
            var stake = CareStakes.Of(o, Weights.Default, out clock);
            double forecast = Math.Min(double.IsInfinity(outlook.Death) ? faint : outlook.Death, deadline);
            if (double.IsFinite(forecast)) { clock = (float)forecast; }
            return stake;
        }

        /// <summary>
        /// The Treat task as the board gets it now: <see cref="TreatOffer"/>, advisory while a player holds the patient (<see cref="PlayerHolds"/>: no bot is granted it, and it is no dead letter).
        /// 2.22.9 (§3.8, D-9.10): advisory too while the patient is being operated on, so Treat and Operate never compete
        /// (recheck 3, r3b-1: only while someone is at work on it, Surgery.AtWork; an incision left alone keeps its Treat). 2.22.10.2
        /// C0 (SPEC K2.5): asked through Surgery.HandsOn, which K2 narrows to the hands at the patient (fetching tools doesn't count).
        /// 2.26.0: and while all their wounds are only being watched (<see cref="OnlyWatched"/>). 2.27.0: and while they are out in the
        /// water or at a detached site (<see cref="BeyondReach"/>). A working escort at their side covers this pass only.
        /// </summary>
        internal static bool BoardOffer(Character p, out WorkOffer offer)
        {
            if (!TreatOffer(p, out offer)) { return false; }
            if (PlayerHolds(p, out _) || Surgery.HandsOn(p) || OnlyWatched(p) || BeyondReach(p) || MedicDuty.EscortHand(p) != null)
            {
                offer = Advisory(offer);
            }
            return true;
        }

        /// <summary>
        /// 2.26.0: nothing for a bot to do at this patient: the wounds are left to heal (<see cref="LeftToHeal"/>) and nothing else
        /// asks for a hand (no "treat everyone" after a battle, no player's call for them, no incision to close). Their Treat task
        /// is then no work left undone: advisory, with the watch as its stated reason (<see cref="PublishTreat"/>). A medic under
        /// a player's order treats them all the same (it watches nothing).
        /// </summary>
        internal static bool OnlyWatched(Character p) =>
            LeftToHeal(p) && !PostBattle.RaisesCare(p) && !Awareness.Asked(p) && Surgery.OpOf(p) is not { Open: true };

        /// <summary>The same offer, read-only on the board (WorkOffer.Advisory).</summary>
        private static WorkOffer Advisory(in WorkOffer o) =>
            new WorkOffer(o.Key, o.Label, o.Source, o.Value, o.Clock, o.SiteHull, o.Class, o.Needs, o.Continuity, o.PinnedTo, o.MaxHands, o.Ttl,
                o.Hard, o.Floor, advisory: true, stake: o.Stake);

        /// <summary>
        /// Publishes one Treat task and remembers it (the owner's queue, CareOffer, the smoke checks). 2.26.0: one that only waits
        /// for wounds to heal carries that as its reason, so the board says "先不用藥" and not "nobody does it".
        /// </summary>
        internal static void PublishTreat(Character p, in WorkOffer offer)
        {
            WorkFeed.Publish(offer);
            bool idle = offer.Advisory && Leases.Holder(offer.Key) == null && !PlayerHolds(p, out _);
            var waits = !idle || MedicDuty.EscortHand(p) != null ? TreatBar.None : OnlyWatched(p) ? TreatBar.Watching : BeyondReach(p) ? TreatBar.OutOfReach : TreatBar.None;
            WorkFeed.Block(offer.Key, waits == TreatBar.None ? null : CarePlan.BarWords(waits), WhyId.Rule);
            careOffers[p.ID] = (p, offer);
        }

        /// <summary>
        /// Resolves the Treat tasks not published this second (2.21.1 1g: a death is a loss, recorded once, before the task is
        /// forgotten; else gone or done). No LINQ (the 2.22.5 loop's Where went with it; the same outcomes).
        /// </summary>
        internal static void ResolveUnseen(HashSet<int> seen)
        {
            careGone.Clear();
            foreach (var pair in careOffers)
            {
                if (!seen.Contains(pair.Key)) { careGone.Add(pair.Key); }
            }
            foreach (int id in careGone)
            {
                var p = careOffers[id].Patient;
                var outcome = LostNow(p) ? WorkOutcome.Lost : p == null || p.Removed || p.IsDead ? WorkOutcome.Gone : WorkOutcome.Done;
                careOffers.Remove(id);
                bool gone = outcome != WorkOutcome.Done;
                WorkFeed.Resolve(new WorkKey(WorkKind.Treat, id), outcome, outcome == WorkOutcome.Lost ? "死了" : gone ? "不在了" : "處理好了");
            }
        }

        /// <summary>
        /// The board's second for Treat (inside WorkBoard.Guard): a player treating a patient who isn't urgent
        /// takes the lease off its bot (F7, as the owner did); the holder asks for cover in a room with a hostile (the minds'
        /// ask-cover); caregivers="skill" says once when only basic care can be given. Who goes is the clearing's.
        /// </summary>
        private static void BoardCare(double now)
        {
            boardPass.Clear();
            foreach (var v in careOffers.Values) { boardPass.Add(v); }
            foreach (var (p, offer) in boardPass)
            {
                if (p == null || p.Removed) { continue; }
                var holder = Leases.Holder(offer.Key);
                if (PlayerHolds(p, out var player))
                {
                    if (holder != null) { Leases.Release(holder, LeaseEnd.Player, $"玩家 {player.Name} 在處理"); }
                    continue;
                }
                // 2.22.9 (§3.8): the operation under way is the patient's care now; its Treat lease goes (self-check 手術 b).
                // Recheck 3 (r3b-1): only while someone is at work on it (Surgery.AtWork), not for an incision left alone.
                // 2.22.10.2 C0 (SPEC K2.5): Surgery.HandsOn, the hands at the patient (K2: fetching tools is not treating).
                if (Surgery.HandsOn(p))
                {
                    if (holder != null) { Leases.Release(holder, LeaseEnd.Released, "在開刀"); }
                    continue;
                }
                if (holder?.Bot is not Character held || held.Removed) { continue; }
                // 2.27.0: he was sent and there is nothing left he could do there (the last remedy given, the wounds only watched,
                // the patient swept outside): the task is let go now, not after he stood idle until it lapsed.
                if (!TreatPresent(held, p) && Verdict(held, p, offer.Class == WorkClass.Life, floor: true) is TreatBar.Gate or TreatBar.Watching or TreatBar.OutOfReach)
                {
                    Leases.Release(holder, LeaseEnd.Released, "他現在幫不上忙");
                    continue;
                }
                AskCover(held, p, offer, now);
            }
            boardPass.Clear();
            if (CaregiversBySkill && !basicSaid) { SayBasicOnlyBoard(); }
        }

        /// <summary>
        /// The skill mode's basic-care note for the board pass (no rows): without a medic among the managed bots and the best medical
        /// skill below <see cref="BasicSkill"/>, said once a round.
        /// </summary>
        private static void SayBasicOnlyBoard()
        {
            Character best = null;
            float skill = float.NegativeInfinity;
            foreach (var c in Character.CharacterList)
            {
                if (c.Removed || c.IsDead || !Config.IsManagedBot(c) || c.AIController is not HumanAIController) { continue; }
                if (c.IsMedic) { return; }
                float s = c.GetSkillLevel(Tags.MedicalSkill);
                if (s > skill || (s == skill && best != null && c.ID < best.ID)) { (best, skill) = (c, s); }
            }
            if (best == null || skill >= BasicSkill) { return; }
            basicSaid = true;
            Journal.Note(Journal.Hands, $"沒有醫官：{best.Name}（醫療 {skill:0}）只能做基本急救，重傷請玩家處理");
        }

        /// <summary>
        /// The Carry task's stake for a patient (§3.2: the patient's stake with WorkCarry; explicitstakes always on since 2.22.9),
        /// null without a patient. For the Carry offer's publisher (Teamwork.CarryOffer).
        /// </summary>
        internal static Stake? CarryStake(Character p)
        {
            if (p == null) { return null; }
            var s = CarePlan.LifeOf(p);
            return new Stake(s.Layer, s.Lives, s.Q, Weights.Default.WorkCarry, s.Prevented, s.Points, s.Uses, true);
        }

        /// <summary>A care follow-up job's appraisal (CarePlan.Deferred): the Treat appraisal for the job's patient, with the job's key and class.</summary>
        internal static Appraisal AppraiseCare(Character bot, WorkOffer offer) =>
            bot == null ? Appraisal.Blocked(CarePlan.BarWords(TreatBar.Unable)) : AppraiseTreat(bot, offer, GameClock.Now);

        /// <summary>A care follow-up grant (CarePlan.Deferred): the Treat grant's path (the patient off the ignore list, onto the reports, the gate's pause ended).</summary>
        internal static void GrantCare(BoardLease lease) => TreatGranted(lease);
    }
}
