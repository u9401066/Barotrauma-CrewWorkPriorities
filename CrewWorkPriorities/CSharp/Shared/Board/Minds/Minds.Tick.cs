// 2.21.0 minds (WP7): the 1 Hz step (decay, the appraisal pulled from the round) and the events pushed by the features.
using Barotrauma;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>The minds' clock: decay, what each bot perceives near it, the events features report, the floor watch.</summary>
    internal static partial class Minds
    {
        private static readonly List<Character> tickBots = new List<Character>();
        private static readonly List<Character> tickDown = new List<Character>();
        private static readonly HashSet<int> downIds = new HashSet<int>();
        private static readonly List<Character> gone = new List<Character>();
        /// <summary>Friendly hits already appraised (victim, shooter) and when: one appraisal per pair every few seconds.</summary>
        private static readonly Dictionary<(int, int), double> lastHit = new Dictionary<(int, int), double>();
        /// <summary>Since when every able bot has declined a task (the floor watch; the smoke check reads the worst).</summary>
        private static readonly Dictionary<WorkKey, double> allDeclinedSince = new Dictionary<WorkKey, double>();
        private static readonly HashSet<WorkKey> declinedKeys = new HashSet<WorkKey>();
        /// <summary>Game seconds each task was last seen held by a lease.</summary>
        private static readonly Dictionary<WorkKey, double> heldAt = new Dictionary<WorkKey, double>();
        private const double HitEvery = 5.0;

        /// <summary>The longest time this round a task stayed declined by every able bot (its label and seconds).</summary>
        internal static (string Label, double Seconds) WorstAllDeclined;

        /// <summary>One step: the strength, each bot's perception and decay, the acts waiting for a grant, the covers, the floor watch.</summary>
        private static void TickNow(double now)
        {
            RefreshStrength(now, true);
            if (!Config.Enabled || !Config.IsAuthority) { return; }
            if (strength <= 0f)
            {
                // Off (strength 0, cwp_board legacy): no appraisal, nothing waits to be said, no cover stays asked (2.20.7).
                StandDown();
                return;
            }
            NoteHeld(now);
            tickBots.Clear();
            tickDown.Clear();
            downIds.Clear();
            foreach (var c in Character.CharacterList)
            {
                if (c == null || c.Removed) { continue; }
                if (Config.IsManagedBot(c)) { tickBots.Add(c); }
                if (c.IsHuman && c.IsOnPlayerTeam && (c.IsDead || c.IsIncapacitated))
                {
                    tickDown.Add(c);
                    downIds.Add(c.ID);
                }
            }
            Forget();
            float s = strength;
            var boss = Boss?.Invoke();
            foreach (var bot in tickBots)
            {
                var mind = Of(bot);
                if (mind == null) { continue; }
                float seconds = double.IsNaN(mind.LastTick) ? 1f : (float)Math.Max(0.0, Math.Min(5.0, now - mind.LastTick));
                mind.LastTick = now;
                var hull = bot.CurrentHull;
                bool hostile = AppraiseHostiles(mind, hull, s);
                if (boss != null && !boss.Removed && !boss.IsDead && mind.Seen.Add(boss.ID))
                {
                    MindRules.Appraise(mind.State, MindEvent.Boss, mind.Vector, s, 0);
                }
                AppraiseDowns(mind, hull, s);
                bool safe = hull != null && !hostile && hull.FireSources.Count == 0 && !WorldState.InCombat;
                MindRules.DecayWith(mind.State, mind.Vector, seconds, OnContinuousLease(bot), safe, JokerNear(mind, hull));
                ExpireDeclines(mind.State, now);
            }
            TickPending(now);
            TickCovers(now);
            WatchFloors(now);
            TickCost(now);
        }

        /// <summary>The minds were turned off mid-round: the acts waiting for a grant are dropped and the cover requests resolved.</summary>
        private static void StandDown()
        {
            pending.Clear();
            allDeclinedSince.Clear();
            if (covers.Count == 0) { return; }
            foreach (var ask in covers.Values) { WorkFeed.Resolve(ask.Key, WorkOutcome.Gone, "心智關閉"); }
            covers.Clear();
        }

        /// <summary>When each task was last held (so "open for 30 s" counts the time without a holder, not the task's age).</summary>
        private static void NoteHeld(double now)
        {
            if (heldAt.Count > 512) { heldAt.Clear(); }
            foreach (var lease in Leases.All())
            {
                if (lease != null) { heldAt[lease.Key] = now; }
            }
        }

        /// <summary>
        /// Seconds the task has waited without a holder: 0 while someone holds it or it isn't open on the feed; else since it
        /// was first published or last held, whichever is later (a watch handed over at a rotation isn't "nobody took it").
        /// </summary>
        private static float OpenFor(WorkKey key, double now)
        {
            if (!WorkFeed.TryGet(key, out var entry) || entry == null || entry.State != FeedState.Open || Leases.Holder(key) != null) { return 0f; }
            double since = entry.FirstSeen;
            if (heldAt.TryGetValue(key, out double held) && held > since) { since = held; }
            return (float)Math.Max(0.0, now - since);
        }

        /// <summary>Drops the minds of characters that left the round.</summary>
        private static void Forget()
        {
            gone.Clear();
            foreach (var c in minds.Keys)
            {
                if (c.Removed || c.IsDead) { gone.Add(c); }
            }
            foreach (var c in gone) { minds.Remove(c); }
        }

        /// <summary>A hostile it knows of in its room or the next: true; a new one is appraised once (+10 when it is alone there).</summary>
        private static bool AppraiseHostiles(Mind mind, Hull hull, float s)
        {
            if (hull == null) { return false; }
            bool any = false;
            foreach (var x in WorldState.Intruders)
            {
                if (x == null || x.Removed || x.IsDead || !Near(hull, x.CurrentHull)) { continue; }
                if (!Awareness.Knows(mind.Bot, Awareness.Kind.Intruder, x)) { continue; }
                any = true;
                if (mind.Seen.Add(x.ID)) { MindRules.Appraise(mind.State, MindEvent.HostileNear, mind.Vector, s, Alone(mind.Bot, hull) ? 1 : 0); }
            }
            return any;
        }

        /// <summary>No other crew member (bot or player) in the room.</summary>
        private static bool Alone(Character bot, Hull hull)
        {
            foreach (var c in Character.CharacterList)
            {
                if (c != bot && c.IsHuman && c.IsOnPlayerTeam && !c.IsDead && c.CurrentHull == hull) { return false; }
            }
            return true;
        }

        /// <summary>A crewmate down or dead in its room or the next: appraised once per fall (again after getting up).</summary>
        private static void AppraiseDowns(Mind mind, Hull hull, float s)
        {
            mind.Down.RemoveWhere(id => !downIds.Contains(id));
            if (hull == null) { return; }
            foreach (var d in tickDown)
            {
                if (d == mind.Bot || !Near(hull, d.CurrentHull)) { continue; }
                if (d.IsDead)
                {
                    if (mind.Dead.Add(d.ID)) { MindRules.Appraise(mind.State, MindEvent.CrewDead, mind.Vector, s, 0); }
                }
                else if (mind.Down.Add(d.ID))
                {
                    MindRules.Appraise(mind.State, MindEvent.CrewDown, mind.Vector, s, 0);
                }
            }
        }

        /// <summary>The bot holds a continuous lease that isn't parked (a post, the watch, the helm, the reactor, a standby).</summary>
        private static bool OnContinuousLease(Character bot)
        {
            foreach (var lease in Leases.All(bot))
            {
                if (lease == null || lease.State == LeaseState.Parked) { continue; }
                if (lease.Kind is WorkKind.Gun or WorkKind.Watch or WorkKind.Helm or WorkKind.Fuel or WorkKind.Standby) { return true; }
            }
            return false;
        }

        /// <summary>A joker shares the room (stress falls faster there).</summary>
        private static bool JokerNear(Mind mind, Hull hull)
        {
            if (hull == null) { return false; }
            foreach (var other in minds.Values)
            {
                if (other != mind && other.Bot.CurrentHull == hull && GroupOf(other) == "joker") { return true; }
            }
            return false;
        }

        /// <summary>Forgets declines that ran out.</summary>
        private static void ExpireDeclines(MindState state, double now)
        {
            if (state.DeclinedUntil.Count == 0) { return; }
            declinedKeys.Clear();
            foreach (var pair in state.DeclinedUntil)
            {
                if (pair.Value <= now) { declinedKeys.Add(pair.Key); }
            }
            foreach (var key in declinedKeys)
            {
                state.DeclinedUntil.Remove(key);
                state.DeclinedWhy.Remove(key);
            }
        }

        /// <summary>
        /// The floor watch: a task every able bot has declined (the draft floor should have given it to someone within
        /// 10 s); the worst of the round is kept for the smoke check and said once when it passes 10 s.
        /// </summary>
        private static void WatchFloors(double now)
        {
            declinedKeys.Clear();
            int able = 0;
            foreach (var bot in tickBots)
            {
                if (!WorldState.IsAble(bot) || !minds.TryGetValue(bot, out var mind)) { continue; }
                able++;
                foreach (var pair in mind.State.DeclinedUntil)
                {
                    if (pair.Value > now) { declinedKeys.Add(pair.Key); }
                }
            }
            foreach (var key in declinedKeys)
            {
                // Someone holds it (drafted by the floor, or a bot that didn't decline): the floor held.
                if (Leases.Holder(key) != null) { allDeclinedSince.Remove(key); continue; }
                int declined = 0;
                foreach (var bot in tickBots)
                {
                    if (WorldState.IsAble(bot) && Declined(bot, key)) { declined++; }
                }
                if (able == 0 || declined < able) { allDeclinedSince.Remove(key); continue; }
                if (!allDeclinedSince.TryGetValue(key, out double since)) { allDeclinedSince[key] = since = now; }
                double seconds = now - since;
                if (seconds <= WorstAllDeclined.Seconds) { continue; }
                string label = key.ToString();
                foreach (var record in declineLog.Values)
                {
                    if (record.Key.Equals(key)) { label = record.Label; break; }
                }
                if (WorstAllDeclined.Seconds <= 10.0 && seconds > 10.0)
                {
                    Journal.Problem($"心智：{label} 全船能做的 bot 都拒絕了 {seconds:0} 秒（應該早就有人被指派）");
                }
                WorstAllDeclined = (label, seconds);
            }
            if (allDeclinedSince.Count > 0)
            {
                foreach (var key in new List<WorkKey>(allDeclinedSince.Keys))
                {
                    if (!declinedKeys.Contains(key)) { allDeclinedSince.Remove(key); }
                }
            }
        }

        /// <summary>An event a feature reports for a bot (applied at once: only numbers change, nothing in the game).</summary>
        private static void FeelNow(Character bot, MindEvent ev, Character other)
        {
            // Off (strength 0, cwp_board legacy): nothing is appraised (and no mind is made, so no trait line is printed).
            if (!Config.Enabled || !Config.IsAuthority || Bypass || Strength <= 0f) { return; }
            var mind = Of(bot);
            if (mind == null) { return; }
            int id = 0;
            switch (ev)
            {
                case MindEvent.FriendlyHit:
                    double now = Timing.TotalTime;
                    var pair = (bot.ID, other?.ID ?? 0);
                    if (lastHit.TryGetValue(pair, out double at) && now - at < HitEvery) { return; }
                    if (lastHit.Count > 256) { lastHit.Clear(); }
                    lastHit[pair] = now;
                    // Trust is about bots only: a player who hits it only raises its stress.
                    id = other != null && other != bot && other.IsBot ? other.ID : 0;
                    break;
                case MindEvent.Helped:
                case MindEvent.Refused:
                    id = other != null && other != bot && other.IsBot ? other.ID : 0;
                    break;
                case MindEvent.TaskDone:
                case MindEvent.TaskFailed:
                    id = (int)WorkKind.Errand;
                    break;
            }
            MindRules.Appraise(mind.State, ev, mind.Vector, Strength, id);
        }
    }
}
