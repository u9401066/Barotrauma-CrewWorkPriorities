// contract 2.22.6 C0 (SPEC-2.22.6 §3.4, §4.3; the spec's Medical/Plan/Casualty.Feed.cs is here: every part of Casualty lives in
// Medical/Casualty). Owner after fan-out: K1 (the HazardSignals of §3.4 from each Life plan, once a second, into
// IncidentBook.ObserveHazard(IncidentKind.Casualty, patient ID, …) (careplan always on since 2.22.9); its Perf.Own("傷患事故")).
// Wiring (C0, integrator): IncidentBook.Sources += Casualty.Feed (App/Wiring.cs), after the breach and fire feeds. Hot path
// (tools/hotpaths.txt): no LINQ, no lambda, no allocation (the lists are reused; the book's reason callbacks are cached).
// 2.22.6 K1: written. The incident never speaks (IncidentBook.VoicesFor is false for it); the medical lines speak. A patient's
// death is Present false and Contained false, so a live run vanishes (Retired) and the death stays Audit.Lost's.
// Ref R74 (incident command "one incident, one owner", extends R58, R59; idea only): one run per patient, its Deferred the plan's reason.
using Barotrauma;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>The casualty incident's feed (2.22.6 §3.4, C4): one hazard-table run per patient whose care is a life.</summary>
    internal static partial class Casualty
    {
        /// <summary>The feed's time (the 效能 line).</summary>
        private static readonly Perf.Slot feedPerf = Perf.Own("傷患事故");
        /// <summary>Scratch: the live plans.</summary>
        private static readonly List<CarePlan.Plan> feedPlans = new List<CarePlan.Plan>();
        /// <summary>Scratch: this second's keys (the Life plans' patients and the live runs').</summary>
        private static readonly List<int> feedKeys = new List<int>();
        /// <summary>Scratch: the keys already listed.</summary>
        private static readonly HashSet<int> feedListed = new HashSet<int>();
        /// <summary>Scratch: the live casualty runs.</summary>
        private static readonly List<(int Key, IncidentState State)> feedLive = new List<(int, IncidentState)>();

        /// <summary>The patient being observed (set only around one ObserveHazard call), for the book's reason callbacks.</summary>
        private static ref Character observing => ref Mine.observing;
        /// <summary>The observed patient's hand on them (null: none).</summary>
        private static ref Character observingHand => ref Mine.observingHand;
        /// <summary>The observed patient's plan reason (null: none).</summary>
        private static ref string observingWhy => ref Mine.observingWhy;
        /// <summary>The observed patient's signals.</summary>
        private static ref HazardSignals observed => ref Mine.observed;
        /// <summary>The book's begin reason (cached: no allocation per second).</summary>
        private static readonly Func<string> FeedBegins = BeginWords;
        /// <summary>The book's change reason (cached: no allocation per second).</summary>
        private static readonly Func<IncidentState, string> FeedWhy = ChangeWords;

        /// <summary>Once a second from the incident book's sources: each Life plan's signals (Present, Assigned, OnSite, Contained, Recovered, Deferred), and every live run's.</summary>
        internal static void Feed(double now)
        {
            if (!Config.IsAuthority || !Config.Enabled) { return; }
            long started = Perf.Begin();
            feedPlans.Clear();
            feedKeys.Clear();
            feedListed.Clear();
            CarePlan.Of(feedPlans);
            for (int i = 0; i < feedPlans.Count; i++)
            {
                var plan = feedPlans[i];
                if (plan.Patient == null || !plan.Life || plan.FollowUp) { continue; }
                if (feedListed.Add(plan.Patient.ID)) { feedKeys.Add(plan.Patient.ID); }
            }
            feedLive.Clear();
            IncidentBook.Of(IncidentKind.Casualty, feedLive);
            for (int i = 0; i < feedLive.Count; i++)
            {
                if (feedListed.Add(feedLive[i].Key)) { feedKeys.Add(feedLive[i].Key); }
            }
            for (int i = 0; i < feedKeys.Count; i++) { ObserveCasualty(feedKeys[i], now); }
            feedPlans.Clear();
            Perf.End(feedPerf, started);
        }

        /// <summary>A real handoff can outlive the Treat lease. A queued operation, tool run or abandoned objective cannot.</summary>
        internal static Character Bedside(Character p)
        {
            if (p == null || p.Removed || p.IsDead) { return null; }
            var op = Surgery.OpOf(p);
            if (op != null && op.Patient == p && op.Objective is AIObjectiveOperate action && action.Op == op &&
                action.Patient == p && action.character == op.Hands && !action.Abandon && !action.IsCompleted &&
                Surgery.HandsOn(p)) { return op.Hands; }

            // A bedside hand after closing, or an actual transfer. Merely selecting a character is not care.
            var hand = p.SelectedBy;
            if (hand == null) { return MedicDuty.EscortHand(p); }
            if (hand.Removed || hand.IsDead || hand.IsIncapacitated || hand.SelectedCharacter != p) { return null; }
            if (Surgery.Dragging(hand, p) || Assigned(new WorkKey(WorkKind.Carry, p.ID)) == hand)
            {
                return Resuscitation.UncoveredArrest(p) == null ? hand : null;
            }
            return hand.AIController is HumanAIController ai && (MedicDuty.RescueTarget(ai) == p || MedicDuty.EscortAtSide(hand, p)) ? hand : null;
        }

        /// <summary>A parked assignment needs another hand. An active one can still be on the way.</summary>
        private static Character Assigned(WorkKey key) => OpenWork.CareHolder(Leases.Holder(key));

        /// <summary>
        /// One patient's signals (§3.4): Present = the Treat task is Life class; Assigned = a Treat, Carry or outside rescue
        /// hand on them or a player treating them (F7); OnSite = that hand is with them; Contained = alive and no longer Life;
        /// Recovered = alive with no Treat task or only the follow-up left; Deferred = the plan's one reason.
        /// </summary>
        private static void ObserveCasualty(int key, double now)
        {
            var plan = CarePlan.OfId(key);
            var p = plan?.Patient ?? (key > 0 && key <= ushort.MaxValue ? Entity.FindEntityByID((ushort)key) as Character : null);
            bool alive = p != null && !p.Removed && !p.IsDead;
            bool present = alive && plan != null && plan.Life && !plan.FollowUp;
            Character hand = null;
            bool onSite = false;
            if (alive)
            {
                hand = Bedside(p) ?? (present ? PlayerWatch.Treating(p) : null);
                if (hand == null)
                {
                    var treat = Assigned(Patients.TreatKey(p));
                    var carry = Assigned(new WorkKey(WorkKind.Carry, key));
                    var outside = Assigned(new WorkKey(WorkKind.Job, key, (int)ErrandSource.OutsideRescue))
                        ?? Assigned(new WorkKey(WorkKind.Errand, key, (int)ErrandSource.OutsideRescue));
                    // Transfer work stays assigned, but a carrier alone cannot cover an arrest.
                    if (outside?.SelectedCharacter == p && Resuscitation.UncoveredArrest(p) == null) { hand = outside; }
                    else if (treat?.AIController is HumanAIController ai && MedicDuty.RescueTarget(ai) == p && treat.SelectedCharacter == p) { hand = treat; }
                    onSite = hand != null;
                    hand ??= treat ?? carry ?? outside;
                }
                else { onSite = true; }
            }
            bool contained = alive && !present;
            bool recovered = alive && (plan == null || plan.FollowUp);
            string deferred = present ? plan.Why : null;
            observing = p;
            observingHand = hand;
            observingWhy = deferred;
            observed = new HazardSignals(present, hand != null, onSite, contained, recovered, deferred);
            IncidentBook.ObserveHazard(IncidentKind.Casualty, key, p != null ? p.Name : "", observed, now, FeedWhy, FeedBegins);
            observing = null;
            observingHand = null;
            observingWhy = null;
        }

        /// <summary>Why the observed run began (the journal's reason; asked only once).</summary>
        private static string BeginWords() => observingWhy != null ? $"有生命危險（{observingWhy}）" : "有生命危險";

        /// <summary>Why the observed run changed into <paramref name="to"/> (the journal's reason; asked only on a change).</summary>
        private static string ChangeWords(IncidentState to)
        {
            switch (to)
            {
                case IncidentState.Assigned:
                    return observingHand != null ? $"{observingHand.Name} 接手" : "有人接手";
                case IncidentState.Working:
                    return observingHand != null ? $"{observingHand.Name} 到病人身邊" : "到場";
                case IncidentState.Unstaffed:
                    return observingWhy ?? "沒有人接";
                case IncidentState.Contained:
                    return "脫離生命危險";
                case IncidentState.Recovered:
                    return "治療工作結束";
                case IncidentState.Closed:
                    return $"恢復 {IncidentRules.RecoveredFor:0} 秒";
                case IncidentState.Detected:
                    return "又有生命危險";
                case IncidentState.Retired:
                    return observing == null || observing.Removed ? "病人不在了" : observing.IsDead ? "病人死亡" : observed.Present ? "又有生命危險，另開一件" : "結束";
                default:
                    return "";
            }
        }
    }
}
