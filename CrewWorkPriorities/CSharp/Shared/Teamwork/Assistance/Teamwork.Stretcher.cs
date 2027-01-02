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
        private static Dictionary<int, (WorkOffer Offer, Character Helper)> carries => Mine.carries;
        /// <summary>2.22.9 recheck 2 (r2b-1): game seconds the stretcher scan last reached its publishing pass (NaN: not this round).</summary>
        private static ref double carryPassAt => ref Mine.carryPassAt;

        /// <summary>2.22.9 recheck 2 (r2b-1): the board computes Carry (on or in shadow; not off, not isolated), so the scan publishes.</summary>
        internal static bool CarryComputed => WorkBoard.IsOn(WorkKind.Carry) || WorkBoard.IsShadow(WorkKind.Carry);

        /// <summary>
        /// 2.22.9 recheck 2 (r2b-1, live check 醫藥 (k)): null while fine; else the words: the board computes Carry, the
        /// stretcher scan is on and a crewmate lies downed at home, yet the scan has not passed its Carry gate for 10 s (a
        /// gate stopping the Carry offer in shadow, as before this fix; a boarding still counts as passed).
        /// </summary>
        internal static string CarryScanGap()
        {
            if (!Config.Enabled || !Config.IsAuthority || !Settings.Enabled || !Settings.Stretcher || !CarryComputed) { return null; }
            double now = GameClock.Now;
            if (!double.IsNaN(carryPassAt) && now - carryPassAt <= 10.0) { return null; }
            foreach (var c in Character.CharacterList)
            {
                if (c.Removed || c.IsDead || !c.IsIncapacitated || !c.IsHuman || !Patients.IsCrew(c) || !HomeScope.IsAtHome(c)) { continue; }
                return double.IsNaN(carryPassAt) ? $"{c.Name} 倒地，抬人掃描這回合還沒發過抬人工作" : $"{c.Name} 倒地，抬人掃描 {now - carryPassAt:0} 秒沒發抬人工作";
            }
            return null;
        }

        private static void ScanStretcher(Submarine mainSub, double now)
        {
            KeepCarries();
            // 2.22.6 (§3.3; merge, NOTES-K1 §5): with Carry on the board the scan publishes the Carry offer (the plan reads it
            // as its Carry step; the stretcher's destination is this file's rule) with the patient's stake, and the board picks
            // the carrier: the grant runs CarryAct (Teamwork.Board.cs). 2.22.9 (D1, rescueboard retired): the own pick and its
            // Leases.Request are deleted, so with Carry off the board nobody is sent with a stretcher (vanilla). 2.22.9 recheck 2
            // (r2b-1): the offer is still published with Carry in shadow (the board journals who it would send, the plan shows
            // its Carry step); only the board's own grant (Carry on) sends anyone.
            if (!CarryComputed) { return; }
            carryPassAt = now;
            foreach (var patient in Character.CharacterList)
            {
                if (patient.Removed || patient.IsDead || !Players.Helpless(patient) || !patient.IsHuman) { continue; }
                // 2.25.1: a player whose client left is no patient: his body is only taken out of a room that kills.
                bool left = !patient.IsIncapacitated;
                bool pressure = PressureEmergency(patient);
                if (WorldState.Boarded && !pressure) { continue; }
                if (pressure && !Awareness.Known(Awareness.Kind.Patient, patient)) { continue; }
                if (left && Safe(patient.CurrentHull)) { continue; }
                if (!(Patients.IsCrew(patient) || Passengers.TreatedNow(patient)) || patient.CurrentHull == null || !(HomeScope.IsAtHome(patient) || MayFetchAshore(patient, now))) { continue; }
                if (patient.SelectedBy != null || Surgery.Operating(patient)) { continue; }
                // By a treatment bed already, or on the way there (Surgery): left alone; one pushed out of range is not, and
                // neither is one whose room by the bed turned deadly (fire, flood: out of there first).
                if (Surgery.Active && ((!pressure && Surgery.InZone(patient) && Safe(patient.CurrentHull)) || Surgery.Carried(patient))) { continue; }
                string key = $"stretcher:{patient.ID}";
                // A previous routine transfer's cooldown must not keep someone in a new crush zone.
                if (pressure ? Running(key) : Busy(key, now)) { continue; }
                if (!left && !pressure && (BeingTreated(patient, null) || (!IsAshore(patient) && Caregivers().Any(m => Vector2.Distance(m.WorldPosition, patient.WorldPosition) < 300f)))) { continue; }
                var destination = Destination(patient, out string why, out var bed);
                if (destination == null || (destination == patient.CurrentHull && bed == null)) { continue; }
                // 2.21.0: a Carry task on the work board (published whenever it computes); a failure strikes the kind.
                try { WorkFeed.Publish(CarryOffer(patient, destination)); }
                catch (System.Exception e) { WorkBoard.Strike(WorkKind.Carry, e); }
            }
        }

        /// <summary>
        /// Starts the carry for <paramref name="helper"/> (the job, the treatment bed's, the log and the radio line); the
        /// objective, or null when it couldn't be added. <paramref name="board"/>: a board grant (CarryAct), no Errand claim
        /// (always so since 2.22.9; the parameter stays for the one caller's clarity).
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
            Speech.Say(helper, Talk.Report, Topic.Teamwork, $"{patient.DisplayName}倒下了，我把人拖去{to}。", $"cwpstretcher{patient.ID}", 60f, fresh: true,
                wanted: () => !patient.Removed && CarryReportCurrent(!patient.IsDead, Players.Helpless(patient), CarryRunning(key, helper)));
            return objective;
        }

        /// <summary>Some bot (not <paramref name="except"/>) is treating the patient (a medic, or a first-aider fetching medicine).</summary>
        internal static bool BeingTreated(Character patient, Character except, float within = float.MaxValue) =>
            Character.CharacterList.Any(c => c != except && c != patient && c.IsBot && c.AIController is HumanAIController ai &&
                MedicDuty.RescueTarget(ai) == patient && Vector2.Distance(c.WorldPosition, patient.WorldPosition) < within);

        /// <summary>
        /// 2.22.10.2 K3: the bot (not <paramref name="except"/>) treating the patient within <paramref name="within"/> px, as
        /// <see cref="BeingTreated"/> but without a query (the stretcher asks it every frame from GetPriority); null: none.
        /// </summary>
        internal static Character Treater(Character patient, Character except, float within)
        {
            if (patient == null) { return null; }
            foreach (var c in Character.CharacterList)
            {
                if (c == except || c == patient || !c.IsBot || c.AIController is not HumanAIController ai) { continue; }
                if (MedicDuty.RescueTarget(ai) == patient && Vector2.Distance(c.WorldPosition, patient.WorldPosition) < within) { return c; }
            }
            return null;
        }

        /// <summary>
        /// 2.22.10.2 K3 (CHALLENGE-2 E7): a stretcher job's end that did not bring the patient (AIObjectiveToBed.NotBrought):
        /// the settle's words, and its Carry task resolved as no longer needed with them (not done). Null: brought, or failed.
        /// Self-check: a carry called done whose patient never moved (the 12-21 false complete) is an audit mismatch.
        /// </summary>
        private static string CarryHanded(AIObjectiveToBed carry, Character patient, bool ok)
        {
            if (carry == null || patient == null) { return null; }
            if (carry.NotBrought is string words)
            {
                string said = $"沒拖到：{words}（{patient.Name} 在 {Room(patient)}）";
                if (carries.TryGetValue(patient.ID, out var c))
                {
                    carries.Remove(patient.ID);
                    WorkFeed.Resolve(c.Offer.Key, WorkOutcome.Gone, said);
                }
                return said;
            }
            if (ok && carry.NeverMoved)
            {
                Audit.Note(Audit.Category.Mismatch, Audit.Mechanism.Errand, $"carrynotmoved|{patient.ID}",
                    $"傷患後送標成完成，但 {patient.Name} 還在原地（{Room(patient)}），不是被拖過去的");
            }
            return null;
        }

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
            // 2.25.2: down in a friendly outpost: aboard first, the rest is decided there.
            if (PressureEmergency(patient)) { why = "這裡會要命"; return PressureExit(patient); }
            if (IsAshore(patient)) { why = "倒在據點裡"; return AboardFrom(patient); }
            var here = patient.CurrentHull;
            bool local = Patients.StaysInPlace(patient);
            bool reachable(Hull room) => Patients.TransferAllowed(local, here, room) && HomeScope.IsHome(room.Submarine) &&
                !float.IsPositiveInfinity(HullChart.Seconds(here, room));
            bool deadly = !Safe(here);
            var free = Caregivers().Where(m => MedicDuty.RescueTarget((HumanAIController)m.AIController) == null).ToList();
            bool medicComing = free.Any(m => Vector2.Distance(m.WorldPosition, patient.WorldPosition) < MedicNear && reachable(m.CurrentHull));
            // 2.25.2: no time for a bed and a surgeon who can: cut where they lie, not dragged off to the next medic meanwhile.
            if (!deadly && (medicComing || Surgery.CutHere(patient))) { return null; }
            Surgery.Plan plan = null;
            var decision = Surgery.Settings.Stretcher ? Surgery.Decide(patient, null, Surgery.Examined(patient), out plan) : Surgery.Decision.None;
            if (decision == Surgery.Decision.Go && reachable(plan.Station.Hull))
            {
                why = plan.Why;
                bed = plan;
                return plan.Station.Hull;
            }
            // A safe treatment room is not abandoned merely because a doctor started treating someone elsewhere.
            if (KeepCareRoom(!deadly, decision == Surgery.Decision.InPlace, Surgery.Active && Surgery.Stations.Any(s => Surgery.SameRoom(here, s)))) { return null; }
            // The medic is treating someone else: bring the patient there (a treatment station). Not for convenience
            // through water or danger (the patient lies with the head at the floor): only out of a room that is killing them.
            bool safeRoom(Hull room) => room != here && reachable(room) && Safe(room) &&
                (deadly || Surgery.DragRouteSafe(patient, null, room, room, out _));
            var busy = Caregivers().FirstOrDefault(m => MedicDuty.RescueTarget((HumanAIController)m.AIController) is Character other &&
                other != patient && safeRoom(m.CurrentHull));
            if (busy != null)
            {
                why = $"醫師 {busy.Name} 正在 {busy.CurrentHull.DisplayName?.Value} 治療別人";
                return busy.CurrentHull;
            }
            var medbay = Storage.MedicalHull(patient.WorldPosition, room => (local || WorldState.IsCrewSub(room.Submarine)) && safeRoom(room));
            if (medbay != null)
            {
                why = deadly ? "這裡會要命" : free.Count == 0 ? "醫師都在忙" : "醫師離得遠";
                return medbay;
            }
            if (deadly)
            {
                why = "這裡會要命";
                // The nearest safe room at home, the patient's own place first (HomeScope.RankBreathable, as the drag to air).
                var place = HomeScope.PlaceOf(patient.Submarine);
                return Hull.HullList.Where(h => h != here && reachable(h) && Safe(h) && OutsideRescue.Settled(h))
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
            // 2.25.2: ashore nobody else can treat them (vanilla's first aid stays on its own sub and team): a life as well.
            bool pressure = PressureEmergency(patient);
            bool ashore = IsAshore(patient), deadly = pressure || ashore || !Safe(patient.CurrentHull);
            // 2.22.10.1: the patient's deadline (a downed player's round clock included).
            double deadline = Triage.Deadline(patient);
            float clock = double.IsInfinity(deadline) ? float.PositiveInfinity : (float)System.Math.Max(1.0, deadline);
            var stake = Patients.CarryStake(patient);
            if (pressure)
            {
                var room = patient.CurrentHull;
                clock = PressureClock(clock, room.LethalPressure > 0f ? 0f : SuitRun.KnownLethal(room));
                stake = new Stake(Layer.Life, 1f, Weights.Default.LifeQ, Weights.Default.WorkCarry);
            }
            var needs = WorkNeeds.BothHands | (ashore ? WorkNeeds.Far : WorkNeeds.None) | (Patients.KindOf(patient) == PatientKind.Player ? WorkNeeds.ForPlayer : WorkNeeds.None);
            // 2.22.6 (merge, NOTES-K1 §5, SPEC §3.2): the patient's stake with WorkCarry (null: Stakes.Default).
            return new WorkOffer(new WorkKey(WorkKind.Carry, patient.ID), $"抬人 {patient.Name} → {Storage.HullName(destination)}", "協作", deadly ? 400f : 40f, clock,
                patient.CurrentHull?.ID ?? 0, deadly ? WorkClass.Life : WorkClass.Support, needs, Continuity.Discrete, ttl: 3f, floor: pressure, stake: stake);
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
