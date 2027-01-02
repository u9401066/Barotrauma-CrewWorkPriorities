using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 2.23.1 (&lt;Sites offisland&gt;): to another floor along the leader's way, where vanilla has no path at all: up or down the
    /// ladder they took, or down through the platform (or off the ledge) they left, one platform at a time. On dry floors the trail was only followed
    /// level before ("ladders and stairs are vanilla's"), so a bot whose searches all failed stood on its mezzanine.
    /// </summary>
    internal static partial class Travel
    {
        /// <summary>Longest a step (one ladder, one drop) may take.</summary>
        private const double StepLimit = 12.0;
        /// <summary>The ladder's middle this far from where they left the floor.</summary>
        private const float LadderNear = 110f;
        /// <summary>
        /// The deepest drop after a leader (px), platform to platform: who hits the floor faster than vanilla's ImpactTolerance (7.5
        /// m/s, a fall of 2.87 m) is hurt, and Neurotrauma may break a leg over it. Deeper ways down go platform by platform. APPROX A-25.4.
        /// </summary>
        private const float StepDrop = 280f;
        /// <summary>The feet this far under the platform they left: it no longer holds them (vanilla: 5 and 16 px), so the next one may.</summary>
        private const float Through = 30f;
        /// <summary>Fallen at least this far and standing: landed.</summary>
        private const float Landed = 50f;

        /// <summary>One change of floor under way.</summary>
        private sealed class FloorStep
        {
            /// <summary>The ladder; null: a drop.</summary>
            public Ladder Ladder;
            public Submarine Sub;
            /// <summary>Where to leave the floor and where to end up, in the sub's frame.</summary>
            public float X, Y;
            public float From;
            /// <summary>The feet when it started (a drop leaves the platform under them).</summary>
            public float Feet;
            public double Until;
            public bool Left;
            public Gap Passage;
            public Character Leader;
        }

        /// <summary>The leader changed floors ahead: starts the same step. False: they took no ladder there and there is no way to drop.</summary>
        private static bool StartStep(Character bot, Character lead, Chase s, double now)
        {
            if (!Settings.OffIsland || !Trail.FloorChange(bot, lead, WalkRise, TrailRange, out Vector2 at, out Vector2 after)) { return false; }
            return StartStep(bot, lead, s, now, at, after, null);
        }

        /// <summary>A visible open hatch still needs a usable ladder or a verified landing, even without a trail.</summary>
        private static bool StartStep(Character bot, Character lead, Chase s, double now, Vector2 at, Vector2 after, Gap passage)
        {
            var sub = bot.Submarine;
            float low = Math.Min(bot.WorldPosition.Y, after.Y), high = Math.Max(bot.WorldPosition.Y, after.Y);
            Ladder ladder = null;
            float nearest = LadderNear;
            if (bot.CanClimb)
            {
                foreach (var l in Ladder.List)
                {
                    if (l?.Item == null || l.Item.Submarine != sub || !l.Item.IsInteractable(bot)) { continue; }
                    var r = l.Item.WorldRect;
                    float d = Math.Min(Math.Abs(r.Center.X - at.X), Math.Abs(r.Center.X - after.X));
                    // It has to reach from this floor to the other one.
                    if (d >= nearest || r.Y < high - WalkRise || r.Y - r.Height > low + WalkRise) { continue; }
                    if (passage != null && (r.Center.X < passage.WorldRect.X + 16f || r.Center.X > passage.WorldRect.Right - 16f)) { continue; }
                    nearest = d;
                    ladder = l;
                }
            }
            float x = ladder?.Item.WorldRect.Center.X ?? at.X;
            if (ladder == null)
            {
                if (after.Y > bot.WorldPosition.Y) { return false; }
                // Where they left the floor, or where they landed (off the end of a ledge).
                if (!RouteMend.Landing(bot, x, StepDrop, out _))
                {
                    x = after.X;
                    if (!RouteMend.Landing(bot, x, StepDrop, out _)) { return false; }
                }
            }
            s.Step = new FloorStep { Ladder = ladder, Sub = sub, X = x - sub.Position.X, Y = after.Y - sub.Position.Y, From = bot.WorldPosition.Y - sub.Position.Y,
                Feet = RouteMend.Feet(bot), Until = now + StepLimit, Passage = passage, Leader = lead };
            if (passage != null) { return true; }
            Escort.Log(bot, $"沒有路線到 {lead.Name}，他從這裡{(after.Y < bot.WorldPosition.Y ? "下去" : "上去")}了 {Math.Abs(after.Y - bot.WorldPosition.Y) / 100f:0.#} 公尺 → " +
                (ladder != null ? "爬同一座梯子" : "從同一個地方跳下去"), Color.LightBlue);
            return true;
        }

        /// <summary>Steers the step under way; false: there is none (any more).</summary>
        private static bool TakeStep(Character bot, HumanAIController ai, Chase s, float deltaTime, double now)
        {
            var step = s.Step;
            if (step == null) { return false; }
            float y = bot.WorldPosition.Y - bot.Submarine?.Position.Y ?? 0f;
            bool there = step.Ladder != null ? Math.Abs(y - step.Y) < 45f : step.From - y > Landed && bot.AnimController.OnGround;
            // On a platform between here and where they landed: on through that one, too.
            if (there && step.Passage == null && step.Ladder == null && y - step.Y > WalkRise && bot.Submarine == step.Sub && !bot.AnimController.InWater &&
                RouteMend.Landing(bot, step.X + step.Sub.Position.X, StepDrop, out _))
            {
                RouteMend.stepsDown++;
                step.From = y;
                step.Feet = RouteMend.Feet(bot);
                step.Left = there = false;
                step.Until = now + StepLimit;
            }
            // R20 instance: one traveller's step
            if (there || now > step.Until || bot.Submarine != step.Sub || bot.AnimController.InWater ||
                (step.Passage != null && (step.Passage.Removed || step.Passage.Open < 1f || step.Passage.ConnectedDoor?.Impassable == true ||
                    (step.Ladder != null && (step.Ladder.Item.Removed || !step.Ladder.Item.IsInteractable(bot))))))
            {
                s.Step = null;
                if (!there && step.Passage != null) { s.NextCrossing = now + DoorRest; }
                if (bot.IsClimbing) { bot.StopClimbing(); }
                if (there)
                {
                    if (step.Ladder != null) { RouteMend.stepsLadder++; } else { RouteMend.stepsDown++; }
                }
                // Vanilla looks for a path from the new floor first.
                Pause(bot, s, now, there ? NoWayGrace : TrailPause * 2);
                return false;
            }
            float side = step.X - (bot.WorldPosition.X - bot.Submarine.Position.X);
            ai.SteeringManager.Reset();
            ai.PathSteering?.ResetPath();
            if (step.Ladder != null && !step.Ladder.Item.Removed)
            {
                if (!bot.IsClimbing && Math.Abs(side) < LadderNear && bot.CanInteractWith(step.Ladder.Item))
                {
                    step.Ladder.Item.TryInteract(bot, ignoreRequiredItems: false, forceSelectKey: true);
                }
                if (bot.IsClimbing)
                {
                    ai.SteeringManager.SteeringManual(deltaTime, new Vector2(0f, Math.Sign(step.Y - y)));
                    return true;
                }
            }
            else if (step.Left || Math.Abs(side) < 25f)
            {
                // Straight down: vanilla lets go of the platform for that (HumanAIController, "ignorePlatforms"), and of every
                // other one as long as it lasts, so only until the feet are through this one: the next catches them (2.25.0).
                step.Left = true;
                if (RouteMend.Feet(bot) > step.Feet - Through) { ai.SteeringManager.SteeringManual(deltaTime, new Vector2(0f, -1f)); }
                return true;
            }
            bot.ReleaseSecondaryItem();
            ai.SteeringManager.SteeringManual(deltaTime, new Vector2(Math.Sign(side), 0f));
            return true;
        }
    }
}
