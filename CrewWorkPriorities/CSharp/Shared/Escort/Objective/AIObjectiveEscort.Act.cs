using Barotrauma;

namespace CrewWorkPriorities
{
    /// <summary>Acting on the job picked: one sub-objective at a time.</summary>
    internal sealed partial class AIObjectiveEscort
    {
        /// <summary>
        /// A sub-objective finished or gave up: decide again right away (Act re-evaluates on the same frame) instead of
        /// rebuilding the same errand from the stale job until the next priority sort.
        /// </summary>
        private void JobDone()
        {
            job = Job.None;
            nextEval = 0.0;
        }

        public override void Act(float deltaTime)
        {
            if (!Config.IsAuthority || !Config.Enabled || (!Escort.Settings.Enabled && !FinishingRescue)) { return; }
            // Priorities are only sorted once a second; the errands change faster than that.
            Evaluate(GameClock.Now);
            if (FinishingRescue) { ActDrag(); return; }
            if (Charge == null || Charge.Removed) { ClearJobs(); return; }
            if (job != Job.Follow) { ForceWalkTemporarily = false; }
            WatchStuck(GameClock.Now);
            CheckAmmoDrop(GameClock.Now);
            // In the way of the charge's cutter or gun: nothing else until it's out of the line.
            if (StepAside(deltaTime) || KeepApart(deltaTime)) { return; }
            switch (job)
            {
                case Job.Suit: ActSuit(); break;
                case Job.Avoid: ActAvoid(); break;
                case Job.Follow: ActFollow(deltaTime); break;
                case Job.Kit: ActKit(); break;
                case Job.Treat: ActTreat(); break;
                case Job.Drag: ActDrag(); break;
                case Job.Hold:
                    ClearJobs();
                    SteeringManager.Reset();
                    break;
                case Job.Pickup: ActPickup(); break;
                case Job.Mine: ActMine(); break;
                case Job.GiveAir: ActGiveAir(); break;
                case Job.Unload: ActUnload(); break;
                case Job.Home: ActHome(); break;
                default: ClearJobs(); break;
            }
        }

        /// <summary>Drops every sub-objective except the one for the current job (one thing at a time).</summary>
        private void ClearJobs(Job keep = Job.None)
        {
            if (keep != Job.Follow)
            {
                RemoveSubObjective(ref follow);
                EndExit();
            }
            if (keep != Job.Kit) { RemoveSubObjective(ref kitObjective); }
            if (keep != Job.Treat && treat != null)
            {
                LetGo(treat.Target);
                RemoveSubObjective(ref treat);
            }
            if (keep != Job.Drag && drag != null)
            {
                LetGo(drag.Patient);
                RemoveSubObjective(ref drag);
            }
            if (keep != Job.Pickup && keep != Job.GiveAir) { RemoveSubObjective(ref reach); }
            if (keep != Job.Mine) { RemoveSubObjective(ref mine); }
            if (keep != Job.Unload) { RemoveSubObjective(ref stow); }
            if (keep != Job.Home) { RemoveSubObjective(ref home); }
            if (keep != Job.Suit) { RemoveSubObjective(ref suitUp); }
            if (keep != Job.Avoid) { RemoveSubObjective(ref avoid); }
            if (keep != Job.Pickup) { SetPick(null); }
            if (keep != Job.Mine) { SetMine(null); }
        }

        /// <summary>
        /// Removing a rescue or a drag from the list doesn't run its cleanup: let go of the patient (vanilla never does on
        /// its own, and keeps the CPR pose that locks movement).
        /// </summary>
        private void LetGo(Character patient)
        {
            if (patient != null && character.SelectedCharacter == patient) { character.DeselectCharacter(); }
        }

        public override void Reset()
        {
            // Reselected after something else ran: the sub-objectives go, so let go of anyone held and free the claims.
            LetGo(treat?.Target);
            LetGo(drag?.Patient);
            SetPick(null);
            SetMine(null);
            base.Reset();
            follow = null;
            kitObjective = null;
            treat = null;
            drag = null;
            reach = null;
            mine = null;
            stow = null;
            stowing = null;
            home = null;
            suitUp = null;
            avoid = null;
            leave = null;
            nextEval = 0.0;
        }

        public override void OnDeselected()
        {
            base.OnDeselected();
            ForceWalkTemporarily = false;
        }
    }
}
