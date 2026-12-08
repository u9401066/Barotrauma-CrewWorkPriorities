using Barotrauma;
using Microsoft.Xna.Framework;

namespace CrewWorkPriorities
{
    /// <summary>Back aboard, to a room inside.</summary>
    internal sealed partial class AIObjectiveEscort
    {
        private void ActHome()
        {
            ClearJobs(Job.Home);
            if (home != null && !subObjectives.Contains(home)) { home = null; }
            if (home == null)
            {
                homeHull = Timing.TotalTime < homeRetry ? null : PickHome();
                if (homeHull == null)
                {
                    // Nowhere livable aboard right now (no air, flooded): find safety decides; look again in a while.
                    if (Timing.TotalTime >= homeRetry) { homeRetry = Timing.TotalTime + 10.0; }
                    noHome = true;
                    JobDone();
                    return;
                }
                noHome = false;
            }
            var hull = homeHull;
            TryAddSubObjective(ref home,
                () => new AIObjectiveGoTo(hull, character, objectiveManager, repeat: false, getDivingGearIfNeeded: true, priorityModifier: 1f, minimumCloseEnoughDistance: 250f)
                {
                    AllowGoingOutside = true,
                    SpeakIfFails = false,
                    // From just outside a small hatch room it's close enough to the centre: that isn't in yet.
                    requiredCondition = () => character.CurrentHull != null && HomeScope.IsHome(character.Submarine)
                },
                onCompleted: () =>
                {
                    RemoveSubObjective(ref home);
                    JobDone();
                },
                onAbandon: () =>
                {
                    RemoveSubObjective(ref home);
                    badHomes.Add(hull);
                    JobDone();
                });
        }

        /// <summary>The proper room (dry, no airlock) of our sub nearest to the bot; any livable room if there is none.</summary>
        private Hull PickHome()
        {
            Hull best = null;
            float bestScore = float.MaxValue;
            var ai = HumanAIController;
            foreach (var hull in Hull.HullList)
            {
                if (hull.Removed || !WorldState.IsCrewSub(hull.Submarine) || badHomes.Contains(hull) || ai.UnreachableHulls.Contains(hull)) { continue; }
                if (!OutsideRescue.Livable(hull)) { continue; }
                float score = Vector2.Distance(hull.WorldPosition, character.WorldPosition);
                // The come-aboard's rule for a proper room (vanilla's IsAirlock is true for every room on many subs).
                if (!AIObjectiveComeAboard.Settled(hull)) { score += 100000f; }
                if (score < bestScore)
                {
                    best = hull;
                    bestScore = score;
                }
            }
            if (best == null && badHomes.Count > 0) { badHomes.Clear(); }
            return best;
        }
    }
}
