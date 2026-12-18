// 2.22.1 P1 home loop: the sub watch's objective (SPEC §4), bound to the Keep lease. AIObjectiveGoAboard (Departure) only
// runs during the departure recall and completes outside it, so the watch has its own: the same walk, for as long as it holds.
using Barotrauma;
using System;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 留船值班 (2.22.1): while the bot is off the main sub or farther than the watch's leash from its post, it walks there
    /// at <see cref="WalkPriority"/> (vanilla's walk, as the departure recall's go-aboard); within reach it is 0 and the bot
    /// does its ordinary work inside the leash (the executor caps far targets of a tethered bot) or idles at the post
    /// (TaskSpawner pins idle to the tether's room). It never completes by itself, never re-sorts the bot's list, and
    /// abandons itself when no live Keep lease of a kind that is on holds it (SubWatch.Bound).
    /// </summary>
    internal sealed class AIObjectiveKeepWatch : AIObjective
    {
        /// <summary>The vanilla identifier of this objective.</summary>
        public override Identifier Identifier { get; set; } = "cwp keep watch".ToIdentifier();
        /// <summary>It runs in any sub (the bot starts in our station at round start).</summary>
        public override bool AllowInAnySub => true;

        /// <summary>The post: the reactor's room (else the helm's, else the rest room by the dock).</summary>
        private readonly Hull post;
        /// <summary>The walk there (null: not walking).</summary>
        private AIObjectiveGoTo goTo;

        /// <summary>Why it gave up (null: it didn't).</summary>
        public string Failure { get; private set; }

        /// <summary>Builds the watch's objective for one post.</summary>
        public AIObjectiveKeepWatch(Character character, AIObjectiveManager objectiveManager, Hull post) : base(character, objectiveManager, 1f)
        {
            AbandonWhenCannotCompleteSubObjectives = false;
            this.post = post;
        }

        /// <summary>The post's room.</summary>
        public Hull Post => post;

        /// <summary>The walk's priority: the bot's second profile task's level (59 − 3 by default), under the first and every order.</summary>
        internal static float WalkPriority => Math.Max(Config.MinPriority, Config.TopPriority - Config.Step);

        /// <summary>
        /// The bot is off the main sub, or farther than the leash from the post (2.22.8 stationpatient: the leash in force,
        /// SubWatch.LeashNow, widened while a player is hurt in our station; the station counts then).
        /// </summary>
        public bool Away => !(WorldState.IsAboard(character, Submarine.MainSub) || character == HomeScope.KeepYielding) || !(HullChart.Seconds(character, post) <= SubWatch.LeashNow);

        /// <summary>Its own priority: <see cref="WalkPriority"/> while away from the post, else 0 (the bot's ordinary work and idle).</summary>
        public override float GetPriority()
        {
            if (!IsAllowed)
            {
                HandleDisallowed();
                return Priority;
            }
            Priority = post != null && !SubWatch.Parked(this) && Away ? WalkPriority : 0f;
            return Priority;
        }

        /// <summary>Never done by itself: the lease ends it.</summary>
        public override bool CheckObjectiveState() => IsCompleted;

        /// <summary>Runs inside vanilla's AI update: a failure abandons the objective (the lease ends) instead of breaking the bot's update.</summary>
        public override void Act(float deltaTime)
        {
            try { Step(); }
            catch (Exception e)
            {
                Abandon = true;
                ModLog.Error("AIObjectiveKeepWatch.Act", e);
            }
        }

        /// <summary>One frame: unbound or no post → abandon; away → walk to the post; there → nothing (the walk removed).</summary>
        private void Step()
        {
            if (!SubWatch.Bound(this) || post == null || post.Removed)
            {
                Abandon = true;
                return;
            }
            if (!Away)
            {
                if (goTo != null) { RemoveSubObjective(ref goTo); }
                return;
            }
            TryAddSubObjective(ref goTo,
                () => new AIObjectiveGoTo(post, character, objectiveManager, repeat: false, getDivingGearIfNeeded: true, priorityModifier: 1f, minimumCloseEnoughDistance: 150f)
                {
                    SpeakIfFails = false,
                    DebugLogWhenFails = false,
                },
                onCompleted: () => RemoveSubObjective(ref goTo),
                onAbandon: () =>
                {
                    Failure = "走不到值班的位置";
                    Abandon = true;
                });
        }

        /// <summary>Vanilla's reset: the walk is made again when needed.</summary>
        public override void Reset()
        {
            base.Reset();
            goTo = null;
        }
    }
}
