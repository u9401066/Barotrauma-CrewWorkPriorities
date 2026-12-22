// 2.22.1 P1 home loop: vanilla's cleanup spinning at home counts as idle (SPEC §3.3), its cap under a home job, and each
// bot's idle clock (monitor I9). Sampled in the per-bot hook (each bot's SortObjectives, about once a second).
using Barotrauma;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>The cleanup's spin, the idle-like rule and cap, and how long each bot has been idle this stay.</summary>
    internal static partial class HomeLoop
    {
        /// <summary>A cleanup whose target was dropped unfinished this many times ...</summary>
        private const int SpinCount = 3;
        /// <summary>... within this many seconds is spinning (vanilla's loop starting and dropping a target it may not take).</summary>
        private const double SpinWindow = 30.0;

        /// <summary>One bot's cleanup samples: the target objective seen last and when targets were dropped unfinished.</summary>
        private sealed class Spin
        {
            /// <summary>The cleanup's current target objective at the last sample (null: the cleanup wasn't current).</summary>
            public AIObjective Last;
            /// <summary>When a target objective was dropped unfinished (oldest first, within <see cref="SpinWindow"/>).</summary>
            public readonly List<double> Drops = new List<double>(4);
        }

        /// <summary>The bots' cleanup samples (at home only).</summary>
        private static readonly Dictionary<Character, Spin> spins = new Dictionary<Character, Spin>();
        /// <summary>Since when each managed bot's current objective has been idle-like this stay (no entry: busy).</summary>
        private static readonly Dictionary<Character, double> idleSince = new Dictionary<Character, double>();

        /// <summary>
        /// While docked, an objective that only looks busy (vanilla's cleanup spinning on refused items) counts as idle for
        /// the roster's free test (wired into Roster.IdleLike in App/RosterClaims.cs): an unordered AIObjectiveCleanupItems
        /// that dropped <see cref="SpinCount"/> targets unfinished within <see cref="SpinWindow"/> s, or whose current target
        /// the take gate refuses (a player's, a resident's: TakeGate.Judge). False away from home and with &lt;HomeFixes loop&gt; off.
        /// </summary>
        public static bool IdleLike(AIObjective objective)
        {
            if (objective is not AIObjectiveCleanupItems loop || Mode == HomeMode.Away) { return false; }
            var bot = objective.character;
            var manager = objective.objectiveManager;
            if (bot == null || manager == null || manager.IsOrder(objective)) { return false; }
            if (Spinning(bot, Timing.TotalTime)) { return true; }
            return loop.CurrentSubObjective is AIObjectiveCleanupItem target && target.item != null && TakeGate.Judge(target.item) != PlayerFirstVerdict.Free;
        }

        /// <summary>
        /// The cap on vanilla's cleanup (PriorityRules) for a bot holding a Deliver or Restock lease while docked: &lt;HomeFixes
        /// jobpriority&gt; − 1, so the spin doesn't pre-empt the home job. 2.23.0 (K1, play 12-21): the same for a board chore (a Job
        /// lease: a generator's fuel, a tank, a sweep), one below its own objective: the profile's tidying (about 41) kept a
        /// bot off the swap it had been granted (30) until its time was up. NaN: no cap (another objective, an order, no such lease).
        /// </summary>
        internal static float CleanupCap(AIObjective objective)
        {
            if (objective is not AIObjectiveCleanupItems || Mode == HomeMode.Away) { return float.NaN; }
            var bot = objective.character;
            var manager = objective.objectiveManager;
            if (manager == null || manager.IsOrder(objective) || !Config.IsManagedBot(bot)) { return float.NaN; }
            var lease = Leases.Of(bot);
            if (lease == null) { return float.NaN; }
            if (lease.Kind == WorkKind.Deliver || lease.Kind == WorkKind.Restock) { return Fixes.HomeJobPriority.Value - 1f; }
            return lease.Kind == WorkKind.Job ? BelowJob(lease.Objective, manager) : float.NaN;
        }

        /// <summary>One below a granted chore's objective while it is alive on the bot (NaN: gone, given up, or ranked at the bottom).</summary>
        private static float BelowJob(AIObjective job, AIObjectiveManager manager)
        {
            if (job == null || job.IsCompleted || job.Abandon || !manager.Objectives.Contains(job)) { return float.NaN; }
            float own = Executor.Trips.TryGet(job, out var trip) ? Executor.Trips.PriorityFor(trip) : job.Priority;
            return own > 1f ? own - 1f : float.NaN;
        }

        /// <summary>The bot's cleanup dropped <see cref="SpinCount"/> targets unfinished in the last <see cref="SpinWindow"/> s.</summary>
        internal static bool Spinning(Character bot, double now)
        {
            if (bot == null || !spins.TryGetValue(bot, out var s)) { return false; }
            Prune(s, now);
            return s.Drops.Count >= SpinCount;
        }

        /// <summary>Since when the bot has been idle-like this stay (NaN: busy, or not sampled at home).</summary>
        internal static double IdleSince(Character bot) => bot != null && idleSince.TryGetValue(bot, out double since) ? since : double.NaN;

        /// <summary>
        /// One bot's sample at home: a cleanup target objective that left the loop's list unfinished (removed by the loop's
        /// sync: its target turned invalid; or given up) since the last sample is a drop; and the idle clock (idle,
        /// standing by, or the roster's idle-like).
        /// </summary>
        private static void Sample(AIObjectiveManager manager, Character bot, double now)
        {
            if (Stay == HomeMode.Away || manager == null || bot == null || !Config.IsManagedBot(bot)) { return; }
            var current = manager.CurrentObjective;
            if (current is AIObjectiveCleanupItems loop && !manager.IsOrder(loop))
            {
                if (!spins.TryGetValue(bot, out var s))
                {
                    if (spins.Count > 64) { spins.Clear(); }
                    spins[bot] = s = new Spin();
                }
                var target = loop.CurrentSubObjective;
                var last = s.Last;
                if (last != null && target != last && !last.IsCompleted && (last.Abandon || !Contains(loop, last))) { s.Drops.Add(now); }
                s.Last = target;
                Prune(s, now);
            }
            else if (spins.TryGetValue(bot, out var other)) { other.Last = null; }
            bool idle = current == null || current is AIObjectiveIdle || Roster.IdleLike(current);
            if (!idle) { idleSince.Remove(bot); }
            else if (!idleSince.ContainsKey(bot)) { idleSince[bot] = now; }
        }

        /// <summary>The objective is still among the loop's target objectives.</summary>
        private static bool Contains(AIObjective loop, AIObjective sub)
        {
            foreach (var o in loop.SubObjectives) { if (o == sub) { return true; } }
            return false;
        }

        /// <summary>Drops older than <see cref="SpinWindow"/> forgotten.</summary>
        private static void Prune(Spin s, double now)
        {
            while (s.Drops.Count > 0 && now - s.Drops[0] > SpinWindow) { s.Drops.RemoveAt(0); }
        }

        /// <summary>The idle step: away, the samples are forgotten (a new stay starts afresh); gone bots dropped.</summary>
        private static void StepIdle(double now)
        {
            if (Stay == HomeMode.Away)
            {
                spins.Clear();
                idleSince.Clear();
                return;
            }
            if (idleSince.Count == 0) { return; }
            List<Character> gone = null;
            foreach (var c in idleSince.Keys)
            {
                if (c.Removed || c.IsDead) { (gone ??= new List<Character>()).Add(c); }
            }
            if (gone != null) { foreach (var c in gone) { idleSince.Remove(c); spins.Remove(c); } }
        }

        /// <summary>Round start: no samples.</summary>
        private static void ResetIdle()
        {
            spins.Clear();
            idleSince.Clear();
        }
    }
}
