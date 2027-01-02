using Barotrauma;
using Microsoft.Xna.Framework;

namespace CrewWorkPriorities
{
    /// <summary>
    /// A caregiver with serious patients and nothing to give any of them (<see cref="MedBrief.StandbyPlace"/>): goes to
    /// the treatment bed (or, without one, the worst patient) and stays there instead of wandering or tidying, so the
    /// patients who step back find it in one place and it is where the medicine will be used once there is some. Below
    /// guns and repairs, above tidying; it steps aside for its own medical errands (making or fetching medicine), and
    /// for its ward round once that has waited the standby out (<see cref="Rounds.StandbyHolds"/>), and comes back.
    /// 2.22.5: one of the go-and-hold objectives on <see cref="CwpGoHold"/> (the go-to and the release test are the base's).
    /// </summary>
    internal sealed class AIObjectiveStandBy : CwpGoHold
    {
        private const float CloseEnough = 150f;

        public override Identifier Identifier { get; set; } = "cwp medic standby".ToIdentifier();
        public override bool KeepDivingGearOn => true;

        private ISpatialEntity place;

        public AIObjectiveStandBy(Character character, AIObjectiveManager objectiveManager) : base(character, objectiveManager, 1f)
        {
        }

        /// <summary>Only this medic's own care reserve may sustain the idle hold over active assignments.</summary>
        internal static bool OwnStandby(WorkKey key, int medic) =>
            key.Kind == WorkKind.Standby && key.Target == medic && key.Sub == 0;

        public override float GetPriority()
        {
            var next = MedBrief.StandbyPlace(character);
            if (next == null)
            {
                Priority = 0f;
                IsCompleted = true;
                return Priority;
            }
            if (next != place)
            {
                place = next;
                Retarget();
            }
            // Making or fetching medicine comes first: that is how this ends. A ward round under way does too: it only
            // runs here after waiting the standby out, and is over in minutes.
            bool errand = Rounds.TargetOf(character) != null;
            if (WorkBoard.IsOn(WorkKind.Standby) && Leases.CurrentOf(character) is BoardLease current &&
                !OwnStandby(current.Key, character.ID)) { errand = true; }
            foreach (var o in objectiveManager.Objectives)
            {
                if (o != this && Executor.Trips.TryGet(o, out var info) && (info.Medical || info.Errand)) { errand = true; break; }
            }
            Priority = errand ? 0f : MedBrief.StandbyPriority;
            return Priority;
        }

        /// <summary>Over once there is nobody to stand by for (or something to give them).</summary>
        protected override bool Released() => MedBrief.StandbyPlace(character) == null;

        /// <summary>The treatment bed, or the worst patient.</summary>
        protected override ISpatialEntity Spot() => place;

        public override void Act(float deltaTime)
        {
            if (place == null) { return; }
            if (character.Submarine == place.Submarine && Vector2.DistanceSquared(character.WorldPosition, place.WorldPosition) < CloseEnough * CloseEnough)
            {
                StopHere();
                return;
            }
            GoToward(() => new AIObjectiveGoTo(Spot(), character, objectiveManager, repeat: true, getDivingGearIfNeeded: true, priorityModifier: 1f, minimumCloseEnoughDistance: CloseEnough)
            {
                SpeakIfFails = false,
                DebugLogWhenFails = false
            }, onCompleted: Retarget);
        }

        public override void Reset()
        {
            base.Reset();
            goTo = null;
        }
    }
}
