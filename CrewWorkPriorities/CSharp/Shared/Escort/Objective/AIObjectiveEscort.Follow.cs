using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>Keeping up, and out of the sub or site after the one escorted.</summary>
    internal sealed partial class AIObjectiveEscort
    {
        private bool IsRearGuard
        {
            get
            {
                if (Role != EscortRole.Guard) { return false; }
                var guards = Escort.TeamOf(Charge).Where(e => e.Role == EscortRole.Guard).ToList();
                return guards.Count > 1 && guards.All(e => e.character.ID <= character.ID);
            }
        }

        private AIObjectiveGoTo EnsureFollow()
        {
            if (follow != null && !subObjectives.Contains(follow)) { follow = null; }
            if (follow != null || Timing.TotalTime < followRetry) { return follow; }
            int index = Math.Max(0, Escort.TeamOf(Charge).OrderBy(e => e.character.ID).ToList().FindIndex(e => e == this));
            TryAddSubObjective(ref follow,
                () => new AIObjectiveGoTo(Charge, character, objectiveManager, repeat: true, getDivingGearIfNeeded: true, priorityModifier: 1f)
                {
                    CloseEnough = Rand.Range(80f, 100f),
                    // The last of several guards stays farther back and covers the rear.
                    CloseEnoughMultiplier = Math.Min(1f + index * Rand.Range(0.8f, 1f), 4f) + (IsRearGuard ? 2f : 0f),
                    ExtraDistanceOutsideSub = 100f,
                    ExtraDistanceWhileSwimming = 100f,
                    AllowGoingOutside = true,
                    IgnoreIfTargetDead = true,
                    IsFollowOrder = true,
                    Mimic = true,
                    DialogueIdentifier = AIObjectiveGoTo.DialogCannotReachPlace,
                    // CWP steers it right now (along the charge's route, to a site door from outside): vanilla's "沒法到那兒！"
                    // every few seconds was about its own missing path, not the bot's (2.20.5: said 8 times on one trip).
                    SpeakCannotReachCondition = () => !Travel.Steering(character) && !Travel.OwnsEntry(character)
                },
                onAbandon: () =>
                {
                    RemoveSubObjective(ref follow);
                    followRetry = Timing.TotalTime + 5.0;
                    double now = Timing.TotalTime;
                    if (!HumanAIController.HasDivingSuit(character) && character.CurrentHull != null && HomeScope.IsHome(character.Submarine))
                    {
                        noSuitUntil = now + 60.0;
                        if (Note("nosuit", now))
                        {
                            Speech.Say(character, Talk.Help, Topic.Escort, $"{Charge?.DisplayName}，我找不到能用的潛水衣，沒辦法跟你出去！", $"cwpescortnosuit{character.ID}", 60f);
                            Escort.Log(character, "跟不上：找不到潛水衣（或氧氣瓶）→ 先回去工作，1 分鐘後再試", Color.Orange);
                        }
                    }
                });
            return follow;
        }

        private void ActFollow(float deltaTime)
        {
            ClearJobs(Job.Follow);
            var charge = Charge;
            // Vanilla only finds the way from a room to someone out in the water within 5 m of the hull (it swims to the
            // nearest gap); farther out it plans a path it never finds and stands there ("沒法到那兒！"). So first out
            // through a way out: the one the charge took, or the nearest to them. Once on the way out it goes all the way:
            // handed back to vanilla with its head through the hatch, it swam back in and started over (25 s at one hatch).
            if ((leave != null && subObjectives.Contains(leave)) || NeedsWayOut(charge))
            {
                RemoveSubObjective(ref follow);
                ActExit(deltaTime);
                return;
            }
            EndExit();
            bool outside = character.CurrentHull == null && charge.CurrentHull == null;
            // Out of sight: along the route they swam (Travel.FollowOutside).
            var goTo = EnsureFollow();
            // In open water a straight swim (the level's waypoints often don't reach where the charge is).
            if (goTo != null && character.CurrentHull == null)
            {
                // Just out of the hatch: straight away from it first (the path starts at the hatch's waypoint, back inside).
                goTo.UsePathingOutside = !(Timing.TotalTime < straightUntil || (outside && (Trail.InSight(character, charge) || Detour(charge))));
            }
            ForceWalkTemporarily = goTo != null && !goTo.ShouldRun(true);
            if (goTo != null && goTo.IsCloseEnough) { Scooters.PutAway(character, charge); }
        }

        private const double DetourTime = 15.0;
        private double noDetourUntil;

        /// <summary>
        /// The waypoint path to a charge out of sight is far longer than the way to them (the points around them aren't
        /// connected to ours): it leads through half the level, and vanilla heads for whichever point it sees on it, 200 m
        /// off. Straight for them instead, around the rock as it comes.
        /// </summary>
        private bool Detour(Character charge)
        {
            double now = Timing.TotalTime;
            if (now < noDetourUntil) { return true; }
            if (!Travel.FarRound(character, charge.WorldPosition, out float limit)) { return false; }
            float straight = Vector2.Distance(character.WorldPosition, charge.WorldPosition);
            noDetourUntil = now + DetourTime;
            PathSteering.ResetPath();
            if (Note("detour", now, 60.0)) { Escort.Log(character, $"照路點去找 {charge.Name} 要繞超過 {limit / 100f:0} 公尺（直線 {straight / 100f:0} 公尺）→ 不繞，直接游過去"); }
            return true;
        }

        private AIObjectiveLeaveSub leave;
        private Hull lastChargeHull;
        private double leaveRetry;
        private double straightUntil;
        /// <summary>Ways out started for this order (more than one: it came back in).</summary>
        private int exits;
        private const double StraightAfterExit = 4.0;

        /// <summary>Aboard (suited, or not needing a suit) while the charge is away and too far for vanilla's gap seeking.</summary>
        private bool NeedsWayOut(Character charge)
        {
            if (charge == null || character.CurrentHull == null || !HomeScope.IsHome(character.Submarine) || !Escort.IsAway(charge)) { return false; }
            // Docked to where the charge is: the docking hatch joins the paths.
            if (charge.Submarine != null && character.Submarine.IsConnectedTo(charge.Submarine)) { return false; }
            // Vanilla gave up on the way to them a moment ago ("沒法到那兒"): out through the exit even when they're close.
            double now = Timing.TotalTime;
            if (now < followRetry && now >= noSuitUntil && HumanAIController.HasDivingSuit(character)) { return true; }
            return Vector2.DistanceSquared(character.WorldPosition, charge.WorldPosition) > 450f * 450f;
        }

        private void EndExit() => RemoveSubObjective(ref leave);

        /// <summary>Out through the exit the charge took (the last room of ours they were in), else the one nearest to them.</summary>
        private void ActExit(float deltaTime)
        {
            if (leave != null && !subObjectives.Contains(leave)) { leave = null; }
            if (leave == null && Timing.TotalTime < leaveRetry)
            {
                // No way out found a moment ago: let vanilla try meanwhile.
                var goTo = EnsureFollow();
                ForceWalkTemporarily = goTo != null && !goTo.ShouldRun(true);
                return;
            }
            ForceWalkTemporarily = false;
            var charge = Charge;
            TryAddSubObjective(ref leave,
                () => new AIObjectiveLeaveSub(character, objectiveManager, () => Charge?.WorldPosition ?? character.WorldPosition,
                    () => Escort.IsExit(lastChargeHull) ? lastChargeHull : null,
                    // No distance in it: the same line is said once (it said it 11 times, each a few metres different).
                    $"{charge.Name} 已經在外面{(++exits > 1 ? $"（第 {exits} 次出艙）" : "")}"),
                onCompleted: () =>
                {
                    RemoveSubObjective(ref leave);
                    straightUntil = Timing.TotalTime + StraightAfterExit;
                },
                onAbandon: () =>
                {
                    RemoveSubObjective(ref leave);
                    leaveRetry = Timing.TotalTime + 15.0;
                });
        }
    }
}
