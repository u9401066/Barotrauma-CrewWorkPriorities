using Barotrauma;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The safe point: the queue of the kinds' callbacks (OnGrant, OnPark, OnResume, OnEnd, the owners' Ended, voiced lines),
    /// carried out from a bot's SortObjectives prefix before its modules run, never inside vanilla's target loops.
    /// </summary>
    internal static partial class WorkBoard
    {
        /// <summary>A queued action of a gone bot, or one waiting longer than this, runs at the first Apply of anyone after a tick.</summary>
        public const double StaleAfter = 2.0;
        /// <summary>Perf sub-slot: the queued actions and the executor's adjustments.</summary>
        internal const string PerfApply = "工作板：套用";

        /// <summary>One queued action.</summary>
        private readonly struct Pending
        {
            /// <summary>Whose Apply runs it (null: anyone's).</summary>
            public readonly Character Bot;
            /// <summary>The kind its exception counts against.</summary>
            public readonly WorkKind Kind;
            /// <summary>What to do.</summary>
            public readonly Action Act;
            /// <summary>When it was queued.</summary>
            public readonly double At;

            /// <summary>Builds one.</summary>
            public Pending(Character bot, WorkKind kind, Action act, double at)
            {
                Bot = bot;
                Kind = kind;
                Act = act;
                At = at;
            }
        }

        /// <summary>The queue, oldest first.</summary>
        private static List<Pending> queue => Mine.queue;
        /// <summary>The actions one Apply runs (reused).</summary>
        private static List<Pending> running => Mine.running;
        /// <summary>A tick ran since the last board-wide pass (gone bots' and stale actions).</summary>
        private static ref bool wideDue => ref Mine.wideDue;
        /// <summary>The Apply sub-slot.</summary>
        private static Perf.Slot applyPerf;
        /// <summary>Actions run since the round started.</summary>
        internal static int Applied { get => Mine.Applied; private set => Mine.Applied = value; }

        /// <summary>
        /// The safe point: called first in Heartbeat.SortObjectivesPrefix for <paramref name="bot"/> (before Modules.Tick):
        /// runs the actions queued for that bot and the board-wide ones, and after a tick those of gone bots and stale ones.
        /// Runs whatever the mode (an off switch's releases still need their callbacks).
        /// </summary>
        public static void Apply(AIObjectiveManager manager, Character bot)
        {
            // 2.22.2 (K4, SPEC §2.7, <ActuatorFixes labels>): CWP's objectives carry a crew-list label before vanilla sorts and sends the current one.
            CrewWorkPriorities.Labels.Stamp(manager);
            if (queue.Count == 0) { return; }
            long started = Perf.Begin();
            double now = GameClock.Now;
            bool wide = wideDue;
            wideDue = false;
            // Callbacks may queue more for the same bot (a release that ends a parked lease): a few passes.
            for (int pass = 0; pass < 3 && queue.Count > 0; pass++)
            {
                running.Clear();
                for (int i = 0; i < queue.Count; i++)
                {
                    var p = queue[i];
                    if (p.Bot == bot || p.Bot == null || (wide && (Gone(p.Bot) || now - p.At > StaleAfter))) { running.Add(p); }
                }
                if (running.Count == 0) { break; }
                queue.RemoveAll(p => p.Bot == bot || p.Bot == null || (wide && (Gone(p.Bot) || now - p.At > StaleAfter)));
                foreach (var p in running)
                {
                    Applied++;
                    try { p.Act(); }
                    catch (Exception e) { Strike(p.Kind, e); }
                }
                wide = false;
            }
            running.Clear();
            Perf.End(applyPerf ??= Perf.Part(PerfApply), started);
        }

        /// <summary>Queues an action for the bot's next <see cref="Apply"/> (null bot: the next Apply of anyone).</summary>
        public static void Defer(Character bot, Action action) => Queue(bot, WorkKind.None, action);

        /// <summary>Queues an action whose exception counts against <paramref name="kind"/>.</summary>
        internal static void Queue(Character bot, WorkKind kind, Action action)
        {
            if (action == null) { return; }
            queue.Add(new Pending(bot, kind, action, GameClock.Now));
        }

        /// <summary>The bot re-ranks its work at its next update (vanilla's own sort, never SortObjectives called here).</summary>
        internal static void Rerank(Character bot)
        {
            if (bot?.AIController is HumanAIController ai) { ai.SortTimer = 0f; }
        }

        /// <summary>Actions waiting now.</summary>
        internal static int Queued => queue.Count;

        /// <summary>The bot can't run its own Apply any more (removed, dead, no AI).</summary>
        private static bool Gone(Character bot) => bot == null || bot.Removed || bot.IsDead || bot.AIController is not HumanAIController;

        /// <summary>Forgets the queue (round start).</summary>
        private static void ClearQueue()
        {
            queue.Clear();
            running.Clear();
            wideDue = false;
            Applied = 0;
        }
    }
}
