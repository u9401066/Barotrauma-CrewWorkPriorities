using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// A bot left out in the water with nothing to do there (an escort dismissed outside, a fight that carried it out)
    /// relies on vanilla's find safety, which only heads for a room it rates safe. With the sub boarded or flooding no
    /// room is, so the bot floats outside for minutes. Here such a bot (suited or not) heads for the nearest room of our
    /// sub anyway — inside, even a wet room or one with an intruder is better than the open sea with monsters around —
    /// preferring a room with a door to the sea (the way in).
    /// </summary>
    internal static class Stranded
    {
        private const double Grace = 4.0;
        private const double Retry = 10.0;

        private static readonly Dictionary<Character, double> outsideSince = new Dictionary<Character, double>();
        private static readonly Dictionary<Character, double> retry = new Dictionary<Character, double>();

        public static void Reset()
        {
            outsideSince.Clear();
            retry.Clear();
        }

        /// <summary>Called per bot from <see cref="Patches.SortObjectivesPrefix"/>.</summary>
        public static void Update(AIObjectiveManager manager, Character bot)
        {
            if (!Config.IsAuthority || !Config.Enabled || !Config.IsManagedBot(bot) || bot.IsIncapacitated) { return; }
            if (bot.CurrentHull != null || bot.Submarine != null || Submarine.MainSub == null)
            {
                outsideSince.Remove(bot);
                return;
            }
            double now = Timing.TotalTime;
            if (!outsideSince.TryGetValue(bot, out double since))
            {
                outsideSince[bot] = now;
                return;
            }
            if (now - since < Grace || (retry.TryGetValue(bot, out double next) && now < next)) { return; }
            // Out there for a reason: an escort with its charge, a rescue, cutting its way in, a player order.
            if (Escort.Of(manager) is AIObjectiveEscort escort && !escort.OnStandby && !escort.Idle) { return; }
            if (OutsideRescue.IsRescuer(bot) || SelfRescue.IsBreaching(bot) || Escort.HasActiveOrders(manager)) { return; }
            if (manager.Objectives.Any(o => o is AIObjectiveComeAboard)) { return; }
            var findSafety = manager.GetObjective<AIObjectiveFindSafety>();
            // Vanilla doesn't want it inside (a fight, a rescue in the water), or has a room in mind and is on its way.
            if (findSafety == null || findSafety.Priority <= 0f) { return; }
            if (findSafety.currentSafeHull != null && !findSafety.cannotFindSafeHull && findSafety.SubObjectives.Any()) { return; }
            retry[bot] = now + Retry;
            manager.AddObjective(new AIObjectiveComeAboard(bot, manager));
            DebugConsole.NewMessage($"[CWP 回船] {bot.Name} 在船外 {now - since:0} 秒、找不到「安全」的房間 → 直接回主艦（有水或有敵人的房間也比待在海裡好）", Color.LightBlue);
            Speech.Say(bot, Talk.Report, Topic.Return, "我在外面太久了，先回船上。", "cwpstranded", 120f);
        }
    }

    /// <summary>Swims to the nearest room of our sub (a room with a door to the sea first) and is done once inside.</summary>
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
            if (!IsInside() && (Escort.HasActiveOrders(objectiveManager) || (Escort.Of(objectiveManager) is AIObjectiveEscort escort && !escort.OnStandby && !escort.Idle) ||
                OutsideRescue.IsRescuer(character) || SelfRescue.IsBreaching(character)))
            {
                Abandon = true;
                Priority = 0f;
                return Priority;
            }
            if (IsInside() || Timing.TotalTime - started > Timeout)
            {
                if (IsInside()) { IsCompleted = true; }
                else { Abandon = true; }
                Priority = 0f;
                return Priority;
            }
            Priority = ComePriority;
            return Priority;
        }

        private bool IsInside() => character.CurrentHull != null && WorldState.IsCrewSub(character.Submarine);

        public override bool CheckObjectiveState()
        {
            if (IsInside())
            {
                DebugConsole.NewMessage($"[CWP 回船] {character.Name} 回到船內（{character.CurrentHull.DisplayName.Value}）", Color.LightGreen);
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

        /// <summary>The nearest room of our sub with a door to the sea (the way in), else the nearest room; no fire.</summary>
        private Hull Pick()
        {
            Hull best = null;
            float bestScore = float.MaxValue;
            foreach (var hull in Hull.HullList)
            {
                if (hull.Removed || !WorldState.IsCrewSub(hull.Submarine) || bad.Contains(hull) || hull.FireSources.Count > 0) { continue; }
                float score = Vector2.Distance(hull.WorldPosition, character.WorldPosition);
                if (!Escort.IsExit(hull)) { score += 2000f; }
                if (score < bestScore)
                {
                    best = hull;
                    bestScore = score;
                }
            }
            return best;
        }

        public override void Reset()
        {
            base.Reset();
            goTo = null;
        }
    }
}
