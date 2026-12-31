using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>A routine line can wait for its own idle speaker to walk over. Speech owns the line and its channel.</summary>
    internal static class Conversation
    {
        private const int Source = (int)ErrandSource.Conversation;
        private const float Reach = 150f, Rank = 5f;
        private const double Wait = 15.0;

        /// <summary>One crew's conversations. New each round, so an old message never follows a player to the next boat.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 228;
            public readonly List<Visit> visits = new List<Visit>();
            public readonly List<BoardLease> leases = new List<BoardLease>();
            public double nextCheck;
        }

        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);
        private static List<Visit> visits => Mine.visits;
        private static List<BoardLease> leases => Mine.leases;
        private static ref double nextCheck => ref Mine.nextCheck;

        /// <summary>One trip per listener and per speaker. Subsequent lines between the same pair keep their order and the first deadline.</summary>
        private sealed class Visit
        {
            public Character Bot, Player;
            public double Until;
            public BoardJob Job;
            public bool Stopped;
            public readonly List<(Func<bool> Wanted, Action Deliver)> Lines = new List<(Func<bool>, Action)>();
        }

        /// <summary>Give a routine question to an idle visitor before asking a busy voice on the radio.</summary>
        internal static Character SpeakerFor(Character player)
        {
            Character voice = Speech.VoiceFor(player);
            if (!Speech.ApproachEnabled || player?.CurrentHull == null || (voice != null && Near(voice, player))) { return voice; }
            float best = float.MaxValue;
            foreach (var bot in Character.CharacterList)
            {
                if (!Config.IsManagedBot(bot) || !Speech.CanSpeak(bot) || bot.Submarine != player.Submarine) { continue; }
                float distance = Vector2.DistanceSquared(bot.WorldPosition, player.WorldPosition);
                if (distance >= best || !Free(bot, player, null)) { continue; }
                if (Near(bot, player)) { return bot; }
                var path = Route(bot, player);
                if (!path.Feasible || path.Seconds >= Wait) { continue; }
                voice = bot;
                best = distance;
            }
            return voice;
        }

        /// <summary>True takes responsibility for the line. False leaves Speech to deliver it immediately.</summary>
        internal static bool Approach(Character bot, Character player, Func<bool> wanted, Action deliver)
        {
            if (!wanted()) { return true; }
            foreach (var other in visits)
            {
                if (other.Bot == bot && other.Player == player)
                {
                    other.Lines.Add((wanted, deliver));
                    return true;
                }
                if (other.Bot == bot || other.Player == player) { return false; }
            }
            if (!Free(bot, player, null) || Near(bot, player)) { return false; }
            double now = GameClock.Now;
            var request = Offer(bot, player);
            if (FailMemory.IsHeld(bot, request.Key, now)) { return false; }
            var route = Route(bot, player);
            if (!route.Feasible || route.Seconds >= Wait) { return false; }
            var v = new Visit { Bot = bot, Player = player, Until = now + Wait };
            v.Lines.Add((wanted, deliver));
            v.Job = new BoardJob
            {
                Offer = request,
                Group = "交談",
                Appraise = (who, offer) => who == bot && CanContinue(v) ? Route(bot, player) : Appraisal.Blocked("沒有空交談"),
                Need = offer => Need(player.CurrentHull),
                Act = lease => lease.Bot == bot && CanContinue(v) && !Near(bot, player) ? Walk(v) : null,
                Wanted = () => !v.Stopped,
                Ended = (lease, end, why) => v.Stopped = true,
                Priority = () => Rank,
                OwnWait = true,
            };
            visits.Add(v);
            return true;
        }

        /// <summary>The destination follows the player, but the board may only give the job to the original speaker.</summary>
        internal static void Publish(double now)
        {
            foreach (var v in visits)
            {
                if (!CanContinue(v) || FailMemory.IsHeld(v.Bot, v.Job.Offer.Key, now) || !Route(v.Bot, v.Player).Feasible)
                {
                    v.Stopped = true;
                    continue;
                }
                v.Job.Offer = Offer(v.Bot, v.Player);
                if (!BoardJobs.Publish(v.Job)) { v.Stopped = true; }
            }
        }

        /// <summary>
        /// Speech.Flush calls this even when the board is off or never granted the job. Neither the board tick nor a lease
        /// callback sends a line. Forget the visit before calling out, so a callback cannot deliver it twice.
        /// </summary>
        internal static void Update()
        {
            if (visits.Count == 0 || !Cadence.Due(ref nextCheck, GameClock.Now, 0.1)) { return; }
            for (int i = visits.Count - 1; i >= 0; i--)
            {
                var v = visits[i];
                v.Lines.RemoveAll(line => !line.Wanted());
                bool walking = CanContinue(v);
                bool arrived = walking && Near(v.Bot, v.Player);
                if (walking && !arrived) { continue; }

                visits.RemoveAt(i);
                v.Stopped = true;
                var key = v.Job.Offer.Key;
                if (BoardJobs.Of(key) == v.Job) { BoardJobs.Withdraw(key, arrived ? "已到對方面前" : "不用走過去了"); }
                if (arrived) { v.Bot.AIController.FaceTarget(v.Player); }
                foreach (var line in v.Lines)
                {
                    try { if (line.Wanted()) { line.Deliver(); } }
                    catch (Exception e) { ModLog.Error("當面交談", e); }
                }
            }
        }

        private static bool CanContinue(Visit v) =>
            !v.Stopped && v.Lines.Count != 0 && GameClock.Now < v.Until && Free(v.Bot, v.Player, v.Job);

        private static WorkOffer Offer(Character bot, Character player) => BoardJobs.ChoreOffer(player.ID, Source,
            "當面交談", nameof(Conversation), Rank, WorkClass.Chore, player.CurrentHull, pinnedTo: bot.ID);

        private static FreeNeed Need(Hull room) => new FreeNeed(WorkKind.Job, WorkClass.Chore, float.NaN, room,
            FreeFlags.Aboard, FreeClaims.Unfit | FreeClaims.Escape | FreeClaims.Trip | FreeClaims.Post | FreeClaims.Gunner |
            FreeClaims.FireTeam | FreeClaims.Duty | FreeClaims.Buddy | FreeClaims.Rescuer | FreeClaims.Helper | FreeClaims.Refueling);

        /// <summary>Even a parked assignment or a reserve is a reason to leave a speaker where they are.</summary>
        private static bool Free(Character bot, Character player, BoardJob own)
        {
            if (!Config.IsAuthority || !Config.Enabled || !Speech.ApproachEnabled || !BoardJobs.On ||
                !ShipMode.Gate(ShipGate.Calm) || !ShipMode.Gate(ShipGate.Chores) || !Players.Able(player) ||
                bot == null || bot.Removed || !bot.Enabled || bot.SelectedItem != null || bot.SelectedSecondaryItem != null ||
                bot.CurrentHull == null || bot.Submarine != player.Submarine || bot.AnimController == null ||
                !bot.CanMove || bot.AnimController.InWater || bot.SelectedBy != null || bot.SelectedCharacter != null ||
                player.CurrentHull == null || !WorldState.IsCrewSub(player.Submarine) || !Roster.Free(bot, Need(player.CurrentHull))) { return false; }
            Leases.AllInto(bot, leases);
            AIObjective walk = null;
            foreach (var l in leases)
            {
                if (own == null || !l.Key.Equals(own.Offer.Key) || l.State == LeaseState.Parked) { return false; }
                walk = l.Objective;
            }
            if (walk?.Abandon == true) { return false; }
            var ai = (HumanAIController)bot.AIController;
            if (ai.UnsafeHulls.Contains(bot.CurrentHull) || ai.UnsafeHulls.Contains(player.CurrentHull)) { return false; }
            var manager = ai.ObjectiveManager;
            if (manager.CurrentObjective is AIObjective current && current != walk && current is not AIObjectiveIdle) { return false; }
            // AddObjective would silently replace another go-to, even one that is not the current objective.
            foreach (var objective in manager.Objectives)
            {
                if (objective is AIObjectiveGoTo && objective != walk) { return false; }
            }
            return true;
        }

        /// <summary>Check the offer and lease. Null means no visit to inspect, an empty string means all visits matched.</summary>
        internal static string AssignmentProblem()
        {
            bool inspected = false;
            foreach (var v in visits)
            {
                if (v.Stopped) { continue; }
                inspected = true;
                var offer = v.Job.Offer;
                if (offer.Key.Target != v.Player.ID || offer.PinnedTo != v.Bot.ID)
                {
                    return $"交談目標 {offer.Key.Target}、指定船員 {offer.PinnedTo}，應為 {v.Player.ID}、{v.Bot.ID}";
                }
                if (Leases.Holder(offer.Key) is BoardLease lease && lease.Bot != v.Bot)
                {
                    return $"應由 {v.Bot.Name} 向 {v.Player.Name} 回報，工作卻由 {lease.Bot?.Name} 接手";
                }
            }
            return inspected ? "" : null;
        }

        private static Appraisal Route(Character bot, Character player) =>
            BoardJobs.ChoreAppraisal(bot, player.CurrentHull, 0f, WorkClass.Chore);

        private static bool Near(Character bot, Character player) => !bot.IsClimbing &&
            Vector2.DistanceSquared(bot.WorldPosition, player.WorldPosition) <= Reach * Reach && bot.CanSeeTarget(player);

        /// <summary>
        /// Vanilla's GoTo.CheckObjectiveState briefly grabs a character on completion. As on ward rounds, keep that
        /// condition false and check distance and sight ourselves. Only a successful arrival turns the speaker.
        /// </summary>
        private static Actuation Walk(Visit v) => new Actuation
        {
            Make = (lease, manager) => new AIObjectiveGoTo(v.Player, v.Bot, manager, repeat: false, getDivingGearIfNeeded: false,
                priorityModifier: 1f, minimumCloseEnoughDistance: Reach)
            {
                PriorityGetter = () => Rank,
                ForceWalkPermanently = true,
                AllowGoingOutside = false,
                FaceTargetOnCompleted = false,
                SpeakIfFails = false,
                DebugLogWhenFails = false,
                requiredCondition = () => false,
            },
            // Only Update ends the walk on arrival. The board's watch can run first, before the bot turns to the player.
            Abort = lease => CanContinue(v) ? null : "不用走過去了",
        };
    }
}
