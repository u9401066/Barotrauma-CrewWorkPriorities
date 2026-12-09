// 2.21.0 minds (WP7): Consider and what it reads from the round (danger, distrust, trade, how long the task is open).
using Barotrauma;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>The minds' verdicts: the context read from the round, the decline records and the acts said on grant.</summary>
    internal static partial class Minds
    {
        /// <summary>One decline as it was decided (the smoke check reads them: floors, reasons, the journal).</summary>
        internal readonly struct DeclineRecord
        {
            /// <summary>The bot.</summary>
            public readonly Character Bot;
            /// <summary>The task.</summary>
            public readonly WorkKey Key;
            /// <summary>The task in words.</summary>
            public readonly string Label;
            /// <summary>Why.</summary>
            public readonly DeclineReason Reason;
            /// <summary>The offer was NoDecline when it was declined (a floor bug if ever true).</summary>
            public readonly bool NoDecline;
            /// <summary>The alternatives counted by the caller.</summary>
            public readonly int Alternatives;
            /// <summary>For Distrust: the crewmate it distrusts (null otherwise).</summary>
            public readonly Character Distrusted;
            /// <summary>Game seconds.</summary>
            public readonly double At;

            /// <summary>Builds a record.</summary>
            public DeclineRecord(Character bot, in WorkOffer offer, DeclineReason reason, int alternatives, Character distrusted, double at)
            {
                Bot = bot;
                Key = offer.Key;
                Label = offer.Label;
                Reason = reason;
                NoDecline = offer.NoDecline;
                Alternatives = alternatives;
                Distrusted = distrusted;
                At = at;
            }
        }

        /// <summary>An act said when the bot gets the task (Reluctant, Volunteer, AskCover).</summary>
        private sealed class Pending
        {
            /// <summary>The bot.</summary>
            public Character Bot;
            /// <summary>The verdict.</summary>
            public MindVerdict Verdict;
            /// <summary>The offer as it was.</summary>
            public WorkOffer Offer;
            /// <summary>Forgotten after this (game seconds).</summary>
            public double Until;
        }

        private static readonly Dictionary<(int, WorkKey), DeclineRecord> declineLog = new Dictionary<(int, WorkKey), DeclineRecord>();
        /// <summary>Decline records journalled by Voice (bot id, key).</summary>
        private static readonly HashSet<(int, WorkKey)> journalled = new HashSet<(int, WorkKey)>();
        private static readonly Dictionary<(int, WorkKey), Pending> pending = new Dictionary<(int, WorkKey), Pending>();
        /// <summary>How long an act waits for the grant before it is forgotten (seconds).</summary>
        private const double PendingFor = 10.0;

        /// <summary>The smoke check asks verdicts without recording, saying or journalling anything.</summary>
        internal static bool DryRun;

        /// <summary>The declines of this round (the latest per bot and task).</summary>
        internal static IEnumerable<DeclineRecord> Declines => declineLog.Values;

        /// <summary>The decline of this bot and task was journalled.</summary>
        internal static bool Journalled(Character bot, WorkKey key) => bot != null && journalled.Contains((bot.ID, key));

        /// <summary>Consider, recorded: a new decline is remembered for 120 s, journalled and said; other acts wait for the grant.</summary>
        private static MindVerdict ConsiderNow(Character bot, in WorkOffer offer, int alternatives, double now)
        {
            float s = Strength;
            if (s <= 0f) { return MindVerdict.Neutral; }
            // Asking again for a task the bot already holds is a heartbeat: it took it, so no new decline, line or cover
            // (an exhausted watch-stander would otherwise say "……好吧，我去" every minute while it stays on the watch).
            var mind = Of(bot);
            if (mind == null) { return MindVerdict.Neutral; }
            if (Leases.Holder(offer.Key)?.Bot == bot)
            {
                // Drafted after declining: the decline is over (it is doing it), so the floor watch doesn't count it.
                if (!DryRun && mind.State.DeclinedUntil.Remove(offer.Key)) { mind.State.DeclinedWhy.Remove(offer.Key); }
                return MindVerdict.Neutral;
            }
            bool points = Executor.Spec(offer.Key.Kind).Solver == KindSolver.Board;
            var ctx = ContextFor(mind, offer, points, now, true, out var distrusted);
            var verdict = MindRules.ConsiderWith(offer, mind.Vector, mind.State, s, alternatives, now, ctx);
            if (DryRun) { return verdict; }
            var state = mind.State;
            var key = (bot.ID, offer.Key);
            if (verdict.Declines)
            {
                if (!state.HasDeclined(offer.Key, now))
                {
                    state.DeclinedUntil[offer.Key] = now + MindRules.DeclineHold;
                    state.DeclinedWhy[offer.Key] = verdict.Reason;
                    declineLog[key] = new DeclineRecord(bot, offer, verdict.Reason, alternatives, verdict.Reason == DeclineReason.Distrust ? distrusted : null, now);
                    // Said and journalled (once per hold: a decline renewed within it was journalled the first time).
                    VoiceNow(bot, verdict, offer);
                }
                return verdict;
            }
            // A decline the floors now overrule (a clock started, a player, nobody else) is dropped at once.
            if (state.DeclinedUntil.Remove(offer.Key)) { state.DeclinedWhy.Remove(offer.Key); }
            if (verdict.Act != MindAct.Accept)
            {
                if (pending.Count > 256) { Prune(now); }
                pending[key] = new Pending { Bot = bot, Verdict = verdict, Offer = offer, Until = now + PendingFor };
            }
            return verdict;
        }

        /// <summary>
        /// What the rules need about one task for this bot: a hostile it knows of at the site, its trust toward the one helped;
        /// for an act (<paramref name="acts"/>, Consider) also a distrusted armed bot there, its trade and how long the task
        /// has been open (a term, asked for every bot and task each second, doesn't need them).
        /// </summary>
        private static MindContext ContextFor(Mind mind, in WorkOffer offer, bool points, double now, bool acts, out Character distrusted)
        {
            var bot = mind.Bot;
            var site = HullById(offer.SiteHull) ?? (offer.PinnedTo != 0 ? bot.CurrentHull : null);
            bool danger = site != null && HostileKnownNear(bot, site);
            distrusted = !acts || site == null ? null : DistrustedAt(mind, site);
            bool offTrade = acts && !danger && distrusted == null && OffTrade(bot, offer.Key.Kind);
            float trust = offer.Key.Kind is WorkKind.Carry or WorkKind.Help or WorkKind.Cover ? mind.State.TrustIn(offer.Key.Target) : 0f;
            float open = acts ? OpenFor(offer.Key, now) : 0f;
            bool refuse = Settings.Refuse && !LegacyRound;
            // 2.21.1 (3a, <MindFixes statescale>): the state's thresholds scale with the strength (Domain is pure: passed in here).
            return new MindContext(danger, distrusted != null, offTrade, trust, open, refuse, mind.State.Seed, offer.Key.GetHashCode(), points, now, Fixes.StateScale.On);
        }

        /// <summary>The bot knows of a hostile in this room or the next one (Awareness; omniscient when Awareness is off).</summary>
        private static bool HostileKnownNear(Character bot, Hull site)
        {
            foreach (var x in WorldState.Intruders)
            {
                if (x == null || x.Removed || x.IsDead || !Near(site, x.CurrentHull)) { continue; }
                if (Awareness.Knows(bot, Awareness.Kind.Intruder, x)) { return true; }
            }
            return false;
        }

        /// <summary>A crewmate bot (never a player) it trusts below -0.5 with a weapon drawn in the room (null: none).</summary>
        private static Character DistrustedAt(Mind mind, Hull site)
        {
            if (mind.State.Trust.Count == 0) { return null; }
            foreach (var pair in mind.State.Trust)
            {
                if (pair.Value >= -0.5f) { continue; }
                var other = pair.Key > 0 && pair.Key <= ushort.MaxValue ? Entity.FindEntityByID((ushort)pair.Key) as Character : null;
                if (other == null || !other.IsBot || other.IsDead || other.Removed || other.CurrentHull != site) { continue; }
                if (Armed(other, drawn: true)) { return other; }
            }
            return null;
        }

        /// <summary>
        /// Not its trade: on a crew of more than three bots, its skill for the kind is under 15 and another managed bot has
        /// at least 30 more (a trade that matters: guns, the helm, medicine, the reactor).
        /// </summary>
        private static bool OffTrade(Character bot, WorkKind kind)
        {
            string skill = SkillOf(kind);
            if (skill == null || Roster.Hands <= 3) { return false; }
            float mine = bot.GetSkillLevel(skill.ToIdentifier());
            if (mine >= 15f) { return false; }
            foreach (var c in Character.CharacterList)
            {
                if (c != bot && Config.IsManagedBot(c) && WorldState.IsAble(c) && c.GetSkillLevel(skill.ToIdentifier()) >= mine + 30f) { return true; }
            }
            return false;
        }

        /// <summary>The skill a kind is about (null: none that makes it "not my trade").</summary>
        private static string SkillOf(WorkKind kind) => kind switch
        {
            WorkKind.Gun or WorkKind.Watch or WorkKind.Cover => "weapons",
            WorkKind.Helm => "helm",
            WorkKind.Treat or WorkKind.Help => "medical",
            WorkKind.Fuel => "mechanical",
            _ => null,
        };

        /// <summary>Forgets the acts and holds that ran out (a long round with many bots and tasks); all of them past a hard cap.</summary>
        private static void Prune(double now)
        {
            var stale = new List<(int, WorkKey)>();
            foreach (var pair in pending)
            {
                if (pair.Value.Until <= now) { stale.Add(pair.Key); }
            }
            foreach (var key in stale) { pending.Remove(key); }
            if (pending.Count > 1024) { pending.Clear(); }
            var said = new List<(int, MindAct, WorkKey)>();
            foreach (var pair in voiced)
            {
                if (pair.Value <= now) { said.Add(pair.Key); }
            }
            foreach (var key in said) { voiced.Remove(key); }
            if (voiced.Count > 1024) { voiced.Clear(); }
        }

        /// <summary>Says the acts that waited for the grant (the bot holds the task now) and forgets the stale ones.</summary>
        private static void TickPending(double now)
        {
            if (pending.Count == 0) { return; }
            List<(int, WorkKey)> done = null;
            foreach (var pair in pending)
            {
                var p = pair.Value;
                bool granted = Leases.Holder(p.Offer.Key)?.Bot == p.Bot;
                if (!granted && now < p.Until) { continue; }
                (done ??= new List<(int, WorkKey)>()).Add(pair.Key);
                if (granted) { VoiceNow(p.Bot, p.Verdict, p.Offer); }
            }
            if (done == null) { return; }
            foreach (var key in done) { pending.Remove(key); }
        }
    }
}
