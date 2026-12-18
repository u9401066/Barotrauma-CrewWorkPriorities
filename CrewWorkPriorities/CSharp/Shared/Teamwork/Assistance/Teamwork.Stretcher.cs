using Barotrauma;
using Microsoft.Xna.Framework;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The downed carried to a medic or to a safe room, at home (aboard, and in our station while it is home): the crew and
    /// whoever the crew treats (2.20.7: Patients.InCare, so the station's dwellers too, only within the station).
    /// </summary>
    internal static partial class Teamwork
    {
        /// <summary>2.21.0: the Carry tasks of running stretcher jobs (patient id → the offer), kept up while the job runs.</summary>
        private static readonly Dictionary<int, (WorkOffer Offer, Character Helper)> carries = new Dictionary<int, (WorkOffer, Character)>();

        private static void ScanStretcher(Submarine mainSub, double now)
        {
            KeepCarries();
            // 2.22.6 (§3.3; merge, NOTES-K1 §5): with <CareFixes rescueboard> on and Carry on the board the scan still publishes
            // the Carry offer (the plan reads it as its Carry step; the stretcher's destination is this file's rule) with the
            // patient's stake, and the board picks the carrier: the grant runs CarryAct (Teamwork.Board.cs). No own pick or
            // Leases.Request then.
            if (WorldState.Boarded) { return; }
            bool onBoard = CarryOnBoard;
            foreach (var patient in Character.CharacterList)
            {
                if (patient.Removed || patient.IsDead || !patient.IsIncapacitated || !patient.IsHuman) { continue; }
                if (!(Patients.IsCrew(patient) || Passengers.TreatedNow(patient)) || patient.CurrentHull == null || !HomeScope.IsAtHome(patient)) { continue; }
                if (patient.SelectedBy != null || Surgery.Operating(patient)) { continue; }
                // By a treatment bed already, or on the way there (Surgery): left alone; one pushed out of range is not, and
                // neither is one whose room by the bed turned deadly (fire, flood: out of there first).
                if (Surgery.Active && ((Surgery.InZone(patient) && Safe(patient.CurrentHull)) || Surgery.Carried(patient))) { continue; }
                string key = $"stretcher:{patient.ID}";
                if (Busy(key, now)) { continue; }
                if (BeingTreated(patient, null) || Caregivers().Any(m => Vector2.Distance(m.WorldPosition, patient.WorldPosition) < 300f)) { continue; }
                var destination = Destination(patient, out string why, out var bed);
                if (destination == null || (destination == patient.CurrentHull && bed == null)) { continue; }
                // A dweller stays in the station (out of it they would be nobody's patient).
                if (Patients.StaysInPlace(patient) && destination.Submarine != patient.CurrentHull.Submarine) { continue; }
                // 2.21.0: a Carry task on the work board (published whenever it computes); its helper asked through the
                // board with Carry on (CarryByBoard), 2.20.7's pick otherwise or when the board's code fails (WorkBoard.Guard).
                var offer = CarryOffer(patient, destination);
                if (WorkBoard.Active)
                {
                    try { WorkFeed.Publish(offer); }
                    catch (System.Exception e) { WorkBoard.Strike(WorkKind.Carry, e); }
                }
                if (onBoard)
                {
                    // 2.22.6 recheck 4 (r4b-1): CarryByBoard's block from before rescueboard went on mid-round is cleared (the
                    // board never blocks Carry; a kept block would stop it granting the carry).
                    if (WorkBoard.Active) { WorkFeed.Block(offer.Key, null); }
                    continue;
                }
                bool started = false;
                WorkBoard.Guard(WorkKind.Carry,
                    () => started = CarryByBoard(patient, destination, why, bed, key, offer, now),
                    () =>
                    {
                        var helper = PickHelper(patient.WorldPosition, StretcherPriority, c => !WorldState.IsCaregiver(c) && WorldState.HasHands(c, both: true), except: patient,
                            cls: offer.Class);
                        started = helper != null && StartStretcher(helper, patient, destination, why, bed, key, now) != null;
                    });
                if (started) { return; }
            }
        }

        /// <summary>
        /// Starts the carry for <paramref name="helper"/> (the job, the treatment bed's, the log and the radio line); the
        /// objective, or null when it couldn't be added. <paramref name="board"/>: a board grant (CarryAct), no Errand claim.
        /// 2.22.6 (P3): the room carry is AIObjectiveToBed's room mode (the old AIObjectiveStretcher's steps).
        /// </summary>
        private static AIObjective StartStretcher(Character helper, Character patient, Hull destination, string why, Surgery.Plan bed, string key, double now,
            bool board = false)
        {
            var manager = ((HumanAIController)helper.AIController).ObjectiveManager;
            string to = destination.DisplayName?.Value ?? "?";
            if (bed != null)
            {
                // To the bed, not just into its room (the foot of the ladder is out of its range).
                var toBed = new AIObjectiveToBed(helper, manager, patient, bed.Station, StretcherPriority, keepHold: false);
                Start(Kind.Stretcher, key, helper, patient, null, toBed, $"{Room(patient)} → {to} 的病床", StretcherCooldown, now, board);
                if (!manager.Objectives.Contains(toBed)) { return null; }
                Surgery.StartJob(patient, bed, helper, Surgery.How.Stretcher);
                Log.Line($"[CWP 協作] 傷患後送：{patient.Name} 倒在 {Room(patient)}（{why}）→ {helper.Name} 把人拖到 {to} 的病床旁", Color.LightBlue);
                return toBed;
            }
            var objective = new AIObjectiveToBed(helper, manager, patient, destination, StretcherPriority);
            Start(Kind.Stretcher, key, helper, patient, null, objective, $"{Room(patient)} → {to}", StretcherCooldown, now, board);
            if (!manager.Objectives.Contains(objective)) { return null; }
            Log.Line($"[CWP 協作] 傷患後送：{patient.Name} 倒在 {Room(patient)}（{why}）→ {helper.Name} 把人拖到 {to}", Color.LightBlue);
            Speech.Say(helper, Talk.Report, Topic.Teamwork, $"{patient.DisplayName}倒下了，我把人拖去{to}。", $"cwpstretcher{patient.ID}", 60f, fresh: true);
            return objective;
        }

        /// <summary>Some bot (not <paramref name="except"/>) is treating the patient (a medic, or a first-aider fetching medicine).</summary>
        internal static bool BeingTreated(Character patient, Character except, float within = float.MaxValue) =>
            Character.CharacterList.Any(c => c != except && c != patient && c.IsBot && c.AIController is HumanAIController ai &&
                MedicDuty.RescueTarget(ai) == patient && Vector2.Distance(c.WorldPosition, patient.WorldPosition) < within);

        private static IEnumerable<Character> Caregivers() =>
            Character.CharacterList.Where(c => c.IsBot && WorldState.IsCaregiver(c) && WorldState.IsAvailable(c) && c.AIController is HumanAIController);

        /// <summary>
        /// Where the downed patient should go: out of a room that is killing them; to the medic busy with someone else;
        /// to the medbay when no medic is free nearby. Null: stay (the medic is coming, or there's nowhere better). A patient
        /// better off by a treatment bed goes there first (<paramref name="bed"/>: next to it, also within its own room).
        /// </summary>
        private static Hull Destination(Character patient, out string why, out Surgery.Plan bed)
        {
            why = null;
            bed = null;
            var here = patient.CurrentHull;
            bool deadly = !Safe(here);
            var free = Caregivers().Where(m => MedicDuty.RescueTarget((HumanAIController)m.AIController) == null).ToList();
            bool medicComing = free.Any(m => Vector2.Distance(m.WorldPosition, patient.WorldPosition) < MedicNear);
            if (!deadly && medicComing) { return null; }
            if (Surgery.Settings.Stretcher && Surgery.Decide(patient, null, Surgery.Examined(patient), out var plan) == Surgery.Decision.Go)
            {
                why = plan.Why;
                bed = plan;
                return plan.Station.Hull;
            }
            // The medic is treating someone else: bring the patient there (a treatment station). Not for convenience
            // through water or danger (the patient lies with the head at the floor): only out of a room that is killing them.
            var busy = Caregivers().Select(m => (m, MedicDuty.RescueTarget((HumanAIController)m.AIController))).FirstOrDefault(x => x.Item2 != null && x.Item2 != patient).m;
            if (busy?.CurrentHull != null && busy.CurrentHull != here && Safe(busy.CurrentHull) && HomeScope.IsHome(busy.CurrentHull.Submarine) &&
                (deadly || Surgery.DragRouteSafe(patient, null, busy.CurrentHull, busy.CurrentHull, out _)))
            {
                why = $"醫師 {busy.Name} 正在 {busy.CurrentHull.DisplayName?.Value} 治療別人";
                return busy.CurrentHull;
            }
            var medbay = Storage.MedicalHull(patient.WorldPosition);
            if (medbay != null && medbay != here && Safe(medbay) && (deadly || free.Count == 0 || !medicComing) &&
                (deadly || Surgery.DragRouteSafe(patient, null, medbay, medbay, out _)))
            {
                why = deadly ? "這裡會要命" : free.Count == 0 ? "醫師都在忙" : "醫師離得遠";
                return medbay;
            }
            if (deadly)
            {
                why = "這裡會要命";
                // The nearest safe room at home, the patient's own place first (HomeScope.RankBreathable, as the drag to air).
                var place = HomeScope.PlaceOf(patient.Submarine);
                return Hull.HullList.Where(h => h != here && HomeScope.IsHome(h.Submarine) && Safe(h) && OutsideRescue.Settled(h))
                    .OrderBy(h => HomeScope.RankBreathable(Vector2.Distance(h.WorldPosition, patient.WorldPosition), HomeScope.PlaceOf(h.Submarine) == place, h.OxygenPercentage, 0f, false))
                    .FirstOrDefault();
            }
            return null;
        }

        /// <summary>No fire, breathable, not flooding, no known intruder.</summary>
        internal static bool Safe(Hull hull) =>
            hull != null && hull.FireSources.Count == 0 && hull.WaterPercentage < 40f && hull.OxygenPercentage > 30f && hull.LethalPressure <= 0f &&
            !WorldState.Intruders.Any(e => (e.CurrentHull ?? e.AnimController?.CurrentHull) == hull);

        // ---------------- 2.21.0: the Carry kind on the work board ----------------

        /// <summary>The Carry task for a downed patient: Life out of a room that is killing them, else Support; their clock; a player's task for a player.</summary>
        internal static WorkOffer CarryOffer(Character patient, Hull destination)
        {
            bool deadly = !Safe(patient.CurrentHull);
            var outlook = Triage.Of(patient);
            float clock = double.IsInfinity(outlook.Death) ? float.PositiveInfinity : (float)System.Math.Max(1.0, outlook.Death);
            var needs = WorkNeeds.BothHands | (Patients.KindOf(patient) == PatientKind.Player ? WorkNeeds.ForPlayer : WorkNeeds.None);
            // 2.22.6 (merge, NOTES-K1 §5, SPEC §3.2): the patient's stake with WorkCarry (explicitstakes on; null: Stakes.Default).
            return new WorkOffer(new WorkKey(WorkKind.Carry, patient.ID), $"抬人 {patient.Name} → {Storage.HullName(destination)}", "協作", deadly ? 400f : 40f, clock,
                patient.CurrentHull?.ID ?? 0, deadly ? WorkClass.Life : WorkClass.Support, needs, Continuity.Discrete, ttl: 3f, stake: Patients.CarryStake(patient));
        }

        /// <summary>
        /// Carry on: 2.20.7's helper pick (plus the mind's term on its distance), asked through the board; the next one on a
        /// refusal, the least unwilling drafted when all of them declined. Started: the stretcher job bound to the lease.
        /// </summary>
        private static bool CarryByBoard(Character patient, Hull destination, string why, Surgery.Plan bed, string key, WorkOffer offer, double now)
        {
            var need = FreeNeed.For(offer);
            var refused = new HashSet<Character>();
            var declined = new List<Character>();
            var words = new List<string>();
            for (int tries = 0; tries < 4; tries++)
            {
                var helper = PickHelper(patient.WorldPosition, StretcherPriority, c => !refused.Contains(c) && !WorldState.IsCaregiver(c) && WorldState.HasHands(c, both: true),
                    c => HelperCost(c, patient, offer), except: patient, cls: offer.Class);
                if (helper == null) { break; }
                // R23 legacy rescueboard
                var verdict = Leases.Request(helper, offer, need, $"{offer.Label}（{why}）", null, () => CarryRunning(key, helper), out var lease, out string no);
                if (verdict != AdmitVerdict.Refuse) { return CarryStarted(helper, lease, patient, destination, why, bed, key, offer, now); }
                refused.Add(helper);
                words.Add($"{helper.Name} {no}");
                if (Minds.Declined(helper, offer.Key)) { declined.Add(helper); }
            }
            if (declined.Count > 0 && declined.Count == refused.Count)
            {
                var drafted = declined[0];
                if (Leases.Draft(drafted, offer, need, $"{offer.Label}（{why}；大家都不想去）", null, () => CarryRunning(key, drafted), out var lease, out _) != AdmitVerdict.Refuse)
                {
                    return CarryStarted(drafted, lease, patient, destination, why, bed, key, offer, now);
                }
            }
            WorkFeed.Block(offer.Key, words.Count == 0 ? "沒有空手的人能抬" : $"沒人接：{string.Join("；", words.Take(3))}");
            return false;
        }

        /// <summary>The helper's cost: 2.20.7's distance (climbing counts double) plus the mind's term in the same unit.</summary>
        private static float HelperCost(Character c, Character patient, WorkOffer offer)
        {
            float d = Distance(c.WorldPosition, patient.WorldPosition);
            float term = Minds.Term(c, offer, d);
            return float.IsNaN(term) || float.IsInfinity(term) ? d : d + term;
        }

        /// <summary>The granted carry starts and is bound to its lease (it couldn't: the lease goes).</summary>
        private static bool CarryStarted(Character helper, BoardLease lease, Character patient, Hull destination, string why, Surgery.Plan bed, string key, WorkOffer offer, double now)
        {
            var objective = StartStretcher(helper, patient, destination, why, bed, key, now);
            if (objective == null)
            {
                if (lease != null) { Leases.Release(lease, LeaseEnd.Released, "抬不了"); }
                return false;
            }
            if (lease != null) { Executor.Bind(lease, objective); }
            carries[patient.ID] = (offer, helper);
            WorkFeed.Block(offer.Key, null);
            return true;
        }

        /// <summary>The helper's stretcher job for this patient is under way (the Carry lease's presence).</summary>
        private static bool CarryRunning(string key, Character helper) =>
            jobs.Any(j => j.Key == key && j.Helper == helper && !j.Objective.Abandon && !j.Objective.IsCompleted);

        /// <summary>Keeps the Carry tasks of running jobs on the board and resolves the ones that are over (every Teamwork update).</summary>
        private static void KeepCarries()
        {
            if (carries.Count == 0) { return; }
            foreach (var (id, carry) in carries.ToList())
            {
                if (CarryRunning($"stretcher:{id}", carry.Helper))
                {
                    if (WorkBoard.Active) { WorkFeed.Publish(carry.Offer); }
                    continue;
                }
                carries.Remove(id);
                WorkFeed.Resolve(carry.Offer.Key, WorkOutcome.Done, "抬人結束");
            }
        }

        /// <summary>
        /// The Carry spec's end: a carry taken from its helper (more urgent work, a player order, hurt, a player took the
        /// patient) drops its stretcher objective (the patient is let go); a resolved, released or reset one finishes as 2.20.7's.
        /// </summary>
        internal static void CarryEnded(BoardLease lease, LeaseEnd end, string why)
        {
            if (lease?.Bot == null || end is LeaseEnd.Done or LeaseEnd.Released or LeaseEnd.Reset or LeaseEnd.Relieved or LeaseEnd.Expired) { return; }
            string key = $"stretcher:{lease.Key.Target}";
            foreach (var job in jobs.Where(j => j.Key == key && j.Helper == lease.Bot && !j.Objective.IsCompleted))
            {
                job.Objective.Abandon = true;
                Log.Line($"[CWP 協作] 傷患後送：{job.Helper.Name} 放下 {job.Client?.Name}（{why}）", Color.Orange);
            }
        }
    }
}
