// 2.23.0 K4 (SPEC-2.23.0 §4). A haul is one board job (ErrandSource.BulkHaul, Target the crate, class Upkeep): the board picks
// who, the grant builds AIObjectiveBulkHaul through the trip table (Cond.Peace), and its end leaves the haul where it stands,
// so the next bot goes on with the same crate. One that lies wholly in our station is offered to an idle resident first.
using Barotrauma;
using System;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>2.23.0 (K4): a haul on the work board, and in a resident's hands.</summary>
    internal static partial class BulkHaul
    {
        /// <summary>The board's source number (ErrandSource.BulkHaul).</summary>
        private const int Source = (int)ErrandSource.BulkHaul;
        /// <summary>The report's group (the round line 雜務's 空罐).</summary>
        private const string Group = "空罐";
        /// <summary>The residents' chore tag (StationHands.Offer).</summary>
        private const string HandTag = "bulkhaul";
        /// <summary>One run lasts this long at most (seconds): a crate route of a whole station fits in it several times.</summary>
        private const double RunLimit = 900.0;
        /// <summary>Nothing moved and no place reached for this long: the run is stuck.</summary>
        private const double StuckAfter = 120.0;

        /// <summary>The trip's priority: the empties' own, or a home job's for what the players want taken apart.</summary>
        private static float Priority(Haul h) => h.From == Pile.Empties ? Empties.Settings.Priority : Fixes.HomeJobPriority.Value;

        /// <summary>
        /// Once a second (BoardJobs.Sources): every haul that waits for hands, unless a resident takes it; one that waits for a machine
        /// is not wanted until the machine can take pieces.
        /// </summary>
        internal static void Publish(double now)
        {
            if (hauls.Count == 0) { return; }
            foreach (var h in hauls)
            {
                if (h.Over || h.Leaving != null || (h.Bot == null && !Ready(h))) { continue; }
                if (h.Bot == null && OfferResident(h)) { continue; }
                if (h.Bot != null && h.Resident) { continue; }
                h.Job.Offer = OfferOf(h);
                BoardJobs.Publish(h.Job);
            }
        }

        /// <summary>It can go on now: allowed, the crate there, the machine not being waited for.</summary>
        private static bool Ready(Haul h) => !h.Over && !h.AwaitsMachine && MayRun(h) && LostCrate(h) == null;

        /// <summary>The offer: at the crate, both hands, the chore's points.</summary>
        private static WorkOffer OfferOf(Haul h) =>
            BoardJobs.ChoreOffer(h.Crate.ID, Source, $"大批搬運：{h.What}", "BulkHaul", Priority(h), WorkClass.Upkeep, RoomOf(h), needs: WorkNeeds.BothHands);

        /// <summary>The crate's room now.</summary>
        private static Hull RoomOf(Haul h) => h.Crate.CurrentHull ?? h.Crate.RootContainer?.CurrentHull ?? h.Bot?.CurrentHull ?? h.CrateRoom;

        /// <summary>The haul's board job (built once).</summary>
        private static BoardJob JobOf(Haul h) => new BoardJob
        {
            Offer = OfferOf(h),
            Need = offer => new FreeNeed(WorkKind.Job, WorkClass.Upkeep, float.NaN, RoomOf(h), FreeFlags.Aboard | FreeFlags.BothHands | (h.Station ? FreeFlags.Far : FreeFlags.None),
                FreeClaims.Escape | FreeClaims.Unfit | FreeClaims.Trip),
            Appraise = (bot, offer) => Appraise(bot, h),
            ActFor = bot => ActFor(bot, h),
            Wanted = () => !h.Over && (h.Bot != null || (h.Leaving == null && Ready(h))),
            Closed = (bot, cause, why) => Closed(h, bot, !h.TimedOut && BoardJobs.Interrupted(cause), why),
            Group = Group,
            About = h, // 2.25.0: the key is the crate; the next haul may use the same one
        };

        /// <summary>One bot's cell: hands and pockets that let it carry a crate, the station gate, a machine it may use, then the walk to the crate.</summary>
        private static Appraisal Appraise(Character bot, Haul h)
        {
            if (h.Bot != bot)
            {
                if (!Empties.HandsForCrate(bot)) { return Appraisal.Blocked("手上或身上不方便"); }
                if (WhyNoAccess(h, bot) is string closed) { return Appraisal.Blocked(closed); }
                if (h.Station && HomeScope.WhyNotAt(bot, HomeScope.Station, HomeWork.Upkeep, false, quiet: true) is string gate) { return Appraisal.Blocked(gate); }
            }
            return BoardJobs.ChoreAppraisal(bot, RoomOf(h), Weights.Default.DefaultWork, WorkClass.Upkeep, h.Crate.ID);
        }

        /// <summary>
        /// Why this one can't do the haul as it stands (null: it can): the crate, the exit or a cabinet with a piece is out of its reach
        /// or asks for an ID card it hasn't. On the way back only the crate counts.
        /// </summary>
        private static string WhyNoAccess(Haul h, Character c)
        {
            if (Storage.Unreachable(c, h.Crate)) { return "剛才走不到箱子"; }
            if (!h.Crate.HasAccess(c)) { return $"拿不到 {h.Crate.Name}"; }
            if (h.Returning || h.Left.Count + h.Load.Count == 0) { return null; }
            if (Storage.Unreachable(c, h.To.Item)) { return $"剛才走不到 {h.To.Item.Name}"; }
            if (!h.To.Item.HasAccess(c)) { return $"打不開 {h.To.Item.Name}"; }
            return AccessTo(h.Left, c) < h.Left.Count ? "東西在的櫃子打不開" : null;
        }

        /// <summary>The grant: this bot goes on with the haul where it stands (null: not now).</summary>
        private static Actuation ActFor(Character bot, Haul h)
        {
            if (h.Bot != null || h.Leaving != null || !Ready(h) || !Empties.HandsForCrate(bot) || WhyNoAccess(h, bot) != null || bot.AIController is not HumanAIController ai) { return null; }
            var run = new AIObjectiveBulkHaul(bot, ai.ObjectiveManager, h);
            var act = BoardJobs.Carry(bot, run, new TripInfo(GearKind.Stow, $"大批{h.What}", Priority(h), Cond.Peace), lease => AbortRun(h));
            if (act == null || !ai.ObjectiveManager.Objectives.Contains(run)) { return null; }
            act.AbortTimedOut = lease => h.TimedOut;
            Began(h, bot, run, resident: false);
            Speech.Say(bot, Talk.Chatter, Topic.Tidy, Lines.Get("bulk.start", "[what]一件一件搬太慢，我用箱子一次搬。", ("what", h.What)), $"cwpbulk{h.Crate.ID}", 600f, crew: true);
            return act;
        }

        /// <summary>Someone is on it now.</summary>
        private static void Began(Haul h, Character bot, AIObjectiveBulkHaul run, bool resident)
        {
            h.Bot = bot;
            h.Resident = resident;
            h.Run = run;
            h.TimedOut = false;
            h.RunSince = h.ProgressAt = Timing.TotalTime;
        }

        /// <summary>The run's own stop: hauling not allowed now, or stuck, or far too long (a failure).</summary>
        private static string AbortRun(Haul h)
        {
            if (WhyStop(h) is string why) { return why; }
            double now = Timing.TotalTime;
            if (h.Run?.Working != true) { h.ProgressAt = now; }
            if (now - h.RunSince < RunLimit && now - h.ProgressAt < StuckAfter) { return null; }
            h.TimedOut = true;
            return "大批搬運卡住了";
        }

        /// <summary>
        /// The run of <paramref name="bot"/> ended: finished, waiting for the machine, called away (the haul waits for the next
        /// hands, no penalty) or failed. A crate still in its hands is put down (BulkHaul.SetDown.cs).
        /// </summary>
        private static void Closed(Haul h, Character bot, bool interrupted, string why)
        {
            if (h.Bot != bot || bot == null) { return; }
            double now = Timing.TotalTime;
            var run = h.Run;
            h.Worked += now - h.RunSince;
            h.Bot = null;
            h.Run = null;
            h.IdleSince = now;
            StartLeft(h, bot);
            if (h.Crate != null && !h.Crate.Removed && h.Crate.GetRootInventoryOwner() == bot)
            {
                h.Leaving = bot;
                h.LeavingSince = now;
            }
            if (run != null && run.Finished) { End(h, run.Failure, now); return; }
            if (h.AwaitsMachine || h.Over) { return; }
            if (interrupted || run?.Failure == null && !h.TimedOut)
            {
                Journal.Note(Tag, $"{bot.Name} 放下大批搬運（{why}）：{h.What}，箱裡 {h.Load.Count}、還沒撿 {h.Left.Count}，有空的人再接手");
                return;
            }
            h.Failures++;
            string failed = run?.Failure ?? why;
            Journal.Note(Tag, $"{bot.Name} 大批搬運沒做成（{failed}）：{h.What}，{(h.Failures < MaxFailures ? "換人再試" : "不再試")}", always: true);
            if (!h.Resident) { FailMemory.Note(bot, h.Job.Offer.Key, EndCause.Failed, now, failed, 300f); }
        }

        // ---------------------------------------------------------------- the station's residents

        /// <summary>A haul wholly in our station, of nothing but plain station things: an idle resident takes it (true).</summary>
        private static bool OfferResident(Haul h)
        {
            if (!h.StationOnly || !Fixes.StationHands.On || StationHands.Holder(HandTag) != null) { return false; }
            if (!StationHands.MayTouch(h.Crate) || !h.Left.Concat(h.Load).All(StationHands.MayTouch)) { return false; }
            return StationHands.Offer(HandTag, (c, manager) =>
            {
                var run = new AIObjectiveBulkHaul(c, manager, h);
                Began(h, c, run, resident: true);
                return run;
            }, c => Empties.HandsForCrate(c, ofCrew: false) && WhyNoAccess(h, c) == null, RoomOf(h));
        }

        /// <summary>A resident's run has no lease: its end is seen here, and its own time limits.</summary>
        private static void FollowResident(Haul h, double now)
        {
            if (h.Bot == null || !h.Resident) { return; }
            string why = AbortRun(h);
            bool gone = StationHands.Holder(HandTag) != h.Bot || h.Run == null || h.Run.IsCompleted || h.Run.Abandon;
            if (why == null && !gone) { return; }
            var who = h.Bot;
            StationHands.Withdraw(HandTag, why ?? "做完了");
            Closed(h, who, !h.TimedOut && h.Run?.Failure == null, why ?? "叫去做別的");
        }
    }
}
