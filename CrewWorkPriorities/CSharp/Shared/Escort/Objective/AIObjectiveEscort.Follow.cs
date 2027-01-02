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

        /// <summary>Failure to cross a dry dock is not evidence that diving gear is missing.</summary>
        internal static bool MissingEscortSuit(bool needsProtection, bool suited, bool dryStation) =>
            needsProtection && !suited && !dryStation;

        /// <summary>Leave path protection to vanilla, but do not copy the leader's suit or scooter on a dry walk.</summary>
        internal static bool MimicDiver(bool station, bool dry) => !station || !dry;

        private AIObjectiveGoTo EnsureFollow()
        {
            if (follow != null && !subObjectives.Contains(follow)) { follow = null; }
            // Combat may call this outside ActFollow. Never let that fallback bypass the airlock check.
            if (SeaRoute(Charge) && !ReadyForWater())
            {
                RemoveSubObjective(ref follow);
                return null;
            }
            bool mimic = MimicDiver(missionStation != null, missionStation != null && DryStationWalk(Charge));
            // A split or a respawn can change the leader without changing the route or the phase.
            if (follow != null && (follow.Mimic != mimic || !ReferenceEquals(follow.Target, Charge))) { RemoveSubObjective(ref follow); }
            if (follow != null || GameClock.Now < followRetry) { return follow; }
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
                    Mimic = mimic,
                    DialogueIdentifier = AIObjectiveGoTo.DialogCannotReachPlace,
                    // CWP steers it right now (along the charge's route, to a site door from outside): vanilla's "沒法到那兒！"
                    // every few seconds was about its own missing path, not the bot's (2.20.5: said 8 times on one trip).
                    SpeakCannotReachCondition = () => !Travel.Steering(character) && !Travel.OwnsEntry(character)
                },
                onAbandon: () =>
                {
                    RemoveSubObjective(ref follow);
                    followRetry = GameClock.Now + 5.0;
                    double now = GameClock.Now;
                    // A failed walk through a dock may just be a hatch. Keep the path retry and vanilla's gear check.
                    if (character.CurrentHull != null && HomeScope.IsHome(character.Submarine) &&
                        MissingEscortSuit(character.NeedsAir && !character.IsImmuneToPressure,
                            HumanAIController.HasDivingSuit(character), DryStationWalk(Charge)))
                    {
                        NoSuit(now, "找不到潛水衣（或氧氣瓶）");
                    }
                });
            return follow;
        }

        private void ActFollow(float deltaTime)
        {
            ClearJobs(Job.Follow);
            var charge = Charge;
            bool sea = SeaRoute(charge);
            // A return, recall or new docking can invalidate an exit while the bot is walking to the button.
            // Once through the hatch let LeaveSub clear it and shut it behind the team.
            if (character.CurrentHull != null)
            {
                if (leave != null && !sea) { EndExit(); }
                if (HomeScope.IsHome(character.Submarine) &&
                    (TeamRecalled || Supplies.IsLeaving(character) || (sea && !ReadyForWater())))
                {
                    ClearJobs();
                    JobDone();
                    return;
                }
            }
            // Vanilla only finds the way from a room to someone out in the water within 5 m of the hull (it swims to the
            // nearest gap); farther out it plans a path it never finds and stands there ("沒法到那兒！"). So first out
            // through a way out: the one the charge took, or the nearest to them. Once on the way out it goes all the way:
            // handed back to vanilla with its head through the hatch, it swam back in and started over (25 s at one hatch).
            if ((leave != null && subObjectives.Contains(leave)) || (sea && NeedsWayOut(charge)))
            {
                ActExit();
                return;
            }
            EndExit();
            // 2.22.8 K5 (FIXPLAN-1218 8C-6, <CombatFixes escortgap>): in the water next to a charge inside a room: in through
            // that room's own opening to the sea (a cut or blown hole has no waypoint, and vanilla's gap seeking never takes it).
            if (EnterByGap(charge, deltaTime))
            {
                RemoveSubObjective(ref follow);
                return;
            }
            bool outside = character.CurrentHull == null && charge.CurrentHull == null;
            // Out of sight: along the route they swam (Travel.FollowOutside).
            var goTo = EnsureFollow();
            // In open water a straight swim (the level's waypoints often don't reach where the charge is).
            if (goTo != null && character.CurrentHull == null)
            {
                // Just out of the hatch: straight away from it first (the path starts at the hatch's waypoint, back inside).
                goTo.UsePathingOutside = !(GameClock.Now < straightUntil || (outside && (Trail.InSight(character, charge) || Detour(charge))));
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
            double now = GameClock.Now;
            // R20 instance: this escort objective's no-detour window
            if (now < noDetourUntil) { return true; }
            if (!Travel.FarRound(character, charge.WorldPosition, out float limit)) { return false; }
            float straight = Vector2.Distance(character.WorldPosition, charge.WorldPosition);
            noDetourUntil = now + DetourTime;
            PathSteering.ResetPath();
            if (Note("detour", now, 60.0)) { Escort.Log(character, $"照路點去找 {charge.Name} 要繞超過 {limit / 100f:0} 公尺（直線 {straight / 100f:0} 公尺）→ 不繞，直接游過去"); }
            return true;
        }

        /// <summary>8C-6: how near the charge (px) the escort in the water looks for the charge's room's opening (about 10 m).</summary>
        private const float GapReach = 1000f;
        /// <summary>8C-6: seconds the swim to one opening may take before it is given up (vanilla's follow takes over again).</summary>
        private const double GapTry = 15.0;
        /// <summary>8C-6: seconds after a given-up swim before the next one.</summary>
        private const double GapRest = 30.0;
        /// <summary>8C-6: px in front of the opening the escort lines up at before it swims through.</summary>
        private const float GapLead = 120f;
        /// <summary>8C-6: the opening being swum to (null: none).</summary>
        private Gap gapIn;
        private double gapSince = double.NaN, noGapUntil;
        /// <summary>8C-6: a swim in by an opening is under way (the next time the escort is in a room counts as an entry).</summary>
        private bool gapActive;
        /// <summary>Escorts that got into a charge's room by its opening this round (8C-6; entries, not attempts: review combat-6; the 戰鬥協助 round line reads it).</summary>
        internal static int GapEntries { get => Mine.GapEntries; private set => Mine.GapEntries = value; }

        /// <summary>2.22.10 live check (escortgap): swims that could not get in by the opening within GapTry this round.</summary>
        internal static int GapGaveUp { get => Mine.GapGaveUp; private set => Mine.GapGaveUp = value; }

        /// <summary>
        /// 2.22.8 K5 (FIXPLAN-1218 8C-6, &lt;CombatFixes escortgap&gt;): the escort is in the water (no room), the charge inside a
        /// room within <see cref="GapReach"/>: it swims to that room's opening to the sea that a body passes (<see
        /// cref="OuterGap"/>), lines up in front of it and swims through; the follow resumes once it is inside. On 12-18 a guard
        /// 3.9 m from the player who had cut his way in floated outside: the cut hole has no waypoint, and vanilla's gap seeking
        /// (AIObjectiveGoTo.cs SeekGaps :876, the Open < 1 skip :883 @ v1.15.40.0, Ref R117) only takes a gap with Open ≥ 1, which a breach never
        /// reaches (Structure.cs LargeGapOpenness 0.75 :63, SetDamage's Lerp :1389, Ref R116). True: it steered this frame.
        /// </summary>
        private bool EnterByGap(Character charge, float deltaTime)
        {
            double now = GameClock.Now;
            var room = charge?.CurrentHull;
            if (character.CurrentHull != null)
            {
                // In a room: a swim under way got in (counted once), and the next one gets a fresh clock.
                if (gapActive) { GapEntries++; }
                gapActive = false;
                gapSince = double.NaN;
            }
            // Review combat-3: "inside a room" is the charge's real position in the room's rect, not CurrentHull (vanilla keeps it
            // within 150 px of a gap, so a player welding the breach from outside still reads as inside).
            if (!Fixes.CombatEscortGap.On || room == null || !InRoom(room, charge.WorldPosition) || character.CurrentHull != null || !character.AnimController.InWater ||
                now < noGapUntil || Vector2.DistanceSquared(character.WorldPosition, charge.WorldPosition) > GapReach * GapReach)
            {
                gapIn = null;
                // Recheck 3 (r3c-2): the swim is off, so a later entry (vanilla's follow through an airlock) isn't counted as one
                // by the gap; gapSince stays (review combat-3: a flicker doesn't restart the clock).
                gapActive = false;
                return false;
            }
            if (gapIn == null || gapIn.Removed || !room.ConnectedGaps.Contains(gapIn) || !Passable(gapIn))
            {
                gapIn = OuterGap(room);
                if (gapIn == null) { return false; }
                // Review combat-3: a flicker of the conditions doesn't restart the clock; only a swim long over does.
                if (double.IsNaN(gapSince) || now - gapSince > GapTry + GapRest) { gapSince = now; }
                gapActive = true;
                if (Note($"gap{gapIn.ID}", now))
                {
                    Escort.Log(character, $"在水中，{charge.Name} 在{HullChart.RoomName(room)}裡（{Vector2.Distance(character.WorldPosition, charge.WorldPosition) / 100f:0.#} 公尺）→ " +
                        "從那間通海的開口游進去（escortgap）");
                }
            }
            if (now - gapSince > GapTry)
            {
                GapGaveUp++;
                Escort.Log(character, $"游 {GapTry:0} 秒還進不了{HullChart.RoomName(room)}的開口 → 先照原版跟隨，{GapRest:0} 秒後再試", Color.Orange);
                noGapUntil = now + GapRest;
                gapIn = null;
                gapActive = false;
                gapSince = double.NaN;
                return false;
            }
            var gap = gapIn;
            var inward = Inward(gap, room);
            var rect = gap.WorldRect;
            var pos = character.WorldPosition;
            // Lined up: within the opening's span (less a margin) and still on the sea side of it.
            bool lined = gap.IsHorizontal ? pos.Y < rect.Y - 20f && pos.Y > rect.Y - rect.Height + 20f : pos.X > rect.X + 20f && pos.X < rect.Right - 20f;
            var aim = lined ? gap.WorldPosition + inward * GapLead : gap.WorldPosition - inward * GapLead;
            var to = aim - pos;
            if (to.LengthSquared() < 1f) { return false; }
            SteeringManager.Reset();
            SteeringManager.SteeringManual(deltaTime, Vector2.Normalize(to));
            if (!lined) { SteeringManager.SteeringAvoid(deltaTime, 2f, 0.5f); }
            return true;
        }

        /// <summary>
        /// 8C-6 (review combat-3): <paramref name="at"/> is inside <paramref name="room"/>'s rect (world coordinates; Y up). Not CurrentHull (APPROX: A-8.13): vanilla keeps it while the
        /// character is within 150 px of a gap (Ragdoll.cs FindHull :1180, :1240 @ v1.15.40.0, Ref R128).
        /// </summary>
        private static bool InRoom(Hull room, Vector2 at)
        {
            var r = room.WorldRect;
            return at.X >= r.X && at.X <= r.Right && at.Y <= r.Y && at.Y >= r.Y - r.Height;
        }

        /// <summary>
        /// 8C-6: the room's opening to the sea a body passes, nearest the escort, one it can see first: an outer gap (not room to
        /// room) that is a broken-through wall section (Structure.cs SectionBodyDisabled :972: damage ≥ MaxHealth, Ref R116) or a
        /// fully open outer door, wide enough for the bot (HumanAIController.MinGapSize, Gap.CanFitThrough; Ref R118). Null: none.
        /// </summary>
        private Gap OuterGap(Hull room)
        {
            float min = (character.AIController as HumanAIController)?.MinGapSize ?? 0f;
            Gap best = null;
            float bestScore = float.MaxValue;
            foreach (var gap in room.ConnectedGaps)
            {
                if (gap == null || gap.Removed || gap.IsRoomToRoom || !gap.CanFitThrough(min) || !Passable(gap)) { continue; }
                float score = Vector2.DistanceSquared(character.WorldPosition, gap.WorldPosition);
                // One behind the hull from here is a last resort (the swim slides round it with the avoidance).
                if (!InSight(gap, Inward(gap, room))) { score += 1e8f; }
                if (score < bestScore)
                {
                    best = gap;
                    bestScore = score;
                }
            }
            return best;
        }

        /// <summary>8C-6: a body passes the gap: a wall section broken through, or (a door's gap) the door fully open.</summary>
        private static bool Passable(Gap gap)
        {
            if (gap.ConnectedDoor != null) { return gap.Open >= 1f; }
            var wall = gap.ConnectedWall;
            if (wall == null) { return gap.Open >= 1f; }
            for (int i = 0; i < wall.Sections.Length; i++)
            {
                if (wall.Sections[i].gap == gap) { return wall.SectionBodyDisabled(i); }
            }
            return false;
        }

        /// <summary>8C-6: the unit direction through the gap into <paramref name="room"/> (a horizontal gap joins left and right).</summary>
        private static Vector2 Inward(Gap gap, Hull room)
        {
            var d = room.WorldPosition - gap.WorldPosition;
            return gap.IsHorizontal ? new Vector2(d.X < 0f ? -1f : 1f, 0f) : new Vector2(0f, d.Y < 0f ? -1f : 1f);
        }

        /// <summary>8C-6: nothing solid between the escort and the point in front of the gap (CheckVisibility in the sub's own frame, its walls block, Submarine.cs :1096, Ref R118).</summary>
        private bool InSight(Gap gap, Vector2 inward)
        {
            var sub = gap.Submarine;
            var front = gap.WorldPosition - inward * GapLead;
            var offset = sub?.Position ?? Vector2.Zero;
            return Submarine.CheckVisibility(FarseerPhysics.ConvertUnits.ToSimUnits(character.WorldPosition - offset), FarseerPhysics.ConvertUnits.ToSimUnits(front - offset),
                ignoreLevel: true, ignoreSubs: true) == null;
        }

        private AIObjectiveLeaveSub leave;
        private Hull lastChargeHull;
        private double leaveRetry;
        private double straightUntil;
        /// <summary>Ways out started for this order (more than one: it came back in).</summary>
        private int exits;
        private const double StraightAfterExit = 4.0;

        /// <summary>Recheck the route at the hatch, independently of the distance that started the trip.</summary>
        internal static bool ExitStillNeeded(bool leaderAway, bool connected, bool recalled) =>
            leaderAway && !connected && !recalled;

        private bool SeaRoute(Character charge)
        {
            if (charge == null || charge.Removed || charge.IsDead || character.CurrentHull == null ||
                character.Submarine == null || !HomeScope.IsHome(character.Submarine)) { return false; }
            bool connected = charge.Submarine != null && (character.Submarine == charge.Submarine || character.Submarine.IsConnectedTo(charge.Submarine));
            return ExitStillNeeded(InSortie(charge), connected, TeamRecalled || Supplies.IsLeaving(character));
        }

        /// <summary>On a sea route, use a dedicated exit if the charge is too far for vanilla's gap seeking.</summary>
        private bool NeedsWayOut(Character charge)
        {
            // Vanilla gave up on the way to them a moment ago ("沒法到那兒"): out through the exit even when they're close.
            double now = GameClock.Now;
            if (now < followRetry && now >= noSuitUntil && HumanAIController.HasDivingSuit(character)) { return true; }
            return Vector2.DistanceSquared(character.WorldPosition, charge.WorldPosition) > 450f * 450f;
        }

        private void EndExit() => RemoveSubObjective(ref leave);

        /// <summary>Out through the exit the charge took (the last room of ours they were in), else the one nearest to them.</summary>
        private void ActExit()
        {
            if (leave != null && !subObjectives.Contains(leave)) { leave = null; }
            if (leave == null && GameClock.Now < leaveRetry)
            {
                // No way out found a moment ago: let vanilla try meanwhile.
                var goTo = EnsureFollow();
                ForceWalkTemporarily = goTo != null && !goTo.ShouldRun(true);
                return;
            }
            // During the retry window the same vanilla objective must keep its path from one frame to the next.
            RemoveSubObjective(ref follow);
            ForceWalkTemporarily = false;
            var charge = Charge;
            TryAddSubObjective(ref leave,
                () => new AIObjectiveLeaveSub(character, objectiveManager, () => Charge?.WorldPosition ?? character.WorldPosition,
                    () => Escort.IsExit(lastChargeHull) ? lastChargeHull : null,
                    // No distance in it: the same line is said once (it said it 11 times, each a few metres different).
                    $"{charge.Name} 已經在外面{(++exits > 1 ? $"（第 {exits} 次出艙）" : "")}",
                    needed: () => !Abandon && Charge == charge && SeaRoute(charge) && ReadyForWater()),
                onCompleted: () =>
                {
                    RemoveSubObjective(ref leave);
                    if (character.CurrentHull == null) { straightUntil = GameClock.Now + StraightAfterExit; }
                    else { nextEval = 0.0; }
                },
                onAbandon: () =>
                {
                    RemoveSubObjective(ref leave);
                    leaveRetry = GameClock.Now + 15.0;
                });
        }
    }
}
