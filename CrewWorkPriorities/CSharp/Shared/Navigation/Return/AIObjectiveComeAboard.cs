using Barotrauma;
using Microsoft.Xna.Framework;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Swims to the nearest room of our sub (a room with a door to the sea first) and is done once inside. Docked at our own
    /// station (2.20.6) the station's rooms are home too: its way in may be taken (the sub's still first) and being inside
    /// either is done; undocked, only the sub.
    /// </summary>
    internal sealed class AIObjectiveComeAboard : AIObjective
    {
        private const double Timeout = 120.0;
        /// <summary>Above find safety outside (80), below combat (90+).</summary>
        private const float ComePriority = 85f;

        public override Identifier Identifier { get; set; } = "cwp come aboard".ToIdentifier();
        public override bool AllowOutsideSubmarine => true;
        public override bool AllowInAnySub => true;
        public override bool KeepDivingGearOn => true;
        public override bool ForceRun => true;

        private readonly double started = Timing.TotalTime;
        private readonly HashSet<Hull> bad = new HashSet<Hull>();
        private AIObjectiveGoTo goTo;
        private Hull target;

        public AIObjectiveComeAboard(Character character, AIObjectiveManager objectiveManager) : base(character, objectiveManager, 1f)
        {
            AbandonWhenCannotCompleteSubObjectives = false;
        }

        public override float GetPriority()
        {
            // A player order, an escort job, a rescue or a breach came up meanwhile: they decide.
            if (!AtHome() && (Escort.HasActiveOrders(objectiveManager) || (Escort.Of(objectiveManager) is AIObjectiveEscort escort && !escort.OnStandby && !escort.Idle) ||
                OutsideRescue.IsRescuer(character) || SelfRescue.IsBreaching(character)))
            {
                Abandon = true;
                Priority = 0f;
                return Priority;
            }
            if (AtHome() || Timing.TotalTime - started > Timeout)
            {
                if (AtHome()) { IsCompleted = true; }
                else { Abandon = true; }
                Priority = 0f;
                return Priority;
            }
            Priority = ComePriority;
            return Priority;
        }

        /// <summary>In a room of home: the crew sub, or our station while it is joined to it (<see cref="HomeScope.IsHome"/>).</summary>
        private bool AtHome() => character.CurrentHull != null && HomeScope.IsHome(character.Submarine);

        public override bool CheckObjectiveState()
        {
            if (AtHome())
            {
                DebugConsole.NewMessage($"[CWP 回船] {character.Name} 回到{(WorldState.IsCrewSub(character.Submarine) ? "船" : "哨站")}內（{character.CurrentHull.DisplayName.Value}）", Color.LightGreen);
                return true;
            }
            return false;
        }

        public override void Act(float deltaTime)
        {
            if (goTo != null && !subObjectives.Contains(goTo)) { goTo = null; }
            if (goTo != null) { return; }
            target = Pick();
            if (target == null)
            {
                Abandon = true;
                return;
            }
            var hull = target;
            TryAddSubObjective(ref goTo,
                () => new AIObjectiveGoTo(hull, character, objectiveManager, repeat: false, getDivingGearIfNeeded: true, priorityModifier: 1f, minimumCloseEnoughDistance: 150f)
                {
                    AllowGoingOutside = true,
                    SpeakIfFails = false,
                    DebugLogWhenFails = false,
                    // Close to a small airlock's centre from outside isn't in.
                    requiredCondition = () => character.CurrentHull != null
                },
                onCompleted: () => RemoveSubObjective(ref goTo),
                onAbandon: () =>
                {
                    bad.Add(hull);
                    RemoveSubObjective(ref goTo);
                });
        }

        /// <summary>The nearest room of home with a door to the sea (the way in), else the nearest room; no fire. A room of our station counts 30 m farther.</summary>
        private Hull Pick()
        {
            Hull best = null;
            float bestScore = float.MaxValue;
            foreach (var hull in Hull.HullList)
            {
                if (hull.Removed || !HomeScope.IsHome(hull.Submarine) || bad.Contains(hull) || hull.FireSources.Count > 0) { continue; }
                float score = RoomScore(Vector2.Distance(hull.WorldPosition, character.WorldPosition), Escort.IsExit(hull), !WorldState.IsCrewSub(hull.Submarine));
                if (score < bestScore)
                {
                    best = hull;
                    bestScore = score;
                }
            }
            return best;
        }

        /// <summary>
        /// How far a room is to swim to (lower first; checked by cwp:selftest): a way in 20 m nearer than any other room, and
        /// one of our station's (joined to the sub) 30 m farther, so the sub is the one to come back to when both are as near.
        /// </summary>
        internal static float RoomScore(float distance, bool wayIn, bool station) =>
            distance + (wayIn ? 0f : 2000f) + (station ? HomeScope.SamePlaceBonus : 0f);

        public override void Reset()
        {
            base.Reset();
            goTo = null;
        }
    }
}
