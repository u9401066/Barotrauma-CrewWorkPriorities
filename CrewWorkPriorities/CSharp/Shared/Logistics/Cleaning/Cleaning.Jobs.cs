// 2.23.0 K3 (SPEC-2.23.0 §3): one home job per dirty room (kind Restock, HomeTask.Clean, class Chore), as many at a time as
// there are sprayers, at most two. The home loop's rules hold as for every home job: only docked and quiet, the station gate,
// the sub watch, a player's order first, withdrawn on the departure recall. A station room no crew member took within
// ResidentsAfter seconds is offered to an idle resident of the station (StationHands), with the station's own things only.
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
        /// <summary>A station room waits this long for a crew member before a resident is asked (s).</summary>
        private const double ResidentsAfter = 20.0;
        /// <summary>One resident objective may take this long (s).</summary>
        private const double ResidentTimeout = 300.0;
        /// <summary>The name of the chore for the station's hands (one resident per name).</summary>
        private const string HandsTag = "clean";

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
        private static List<Job> scratch => Mine.scratch;
        /// <summary>The resident helping now, its objective and since when (null: none).</summary>
        private static ref Character resident => ref Mine.resident;
        private static ref AIObjectiveCleanRoom residentWork => ref Mine.residentWork;
        private static ref double residentSince => ref Mine.residentSince;
        /// <summary>Times a resident took a room this round.</summary>
        private static ref int helped => ref Mine.helped;

        /// <summary>Round start: no jobs, no helper.</summary>
        private static void ResetJobs()
        {
            jobs.Clear();
            scratch.Clear();
            resident = null;
            residentWork = null;
            helped = 0;
        }

        /// <summary>Who is cleaning now (null: nobody).</summary>
        private static string Working
        {
            get
            {
                foreach (var job in jobs.Values) { if (job.Bot != null) { return job.Bot.Name; } }
                return resident?.Name;
            }
        }

        /// <summary>Rooms being cleaned or offered (a sprayer each).</summary>
        private static int Busy => jobs.Count + (resident != null ? 1 : 0);

        /// <summary>Once a second: a job whose room may not be cleaned now is withdrawn at once; the resident's work is followed.</summary>
        private static void StepJobs(bool home, double now)
        {
            if (jobs.Count > 0)
            {
                scratch.Clear();
                scratch.AddRange(jobs.Values);
                foreach (var job in scratch)
                {
                    string why = home ? StopWhy(job.Hull) : "不在家了";
                    if (why != null) { HomeJobs.Withdraw(job.Key, why); }
                    if (HomeJobs.Of(job.Key) == null && Leases.Holder(job.Key) == null) { jobs.Remove(job.Hull); }
                }
                scratch.Clear();
            }
            if (resident != null) { StepResident(home, now); }
        }

        /// <summary>Offers the most pressing rooms while there are tools; a station room nobody took goes to a resident.</summary>
        private static void Offer(double now)
        {
            if (Lack.Length > 0 || HomeLoop.Mode != HomeMode.Docked) { return; }
            foreach (var room in due)
            {
                if (jobs.TryGetValue(room.Hull, out var waiting))
                {
                    if (waiting.Bot == null && resident == null && now - waiting.Since >= ResidentsAfter) { AskResident(room, waiting, now); }
                    continue;
                }
                if (Busy >= Math.Min(MaxJobs, Math.Max(1, sprayers.Count)) || now < room.SkipUntil || StopWhy(room.Hull) != null) { continue; }
                if (resident != null && residentWork?.Room == room.Hull) { continue; }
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
                Journal.Note(Tag, $"{lease?.Bot?.Name ?? "?"} 沒打掃成 {Storage.HullName(job.Hull)}：{failure}，{SkipFor / 60:0} 分鐘內不再去", always: true);
            }
            else if (objective != null && !objective.IsCompleted) { Journal.Note(Tag, $"{lease?.Bot?.Name ?? "?"} 先不打掃 {Storage.HullName(job.Hull)}：{why}"); }
            job.Bot = null;
            job.Objective = null;
            // Off the list, so the home job isn't wanted any more (HomeJobs.Step takes it off the board); the next scan offers the room again.
            if (objective != null || HomeJobs.Of(job.Key) == null) { jobs.Remove(job.Hull); }
        }

        /// <summary>
        /// Nobody of the crew was free: an idle resident is offered the station room, with the station's own sprayer and liquid
        /// only (they never touch the sub, a player's things or what the generators keep: <see cref="PickKit"/>).
        /// </summary>
        private static void AskResident(Room room, Job waiting, double now)
        {
            if (HomeScope.PlaceOf(room.Hull.Submarine) != HomePlace.Station) { return; }
            CountBottles();
            if (!PickKit(null, room.Hull, true, out var sprayer, out var bottle)) { return; }
            var hull = room.Hull;
            Character who = null;
            AIObjectiveCleanRoom work = null;
            bool taken = StationHands.Offer(HandsTag, (c, manager) =>
            {
                who = c;
                return work = new AIObjectiveCleanRoom(c, manager, hull, sprayer, bottle) { OwnPriority = AIObjectiveCleanRoom.ResidentPriority };
            }, c => WorldState.HasHands(c, both: true), hull);
            if (!taken || who == null || work == null) { return; }
            resident = who;
            residentWork = work;
            residentSince = now;
            helped++;
            HomeJobs.Withdraw(waiting.Key, $"哨站的 {who.Name} 去打掃了");
            jobs.Remove(hull);
            Journal.Note(Tag, $"船員都在忙，哨站的 {who.Name} 幫忙打掃 {Storage.HullName(hull)}", always: true);
        }

        /// <summary>The resident's work: over when it is done, given up, taken away or must stop; a sprayer still in its hands is put down.</summary>
        private static void StepResident(bool home, double now)
        {
            string why = home ? StopWhy(residentWork.Room) : "不在家了";
            if (now - residentSince > ResidentTimeout) { why ??= "太久了"; }
            var manager = (resident.AIController as HumanAIController)?.ObjectiveManager;
            bool gone = resident.Removed || resident.IsDead || manager == null;
            bool over = gone || residentWork.IsCompleted || residentWork.Abandon || (now - residentSince > 5.0 && !manager.Objectives.Contains(residentWork));
            if (!over && why == null) { return; }
            if (!over)
            {
                residentWork.Abandon = true;
                manager.Objectives.Remove(residentWork);
            }
            if (!residentWork.IsCompleted && rooms.TryGetValue(residentWork.Room, out var room)) { room.SkipUntil = Math.Max(room.SkipUntil, now + ResidentsAfter); }
            residentWork.PutDown();
            resident = null;
            residentWork = null;
        }
    }
}
