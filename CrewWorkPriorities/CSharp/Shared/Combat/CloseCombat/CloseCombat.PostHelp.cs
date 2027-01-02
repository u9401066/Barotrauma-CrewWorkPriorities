using Barotrauma;
using Barotrauma.Networking;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>One local request for armed help per room. The gunner can always defend without waiting for the board.</summary>
    internal static partial class CloseCombat
    {
        private const double ReportLife = 10.0;
        private const float DefenceSeconds = 4f;
        private static bool PostHelpOn => Active && Teamwork.Settings.Enabled && Teamwork.HelpOnBoard;

        /// <summary>A report identifies the hostile and the room, never a live track across compartments.</summary>
        private sealed class PostCall
        {
            public Hull Room;
            public Character Enemy;
            public Character Caller;
            public double Seen;
            public double NextCall;
            public BoardJob Job;
            public AIChatMessage Pending;
            public Character Speaker;
            public readonly List<Character> Audience = new List<Character>();
            public readonly Dictionary<Character, double> Heard = new Dictionary<Character, double>();
        }

        /// <summary>A stale report cannot send a defender into another room or redirect a rescuer.</summary>
        internal static bool CanRespond(bool saw, bool heard, bool informed, bool sameRoom, double age, bool committed) =>
            !committed && sameRoom && age >= 0.0 && age < ReportLife && (saw || heard || informed);

        private static bool LiveContact(PostCall call) => PostHelpOn && call.Room is { Removed: false } &&
            call.Enemy is { Removed: false, IsDead: false, IsIncapacitated: false, Enabled: true } enemy &&
            !enemy.IsHandcuffed && enemy.ForceDisableTargetingTimer <= 0f && enemy.CurrentHull == call.Room &&
            GameClock.Now - call.Seen < ReportLife && HomeScope.HostileHere(enemy) &&
            WorldState.IsCrewSub(call.Room.Submarine);

        /// <summary>Called on a gunner's direct evidence. Coalesce requests before the next board tick.</summary>
        internal static void CallPostHelp(Character gunner, Character enemy)
        {
            if (!PostHelpOn || !Config.IsManagedBot(gunner) || !WorldState.IsAble(gunner) ||
                enemy?.CurrentHull is not Hull room || gunner.CurrentHull?.Submarine != room.Submarine ||
                !WorldState.IsCrewSub(room.Submarine) || !HomeScope.HostileHere(enemy) || Sides.Friendly(gunner, enemy)) { return; }
            double now = GameClock.Now;
            if (!Mine.postCalls.TryGetValue(room.ID, out var call) || !LiveContact(call))
            {
                call = new PostCall { Room = room, Enemy = enemy, Caller = gunner, Seen = now };
                Mine.postCalls[room.ID] = call;
            }
            if (call.Enemy != enemy) { return; }
            call.Seen = now;
            if (!Speech.CanSpeak(call.Caller)) { call.Caller = gunner; }
        }

        /// <summary>Only listeners on the channel actually used receive information from the call.</summary>
        private static void RequestCover(PostCall call, double now)
        {
            var gunner = call.Caller;
            if (now < call.NextCall || !Speech.CanSpeak(gunner)) { return; }
            call.NextCall = now + 8.0;
            string words = Lines.Get("combat.post.help", "[room]有[enemy]，我先離砲自衛，誰能來掩護？",
                ("room", call.Room.DisplayName?.Value ?? "?"), ("enemy", call.Enemy.DisplayName));
            Speech.CombatCall(gunner, Topic.Gunnery, words, $"cwppostcall{call.Room.ID}", 8f, false,
                () => LiveContact(call) && call.Caller == gunner && !BoardJobs.Busy(call.Job.Offer.Key),
                message =>
                {
                    if (message == null || !LiveContact(call) || call.Caller != gunner) { return; }
                    call.Pending = message;
                    call.Speaker = gunner;
                    call.Audience.Clear();
                    foreach (var listener in Roster.Bots)
                    {
                        if (Speech.HandoffHears(gunner, listener, message.MessageType)) { call.Audience.Add(listener); }
                    }
                }, stake: call.Job.Offer.Stake);
        }

        /// <summary>Queue acceptance is not delivery. Only credit listeners still on the actual channel at transmission.</summary>
        private static void CheckDelivery(PostCall call, double now)
        {
            var message = call.Pending;
            if (message == null || !(message.SendTime > 0d)) { return; }
            call.Pending = null;
            if (call.Speaker != call.Caller) { return; }
            foreach (var listener in call.Audience)
            {
                if (Speech.HandoffHears(call.Speaker, listener, message.MessageType)) { call.Heard[listener] = now; }
            }
            call.Audience.Clear();
        }

        /// <summary>Use the existing help publisher. An occupied second line needs no third person in the doorway.</summary>
        internal static void PublishPostHelp(double now)
        {
            if (Mine.postCalls.Count == 0) { return; }
            var expired = Mine.expiredCalls;
            expired.Clear();
            foreach (var pair in Mine.postCalls)
            {
                var call = pair.Value;
                if (!LiveContact(call)) { expired.Add(pair.Key); continue; }
                CheckDelivery(call, now);
                call.Job ??= DefenceJob(call);
                if (!BoardJobs.Busy(call.Job.Offer.Key))
                {
                    if (AlreadyCovered(call)) { continue; }
                    RequestCover(call, now);
                }
                BoardJobs.Publish(call.Job);
            }
            foreach (int room in expired) { Mine.postCalls.Remove(room); }
            expired.Clear();
        }

        private static bool AlreadyCovered(PostCall call)
        {
            foreach (var mate in CombatRoles.Engagers(call.Enemy))
            {
                if (mate != call.Caller && mate.CurrentHull == call.Room && !HeldUp(mate, GameClock.Now)) { return true; }
            }
            return false;
        }

        private static BoardJob DefenceJob(PostCall call)
        {
            var key = new WorkKey(WorkKind.Job, call.Room.ID, (int)ErrandSource.PostDefence);
            string label = Lines.Get("combat.post.cover", "掩護砲手（[room]）", ("room", call.Room.DisplayName?.Value ?? "?"));
            return new BoardJob
            {
                Offer = new WorkOffer(key, label, "CloseCombat", LeaseRules.ClassValue(WorkClass.Life), siteHull: call.Room.ID,
                    cls: WorkClass.Life, ttl: 2f, stake: new Stake(Layer.Life, 1f, Weights.Default.LifeQ, DefenceSeconds)),
                Need = o => new FreeNeed(WorkKind.Job, WorkClass.Life, float.NaN, call.Room, FreeFlags.Aboard,
                    FreeClaims.Unfit | FreeClaims.Escape | FreeClaims.Caregiver | FreeClaims.FireTeam | FreeClaims.Rescuer |
                    FreeClaims.Buddy | FreeClaims.Breach | FreeClaims.Gunner | FreeClaims.Post),
                Wanted = () => LiveContact(call) && Mine.postCalls.TryGetValue(call.Room.ID, out var current) && current == call,
                Appraise = (bot, offer) => DefendCost(bot, call),
                Act = lease => new Actuation
                {
                    Make = (l, manager) => StartDefence(l.Bot, manager, call),
                    Done = l => !LiveContact(call),
                    Abort = l => !MayDefend(l.Bot, call) ? "不能派" : null,
                },
                Priority = () => Bands.Cover,
                Group = "掩護",
            };
        }

        private static bool MayDefend(Character bot, PostCall call)
        {
            if (bot == null || bot == call.Caller || !Config.IsManagedBot(bot) || !WorldState.IsAble(bot) ||
                bot.CurrentHull?.Submarine != call.Room.Submarine || bot.SelectedCharacter != null ||
                !LiveContact(call) || Sides.Friendly(bot, call.Enemy) || !CombatRoles.FrontLine(bot, out _) ||
                !CombatRoles.CarriesLoadedGun(bot) || Triage.OffDuty(bot) || Casualty.IsWounded(bot) ||
                bot.AIController is not HumanAIController ai || Escort.HasOrdersBesidesFight(ai.ObjectiveManager)) { return false; }
            bool committed = Gunnery.HoldsPostAny(bot) || Gunnery.IsGunner(bot) || Gunnery.DefendingPost(bot) ||
                FireFighting.IsAssigned(bot) || OutsideRescue.IsRescuer(bot) || BuddyAid.IsHelping(bot);
            return CanRespond(bot.CurrentHull == call.Room && bot.CanSeeTarget(call.Enemy),
                call.Heard.TryGetValue(bot, out double heardAt) && GameClock.Now - heardAt < ReportLife,
                Awareness.Enabled && Awareness.KnowsIntruderAt(bot, call.Enemy, call.Room),
                call.Enemy.CurrentHull == call.Room, GameClock.Now - call.Seen, committed);
        }

        private static Appraisal DefendCost(Character bot, PostCall call)
        {
            if (!MayDefend(bot, call)) { return Appraisal.Blocked("不能派"); }
            foreach (var fight in CombatRoles.CurrentCombats(bot))
            {
                if (fight.Enemy != call.Enemy || Leases.Holder(call.Job.Offer.Key)?.Bot != bot) { return Appraisal.Blocked("走不開"); }
            }
            float seconds = HullChart.Seconds(bot, call.Room, running: true, out bool exact);
            if (!float.IsFinite(seconds)) { return Appraisal.Blocked("走不到"); }
            var parts = HazardMap.Appraise(bot, call.Room.ID, DefenceSeconds, running: true, fireWork: false, out string block);
            if (block != null) { return Appraisal.Blocked(block); }
            float risk = CrewWorkPriorities.Risk.Combine(parts);
            return CrewWorkPriorities.Risk.WithinCap(WorkClass.Life, risk, Weights.Default.LifeQ, Weights.Default, out string why)
                ? new Appraisal(seconds, exact, risk, parts, 0f, 0f) : Appraisal.Blocked(why ?? "太危險");
        }

        private static AIObjective StartDefence(Character bot, AIObjectiveManager manager, PostCall call)
        {
            if (!MayDefend(bot, call) || AlreadyCovered(call)) { return null; }
            foreach (var fight in CombatRoles.CurrentCombats(bot)) { if (!fight.Abandon) { return null; } }
            var defence = new AIObjectiveCombat(bot, call.Enemy, AIObjectiveCombat.CombatMode.Offensive, manager);
            string reply = Lines.Get("combat.post.answer", "我去[room]掩護砲手！", ("room", call.Room.DisplayName?.Value ?? "?"));
            Speech.CombatCall(bot, Topic.Gunnery, reply, $"cwppostanswer{call.Room.ID}", 8f, false,
                () => !defence.Abandon && LiveContact(call), stake: call.Job.Offer.Stake);
            Journal.Note(Journal.Handover, $"{bot.Name} → {call.Job.Offer.Label}");
            return defence;
        }
    }
}
