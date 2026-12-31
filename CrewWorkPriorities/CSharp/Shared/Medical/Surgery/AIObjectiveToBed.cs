using Barotrauma;
using Microsoft.Xna.Framework;
using System;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Drags a downed patient next to a treatment bed (within its range, in its room). Added under the medic's rescue
    /// (keepHold: it keeps holding on arrival and treats there) or as a stretcher helper's own job. Its counters live in
    /// the patient's <see cref="Surgery.Job"/>: vanilla resets a rescue's sub-objectives whenever it is selected again, and
    /// the rescue then adds a new one. It never gives up by Abandon (that would abandon the rescue too): it finishes, and
    /// the rescue treats in place. It never lets go on a ladder (the patient would fall down the hatch). It keeps hold by
    /// vanilla's rules (Surgery.Grip.cs): no grab vanilla would undo at once (a wall or floor between them, the patient hung
    /// above in a hatch), a grip lost at once is a slip, not a drop, a patient hung in the hatch is let go of and fetched from
    /// above, and on a ladder it waits for a patient trailing behind (vanilla pulls them through the hatch only while it climbs).
    /// 2.22.6 (P3): a second mode, <see cref="Modes.Room"/> (AIObjectiveToBed.Room.cs), is the old stretcher: a room, no bed.
    /// </summary>
    internal sealed partial class AIObjectiveToBed : AIObjective
    {
        private const int MaxLostGrips = 4;
        /// <summary>Grabs vanilla undid at once (each about a frame): more than this, the grip can't be had from where it is.</summary>
        private const int MaxSlips = 12;
        /// <summary>Times the patient may hang in a hatch before the transfer gives up; after how long hanging it is let go of.</summary>
        private const int MaxHangs = 3;
        private const double HangFor = 1.0;
        /// <summary>After a slip, no grab for this long: the carrier moves (closer, or up to the patient) first.</summary>
        private const double SlipPause = 0.6;
        private const int MaxGoToFailures = 3;
        private const double RetryDelay = 1.5;
        /// <summary>At the spot but the patient still out of range (stuck in the hatch): this long more, towards the bed itself.</summary>
        private const double SqueezeFor = 6.0;
        private const double LadderWait = 5.0;

        public override Identifier Identifier { get; set; } = "cwp to bed".ToIdentifier();
        public override bool AllowInAnySub => true;
        public override bool ConcurrentObjectives => true;

        public readonly Character Patient;
        private readonly Surgery.Station bed;
        private readonly float priority;
        private readonly bool keepHold;
        private AIObjectiveGoTo goTo;
        private bool finished, success, wasHolding;
        private double nextGoTo, nextCheck, spotAt = double.NaN, pendingSince = double.NaN;
        private double gripSince = double.NaN, nextGrab, hungSince = double.NaN, ladderSince = double.NaN;
        private bool ladderWaiting;
        private string pending;
        private bool pendingShort;
        /// <summary>Where the patient lay when the carry began (the settle's self-check: a carry called done whose patient never moved).</summary>
        private readonly Hull startHull;
        private readonly Vector2 startAt;

        public AIObjectiveToBed(Character character, AIObjectiveManager objectiveManager, Character patient, Surgery.Station bed, float priority, bool keepHold)
            : base(character, objectiveManager, 1f)
        {
            AbandonWhenCannotCompleteSubObjectives = false;
            Patient = patient;
            this.bed = bed;
            this.priority = priority;
            this.keepHold = keepHold;
            startHull = patient?.CurrentHull;
            startAt = patient?.WorldPosition ?? Vector2.Zero;
        }

        /// <summary>
        /// Only polled as a top-level objective (the stretcher); under a rescue the rescue's priority counts. 2.22.10.2 K3
        /// (CHALLENGE-2 E7): a stretcher whose patient is on a clock goes at <see cref="Teamwork.CriticalCarryPriority"/>, above
        /// vanilla's rescue of the downed (Ref R167: in the 12-21 round the carrier's own rescue at 59.8 outbid the carry at 59.4,
        /// and the carry was called done with the patient still at the dock).
        /// </summary>
        public override float GetPriority()
        {
            if (Mode == Modes.Room) { RoomChecks(); }
            Priority = finished ? 0f : !keepHold && Critical() ? Math.Max(priority, Teamwork.CriticalCarryPriority) : priority;
            return Priority;
        }

        public override bool CheckObjectiveState() => Mode == Modes.Room ? finished && !Abandon : finished;

        public override void Act(float deltaTime)
        {
            if (finished) { return; }
            if (Mode == Modes.Room)
            {
                RoomAct();
                return;
            }
            double now = GameClock.Now;
            var job = Surgery.JobOf(Patient);
            if (job == null || job.Station != bed) { Finish(false, null, false); return; }
            bool holding = character.SelectedCharacter == Patient;
            if (holding && double.IsNaN(job.DragStarted)) { job.DragStarted = now; }
            // A grip seen first now (vanilla's treatment took it, or another objective of ours): it counts from here.
            if (holding && !wasHolding && double.IsNaN(gripSince)) { gripSince = now; }
            if (wasHolding && !holding) { GripLost(job, now); }
            wasHolding = holding;
            if (finished) { return; }
            if (pending != null)
            {
                // Waiting to get off the ladder before letting go.
                if (!character.IsClimbing || now - pendingSince >= LadderWait) { Finish(false, pending, pendingShort); return; }
            }
            else if (Check(job, holding, now)) { return; }
            if (holding && pending == null)
            {
                if (Hanging(job, now)) { return; }
                PaceLadder(now);
            }
            if (holding && Surgery.Arrived(Patient, bed))
            {
                Finish(true, null, false);
                return;
            }
            if (holding && !double.IsNaN(spotAt) && now - spotAt > SqueezeFor)
            {
                if (Surgery.Kept(Patient, bed)) { Finish(true, null, false); }
                else { Fail("拖不進範圍", false); }
                return;
            }
            ISpatialEntity target = !holding ? Patient : double.IsNaN(spotAt) ? bed.Spot : bed.Item;
            if (goTo != null && goTo.Target != target) { RemoveSubObjective(ref goTo); }
            // Only a grab vanilla's drag keeps (run 133: grabbed through the hatch from below, undone the same frame).
            bool reachable = !holding && pending == null && character.CanInteractWith(Patient);
            if (reachable && now >= nextGrab && Surgery.GripHolds(character, Patient))
            {
                RemoveSubObjective(ref goTo);
                character.SelectCharacter(Patient);
                wasHolding = true;
                gripSince = now;
                return;
            }
            // R20 instance: this carry's next go-to
            if (now < nextGoTo) { return; }
            // Within reach but no grip from here: closer (up the ladder to a patient in the hatch).
            float close = !holding ? (reachable ? 40f : 90f) : double.IsNaN(spotAt) ? 40f : 20f;
            TryAddSubObjective(ref goTo,
                () => new AIObjectiveGoTo(target, character, objectiveManager, repeat: false, getDivingGearIfNeeded: false, priorityModifier: 1f, minimumCloseEnoughDistance: close)
                {
                    SpeakIfFails = false,
                    DebugLogWhenFails = false,
                    IsFollowOrder = !holding
                },
                onCompleted: () =>
                {
                    RemoveSubObjective(ref goTo);
                    if (character.SelectedCharacter == Patient && double.IsNaN(spotAt)) { spotAt = GameClock.Now; }
                },
                onAbandon: () =>
                {
                    RemoveSubObjective(ref goTo);
                    nextGoTo = GameClock.Now + RetryDelay;
                    if (Surgery.JobOf(Patient) is Surgery.Job j && ++j.GoToFailures >= MaxGoToFailures) { Fail("走不到", false); }
                });
        }

        /// <summary>
        /// The grip is gone: a real drop when it had held (at most <see cref="MaxLostGrips"/>), a slip when vanilla undid it
        /// at once (at most <see cref="MaxSlips"/>: in run 133 five such frames ended the transfer as "抓不住 5 次").
        /// </summary>
        private void GripLost(Surgery.Job job, double now)
        {
            if (double.IsNaN(gripSince) || Surgery.RealDrop(now - gripSince))
            {
                if (++job.LostGrips > MaxLostGrips) { Fail($"抓不住 {job.LostGrips} 次", false); }
            }
            else
            {
                nextGrab = now + SlipPause;
                if (++job.Slips > MaxSlips) { Fail($"一抓就被放開 {job.Slips} 次（中間有牆或地板）", false); }
            }
            gripSince = double.NaN;
        }

        /// <summary>
        /// The patient hangs in a hatch above, the carrier below, off the ladder, for <see cref="HangFor"/>: pulled by the
        /// arms from there they only wedge in. Let go (not a drop), and get them from above or from the ladder, whose pull
        /// takes them through. True: let go now.
        /// </summary>
        private bool Hanging(Surgery.Job job, double now)
        {
            if (!Surgery.HungNow(character, Patient, out float above))
            {
                hungSince = double.NaN;
                return false;
            }
            if (double.IsNaN(hungSince)) { hungSince = now; }
            // R20 hold: hung on the ladder for HangFor before it lets go
            if (now - hungSince < HangFor) { return false; }
            hungSince = double.NaN;
            character.DeselectCharacter();
            wasHolding = false;
            gripSince = double.NaN;
            nextGrab = now + SlipPause;
            RemoveSubObjective(ref goTo);
            if (++job.Hangs >= MaxHangs) { Fail($"病人卡在艙口 {job.Hangs} 次", false); }
            else { Log.Problem(LogArea.Medical, $"[CWP 病床] {character.Name} 把 {Patient.Name} 卡在 {Storage.HullName(Patient.CurrentHull)}（高 {above:0} px），先放手，回去從上面或梯子上重抓（第 {job.Hangs} 次）", Color.Orange); }
            return true;
        }

        /// <summary>
        /// On a ladder with the patient trailing more than <see cref="Surgery.LadderLag"/> behind: hold still (after this
        /// frame's steering) until they caught up, at most <see cref="Surgery.LadderHoldMax"/> each time. Vanilla pulls them
        /// hard to the carrier only while it climbs; stepping off first left them across the hatch in run 133.
        /// </summary>
        private void PaceLadder(double now)
        {
            if (!character.IsClimbing)
            {
                (ladderWaiting, ladderSince) = (false, double.NaN);
                return;
            }
            float lag = Vector2.Distance(Surgery.Torso(Patient), Surgery.Torso(character));
            if (!Surgery.WaitOnLadder(lag, ladderWaiting))
            {
                ladderWaiting = false;
                // Caught up: a later lag may be waited for again.
                if (lag <= Surgery.LadderCaughtUp) { ladderSince = double.NaN; }
                return;
            }
            if (double.IsNaN(ladderSince))
            {
                ladderSince = now;
                Log.Detail(LogArea.Medical, $"[CWP 病床] {character.Name} 在梯子上等 {Patient.Name} 跟上（差 {lag:0} px）", Color.LightBlue);
            }
            ladderWaiting = now - ladderSince < Surgery.LadderHoldMax;
            if (ladderWaiting) { (character.AIController as HumanAIController)?.SteeringManager?.Reset(); }
        }

        /// <summary>The reasons to stop on the way. True: stopped (or the stop waits for the ladder).</summary>
        private bool Check(Surgery.Job job, bool holding, double now)
        {
            // 2.22.10.2 K3: a stretcher's end without the patient brought is not a "done" (the settle says why).
            if (Patient.Removed || Patient.IsDead || !Patient.IsIncapacitated)
            {
                if (!keepHold) { MarkHanded(Patient.Removed || Patient.IsDead ? "病人已經不在了" : "病人自己起來了"); }
                Finish(false, null, false);
                return true;
            }
            // 2.25.1: a player took them, or only opened their health window: the job waits for him, without a failure.
            if (PlayerWatch.HandsOn(Patient) is Character player)
            {
                if (!keepHold) { MarkHanded($"{player.Name} 在處理病人"); }
                Finish(false, null, false);
                return true;
            }
            if (Patient.SelectedBy != null && Patient.SelectedBy != character)
            {
                Fail($"{Patient.SelectedBy.Name} 抓著病人", false);
                return pending != null || finished;
            }
            // A stretcher helper hands over to a medic who is on the patient (2.22.10.2 K3: not a "done", and not while a patient
            // on a clock has to reach the bed and the medic has nothing to treat them with here).
            if (!keepHold && HandOver() is string handed)
            {
                MarkHanded(handed);
                Finish(false, null, false);
                return true;
            }
            if (!Surgery.StationUsable(bed, Patient, character.AIController as HumanAIController, out string why, capacity: false))
            {
                Fail($"床那裡不安全（{why}）", false);
                return pending != null || finished;
            }
            // The drag's own time counts from the first grip (Eta is the drag only); walking over has its own limit.
            bool late = double.IsNaN(job.DragStarted) ? now - job.Started > job.ApproachLimit : now - job.DragStarted > 2 * job.Eta + 20f;
            if (late)
            {
                Fail(double.IsNaN(job.DragStarted) ? $"走到病人身邊太久（{now - job.Started:0} 秒）" : "逾時", false);
                return pending != null || finished;
            }
            bool watchDrag = job.Carrier == character && holding && job.Need?.Ventilation == true && bed.Ventilates && !character.IsClimbing &&
                Patient.CurrentHull != null && character.CurrentHull != null;
            if (!watchDrag && job.Carrier == character) { job.ResetProgress(); }
            // 2.25.2: watched from the first step towards the patient, not from the grip: an operation where he lies waits for this carry.
            // R20 instance: this carry's own next check
            if (now < nextCheck) { return false; }
            nextCheck = now + 1.0;
            if (Surgery.Worsened(job, character, out string worse)) { Fail($"途中惡化：{worse}", true); }
            else if (holding && !Surgery.LiveRouteSafe(character, Patient, out string route)) { Fail(route, true); }
            // A valid path can still leave both bodies wedged at its first waypoint. Stop only this transfer
            // so the rescue can treat in place. Every carrier observes this patient's short ventilation retry.
            else if (watchDrag && !Surgery.Kept(Patient, bed) &&
                job.DragStalled(now, Patient.WorldPosition, character.WorldPosition, Surgery.Centre(bed)))
            {
                Fail("送往通氣病床途中停滯，先就地處理", true);
            }
            return pending != null || finished;
        }

        /// <summary>Stops the transfer, but not while climbing: then it keeps going until off the ladder (at most 5 s).</summary>
        private void Fail(string why, bool shortCooldown)
        {
            if (finished || pending != null) { return; }
            if (character.IsClimbing && character.SelectedCharacter == Patient)
            {
                pending = why;
                pendingShort = shortCooldown;
                pendingSince = GameClock.Now;
                return;
            }
            Finish(false, why, shortCooldown);
        }

        /// <summary>
        /// Done: arrived (the job is parked; the medic keeps holding and treats), or not (<paramref name="why"/>: a failure,
        /// logged with a cooldown; null: nothing to report, such as the patient getting up). Never Abandon under a rescue.
        /// </summary>
        private void Finish(bool arrived, string why, bool shortCooldown)
        {
            if (finished) { return; }
            finished = true;
            success = arrived;
            if (arrived && character.SelectedCharacter == Patient && NotBrought == null && !NeverMoved)
            {
                MedBrief.Brought(character, Patient);
            }
            RemoveSubObjective(ref goTo);
            var job = Surgery.JobOf(Patient);
            if (job != null && job.Station == bed)
            {
                if (arrived) { Surgery.Arrive(job, ""); }
                else if (why != null) { Surgery.TransferFailed(job, character, why, shortCooldown); }
                else if (Patient.Removed || Patient.IsDead || !Patient.IsIncapacitated) { Surgery.EndJob(job, null); }
                else { Surgery.Released(job, character); }
            }
            if (!keepHold || !arrived) { LetGo(); }
            // On its own (the stretcher) a failure may abandon it: no parent to take down with it.
            if (!arrived && SourceObjective == null && why != null) { Abandon = true; }
            else { IsCompleted = true; }
        }

        /// <summary>Lets go, except on a ladder (the guard lets go once off it).</summary>
        private void LetGo()
        {
            if (character.SelectedCharacter == Patient && !character.IsClimbing) { character.DeselectCharacter(); }
        }

        public override void OnDeselected()
        {
            if (Mode == Modes.Room) { RoomDeselected(); }
            else if (!keepHold || !success) { LetGo(); }
            wasHolding = false;
            gripSince = double.NaN;
            base.OnDeselected();
        }

        public override void OnAbandon()
        {
            if (Mode == Modes.Room) { RoomLetGo(); }
            else { LetGo(); }
            base.OnAbandon();
        }

        public override void OnCompleted()
        {
            if (Mode == Modes.Room) { RoomLetGo(); }
            else if (!keepHold || !success) { LetGo(); }
            base.OnCompleted();
        }

        public override void Reset()
        {
            base.Reset();
            goTo = null;
        }
    }
}
