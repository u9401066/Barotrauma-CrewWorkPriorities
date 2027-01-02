using Barotrauma;
using Microsoft.Xna.Framework;
using System;

namespace CrewWorkPriorities
{
    /// <summary>Along the leader's way where vanilla has none.</summary>
    internal static partial class Travel
    {
        /// <summary>Held up following someone in a site: along the way they went for a while (from the stuck detection).</summary>
        internal static bool TakeTrail(Character bot, Character lead)
        {
            if (!Settings.FollowTrail || bot.CurrentHull == null || lead.Submarine != bot.Submarine || !WorldState.IsSite(bot.Submarine) || !Trail.HasRoute(lead)) { return false; }
            var s = Of(bot);
            double now = GameClock.Now;
            // R20 instance: one traveller's pause
            if (now < s.PauseUntil) { return false; }
            // A stuck report must not restart an indoor crossing's timeout.
            if (s.Step?.Passage != null) { return now < s.Step.Until; }
            if (s.Crossing != null) { return now < s.Until; }
            Begin(s, now);
            return true;
        }

        private static Chase Of(Character bot)
        {
            if (!chases.TryGetValue(bot, out var s))
            {
                if (chases.Count > 64) { chases.Clear(); }
                chases[bot] = s = new Chase();
            }
            return s;
        }

        private static void Begin(Chase s, double now)
        {
            s.Crossing = null;
            s.Until = now + TrailSpell;
            s.LastProgress = now;
            s.Best = float.MaxValue;
            s.Index = -1;
            s.NextScan = 0.0;
            s.Around = false;
        }

        private static void Pause(Character bot, Chase s, double now, double seconds)
        {
            s.Crossing = null;
            s.Until = 0.0;
            s.PauseUntil = now + seconds;
            s.NoWaySince = double.NaN;
            (bot.AIController as HumanAIController)?.PathSteering?.ResetPath();
        }

        /// <summary>
        /// Whether to steer instead of vanilla: once vanilla has had no way for a moment, for a spell at a time; in
        /// between it gets to look for one again.
        /// </summary>
        private static bool TakesOver(Character bot, Chase s, double now, bool noWay)
        {
            // R20 instance: one traveller's trail stretch
            if (now < s.Until) { return true; }
            if (s.Until > 0.0) { Pause(bot, s, now, TrailPause); }
            // R20 instance: one traveller's pause
            if (now < s.PauseUntil) { return false; }
            if (!noWay)
            {
                s.NoWaySince = double.NaN;
                return false;
            }
            if (double.IsNaN(s.NoWaySince)) { s.NoWaySince = now; }
            // R20 hold: no way for NoWayGrace before it gives up
            if (now - s.NoWaySince < NoWayGrace) { return false; }
            Begin(s, now);
            s.Logged = false;
            return true;
        }

        private static bool LeavesSite(SteeringPath path, Character bot)
        {
            if (path == null || path.Finished || path.Unreachable) { return false; }
            bool ruin = bot.Submarine?.Info?.IsRuin == true;
            for (int i = Math.Max(path.CurrentIndex, 0); i < path.Nodes.Count; i++)
            {
                // Between a ruin's modules some are in no room.
                if (path.Nodes[i].Submarine != bot.Submarine || (!ruin && path.Nodes[i].CurrentHull == null)) { return true; }
            }
            return false;
        }

        /// <summary>Vanilla's way there is fine up to this many times the straight line, plus a bit.</summary>
        private const float DetourFactor = 3f;
        private const float DetourExtra = 1500f;

        private static bool NoGoodWay(Character bot, Character lead)
        {
            var path = (bot.AIController as HumanAIController)?.PathSteering?.CurrentPath;
            if (path == null || path.Unreachable) { return true; }
            return path.CurrentIndex >= 0 && FarRound(bot, lead.WorldPosition, out _);
        }

        /// <summary>The way vanilla has from here is far longer than the straight line there. False as well when it has none.</summary>
        internal static bool FarRound(Character bot, Vector2 target, out float limit)
        {
            limit = Vector2.Distance(bot.WorldPosition, target) * DetourFactor + DetourExtra;
            var path = (bot.AIController as HumanAIController)?.PathSteering?.CurrentPath;
            if (path == null || path.Finished || path.Unreachable) { return false; }
            Vector2 at = bot.WorldPosition;
            float length = 0f;
            for (int i = Math.Max(path.CurrentIndex, 0); i < path.Nodes.Count && length <= limit; i++)
            {
                length += Vector2.Distance(at, path.Nodes[i].WorldPosition);
                at = path.Nodes[i].WorldPosition;
            }
            return length > limit;
        }

        /// <summary>After a replan, a null path or a zero-node path still counts as missing, but only between rooms of this escort.</summary>
        internal static bool ProbeCrossing(bool assignedBetweenRooms, bool missing, bool unreachable, int nodes) =>
            assignedBetweenRooms && (missing || unreachable || nodes == 0);

        /// <summary>A side room behind the leader, the sea and blocked openings are never shortcuts.</summary>
        internal static bool TowardsLeader(bool interior, bool blocked, bool nextRoom, float ahead, float offset) =>
            interior && !blocked && ahead > 0f && (nextRoom || ahead > offset);

        /// <summary>The fallback can use a built-in button on a dry site door, never a mission station's or a circuit's.</summary>
        internal static bool RoomButton(bool station, bool builtIn, bool dry, bool allowed, bool held, double wait) =>
            !station && builtIn && dry && allowed && !held && wait <= 0.0;

        /// <summary>A swimmer or walker must make progress even if a stuck report reset vanilla's path.</summary>
        internal static bool CrossingExpired(double now, double lastProgress, double until) =>
            now >= until || now - lastProgress >= ProgressTime;

        private static bool ToSea(Hull room)
        {
            foreach (var gap in room.ConnectedGaps)
            {
                if (!gap.IsRoomToRoom && gap.Open > 0f) { return true; }
            }
            return false;
        }

        private static Gap NextOpening(Character bot, Character lead)
        {
            var room = bot.CurrentHull;
            Gap best = null;
            float score = 0f;
            foreach (var gap in room.ConnectedGaps)
            {
                if (gap == null || gap.Removed || gap.Submarine != room.Submarine || gap.ConnectedWall != null) { continue; }
                var door = gap.ConnectedDoor;
                bool blocked = door != null && (door.Impassable || door.IsStuck || door.IsJammed);
                bool direct = gap.linkedTo.Contains(lead.CurrentHull);
                Vector2 normal = AIObjectiveLeaveSub.Outward(gap, room);
                Vector2 to = lead.WorldPosition - gap.WorldPosition;
                float ahead = Vector2.Dot(normal, to);
                float side = Math.Abs(gap.IsHorizontal ? to.Y : to.X);
                if (!TowardsLeader(gap.IsRoomToRoom, blocked, direct, ahead, side)) { continue; }
                // Only a door directly to the leader's room may be opened. Never guess an airlock circuit.
                if (gap.Open < 1f && (!direct || door == null || !door.HasIntegratedButtons)) { continue; }
                float distance = Vector2.Distance(bot.WorldPosition, gap.WorldPosition);
                if (distance > 500f) { continue; }
                float rank = (direct ? 2000f : 1000f) - distance - Math.Min(400f, side);
                if (rank > score) { best = gap; score = rank; }
            }
            return best;
        }

        /// <summary>One local crossing, without changing the waypoint graph, seeking a sea door or forcing a barrier.</summary>
        private static bool CrossRoom(AIObjectiveGoTo goTo, Character bot, Character lead, HumanAIController ai, Chase s,
            bool station, float deltaTime, double now)
        {
            if (s.Crossing == null)
            {
                // R20 instance: this follower's next local crossing attempt
                if (now < s.NextCrossing) { return false; }
                s.NextCrossing = now + 0.5;
                s.Crossing = NextOpening(bot, lead);
                if (s.Crossing == null) { return false; }
                s.From = bot.CurrentHull;
                s.Leader = lead;
                s.Best = float.MaxValue;
                s.LastProgress = now;
            }
            var gap = s.Crossing;
            if (gap.Removed || !gap.IsRoomToRoom || CrossingExpired(now, s.LastProgress, s.Until))
            {
                s.NextCrossing = now + DoorRest;
                Pause(bot, s, now, TrailPause);
                return true;
            }
            var door = gap.ConnectedDoor;
            var normal = AIObjectiveLeaveSub.Outward(gap, s.From);
            Vector2 goal = gap.WorldPosition + normal * 100f;
            var next = Hull.FindHull(goal, null, useWorldCoordinates: true);
            if (next == null || next == s.From || next.Submarine != s.From.Submarine || !gap.linkedTo.Contains(next) ||
                next.FireSources.Count > 0 || next.LethalPressure > 0f ||
                (next.WaterPercentage > 50f && bot.NeedsAir && !bot.IsImmuneToPressure && !HumanAIController.HasDivingSuit(bot)) ||
                Vector2.Dot(normal, lead.WorldPosition - gap.WorldPosition) <= 0f ||
                (door != null && (door.Impassable || door.IsStuck || door.IsJammed)))
            {
                s.Crossing = null;
                return false;
            }
            if (Hazards.HoldsBack(goTo, bot, goal)) { return true; }
            if (gap.Open < 1f)
            {
                if (door == null || next != lead.CurrentHull || !door.HasIntegratedButtons || station) { s.Crossing = null; return false; }
                if (door.IsOpen || gap.Open > 0f || RecentlyPressed(door, now) || now < s.NextPress) { ai.SteeringManager.Reset(); return true; }
                bool dry = next.WaterPercentage < 10f && s.From.WaterPercentage < 10f && s.From.FireSources.Count == 0;
                bool held = ToSea(s.From) || ToSea(next) || (DoorIntents.BoardDecides && DoorIntents.Winner(door).Want == DoorWant.Close) ||
                    (DoorTouch.Last(door, out var source, out double atDoor) && DoorRules.PlayerLike(source) && now - atDoor < DoorRules.PlayerHold);
                if (!RoomButton(station, door.HasIntegratedButtons, dry, door.HasAccess(bot), held, s.NextPress - now) ||
                    !door.Item.IsInteractable(bot) || !DoorwayClear(door, bot))
                {
                    s.Crossing = null;
                    return false;
                }
                if (!bot.CanInteractWith(door.Item, checkLinked: false))
                {
                    // Walk only on the near side of a level door. Never reach through a wall or climb at a shut hatch.
                    var near = gap.WorldPosition - normal * 65f;
                    near.Y = bot.WorldPosition.Y;
                    if (!gap.IsHorizontal || Math.Abs(bot.WorldPosition.Y - gap.WorldPosition.Y) > WalkRise ||
                        !LocalPath.Clear(bot, near)) { s.Crossing = null; return false; }
                    return SeekOpening(bot, ai, s, near, deltaTime, now);
                }
                s.NextPress = now + PressInterval;
                if (DoorGate.Press(door.Item, bot, DoorWriter.Traversal)) { NotePress(door, now); doorsOpened++; }
                ai.SteeringManager.Reset();
                return true;
            }
            if (!gap.CanFitThrough(ai.MinGapSize)) { s.Crossing = null; return false; }
            bool swims = bot.AnimController.InWater;
            var pos = bot.WorldPosition;
            if (!swims && !gap.IsHorizontal)
            {
                s.Crossing = null;
                var at = new Vector2(goal.X, pos.Y);
                return Settings.OffIsland && LocalPath.Clear(bot, at) && StartStep(bot, lead, s, now, at, goal, gap);
            }
            if (!swims)
            {
                if (Math.Abs(pos.Y - goal.Y) > WalkRise) { s.Crossing = null; return false; }
                goal.Y = pos.Y;
            }
            if (!LocalPath.Clear(bot, goal))
            {
                goal = gap.WorldPosition - normal * 80f;
                if (!swims || !LocalPath.Clear(bot, goal)) { s.Crossing = null; return false; }
            }
            return SeekOpening(bot, ai, s, goal, deltaTime, now);
        }

        private static bool SeekOpening(Character bot, HumanAIController ai, Chase s, Vector2 goal, float deltaTime, double now)
        {
            Vector2 to = goal - bot.WorldPosition;
            float distance = to.Length();
            if (distance < s.Best - ProgressStep) { s.Best = distance; s.LastProgress = now; }
            ai.SteeringManager.Reset();
            if (distance > 1f) { ai.SteeringManager.SteeringManual(deltaTime, to / distance); }
            return true;
        }

        /// <summary>Steers along the route of the one being followed; false: vanilla's path (or nothing) will do.</summary>
        private static bool FollowInside(AIObjectiveGoTo goTo, Character bot, float deltaTime, bool stationWalk = false)
        {
            if (!goTo.IsFollowOrder || goTo.Target is not Character lead || lead == bot || bot.AIController is not HumanAIController ai) { return false; }
            double now = GameClock.Now;
            var s = Of(bot);
            bool assigned = goTo.SourceObjective is AIObjectiveEscort escort && escort.InField && escort.Charge == lead &&
                !escort.Abandon && !escort.Avoiding && !escort.Evacuating && !escort.TeamRecalled && !lead.Removed && !lead.IsDead &&
                bot.CurrentHull?.Submarine != null && lead.CurrentHull?.Submarine == bot.CurrentHull.Submarine;
            bool between = assigned && lead.CurrentHull != bot.CurrentHull;
            if (s.Crossing != null && (!between || s.From != bot.CurrentHull || s.Leader != lead))
            {
                s.Crossing = null;
                s.Until = 0.0;
                s.NoWaySince = double.NaN;
                ai.PathSteering?.ResetPath();
            }
            if (s.Step?.Passage != null && (!assigned || s.Step.Leader != lead)) { s.Step = null; }
            if ((goTo.IsCloseEnough && (!between || bot.CanSeeTarget(lead))) || bot.SelectedCharacter != null || lead.Submarine != bot.Submarine)
            {
                s.NoWaySince = double.NaN;
                s.Until = 0.0;
                s.Step = null;
                s.Crossing = null;
                return false;
            }
            if (TakeStep(bot, ai, s, deltaTime, now)) { return true; }
            // No path at all (none found, or none kept since the stuck detection dropped it).
            var path = ai.PathSteering?.CurrentPath;
            bool none = path == null || path.Unreachable || (between && path.Nodes.Count == 0);
            // Vanilla's way out of here and round to another way in counts as none: with a door welded shut between them
            // a whole team swam off like that and got stuck outside, with cutters on them.
            bool noWay = path?.Unreachable == true || (LeavesSite(path, bot) && FarRound(bot, lead.WorldPosition, out _));
            // A missing path during a replan gets the same grace as an empty, unreachable path. Do not require
            // recorded footsteps to take an immediately visible doorway in the direction of the escorted leader.
            bool local = ProbeCrossing(between, path == null, path?.Unreachable == true, path?.Nodes.Count ?? 0);
            if (!local && s.Crossing != null) { s.Crossing = null; s.Until = 0.0; }
            bool taking = local && TakesOver(bot, s, now, true);
            if (taking && CrossRoom(goTo, bot, lead, ai, s, stationWalk, deltaTime, now)) { return true; }
            if (!stationWalk && (noWay || now < s.Until) && CycleAirlock(goTo, bot, lead, deltaTime)) { return true; }
            if (!(local ? taking : TakesOver(bot, s, now, noWay)) || !Trail.HasRoute(lead)) { return false; }
            if (!Trail.Ahead(bot, lead, ref s.Index, ref s.NextScan, TrailRange, ArriveRange, out Vector2 goal, out Vector2 beyond))
            {
                // Nothing of it in sight: perhaps just around a corner.
                if (bot.AnimController.InWater && Trail.Nearest(bot, lead, 600f) is Vector2 near && LocalPath.Plan(bot, near) != null) { return true; }
                if (!bot.AnimController.InWater && none && StartStep(bot, lead, s, now)) { return true; }
                Pause(bot, s, now, TrailPause * 2);
                return false;
            }
            if (Hazards.HoldsBack(goTo, bot, goal))
            {
                s.LastProgress = now;
                return true;
            }
            Vector2 to = goal - bot.WorldPosition;
            bool swims = bot.AnimController.InWater;
            // On dry floors along them; ladders and stairs are vanilla's, but where it has no way at all the leader's own are
            // taken (2.23.1, Travel.Steps.cs).
            if (!swims && Math.Abs(to.Y) > WalkRise)
            {
                if (none && StartStep(bot, lead, s, now)) { return true; }
                Pause(bot, s, now, TrailPause);
                return false;
            }
            if (!stationWalk && to.Length() < ArriveRange && beyond != goal && OpenAhead(bot, s, beyond, deltaTime, now)) { return true; }
            float distance = to.Length();
            if (distance < s.Best - ProgressStep)
            {
                s.Best = distance;
                s.LastProgress = now;
            }
            else if (now - s.LastProgress > ProgressTime)
            {
                if (!s.Around && LocalPath.Plan(bot, distance < ArriveRange ? beyond : goal) != null)
                {
                    s.Around = true;
                    s.LastProgress = now;
                    s.Best = float.MaxValue;
                    return true;
                }
                Pause(bot, s, now, TrailPause * 2);
                return false;
            }
            if (!s.Logged)
            {
                s.Logged = true;
                trails++;
                Escort.Log(bot, $"在{Storage.HullName(bot.CurrentHull)}沒有路線到 {lead.Name} → 沿他走過的路跟上", Color.LightBlue);
            }
            bot.ReleaseSecondaryItem();
            if (!swims) { to = new Vector2(to.X, 0f); }
            ai.SteeringManager.Reset();
            if (to.LengthSquared() > 1f) { ai.SteeringManager.SteeringManual(deltaTime, Vector2.Normalize(to)); }
            return true;
        }

        /// <summary>
        /// Out in the water, following someone who is out of sight or has gone into a wreck or ruin: along the way they
        /// swam, in through the opening they took (vanilla's way round led to one with a wall across it).
        /// </summary>
        private static bool FollowOutside(AIObjectiveGoTo goTo, Character bot, float deltaTime)
        {
            if (!goTo.IsFollowOrder || goTo.Target is not Character lead || lead == bot || bot.SelectedCharacter != null) { return false; }
            var hull = lead.CurrentHull ?? lead.AnimController?.CurrentHull;
            if (hull != null)
            {
                if (goTo.IsCloseEnough || !WorldState.IsSite(hull.Submarine)) { return false; }
                // Gone in somewhere: vanilla knows doors; only where it has no way, or one all the way round. One owner
                // with a hold (Travel.Outside), not 12 s turns with 4 s back to a vanilla that has no path.
                var s = Of(bot);
                double now = GameClock.Now;
                if (Settings.HoldSteer ? !OwnsOutside(bot, lead, s, now) : !TakesOver(bot, s, now, NoGoodWay(bot, lead))) { return false; }
                if (Settings.OutsideDoors && DoorIntoSite(bot, lead, hull.Submarine, s, deltaTime, now)) { return true; }
                if (!Trail.SteerAfter(goTo, bot, lead, deltaTime, entering: true))
                {
                    // Ours to steer and the route gives nothing this moment (held up at its edge): round the edge towards
                    // the way they went in, else vanilla for now.
                    return Settings.HoldSteer && TowardsEntry(bot, lead, hull.Submarine);
                }
            }
            else if (!ProbeWater(bot.Submarine == null && lead.Submarine == null, goTo.IsCloseEnough, Vector2.DistanceSquared(bot.WorldPosition, lead.WorldPosition))
                || !Trail.SteerAfter(goTo, bot, lead, deltaTime)) { return false; }
            if (!chasing.TryGetValue(bot, out double said) || GameClock.Now - said > 60.0)
            {
                chasing[bot] = GameClock.Now;
                Escort.Log(bot, $"{(hull != null ? $"{lead.Name} 進了{hull.Submarine.Info?.Name}" : $"看不到 {lead.Name}（中間有岩壁或船殼）")} → 照他游過的路線跟過去", Color.LightBlue);
            }
            return true;
        }

        /// <summary>In a cave even vanilla's close-enough distance can cross rock. Keep the old handoff at a hatch.</summary>
        internal static bool ProbeWater(bool bothOutside, bool closeEnough, float distanceSquared) =>
            bothOutside || (!closeEnough && distanceSquared >= 300f * 300f);
    }
}
