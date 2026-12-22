using Barotrauma;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Jobs whose grants give nothing. 2.23.1 (play 12-22: 395 of 916 sweep grants, 176 of 251 ammunition grants and 58 of 126
    /// carry-backs ended at once with "沒得做了"): a source that offers work it can't start is asked again only after a while,
    /// longer each time, until a grant starts something. Never for life, ship or station work, nor a bot's own (pinned) work.
    /// </summary>
    internal static partial class BoardJobs
    {
        /// <summary>This many grants in a row that started nothing (one may just have been the wrong bot).</summary>
        private const int EmptyTries = 2;
        private const double EmptyWait = 60.0;
        private const double EmptyWaitMax = 600.0;
        /// <summary>An empty grant this long ago says nothing about now.</summary>
        private const double EmptyMemory = 900.0;
        /// <summary>The keys whose last grants started nothing: how many, when last, and not offered until when.</summary>
        private static readonly Dictionary<WorkKey, (int Count, double At, double Until)> emptied = new Dictionary<WorkKey, (int, double, double)>();

        /// <summary>Grants this round that started nothing.</summary>
        internal static int EmptyGrants { get; private set; }

        /// <summary>The key rests after empty grants. No allocation.</summary>
        private static bool RestsEmpty(WorkKey key) => emptied.Count > 0 && emptied.TryGetValue(key, out var e) && Timing.TotalTime < e.Until;

        /// <summary>A grant of the job started nothing.</summary>
        private static void NoteEmpty(BoardJob job)
        {
            EmptyGrants++;
            if (job == null || job.Offer.Class < WorkClass.Support || job.Offer.PinnedTo != 0) { return; }
            var key = job.Offer.Key;
            double now = Timing.TotalTime;
            int count = emptied.TryGetValue(key, out var e) && now - e.At < EmptyMemory ? e.Count + 1 : 1;
            double wait = count < EmptyTries ? 0.0 : Math.Min(EmptyWaitMax, EmptyWait * (1 << Math.Min(count - EmptyTries, 4)));
            if (emptied.Count > 512) { emptied.Clear(); }
            emptied[key] = (count, now, now + wait);
            if (wait > 0.0) { Journal.Verbose(Journal.Board, $"{job.Offer.Label}：連續 {count} 次派了人卻沒有能做的 → {wait:0} 秒內不再提出"); }
        }

        /// <summary>Round start: forgets the empty grants.</summary>
        private static void ResetEmpty()
        {
            emptied.Clear();
            EmptyGrants = 0;
        }
    }
}
