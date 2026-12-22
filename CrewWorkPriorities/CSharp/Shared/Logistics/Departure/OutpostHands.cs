// 2.25.0 W3 (<HomeFixes outposthands>; play 12-22, the round of 23:12: docked at an outpost for eight minutes, all ten bots ashore and idle,
// while the sweep and the ammunition keeper offered work aboard that the free test refused them for "不在船上"). Not our own
// station (its jobs already go both ways, HomeScope). One open board job per hand wanted; the walk is the recall's.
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

        /// <summary>The jobs by the room they go to.</summary>
        private static readonly Dictionary<int, BoardJob> jobs = new Dictionary<int, BoardJob>();
        /// <summary>The rooms with work left lying, this second (reused).</summary>
        private static readonly List<Hull> rooms = new List<Hull>();
        private static readonly Func<Hull, bool> dryRoom = h => !h.IsWetRoom && h.WaterPercentage < 30f;

        /// <summary>The module: its round reset.</summary>
        internal static Module Register() => new Module("據點派人回船") { Reset = () => jobs.Clear() };

        /// <summary>Docked at a friendly outpost that isn't ours, nobody recalled yet.</summary>
        private static bool Ashore => Fixes.OutpostHands.On && Config.Enabled && WorldState.AtOutpost && WorldState.Docked && !HomeScope.Joined && !Departure.Recalling;

        /// <summary>Once a second (BoardJobs.Sources): one job per hand still wanted aboard, each to a room with work left lying.</summary>
        internal static void Publish(double now)
        {
            if (!Ashore) { return; }
            int aboard = Aboard();
            // Those on their way back count as well (2.25.0: each second asked for two more while the first two walked).
            int wanted = Hands - aboard - BoardJobs.Running(Source);
            if (wanted <= 0) { return; }
            rooms.Clear();
            foreach (var e in WorkFeed.Live())
            {
                var o = e.Offer;
                if (e.State != FeedState.Open || o.Advisory || o.PinnedTo != 0 || (o.Key.Kind == WorkKind.Job && o.Key.Sub == Source) || now - e.FirstSeen < LeftFor || Leases.Holder(o.Key)?.Bot != null) { continue; }
                if (Leases.HullOf(o.SiteHull) is Hull room && WorldState.IsCrewSub(room.Submarine) && !rooms.Contains(room) && !BoardJobs.Busy(JobFor(room).Offer.Key)) { rooms.Add(room); }
                if (rooms.Count >= wanted) { break; }
            }
            foreach (var room in rooms)
            {
                var job = JobFor(room);
                job.AtOnce = Hands - aboard;
                BoardJobs.Publish(job);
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

        private static BoardJob JobFor(Hull room)
        {
            if (jobs.TryGetValue(room.ID, out var job)) { return job; }
            jobs[room.ID] = job = new BoardJob
            {
                Offer = BoardJobs.ChoreOffer(room.ID, Source, $"回船做事：{Storage.HullName(room)}", "OutpostHands", Points, WorkClass.Chore, room, needs: WorkNeeds.Far),
                Appraise = (bot, offer) => WorldState.IsAboard(bot, Submarine.MainSub) ? Appraisal.Blocked("已經在船上") : BoardJobs.ChoreAppraisal(bot, room, 0f, WorkClass.Chore),
                ActFor = bot => Go(bot, room),
                Wanted = () => Ashore,
                Priority = () => Rank,
                Group = "回船",
                Need = offer => new FreeNeed(offer.Key.Kind, offer.Class, BusyAbove, room, FreeFlags.Far, FreeClaims.Escape | FreeClaims.Unfit | FreeClaims.Trip),
            };
            return job;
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
