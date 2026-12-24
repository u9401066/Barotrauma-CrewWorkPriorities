// 2.23.0 K3 (SPEC-2.23.0 §3): one home job per dirty room (kind Restock, HomeTask.Clean, class Chore), as many at a time as
// there are sprayers, at most two. The home loop's rules hold as for every home job: only docked and quiet, the station gate,
// the ship's watch, a player's order first, withdrawn on the departure recall. 2.26.2: a station room is a resident's before the
// crew's (HomeJob.Hand, StationHands), with the station's own things only.
using Barotrauma;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>The cleaning's jobs on the board, the residents' help, and why a job stops.</summary>
    internal static partial class Cleaning
    {
        /// <summary>Rooms offered at a time at most.</summary>
        private const int MaxJobs = 2;
        /// <summary>A room whose last try failed is left alone this long (s).</summary>
        private const double SkipFor = 600.0;

        /// <summary>One offered room.</summary>
        private sealed class Job
        {
            /// <summary>The room, and its key on the board.</summary>
            public Hull Hull;
            /// <summary>The key.</summary>
            public WorkKey Key;
            /// <summary>Since when it has been offered.</summary>
            public double Since;
            /// <summary>The bot carrying it out, and its objective (null: open).</summary>
            public Character Bot;
            /// <summary>The objective.</summary>
            public AIObjectiveCleanRoom Objective;
        }

        /// <summary>The rooms offered or being cleaned by the crew.</summary>
        private static Dictionary<Hull, Job> jobs => Mine.jobs;
        /// <summary>Scratch: the jobs to look at.</summary>
        private static readonly List<Job> scratch = new List<Job>();
        /// <summary>Times a resident took a room this round.</summary>
        private static ref int helped => ref Mine.helped;

        /// <summary>Who is cleaning now (null: nobody).</summary>
        private static string Working
        {
            get
            {
                foreach (var job in jobs.Values) { if (job.Bot != null) { return job.Bot.Name; } }
                return null;
            }
        }

        /// <summary>Rooms being cleaned or offered (a sprayer each).</summary>
        private static int Busy => jobs.Count;

        /// <summary>Once a second: a job whose room may not be cleaned now is withdrawn at once.</summary>
        private static void StepJobs(bool home, double now)
        {
            if (jobs.Count == 0) { return; }
            scratch.Clear();
            scratch.AddRange(jobs.Values);
            foreach (var job in scratch)
            {
                string why = home ? StopWhy(job.Hull, StationHands.HolderOf(job.Key) != null) : "不在家了";
                if (why != null) { HomeJobs.Withdraw(job.Key, why); }
                if (HomeJobs.Of(job.Key) == null && Leases.Holder(job.Key) == null && StationHands.HolderOf(job.Key) == null) { jobs.Remove(job.Hull); }
            }
            scratch.Clear();
        }

        /// <summary>Offers the most pressing rooms while there are tools.</summary>
        private static void Offer(double now)
        {
            if (Lack.Length > 0 || HomeLoop.Mode != HomeMode.Docked) { return; }
            foreach (var room in due)
            {
                if (jobs.ContainsKey(room.Hull)) { continue; }
                if (Busy >= Math.Min(MaxJobs, Math.Max(1, sprayers.Count)) || now < room.SkipUntil || StopWhy(room.Hull) != null) { continue; }
                if (!PickKit(null, room.Hull, false, out _, out _)) { continue; }
                Publish(room, now);
            }
        }

        /// <summary>One room on the board.</summary>
        private static void Publish(Room room, double now)
        {
            var hull = room.Hull;
            var key = new WorkKey(WorkKind.Restock, hull.ID, (int)HomeTask.Clean);
            bool station = HomeScope.PlaceOf(hull.Submarine) == HomePlace.Station;
            var job = new Job { Hull = hull, Key = key, Since = now };
            var offer = new WorkOffer(key, $"打掃：{Storage.HullName(hull)}", Tag, HomeValue.OfChore(HomeTask.Clean, DirtRules.Weight(room.Ratio, room.Vent)),
                siteHull: hull.ID, cls: HomeTasks.ClassOf(HomeTask.Clean), needs: WorkNeeds.BothHands | (station ? WorkNeeds.Far : WorkNeeds.None));
            bool published = HomeJobs.Publish(new HomeJob
            {
                Offer = offer,
                Owner = Tag,
                Place = station ? HomePlace.Station : HomePlace.Sub,
                Cost = bot => Seconds(hull, bot),
                Start = bot => Start(job, bot),
                Wanted = () => jobs.ContainsKey(hull) && (job.Bot != null || room.Due),
                Ended = (lease, end, why) => Ended(job, lease, end, why),
                Hand = station ? HandOf(job) : null,
            });
            if (published) { jobs[hull] = job; }
        }

        /// <summary>A bot's seconds to the room by way of the sprayer (+infinity: none for it, another one of ours carries it).</summary>
        private static float Seconds(Hull hull, Character bot)
        {
            if (!PickKit(bot, hull, false, out var sprayer, out _)) { return float.PositiveInfinity; }
            if (sprayer.IsOwnedBy(bot) || sprayer.CurrentHull == null) { return HullChart.Seconds(bot, hull); }
            return HullChart.Seconds(bot, sprayer.CurrentHull) + HullChart.Seconds(sprayer.CurrentHull, hull);
        }

        /// <summary>The grant: the tools for this bot and its objective, ranked by the trip table (null: it couldn't start).</summary>
        private static AIObjective Start(Job job, Character bot)
        {
            if (bot?.AIController is not HumanAIController ai || bot.Inventory == null || StopWhy(job.Hull) != null) { return null; }
            CountBottles();
            if (!PickKit(bot, job.Hull, false, out var sprayer, out var bottle)) { return null; }
            if ((!sprayer.IsOwnedBy(bot) && !TakeGate.May(sprayer, bot, Tag)) || (bottle != null && !TakeGate.May(bottle, bot, Tag))) { return null; }
            var objective = new AIObjectiveCleanRoom(bot, ai.ObjectiveManager, job.Hull, sprayer, bottle);
            var info = new TripInfo(GearKind.Stock, Storage.HullName(job.Hull), Fixes.HomeJobPriority.Value, Cond.None) { Word = "打掃" };
            if (!Executor.Trips.Add(ai.ObjectiveManager, objective, info)) { return null; }
            job.Bot = bot;
            job.Objective = objective;
            Journal.Note(Tag, $"{bot.Name} 去打掃 {Storage.HullName(job.Hull)}（{sprayer.Name}{(bottle != null ? $"，裝上 {bottle.Name} {bottle.ConditionPercentage:0}%" : "")}）");
            Speech.Say(bot, Talk.Chatter, Topic.Work, Lines.Get("clean.go", "我去打掃[room]。", ("room", Storage.HullName(job.Hull))), "cwpclean", 300f);
            return objective;
        }

        /// <summary>The lease ended: a failure sets the room aside; called away for something else, it is offered again.</summary>
        private static void Ended(Job job, BoardLease lease, LeaseEnd end, string why)
        {
            // A relieved holder whose successor already runs ends only its own lease.
            if (lease?.Bot != null && job.Bot != null && lease.Bot != job.Bot) { return; }
            var objective = job.Objective;
            if (objective?.Failure is string failure)
            {
                if (rooms.TryGetValue(job.Hull, out var room)) { room.SkipUntil = GameClock.Now + SkipFor; }
                Journal.Note(Tag, $"{job.Bot?.Name ?? "?"} 沒打掃成 {Storage.HullName(job.Hull)}：{failure}，{SkipFor / 60:0} 分鐘內不再去", always: true);
            }
            else if (objective != null && !objective.IsCompleted) { Journal.Note(Tag, $"{job.Bot?.Name ?? "?"} 先不打掃 {Storage.HullName(job.Hull)}：{why}"); }
            job.Bot = null;
            job.Objective = null;
            // Off the list, so the home job isn't wanted any more (HomeJobs.Step takes it off the board); the next scan offers the room again.
            if (objective != null || HomeJobs.Of(job.Key) == null) { jobs.Remove(job.Hull); }
        }

        /// <summary>
        /// 2.26.2: a resident does the station's room with the station's own sprayer and liquid (they never touch the sub, a
        /// player's things or what the generators keep: <see cref="PickKit"/>); what he still holds at the end is put down.
        /// </summary>
        private static HandPart HandOf(Job job) => new HandPart
        {
            Appraise = (who, offer) =>
            {
                if (!WorldState.HasHands(who, both: true)) { return Appraisal.Blocked("兩手沒空"); }
                CountBottles();
                return PickKit(null, job.Hull, true, out _, out _) ? BoardJobs.ChoreAppraisal(who, job.Hull, Weights.Default.DefaultWork, offer.Class) : Appraisal.Blocked("哨站沒有能用的清潔工具");
            },
            Make = (who, manager) =>
            {
                CountBottles();
                if (StopWhy(job.Hull, resident: true) != null || !PickKit(null, job.Hull, true, out var sprayer, out var bottle)) { return null; }
                job.Bot = who;
                helped++;
                return job.Objective = new AIObjectiveCleanRoom(who, manager, job.Hull, sprayer, bottle) { OwnPriority = AIObjectiveCleanRoom.ResidentPriority };
            },
            Ended = (who, run, done, why) =>
            {
                (run as AIObjectiveCleanRoom)?.PutDown();
                Ended(job, null, done ? LeaseEnd.Done : LeaseEnd.Preempted, why);
            },
        };
    }
}
