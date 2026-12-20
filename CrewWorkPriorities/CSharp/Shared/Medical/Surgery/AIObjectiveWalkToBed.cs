using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;

namespace CrewWorkPriorities
{
    /// <summary>
    /// A conscious bot walks to a treatment bed and stays within its range; lying on it is tried (at most 3 times per
    /// job, only on a free bed) but never required, since the bed works by range. Lying needs care: a live go-to clears
    /// the bed selection every frame, the bed's Controller walks the user into place itself (steering must keep still
    /// meanwhile), interacting with the bed already selected gets up again, and a stun clears it.
    /// </summary>
    internal sealed class AIObjectiveWalkToBed : AIObjective
    {
        private const int MaxLieTries = 3;
        private const int MaxGoToFailures = 3;
        private const double RetryDelay = 1.5;
        private const double AlignFor = 3.0, ConfirmFor = 3.0;
        private const float AlignedWithin = 8f;

        private enum Phase { Going, Standing, Aligning, Lying }

        public override Identifier Identifier { get; set; } = "cwp walk to bed".ToIdentifier();
        public override bool AllowInAnySub => true;
        public override bool KeepDivingGearOn => true;
        public override bool ConcurrentObjectives => true;

        private readonly Surgery.Station bed;
        private AIObjectiveGoTo goTo;
        private Phase phase;
        private double phaseSince, nextGoTo;
        private bool stopped, triedHere, lyingSaid;
        private string standSaid;

        public AIObjectiveWalkToBed(Character character, AIObjectiveManager objectiveManager, Surgery.Station bed) : base(character, objectiveManager, 1f)
        {
            AbandonWhenCannotCompleteSubObjectives = false;
            this.bed = bed;
        }

        private bool Mine => !stopped && Surgery.JobOf(character) is Surgery.Job job && job.Walker == this && !character.IsIncapacitated;

        public override float GetPriority()
        {
            if (!Mine) { Priority = 0f; }
            else if (Triage.Urgent(character) || AIObjectiveRescueAll.GetVitalityFactor(character) < Casualty.WoundedVitality) { Priority = Casualty.SeekPriority; }
            else { Priority = Surgery.Busy(character, out _) ? 0f : Surgery.BedPriority; }
            return Priority;
        }

        public override bool CheckObjectiveState() => !Mine;

        /// <summary>The job is over: off the bed and done.</summary>
        public void Stop()
        {
            stopped = true;
            GetOff();
            Priority = 0f;
        }

        public override void Act(float deltaTime)
        {
            var job = Surgery.JobOf(character);
            if (!Mine || job == null) { return; }
            double now = Timing.TotalTime;
            if (character.SelectedBy != null && phase != Phase.Lying)
            {
                SteeringManager.Reset();
                return;
            }
            bool kept = Surgery.Kept(character, bed);
            switch (phase)
            {
                case Phase.Going:
                    if (kept)
                    {
                        RemoveSubObjective(ref goTo);
                        if (job.Stage == Surgery.Stage.Moving) { Surgery.Arrive(job, ""); }
                        Enter(Phase.Standing, now);
                        triedHere = false;
                        return;
                    }
                    // R20 instance: this walk's next go-to
                    if (now < nextGoTo) { return; }
                    var spot = bed.Spot;
                    TryAddSubObjective(ref goTo,
                        () => new AIObjectiveGoTo(spot, character, objectiveManager, repeat: false, getDivingGearIfNeeded: true, priorityModifier: 1f, minimumCloseEnoughDistance: 40f)
                        {
                            SpeakIfFails = false,
                            DebugLogWhenFails = false
                        },
                        onCompleted: () => RemoveSubObjective(ref goTo),
                        onAbandon: () =>
                        {
                            // As the drag does: a short wait, and after 3 failures the job ends with a cooldown (Casualty gets the bot back).
                            RemoveSubObjective(ref goTo);
                            nextGoTo = Timing.TotalTime + RetryDelay;
                            if (Surgery.JobOf(character) is Surgery.Job j && j.Walker == this && ++j.GoToFailures >= MaxGoToFailures)
                            {
                                Surgery.TransferFailed(j, character, $"走不到（{j.GoToFailures} 次）", false);
                            }
                        });
                    return;
                case Phase.Standing:
                    if (!kept)
                    {
                        Enter(Phase.Going, now);
                        triedHere = false;
                        return;
                    }
                    SteeringManager.Reset();
                    if (!triedHere && MayLie(job)) { Enter(Phase.Aligning, now); }
                    return;
                case Phase.Aligning:
                    float dx = Surgery.Centre(bed).X - character.WorldPosition.X;
                    if (Math.Abs(dx) > AlignedWithin && now - phaseSince < AlignFor)
                    {
                        SteeringManager.SteeringManual(deltaTime, new Vector2(Math.Sign(dx), 0f));
                        return;
                    }
                    SteeringManager.Reset();
                    triedHere = true;
                    job.LieTries++;
                    bed.Item.TryInteract(character, forceSelectKey: true);
                    Enter(Phase.Lying, now);
                    return;
                case Phase.Lying:
                    SteeringManager.Reset();
                    bool selected = character.SelectedSecondaryItem == bed.Item;
                    float lay = MedicalKnowledge.Strongest(character, "laytable".ToIdentifier());
                    if (selected && (lay > 0f || (bed.Controller?.User == character && bed.Controller.UserInCorrectPosition)))
                    {
                        if (!lyingSaid)
                        {
                            lyingSaid = true;
                            Log.Detail(LogArea.Medical, $"[CWP 病床] {character.Name} 躺上病床（laytable {lay:0}）", Color.LightGreen);
                        }
                        return;
                    }
                    if (lyingSaid && !selected)
                    {
                        // Knocked off (a stun clears the selection): one more try if any are left.
                        lyingSaid = false;
                        triedHere = false;
                        Enter(Phase.Standing, now);
                        return;
                    }
                    // R20 hold: the lie-down is confirmed after ConfirmFor
                    if (now - phaseSince < ConfirmFor) { return; }
                    GetOff();
                    Say($"躺不上去（{job.LieTries} 次），站在床邊");
                    Enter(Phase.Standing, now);
                    return;
            }
        }

        private void Enter(Phase next, double now)
        {
            phase = next;
            phaseSince = now;
        }

        /// <summary>Lying is worth a try: allowed, the bed can be lain on and is free, tries left; else why not, said once.</summary>
        private bool MayLie(Surgery.Job job)
        {
            if (!Surgery.Settings.Lie || !bed.CanLie || bed.Controller == null || job.LieTries >= MaxLieTries || character.SelectedSecondaryItem == bed.Item) { return false; }
            if (bed.Controller.User != null && bed.Controller.User != character)
            {
                Say($"床上已經有 {bed.Controller.User.Name}，站在床邊");
                return false;
            }
            if (!bed.Controller.HasRequiredItems(character, addMessage: false))
            {
                Say("穿著外骨骼（或少了躺床的條件），站在床邊");
                return false;
            }
            return true;
        }

        private void Say(string text)
        {
            if (standSaid == text) { return; }
            standSaid = text;
            Log.Detail(LogArea.Medical, $"[CWP 病床] {character.Name} {text}", Color.LightBlue);
        }

        private void GetOff()
        {
            if (character.SelectedSecondaryItem == bed.Item) { character.ReleaseSecondaryItem(); }
        }

        public override void OnCompleted()
        {
            GetOff();
            base.OnCompleted();
        }

        public override void OnAbandon()
        {
            GetOff();
            base.OnAbandon();
        }

        public override void OnDeselected()
        {
            GetOff();
            if (phase != Phase.Going) { Enter(Phase.Standing, Timing.TotalTime); }
            base.OnDeselected();
        }

        public override void Reset()
        {
            base.Reset();
            goTo = null;
        }
    }
}
