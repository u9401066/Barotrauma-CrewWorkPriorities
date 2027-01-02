// 2.22.6 K3 (SPEC-2.22.6 §3.3 "Carry", §3.5, §4.3, P3; contract C0; 2.22.9 D1: rescueboard retired, its off path deleted). With the board's jobs on, the
// medic's resupply (醫療補給) is one Support BoardJob per caregiver who has patients waiting and no medicine (Sub =
// ErrandSource.Teamwork 19, Target = the caregiver; 40 points: the default stake of its class), the spare the nearest one to the
// caregiver (2.22.10.2 K1: SupplySource's pick for a delivery, a rescue's draw, claimed by the job), found again at most every 2 s. Teamwork.PickHelper's rules are the
// appraisal (its blocks, the trip to the spare and on to the caregiver as seconds); the grant runs the existing
// AIObjectiveHandOver through the actuator, registered as a Teamwork job without the RosterSweep claim. The stretcher is the
// executor of the plan's Carry offer (K1 publishes it; K1's CarryBoardSpec acts through CarryAct): the bed transfer
// (AIObjectiveToBed, Surgery's job) or the room mode (the old AIObjectiveStretcher's steps), by the 2.22.5 destination rule.
// CarryEnded stays the end. The other Teamwork errands (take-over, supply, ammo, clear path, battery, the CPR runner) are not
// medical errands of §3.5 and keep their 2.22.5 path. Wiring (C0, integrator): Publish through App/BoardKinds.MedicalJobs.
using Barotrauma;
using Microsoft.Xna.Framework;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>Teamwork's medical jobs on the board and the stretcher's act for a board-granted Carry (2.22.6 §3.3, §3.5).</summary>
    internal static partial class Teamwork
    {
        /// <summary>The report group of the resupply job.</summary>
        private const string SupplyGroup = "醫療補給";
        /// <summary>The spare is looked for again at most this often (a walk over the item list).</summary>
        private const double SpareEvery = 2.0;
        /// <summary>The hand-over itself, as in RunSeconds.</summary>
        private const float HandOverSeconds = 2f;

        /// <summary>The medic's resupply goes through the board: the board's jobs on (2.22.9 D1: off, nobody runs it, vanilla).</summary>
        private static bool SupplyOnBoard => BoardJobs.On;

        /// <summary>
        /// The plan's Carry offer carries the downed (Carry on the board). 2.22.9 (D1): the old stretcher pick and the
        /// actuator's fall-back to it are deleted; off, nobody is sent with a stretcher (vanilla).
        /// </summary>
        internal static bool CarryOnBoard => WorkBoard.IsOn(WorkKind.Carry);

        /// <summary>One caregiver's resupply job.</summary>
        private sealed class SupplyJob
        {
            /// <summary>Who needs the medicine.</summary>
            public Character Medic;
            /// <summary>The job on the board.</summary>
            public BoardJob Job;
            /// <summary>The spare to bring (null: none found).</summary>
            public Item Spare;
            /// <summary>When the spare was looked for.</summary>
            public double SpareAt = double.NegativeInfinity;
        }

        /// <summary>The resupply jobs by caregiver.</summary>
        private static Dictionary<Character, SupplyJob> supplyBoard => Mine.supplyBoard;
        /// <summary>Caregivers whose job is to be forgotten (reused).</summary>
        private static List<Character> supplyGone => Mine.supplyGone;

        /// <summary>Once a second from the board jobs' sources: a resupply job for each caregiver ScanMedic would serve.</summary>
        internal static void Publish(double now)
        {
            if (!SupplyOnBoard || !Config.Enabled || !Config.IsAuthority || !Settings.Enabled || !Settings.MedicSupply || Submarine.MainSub == null) { return; }
            // The crew and whoever the crew treats, at home, needing care (ScanMedic's list): how many, and one of them.
            int waiting = 0;
            Character one = null;
            foreach (var p in Character.CharacterList)
            {
                if (!(Patients.IsCrew(p) || Passengers.TreatedNow(p)) || !HomeScope.IsAtHome(p) || !NeedsCare(p)) { continue; }
                waiting++;
                one = p;
            }
            if (waiting > 0)
            {
                foreach (var medic in Character.CharacterList)
                {
                    if (!medic.IsBot || !WorldState.IsCaregiver(medic) || !WorldState.IsAvailable(medic) || medic.AIController is not HumanAIController) { continue; }
                    // The medic hurt as well doesn't count itself; somebody else must need it.
                    if (waiting == 1 && one == medic) { continue; }
                    PublishSupply(medic, now);
                }
            }
            PruneSupply();
        }

        /// <summary>The caregiver's job this second, while it has no medicine and the cooldown since the last run is over (or its run goes on).</summary>
        private static void PublishSupply(Character medic, double now)
        {
            string key = $"medic:{medic.ID}";
            bool running = Running(key);
            if (!running)
            {
                if (!Config.IsManagedBot(medic) || !HomeScope.IsAtHome(medic) || medic.Inventory == null || IsHelper(medic)) { return; }
                if (cooldown.TryGetValue(key, out double until) && now < until) { return; }
                if (SpecificDelivery(medic)) { return; }
                // A banned item (medical.xml <Ban>, 2.20.5) is no medicine: neither what the medic carries nor what is brought.
                if (Carries(medic, i => ItemCatalog.Of(i)?.IsMedicine == true && i.Condition > 0f && !ItemBans.Banned(i.Prefab))) { return; }
            }
            if (!supplyBoard.TryGetValue(medic, out var job)) { supplyBoard[medic] = job = NewSupplyJob(medic, key); }
            if (!running && now - job.SpareAt >= SpareEvery)
            {
                job.SpareAt = now;
                job.Spare = SupplySource.Pick(SupplyMatch, SupplyAsk.Delivery(medic, DrawNeed.Rescue, 0, SupplyKey(medic)), out _);
            }
            if (job.Spare == null || job.Spare.Removed || (!running && !SpareAvailable(job.Spare, SupplyKey(medic)))) { return; }
            job.Job.About = job.Spare; // 2.25.0: the next spare is another try
            job.Job.Offer = new WorkOffer(SupplyKey(medic), $"醫療補給 → {medic.Name}", "Teamwork",
                LeaseRules.ClassValue(WorkClass.Support), siteHull: job.Spare.CurrentHull?.ID ?? 0, cls: WorkClass.Support, ttl: 3f);
            BoardJobs.Publish(job.Job);
        }

        /// <summary>Keep a second runner from fetching generic supplies while Help is bringing the specific item.
        /// A hand-over already in progress finishes. The existing Help publisher owns cancellation and reassignment.</summary>
        internal static bool SpecificDelivery(Character medic)
        {
            if (!Leases.Holds(medic, WorkKind.Treat)) { return false; }
            Leases.AllInto(medic, runnerLeases);
            bool waiting = false;
            foreach (var lease in runnerLeases)
            {
                if (lease.Kind != WorkKind.Treat || lease.State == LeaseState.Parked) { continue; }
                var help = new WorkKey(WorkKind.Help, lease.Key.Target);
                if (WorkFeed.TryGet(help, out var entry) && entry.IsLive && Leases.Holder(help) is BoardLease delivery &&
                    delivery.State != LeaseState.Parked && delivery.Bot is Character runner && runner != medic && !runner.Removed && !runner.IsDead)
                {
                    waiting = true;
                    break;
                }
            }
            runnerLeases.Clear();
            return waiting;
        }

        /// <summary>The resupply job's key: its offer, and (2.22.10.2 K1) its claim on the spare it brings.</summary>
        private static WorkKey SupplyKey(Character medic) => new WorkKey(WorkKind.Job, medic.ID, (int)ErrandSource.Teamwork);

        /// <summary>Shared source, two different targets: a requested item or the caregiver to resupply.</summary>
        internal static GoalLink GoalFor(WorkKey key)
        {
            if (key.Kind != WorkKind.Job || key.Sub != (int)ErrandSource.Teamwork || key.Target <= 0) { return default; }
            foreach (var need in helpNeeds.Values)
            {
                if (need.Target == null || need.Target.Removed || need.Target.ID != key.Target || !need.Job.Offer.Key.Equals(key)) { continue; }
                if (need.Client == null || need.Client.Removed || need.Client.IsDead) { return default; }
                return HelpGoal(need.Kind, key.Target, need.Client.ID, need.Patient is { Removed: false, IsDead: false } p ? p.ID : 0);
            }
            foreach (var supply in supplyBoard.Values)
            {
                var medic = supply.Medic;
                if (medic == null || medic.Removed || medic.IsDead || medic.ID != key.Target || !supply.Job.Offer.Key.Equals(key)) { continue; }
                return new GoalLink(GoalKind.Supply, medic.ID, SupplyGroup);
            }
            return default;
        }

        internal static GoalLink HelpGoal(Kind kind, int target, int client, int patient) => kind switch
        {
            Kind.PlayerCare when patient > 0 => new GoalLink(GoalKind.Care, patient, KindNames[(int)kind]),
            Kind.TakeOver => new GoalLink(GoalKind.Repair, target, KindNames[(int)kind]),
            Kind.ClearPath => new GoalLink(GoalKind.Cleanup, target, KindNames[(int)kind]),
            Kind.Supply or Kind.AmmoShare => new GoalLink(GoalKind.Supply, client, KindNames[(int)kind]),
            _ => default
        };

        /// <summary>The cached pick may have entered a carried crate or been claimed by a different runner.</summary>
        private static bool SpareAvailable(Item spare, WorkKey key) =>
            spare != null && !spare.Removed && spare.GetRootInventoryOwner() is not Character && !Storage.InMovingCrate(spare) &&
            (!SupplySource.Claimed(spare, out var owner) || owner.Equals(key));

        /// <summary>Medicine for the usual wounds, usable and not banned (ScanMedic's match).</summary>
        private static bool SupplyMatch(Item i) =>
            ItemCatalog.Of(i) is ItemFacts info && info.IsMedicine && i.Condition > 0f && Treating(info) && !ItemBans.Banned(i.Prefab);

        /// <summary>A Teamwork job on this key is under way.</summary>
        private static bool Running(string key)
        {
            foreach (var j in jobs)
            {
                if (j.Key == key && !j.Objective.Abandon && !j.Objective.IsCompleted) { return true; }
            }
            return false;
        }

        /// <summary>The caregiver's job (built once per caregiver).</summary>
        private static SupplyJob NewSupplyJob(Character medic, string key)
        {
            var job = new SupplyJob { Medic = medic };
            job.Job = new BoardJob
            {
                Appraise = (bot, offer) => AppraiseSupply(job, bot),
                Act = lease => ActSupply(job, key, lease),
                Wanted = () => SupplyOnBoard && Settings.Enabled && Settings.MedicSupply && !job.Medic.Removed &&
                    (Running(key) || !SpecificDelivery(job.Medic)),
                Group = SupplyGroup,
            };
            return job;
        }

        /// <summary>PickHelper's rules for one bot as blocks (TrySupply's accept too); the trip to the spare and on as seconds.</summary>
        private static Appraisal AppraiseSupply(SupplyJob job, Character bot)
        {
            var spare = job.Spare;
            if (spare == null || spare.Removed) { return Appraisal.Blocked("找不到備用的醫療用品"); }
            if (bot == job.Medic) { return Appraisal.Blocked("是要補給的人"); }
            string why = HelperUnfit(bot);
            if (why == null && (!SpareAvailable(spare, SupplyKey(job.Medic)) || !spare.IsInteractable(bot))) { why = "拿不到那份醫療用品"; }
            if (why == null && Distance(bot.WorldPosition, spare.WorldPosition) > Settings.Range) { why = "太遠"; }
            if (why != null) { return Appraisal.Blocked(why); }
            var hull = spare.CurrentHull ?? (spare.GetRootInventoryOwner() as Character)?.CurrentHull;
            float seconds = HullChart.Seconds(bot, hull) + HullChart.Seconds(hull, job.Medic.CurrentHull) + HandOverSeconds;
            return float.IsInfinity(seconds) || float.IsNaN(seconds) ? Appraisal.Blocked("走不到") : new Appraisal(seconds, false, 0f, default, 0f, 0f);
        }

        /// <summary>
        /// PickHelper's free test for one bot, less what the board does itself (the roster's free test, what it is doing now):
        /// a managed bot at home, able, not helping, not at a turret post or outside, not hurt, no orders, a hand free. Null: fit.
        /// </summary>
        private static string HelperUnfit(Character bot)
        {
            if (bot == null || !bot.IsBot || !Config.IsManagedBot(bot) || bot.AIController is not HumanAIController ai) { return "不歸 CWP 管"; }
            if (!WorldState.IsAvailable(bot) || Casualty.IsWounded(bot) || Triage.OffDuty(bot)) { return "不能行動"; }
            // Badly cut and waiting for the medic, somebody walked off to fetch the medicine for him, and nobody could treat him (12-24).
            if (NeedsCare(bot)) { return "自己還等著治療"; }
            if (IsHelper(bot)) { return "正在幫別人"; }
            if (Gunnery.HoldsPost(bot)) { return "守著砲位"; }
            if (OutsideRescue.IsRescuer(bot)) { return "正在出艙救人"; }
            var manager = ai.ObjectiveManager;
            if (Escort.HasActiveOrders(manager) || manager.CurrentOrder != null) { return "有命令在身"; }
            if (bot.CurrentHull == null || !HomeScope.IsAtHome(bot)) { return "不在船上"; }
            return WorldState.HasHands(bot, both: false) ? null : "手上沒空";
        }

        /// <summary>
        /// The grant: the existing hand-over made by the actuator, registered as a Teamwork job (no roster claim); its line and radio
        /// as TrySupply's. 2.22.10.2 K1: the spare is claimed for the run (another errand's pick passes it by) and the claim
        /// ends with it; the line names the copy by its id, the one the pick judged.
        /// </summary>
        private static Actuation ActSupply(SupplyJob job, string key, BoardLease lease)
        {
            var helper = lease?.Bot;
            var medic = job.Medic;
            var spare = job.Spare;
            if (helper?.AIController is not HumanAIController || !SupplyOnBoard || spare == null || spare.Removed || Running(key)) { return null; }
            if (!SpareAvailable(spare, SupplyKey(medic))) { return null; }
            if (medic.Removed || medic.IsDead || medic.IsIncapacitated || SpecificDelivery(medic)) { return null; }
            const string because = "身上沒有藥了，傷患還在等";
            return new Actuation
            {
                Make = (l, manager) =>
                {
                    if (!SupplySource.Claim(spare, SupplyKey(medic))) { return null; }
                    var objective = new AIObjectiveHandOver(helper, manager, spare, medic, SupplyPriority);
                    // 2.22.10.2 review (spec-9): the end line names the same #id as this start line (SPEC §4).
                    Start(Kind.MedicSupply, key, helper, medic, spare, objective, $"醫療用品 {SupplySource.Name(spare)}", MedicCooldown, GameClock.Now, board: true);
                    if (!manager.Objectives.Contains(objective))
                    {
                        SupplySource.Unclaim(spare, SupplyKey(medic));
                        return null;
                    }
                    SupplySource.Watch(objective, helper, spare, SupplyKey(medic));
                    Log.Key(LogArea.Medical, $"[CWP 協作] {KindNames[(int)Kind.MedicSupply]}：{medic.Name} {because}（{Room(medic)}）→ {helper.Name} 拿 {SupplySource.Name(spare)} 送過去（工作板）", Color.LightBlue);
                    Speech.Say(helper, Talk.Report, Topic.Teamwork, $"{medic.DisplayName}，{because}，我拿{spare.Name}過去給你，你繼續做。", $"cwpsupply{medic.ID}", 60f, fresh: true);
                    return objective;
                },
                Abort = l => medic.Removed || medic.IsDead ? "醫官不在了" : spare.Removed ? "醫療用品沒了" : null,
                OnStop = (l, o) => SupplySource.Unclaim(spare, SupplyKey(medic)),
            };
        }

        /// <summary>Forgets the jobs of caregivers that are gone (the board withdraws unheard jobs itself).</summary>
        private static void PruneSupply()
        {
            if (supplyBoard.Count == 0) { return; }
            foreach (var (medic, _) in supplyBoard)
            {
                if (medic.Removed || medic.IsDead) { supplyGone.Add(medic); }
            }
            foreach (var medic in supplyGone) { supplyBoard.Remove(medic); }
            supplyGone.Clear();
        }

        /// <summary>
        /// The act of a board-granted Carry lease (K1's CarryBoardSpec.Act): the stretcher in room mode or Surgery's bed
        /// transfer, by the 2.22.5 destination rule (<see cref="Destination"/>). Null: nothing to start (the patient no longer
        /// needs it, nowhere better to go, a carry already under way), so the kind's own OnGrant runs and releases the lease.
        /// </summary>
        internal static Actuation CarryAct(BoardLease lease)
        {
            var helper = lease?.Bot;
            if (helper?.AIController is not HumanAIController || !Settings.Enabled || !Settings.Stretcher) { return null; }
            if (lease.Key.Target <= 0 || lease.Key.Target > ushort.MaxValue || Entity.FindEntityByID((ushort)lease.Key.Target) is not Character patient) { return null; }
            if (patient.Removed || patient.IsDead || !Players.Helpless(patient) || patient.CurrentHull == null) { return null; }
            if (patient.SelectedBy != null && patient.SelectedBy != helper) { return null; }
            string key = $"stretcher:{patient.ID}";
            if (Running(key)) { return null; }
            var destination = Destination(patient, out string why, out var bed);
            if (destination == null || (destination == patient.CurrentHull && bed == null)) { return null; }
            if (!Patients.TransferAllowed(Patients.StaysInPlace(patient), patient.CurrentHull, destination)) { return null; }
            if (PressureEmergency(patient) && !CanEvacuate(helper, patient, destination)) { return null; }
            return new Actuation
            {
                Make = (l, manager) =>
                {
                    if (patient.Removed || patient.IsDead || !Players.Helpless(patient) || (patient.SelectedBy != null && patient.SelectedBy != helper) ||
                        (PressureEmergency(patient) && !CanEvacuate(helper, patient, destination))) { return null; }
                    var made = StartStretcher(helper, patient, destination, why ?? "工作板", bed, key, GameClock.Now, board: true);
                    // 2.22.6 merge: the scan skips a patient being dragged, so KeepCarries keeps the granted Carry task on the
                    // feed while the drag runs and resolves it Done when it is over (as 2.21.0's own carries).
                    if (made != null && l != null && !l.Offer.Key.IsEmpty) { carries[patient.ID] = (l.Offer, helper); }
                    return made;
                },
                // Settle's rule: never leave the carrier dragging the patient after the run stopped.
                OnStop = (l, o) =>
                {
                    if (o != null && !o.IsCompleted && helper.SelectedCharacter == patient) { helper.DeselectCharacter(); }
                },
            };
        }
    }
}
