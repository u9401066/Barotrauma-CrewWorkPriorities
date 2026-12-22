// 2.25.0 W3 (<HomeFixes outposthands>; play 12-22, the round of 23:12: docked at an outpost for eight minutes, all ten bots ashore and idle,
// while the sweep and the ammunition keeper offered work aboard that the free test refused them for "不在船上"). Not our own
// station (its jobs already go both ways, HomeScope). One open board job per hand wanted; the walk is the recall's.
// 2.25.2: only who could do a piece of the waiting work goes (a gun for the armory waited for a key holder, and hands without the
// key walked back for it again and again), and a room whose hand found nothing to take on rests for a while.
using Barotrauma;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>Work aboard with everybody ashore at somebody else's outpost: a hand or two go back.</summary>
    internal static class OutpostHands
    {
        /// <summary>The board's source number (ErrandSource.BackAboard).</summary>
        private const int Source = (int)ErrandSource.BackAboard;
        /// <summary>The most hands aboard this asks for: the rest of the crew has its shore leave.</summary>
        private const int Hands = 2;
        /// <summary>Work aboard is left lying when nobody took it for this long (s).</summary>
        private const double LeftFor = 20.0;
        /// <summary>The job's worth in the Rest layer, the walk's priority, and a bot busier than this stays at it.</summary>
        private const float Points = 15f, Rank = 15f, BusyAbove = 5f;

        /// <summary>A room rests this long after a hand came for its work and took none (s).</summary>
        private const double RestFor = 300.0;
        /// <summary>The hand has this long aboard to take work (s): the board gives it out once a second, a changed suit or a wound comes first.</summary>
        private const double SettleFor = 45.0;
        /// <summary>Who could do a room's work is asked again after this (s), and for at most this many rooms a second.</summary>
        private const double LookFor = 10.0;
        private const int LooksAtOnce = 4;
        /// <summary>The most waiting offers of one room the bots are asked about.</summary>
        private const int OffersAsked = 8;

        /// <summary>A room of the sub that had work left lying.</summary>
        private sealed class Site
        {
            /// <summary>The job that sends a hand there.</summary>
            public BoardJob Job;
            /// <summary>The offers nobody took, this second.</summary>
            public readonly List<WorkOffer> Waiting = new List<WorkOffer>();
            /// <summary>The bots ashore that could do one of them (entity ids), and when that was asked.</summary>
            public readonly HashSet<int> Able = new HashSet<int>();
            public double AskedAt = double.NegativeInfinity;
            /// <summary>No hand is sent before this, unless a life or the ship asks.</summary>
            public double RestUntil;
            /// <summary>The bot that came for the work, aboard since <see cref="CameAt"/> (null: nobody to follow).</summary>
            public Character Came;
            public double CameAt;
        }

        /// <summary>The rooms by entity id.</summary>
        private static readonly Dictionary<int, Site> sites = new Dictionary<int, Site>();
        /// <summary>The rooms with work left lying this second, in the board's order (reused).</summary>
        private static readonly List<Site> left = new List<Site>();
        private static readonly Func<Hull, bool> dryRoom = h => !h.IsWetRoom && h.WaterPercentage < 30f;

        /// <summary>The module: its round reset.</summary>
        internal static Module Register() => new Module("據點派人回船")
        {
            Reset = () =>
            {
                sites.Clear();
                left.Clear();
            }
        };

        /// <summary>Docked at a friendly outpost that isn't ours, nobody recalled yet.</summary>
        private static bool Ashore => Fixes.OutpostHands.On && Config.Enabled && WorldState.AtOutpost && WorldState.Docked && !HomeScope.Joined && !Departure.Recalling;

        /// <summary>Once a second (BoardJobs.Sources): one job per hand still wanted aboard, each to a room with work left lying that somebody ashore could do.</summary>
        internal static void Publish(double now)
        {
            if (!Ashore) { return; }
            Look(now);
            Follow(now);
            int aboard = Aboard();
            // Those on their way back count as well (2.25.0: each second asked for two more while the first two walked).
            int wanted = Hands - aboard - BoardJobs.Running(Source), looks = 0;
            foreach (var site in left)
            {
                if (wanted <= 0) { return; }
                if (site.Came != null || BoardJobs.Busy(site.Job.Offer.Key) || (now < site.RestUntil && !site.Waiting.Exists(o => o.Class <= WorkClass.Ship))) { continue; }
                if (now - site.AskedAt >= LookFor && looks++ < LooksAtOnce) { AskAround(site, now); }
                if (site.Able.Count == 0) { continue; }
                site.Job.AtOnce = Hands - aboard;
                if (BoardJobs.Publish(site.Job)) { wanted--; }
            }
        }

        /// <summary>The offers nobody took for <see cref="LeftFor"/> seconds, by their room.</summary>
        private static void Look(double now)
        {
            foreach (var site in left) { site.Waiting.Clear(); }
            left.Clear();
            foreach (var e in WorkFeed.Live())
            {
                var o = e.Offer;
                if (e.State != FeedState.Open || o.Advisory || o.PinnedTo != 0 || (o.Key.Kind == WorkKind.Job && o.Key.Sub == Source) || now - e.FirstSeen < LeftFor || Leases.Holder(o.Key)?.Bot != null) { continue; }
                if (Leases.HullOf(o.SiteHull) is not Hull room || !WorldState.IsCrewSub(room.Submarine)) { continue; }
                var site = SiteOf(room);
                if (site.Waiting.Count == 0) { left.Add(site); }
                if (site.Waiting.Count < OffersAsked) { site.Waiting.Add(o); }
            }
        }

        /// <summary>Which bots ashore could do a piece of the room's work.</summary>
        private static void AskAround(Site site, double now)
        {
            site.AskedAt = now;
            site.Able.Clear();
            foreach (var bot in Roster.Bots)
            {
                if (WorldState.IsAboard(bot, Submarine.MainSub)) { continue; }
                foreach (var offer in site.Waiting)
                {
                    if (!BoardJobs.Could(bot, offer)) { continue; }
                    site.Able.Add(bot.ID);
                    break;
                }
            }
        }

        /// <summary>
        /// The hands that came: one with work of its own now was worth the walk; one without after <see cref="SettleFor"/> seconds,
        /// with the room's work still lying there, wasn't, and the room rests.
        /// </summary>
        private static void Follow(double now)
        {
            foreach (var site in sites.Values)
            {
                if (site.Came is not Character bot) { continue; }
                bool works = Leases.Of(bot) is BoardLease lease && !(lease.Kind == WorkKind.Job && lease.Key.Sub == Source);
                if (works || site.Waiting.Count == 0 || bot.Removed || bot.IsDead || !bot.IsBot) { site.Came = null; continue; }
                if (now - site.CameAt < SettleFor) { continue; }
                site.Came = null;
                site.RestUntil = now + RestFor;
                Log.Detail(LogArea.Home, $"[CWP 出港] {bot.Name} 回船後沒有接到工作（{site.Waiting[0].Label}）：{RestFor / 60:0} 分鐘內不再為這個房間派人回船");
            }
        }

        /// <summary>
        /// Our bots aboard that may take chores, at one now or not: no order, no tether to a post, nothing that keeps them from working
        /// (2.25.0: the reactor warden and one with an order counted, and nobody came back for the work they can't do).
        /// </summary>
        private static int Aboard()
        {
            int n = 0;
            foreach (var bot in Roster.Bots)
            {
                if (!WorldState.IsAboard(bot, Submarine.MainSub) || (Leases.Of(bot) is BoardLease l && l.Kind == WorkKind.Job && l.Key.Sub == Source)) { continue; }
                if (Roster.WhyNot(bot, new FreeNeed(WorkKind.Job, WorkClass.Chore, float.NaN, null, FreeFlags.Far, FreeClaims.Escape | FreeClaims.Unfit)) == null) { n++; }
            }
            return n;
        }

        /// <summary>The room's record and its job (made once).</summary>
        private static Site SiteOf(Hull room)
        {
            if (sites.TryGetValue(room.ID, out var site)) { return site; }
            sites[room.ID] = site = new Site();
            site.Job = new BoardJob
            {
                Offer = BoardJobs.ChoreOffer(room.ID, Source, $"回船做事：{Storage.HullName(room)}", "OutpostHands", Points, WorkClass.Chore, room, needs: WorkNeeds.Far),
                Appraise = (bot, offer) => WorldState.IsAboard(bot, Submarine.MainSub) ? Appraisal.Blocked("已經在船上")
                    : !site.Able.Contains(bot.ID) && BoardJobs.RunningFor(bot, Source) != site.Job ? Appraisal.Blocked("做不了那裡的工作（鑰匙、技能或剛失敗過）")
                    : BoardJobs.ChoreAppraisal(bot, room, 0f, WorkClass.Chore),
                ActFor = bot => Go(bot, room),
                Wanted = () => Ashore,
                Ended = (lease, end, why) => Came(site, lease.Bot),
                Priority = () => Rank,
                Group = "回船",
                Need = offer => new FreeNeed(offer.Key.Kind, offer.Class, BusyAbove, room, FreeFlags.Far, FreeClaims.Escape | FreeClaims.Unfit | FreeClaims.Trip),
            };
            return site;
        }

        /// <summary>The walk ended: the bot is followed when it is aboard (one that never got there is the failure memory's).</summary>
        private static void Came(Site site, Character bot)
        {
            if (bot == null || !WorldState.IsAboard(bot, Submarine.MainSub)) { return; }
            (site.Came, site.CameAt) = (bot, Timing.TotalTime);
        }

        /// <summary>The grant: the recall's walk aboard, wanted while we are docked here.</summary>
        private static Actuation Go(Character bot, Hull room)
        {
            if (!Ashore || bot.IsPlayer) { return null; }
            var entry = Haul.EntryHull(bot.WorldPosition, dryRoom) ?? room;
            Log.Detail(LogArea.Home, $"[CWP 出港] {bot.Name} 從據點回船做事（{Storage.HullName(room)}有沒人做的工作，船上能做事的 {Aboard()} 人）");
            Speech.Say(bot, Talk.Chatter, Topic.Work, Lines.Get("home.backaboard", "船上還有事沒人做，我先回去。"), "cwpbackaboard", 300f);
            return new Actuation
            {
                Make = (lease, manager) => new AIObjectiveGoAboard(bot, manager, entry, wanted: () => Ashore, rank: c => Rank),
                Abort = lease => Ashore ? null : "不停在據點了，或在召回",
            };
        }
    }
}
