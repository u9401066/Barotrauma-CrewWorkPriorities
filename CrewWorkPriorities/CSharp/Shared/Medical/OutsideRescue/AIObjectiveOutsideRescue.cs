using Barotrauma;
using Microsoft.Xna.Framework;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Gets a diving suit, swims out to the downed crewmate, grabs them and drags them into a livable room of the main
    /// sub (the nearest one to where they were, not the airlock), then lets go.
    /// </summary>
    internal sealed partial class AIObjectiveOutsideRescue : AIObjective
    {
        private const double Timeout = 300.0;
        private const double EscortTimeout = 480.0;
        private const double CheckInterval = 0.5;
        /// <summary>An enemy this close to the rescuer or the patient stops the rescue (2.22.6: the run's Threat).</summary>
        internal const float AbortGap = 800f;
        private const float LowTank = 10f;
        private const double LowAirLimit = 4.0;
        private const double RetryDelay = 2.0;
        private const double ArrivedLimit = 8.0;
        private const int MaxGearTries = 2;
        private const int MaxGoToFailures = 3;
        private const int MaxDestinations = 4;
        private const int MaxLostGrips = 4;

        public override Identifier Identifier { get; set; } = "cwp outside rescue".ToIdentifier();
        public override bool ForceRun => true;
        // Grab as soon as the patient is within reach, not only when the walk ends.
        public override bool ConcurrentObjectives => true;
        public override bool AllowOutsideSubmarine => true;
        public override bool AllowInAnySub => true;
        public override bool KeepDivingGearOn => true;

        public readonly Character Patient;
        /// <summary>Run by an escort out with the patient (as its sub-objective), not dispatched from the sub.</summary>
        public bool ByEscort { get; set; }
        /// <summary>Pulling the downed out from among hostiles (an escort's evacuation, 2.20.2): they don't stop it.</summary>
        public bool UnderFire { get; set; }
        public bool Finished { get; private set; }
        public bool Succeeded { get; private set; }
        public bool Failed { get; private set; }
        public string FailReason { get; private set; }
        /// <summary>Where the rescuer was when a hostile within the abort gap of it (not of the patient) stopped the rescue (2.22.6 recheck 4, r4a-1; null: not that).</summary>
        public Vector2? ThreatAt { get; private set; }
        /// <summary>The sub <see cref="ThreatAt"/> is kept relative to (the rescuer's, else the main sub; 2.22.6 recheck 5, r5a-2: the sub moves).</summary>
        public Submarine ThreatSub { get; private set; }
        private readonly double started = GameClock.Now;
        private readonly HashSet<Hull> badHulls = new HashSet<Hull>();
        private AIObjectiveFindDivingGear findGear;
        private AIObjectiveGoTo goTo;
        private Hull destination;
        private bool tripStarted;
        private bool wasHolding;
        private bool arrived;
        private double arrivedAt;
        private double nextCheck;
        private double nextGoTo;
        private double nextDestinationCheck;
        private double lowAir;
        private int gearTries;
        private int goToFailures;
        private int destinations;
        private int lostGrips;

        public AIObjectiveOutsideRescue(Character character, AIObjectiveManager objectiveManager, Character patient)
            : base(character, objectiveManager, 1f)
        {
            AbandonWhenCannotCompleteSubObjectives = false;
            Patient = patient;
        }

        public override float GetPriority()
        {
            if (!IsAllowed)
            {
                HandleDisallowed();
                return Priority;
            }
            if (Finished)
            {
                if (!Abandon) { IsCompleted = true; }
                Priority = 0f;
            }
            else if (!Config.Enabled || (ByEscort ? !Escort.Settings.Enabled : !OutsideRescue.Settings.Enabled))
            {
                Priority = 0f;
                Abandon = true;
            }
            else
            {
                Evaluate(GameClock.Now);
                Priority = Finished || Abandon ? 0f : OutsideRescue.Priority;
            }
            return Priority;
        }

        public override bool CheckObjectiveState() => Finished && !Abandon;

        private bool SuitReady() =>
            HumanAIController.HasDivingSuit(character, AIObjectiveFindDivingGear.GetMinOxygen(character), true, true);

        private void Evaluate(double now)
        {
            // R20 instance: this rescue's check
            if (now < nextCheck) { return; }
            nextCheck = now + CheckInterval;
            if (Patient == null || Patient.Removed || Patient.IsDead) { Fail("傷患已死亡或消失", FailKind.Patient); return; }
            if (!Players.Helpless(Patient)) { Succeed("已經恢復行動，不用拖了"); return; }
            // An escort may start inside a wreck or ruin (not "available" to the crew there, but able).
            if ((!ByEscort && !WorldState.IsAvailable(character)) || character.IsIncapacitated || !WorldState.HasHands(character, both: true)) { Fail("救援者無法行動", FailKind.Rescuer); return; }
            // Out of a ruin and home from there takes an escort longer than fetching someone next to the sub.
            double limit = ByEscort ? EscortTimeout : Timeout;
            // 2.22.6 (outsideretry): a board run's times are its machine's (RescueRunMachine: Going, Bringing), not this one.
            if (!RunMode && now - started > limit) { Fail($"超時（{limit:0} 秒）", FailKind.Lost, "time"); return; }
            if (RunMode) { TrackWay(); }
            if (tripStarted)
            {
                if (DivingGear.WornDivingGear(character, out float tank) == null || !HumanAIController.HasDivingSuit(character, 0f, false, false))
                {
                    Fail("潛水衣不在身上", FailKind.Lost, "gear");
                    return;
                }
                if (tank < LowTank) { Fail($"氧氣瓶快沒了（{tank:0}%）", FailKind.Lost, "gear"); return; }
                lowAir = character.IsLowInOxygen ? lowAir + CheckInterval : 0.0;
                if (lowAir > LowAirLimit) { Fail("救援者缺氧", FailKind.Lost, "gear"); return; }
            }
            // Boarders inside are the combat logic's business; out in the water the rescue stops. 2.22.6 (outsideretry): a board
            // run already holding the patient keeps bringing them in (the machine's Bringing ignores Threat, §3.6).
            if (!UnderFire && (character.CurrentHull == null || Patient.CurrentHull == null) && !(RunMode && character.SelectedCharacter == Patient) && Covered?.Invoke() != true)
            {
                // 2.22.6 recheck 3 (r3a-1): always the abort gap (SPEC §3.6 Threat: 800 px of the rescuer or the patient), never
                // the patient's bleeding hold or hostilegap. Recheck 4 (r4a-1): a hostile near the rescuer also records the rescuer's
                // place in ThreatAt, which the run's wait then holds on too (no grant, abort, grant loop). 2.22.6 final review
                // walk-4: whichever check trips, a hostile near the rescuer records its place (a hostile near both would
                // otherwise leave only the patient's hold, and the next rescuer would go the same way into it).
                bool atPatient = OutsideRescue.NearestHostile(Patient.WorldPosition, AbortGap, out var enemy, out float gap);
                if (OutsideRescue.NearestHostile(character.WorldPosition, AbortGap, out var near, out float nearGap))
                {
                    ThreatAt = character.WorldPosition;
                    ThreatSub = character.Submarine ?? Submarine.MainSub;
                    if (!atPatient)
                    {
                        enemy = near;
                        gap = nearGap;
                    }
                }
                else if (!atPatient) { return; }
                Fail($"{enemy.DisplayName} 靠近了（{gap / 100f:0} 公尺）", FailKind.Threat);
            }
        }

        public override void Act(float deltaTime)
        {
            if (Finished) { return; }
            double now = GameClock.Now;
            if (!tripStarted)
            {
                if (!SuitReady())
                {
                    RemoveSubObjective(ref goTo);
                    if (gearTries >= MaxGearTries)
                    {
                        Fail("拿不到潛水衣", FailKind.Rescuer);
                        return;
                    }
                    TryAddSubObjective(ref findGear,
                        () => new AIObjectiveFindDivingGear(character, needsDivingSuit: true, objectiveManager, 1f),
                        onCompleted: () =>
                        {
                            RemoveSubObjective(ref findGear);
                            gearTries++;
                        },
                        onAbandon: () => Fail("拿不到潛水衣", FailKind.Rescuer));
                    return;
                }
                RemoveSubObjective(ref findGear);
                tripStarted = true;
            }

            var patientHull = Patient.CurrentHull;
            if (patientHull != null && character.CurrentHull != null && HomeScope.IsHome(Patient.Submarine) && Accepts(patientHull))
            {
                Succeed(null);
                return;
            }

            bool holding = character.SelectedCharacter == Patient;
            if (wasHolding && !holding)
            {
                Vector2 apart = Patient.WorldPosition - character.WorldPosition;
                var node = HumanAIController?.PathSteering?.CurrentPath?.CurrentNode;
                Log.Line($"[CWP 出艙救援] {character.Name} 抓不住 {Patient.Name}（第 {lostGrips + 1} 次，差 ({apart.X / 100f:0.0}, {apart.Y / 100f:0.0}) 公尺，" +
                    $"在 {Storage.HullName(character.CurrentHull)}，{(character.IsClimbing ? "爬梯子" : character.AnimController.InWater ? "游泳" : "走路")}{(LocalPath.Active(character) ? "、正在繞過邊緣" : "")}" +
                    $"{(node == null ? "" : $"，下一點 #{node.ID}{(node.Ladders != null ? "（梯子）" : "")}{(node.ConnectedDoor != null ? "（門）" : "")}")}）", Color.Gray);
            }
            // Out of a site there are more narrow spots than next to the sub (a beacon's airlock: 12 lost grips, home all the same).
            if (wasHolding && !holding && ++lostGrips > (ByEscort ? MaxLostGrips * 4 : MaxLostGrips))
            {
                Fail("一直抓不住傷患", FailKind.Lost, "grip");
                return;
            }
            wasHolding = holding;
            if (!holding)
            {
                if (!character.CanInteractWith(Patient))
                {
                    arrived = false;
                    Approach(now);
                    return;
                }
                RemoveSubObjective(ref goTo);
                // Right outside the hatch: the way out is done, or it would pull outwards against the way in.
                if (leave != null) { leftBy = Exit; }
                RemoveSubObjective(ref leave);
                character.SelectCharacter(Patient);
                wasHolding = true;
                if (destination == null) { Log.Line($"[CWP 出艙救援] {character.Name} 抓住了 {Patient.Name}，往船內拖", Color.LightGreen); }
            }
            BringIn(now);
        }

        /// <summary>For the log of someone stuck with a body in tow: where it is and whether vanilla pulls it at all. Empty otherwise.</summary>
        internal static string TowState(Character bot)
        {
            var body = bot.SelectedCharacter;
            if (body == null || !Players.Helpless(body)) { return ""; }
            Vector2 apart = body.WorldPosition - bot.WorldPosition;
            return $"｜拖著 {body.Name}（差 ({apart.X / 100f:0.0}, {apart.Y / 100f:0.0}) 公尺，{(bot.AnimController.SimplePhysicsEnabled ? "簡化物理：拉不動" : "完整物理")}）";
        }

        private void Approach(double now)
        {
            // 2.22.6 (outsideretry): after a retry, out by the run's exit first (the first leg), then the go-to below from outside.
            if (RunMode && LeaveBy(now)) { return; }
            if (goTo != null && goTo.Target != Patient) { RemoveSubObjective(ref goTo); }
            // R20 instance: this rescue's next go-to
            if (now < nextGoTo) { return; }
            // Follow-style go-to: leaves through an airlock to a target in the water, steers through open gaps, and
            // doesn't give up on a flooded room (the rescuer wears a suit).
            TryAddSubObjective(ref goTo,
                () => new AIObjectiveGoTo(Patient, character, objectiveManager, repeat: false, getDivingGearIfNeeded: true, priorityModifier: 1f, minimumCloseEnoughDistance: 90f)
                {
                    AllowGoingOutside = true,
                    IsFollowOrder = true,
                    SpeakIfFails = false
                },
                onCompleted: () => RemoveSubObjective(ref goTo),
                onAbandon: () =>
                {
                    RemoveSubObjective(ref goTo);
                    nextGoTo = GameClock.Now + RetryDelay;
                    // 2.22.6 (outsideretry): a board run takes another way at the first failure instead of the same go-to again.
                    if (RunMode) { Reroute($"走不到 {Patient.Name} 身邊"); }
                    else if (++goToFailures >= MaxGoToFailures) { Fail($"走不到 {Patient.Name} 身邊", FailKind.Way); }
                });
        }

        private void BringIn(double now)
        {
            if (destination != null && now >= nextDestinationCheck)
            {
                nextDestinationCheck = now + RetryDelay;
                if (!OutsideRescue.Livable(destination)) { DropDestination(); }
            }
            if (destination == null)
            {
                destination = PickDestination();
                if (destination == null)
                {
                    Fail("船內沒有安全的房間可以安置", FailKind.Lost, "room");
                    return;
                }
                arrived = false;
                arrivedAt = 0.0;
                Log.Line($"[CWP 出艙救援] {character.Name} 帶 {Patient.Name} 去 {destination.DisplayName.Value}", Color.LightGreen);
            }
            // 2.22.6 (outsideretry): after a retry, in by the run's exit first (from outside), then on to the room.
            if (RunMode && EnterBy(now)) { return; }
            if (goTo != null && goTo.Target != destination) { RemoveSubObjective(ref goTo); }
            if (arrived)
            {
                // At the room but the patient isn't in it (stuck in the door).
                if (arrivedAt <= 0.0) { arrivedAt = now; }
                if (now - arrivedAt <= ArrivedLimit) { return; }
                if (!RunMode) { Fail("拖不進房間", FailKind.Way); }
                else if (Reroute("拖不進房間", wayOut: false))
                {
                    DropDestination();
                    arrived = false;
                }
                return;
            }
            // R20 instance: this rescue's next go-to
            if (now < nextGoTo) { return; }
            // Like find safety: from outside the way in may lead through an airlock.
            TryAddSubObjective(ref goTo,
                () => new AIObjectiveGoTo(destination, character, objectiveManager, repeat: false, getDivingGearIfNeeded: true, priorityModifier: 1f, minimumCloseEnoughDistance: 250f)
                {
                    AllowGoingOutside = true,
                    SpeakIfFails = false,
                    // From just outside a small hatch room it's close enough to the centre: that isn't in yet.
                    requiredCondition = () => character.CurrentHull != null && HomeScope.IsHome(character.Submarine)
                },
                onCompleted: () =>
                {
                    RemoveSubObjective(ref goTo);
                    arrived = true;
                },
                onAbandon: () =>
                {
                    RemoveSubObjective(ref goTo);
                    DropDestination();
                    nextGoTo = GameClock.Now + RetryDelay;
                    if (RunMode) { Reroute("進不了船內（路線不通）"); }
                    else if (++destinations >= MaxDestinations) { Fail("進不了船內（路線不通）", FailKind.Way); }
                });
        }

        private void DropDestination()
        {
            if (destination != null) { badHulls.Add(destination); }
            destination = null;
            RemoveSubObjective(ref goTo);
        }

        /// <summary>Patient is in a proper room, or in the room it was dragged to as long as that is livable.</summary>
        private bool Accepts(Hull hull) => OutsideRescue.Settled(hull) || (arrived && OutsideRescue.Livable(hull));

        /// <summary>The proper room at home (no airlock, dry; the sub, or our station while it is home) nearest to the patient; any livable room if there is none.</summary>
        private Hull PickDestination()
        {
            var ai = HumanAIController;
            Hull best = null;
            float bestScore = float.MaxValue;
            foreach (var hull in Hull.HullList)
            {
                if (hull.Removed || !HomeScope.IsHome(hull.Submarine) || badHulls.Contains(hull) || ai.UnreachableHulls.Contains(hull)) { continue; }
                if (!OutsideRescue.Livable(hull)) { continue; }
                float score = Vector2.Distance(hull.WorldPosition, Patient.WorldPosition);
                if (!OutsideRescue.Settled(hull)) { score += 100000f; }
                if (score < bestScore)
                {
                    best = hull;
                    bestScore = score;
                }
            }
            return best;
        }

        private void Release()
        {
            if (character.SelectedCharacter == Patient) { character.DeselectCharacter(); }
        }

        private void Succeed(string note)
        {
            if (Finished) { return; }
            Finished = true;
            Succeeded = true;
            IsCompleted = true;
            Release();
            string room = Patient.CurrentHull?.DisplayName.Value;
            if (note == null && room != null)
            {
                Speech.Say(character, Talk.Help, Topic.Rescue, $"{Patient.DisplayName} 已帶回船內（{room}），需要治療！", $"cwpoutsiderescuedone{Patient.ID}", 60f);
                Log.Line($"[CWP 出艙救援] {character.Name} 把 {Patient.Name} 帶回船內（{room}），交給急救", Color.LightGreen);
            }
            else
            {
                Log.Line($"[CWP 出艙救援] {character.Name} 與 {Patient.Name}：{note ?? "完成"}", Color.LightGreen);
            }
        }

        /// <summary>Gives up with <paramref name="reason"/>; <paramref name="kind"/> and <paramref name="word"/> tell a board run what kind of failure it was.</summary>
        private void Fail(string reason, FailKind kind, string word = null)
        {
            if (Finished) { return; }
            Finished = true;
            Failed = true;
            FailReason = reason;
            Kind = kind;
            FailWord = word;
            Abandon = true;
            Release();
            Log.Line($"[CWP 出艙救援] {character.Name} 放棄救 {Patient?.Name}：{reason}", Color.Orange);
        }

        public override void Reset()
        {
            base.Reset();
            findGear = null;
            goTo = null;
            leave = null;
        }
    }
}
