// contract 2.22.7 C0 (SPEC-2.22.7 §3.7, BoardJobs wave 2); body K2. App/BoardKinds.Logistics calls Publish once a second as a
// board-job source (its own try and perf slot). A bot's own stray stack is one job pinned to that bot (ErrandSource.Tidy 36,
// Target the bot, WorkOffer.PinnedTo: no other bot may take it; the board still decides when, the bot's higher work wins),
// Rest at the old band (<Tidy priority> 20, or the blocked restock's rank up to <Tidy fullpriority> 45), class Chore, 0
// lives (A-7.5). The restock pass chooses the stack (Tidy.TryStart, the ladder's place and gate); the grant starts 2.22.6's
// move (AIObjectiveMoveItem, DropIfFails false; vanilla's cleanup with <Storage homes="false">) through the trip table at
// that priority (Cond.Peace), timed out after 180 s; the end is judged in Tidy.Trips.cs as 2.22.6's Settle did.
using Barotrauma;
using Microsoft.Xna.Framework;

namespace CrewWorkPriorities
{
    /// <summary>2.22.7 (K2): tidying as wave-2 board jobs pinned to the pocket owner.</summary>
    internal static partial class Tidy
    {
        /// <summary>The board's source number of tidying (ErrandSource.Tidy).</summary>
        private const int Source = (int)ErrandSource.Tidy;
        /// <summary>The report group (the round line 雜務's 整理).</summary>
        private const string Group = "整理";
        /// <summary>A chosen stack older than this is no longer offered (two scans and a little: the pass chooses again).</summary>
        private const double WantFor = 2 * ScanInterval + 2.0;

        /// <summary>
        /// Once a second (BoardJobs.Sources, &lt;BoardFixes jobswave2&gt; and &lt;Tidy enabled&gt;): each bot's chosen stack as a
        /// job pinned to it, while tidying may go on. No allocation (the jobs are built once per bot).
        /// </summary>
        internal static void Publish(double now)
        {
            if (!BoardJobs.Wave2 || !Settings.Enabled || !Config.Enabled || !Config.IsAuthority || states.Count == 0 || !ShipMode.Gate(ShipGate.ChoresNoBoarding)) { return; }
            foreach (var state in states.Values)
            {
                if (!Offered(state, now)) { continue; }
                var hull = state.WantTarget?.CurrentHull ?? state.Bot.CurrentHull;
                state.Job.Offer = BoardJobs.ChoreOffer(state.Bot.ID, Source, "整理口袋", "Tidy", state.WantPriority, WorkClass.Chore, hull, pinnedTo: state.Bot.ID);
                BoardJobs.Publish(state.Job);
            }
        }

        /// <summary>The board key of a bot's tidying.</summary>
        private static WorkKey KeyOf(Character bot) => new WorkKey(WorkKind.Job, bot.ID, Source);

        /// <summary>
        /// 2.22.8 (W5, &lt;BoardFixes jobswave2&gt;): the failure memory's sub-key of one stack in a bot's pocket (the job is the
        /// bot's, so the item's wait is kept per item, like 2.22.6's medical sub-keys: the lease core doesn't read it; the
        /// bot's own Ignored list still decides, same seconds). Entity ids are unique, so it never equals a bot's job key.
        /// </summary>
        private static WorkKey ItemKey(Item item) => new WorkKey(WorkKind.Job, item.ID, Source);

        /// <summary>The bot's chosen stack is still to be put away: fresh, still on the bot, no trip under way.</summary>
        private static bool Offered(State state, double now) =>
            state.Objective == null && state.Want != null && now - state.WantAt <= WantFor && !state.Want.Removed &&
            state.Want.GetRootInventoryOwner() == state.Bot && state.Bot is { Removed: false, IsDead: false } && Armory.LeftBe(state.Bot) == null;

        /// <summary>The bot's pinned job (built once with its state).</summary>
        private static BoardJob MakeJob(State state) => new BoardJob
        {
            Offer = default,
            Appraise = (bot, offer) => bot != state.Bot ? Appraisal.Blocked("只給自己") :
                BoardJobs.ChoreAppraisal(bot, state.WantTarget?.CurrentHull ?? bot.CurrentHull, Weights.Default.DefaultWork, WorkClass.Chore),
            ActFor = bot => ActFor(bot, state),
            Wanted = () => Settings.Enabled && (state.Objective != null || (ShipMode.Gate(ShipGate.ChoresNoBoarding) && Offered(state, GameClock.Now))),
            Closed = (bot, cause, why) => Closed(state, bot, cause, why),
            Group = Group,
        };

        /// <summary>
        /// The grant (or the old pick, right after the choice): the chosen stack still on the bot, then 2.22.6's move at the
        /// chosen priority. Null: not now (the stack went elsewhere, the peace is gone, the trip was refused).
        /// </summary>
        private static Actuation ActFor(Character bot, State state)
        {
            double now = GameClock.Now;
            var manager = (bot?.AIController as HumanAIController)?.ObjectiveManager;
            if (manager == null || bot != state.Bot || !ShipMode.Gate(ShipGate.ChoresNoBoarding) || !Offered(state, now)) { return null; }
            var item = state.Want;
            var target = state.WantTarget;
            if (target != null && (target.Removed || state.WantBox == null)) { return null; }
            // 2.26.0: chosen up to two scans ago: gone, or spoken for by now, and another is asked for before anybody sets out.
            if (target != null && !Storage.HasPlace(state.WantBox, item, bot))
            {
                state.WantBox = Storage.HomeFor(item, bot);
                state.WantTarget = target = state.WantBox?.Item;
                if (target == null)
                {
                    state.Want = null;
                    return null;
                }
            }
            AIObjective objective = target == null
                ? new AIObjectiveCleanupItem(item, bot, manager)
                : new AIObjectiveMoveItem(bot, item, manager, null, state.WantBox)
                {
                    TakeWholeStack = true,
                    // Can't put it in: it stays on the bot (judged when the trip ends), never dropped where it stands.
                    DropIfFails = false,
                    Equip = false
                };
            var act = BoardJobs.Carry(bot, objective, new TripInfo(GearKind.Stow, item.Name, state.WantPriority, Cond.Peace), lease => AbortTidy(state));
            if (act == null) { return null; }
            // 2.22.7 recheck 3 (r3a-2): only its own time limit is a failure; its other stops are the bot called away.
            act.AbortTimedOut = lease => state.TimedOut;
            state.Objective = objective;
            state.Item = item;
            state.Target = target;
            state.Started = now;
            state.TimedOut = false;
            state.StartGap = target != null ? Vector2.Distance(bot.WorldPosition, target.WorldPosition) : 0f;
            state.Want = state.WantTarget = null;
            state.WantBox = null;
            NoteTripItem(item);
            if (target != null) { Storage.NoteDecision(bot, item, target); }
            CarryLedger.NoteReturn(bot, item, now);
            if (BoardJobs.Wave2) { Log.Detail(LogArea.Board, $"[CWP 雜務] 整理口袋 {bot.Name}（只給自己；{item.Name}{(target != null ? $" → {target.Name}" : "")}）", Color.LightBlue); }
            return act;
        }

        /// <summary>
        /// The run's own stop after 180 s: a timeout while it was the bot's current work (a failure), else it waited behind
        /// other work all that time (called away, not a failure). 2.26.0: or its place is gone: it keeps the thing.
        /// </summary>
        private static string AbortTidy(State state)
        {
            // 2.26.2: a player is at its pockets, or was a moment ago: called away.
            if (state.Objective != null && Armory.LeftBe(state.Bot) is string left) { return left; }
            if (state.Objective != null && Storage.LostPlace(state.Target, state.Item, state.Bot) is string lost) { return lost; }
            if (state.Objective == null || GameClock.Now - state.Started < TripTimeout) { return null; }
            var manager = (state.Bot?.AIController as HumanAIController)?.ObjectiveManager;
            state.TimedOut = manager?.CurrentObjective == state.Objective;
            return manager == null ? "人不在了" : Storage.WhyOff(manager, state.Objective, true, TripTimeout);
        }
    }
}
