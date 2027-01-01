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
            s.Until = now + TrailSpell;
            s.LastProgress = now;
            s.Best = float.MaxValue;
            s.Index = -1;
            s.NextScan = 0.0;
            s.Around = false;
        }

        private static void Pause(Character bot, Chase s, double now, double seconds)
        {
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

        /// <summary>Steers along the route of the one being followed; false: vanilla's path (or nothing) will do.</summary>
        private static bool FollowInside(AIObjectiveGoTo goTo, Character bot, float deltaTime, bool stationWalk = false)
        {
            if (!goTo.IsFollowOrder || goTo.Target is not Character lead || lead == bot || bot.AIController is not HumanAIController ai) { return false; }
            double now = GameClock.Now;
            var s = Of(bot);
            if (goTo.IsCloseEnough || bot.SelectedCharacter != null || lead.Submarine != bot.Submarine)
            {
                s.NoWaySince = double.NaN;
                s.Until = 0.0;
                s.Step = null;
                return false;
            }
            if (TakeStep(bot, ai, s, deltaTime, now)) { return true; }
            // No path at all (none found, or none kept since the stuck detection dropped it).
            bool none = ai.PathSteering?.CurrentPath?.Unreachable ?? true;
            // Vanilla's way out of here and round to another way in counts as none: with a door welded shut between them
            // a whole team swam off like that and got stuck outside, with cutters on them.
            bool noWay = ai.PathSteering?.CurrentPath?.Unreachable == true || (LeavesSite(ai.PathSteering?.CurrentPath, bot) && FarRound(bot, lead.WorldPosition, out _));
            if (!stationWalk && (noWay || now < s.Until) && CycleAirlock(goTo, bot, lead, deltaTime)) { return true; }
            if (!TakesOver(bot, s, now, noWay) || !Trail.HasRoute(lead)) { return false; }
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
