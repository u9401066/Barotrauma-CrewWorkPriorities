using Barotrauma;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Jobs whose grants give nothing. 2.23.1 (play 12-22: 395 of 916 sweep grants, 176 of 251 ammunition grants and 58 of 126
    /// carry-backs ended at once with "沒得做了"): a source that offers work it can't start is asked again only after a while,
    /// longer each time, until a grant starts something. Never for life, ship or station work, nor a bot's own (pinned) work,
    /// nor a source that waits by itself (<see cref="BoardJob.OwnWait"/>). 2.25.0 (review): what rests is the need, not the
    /// key: a key that stands for many needs names the one it is about now (<see cref="BoardJob.About"/>), and a rest is over
    /// as soon as the same work is offered as something more urgent.
    /// </summary>
    internal static partial class BoardJobs
    {
        /// <summary>This many grants in a row that started nothing (one may just have been the wrong bot).</summary>
        private const int EmptyTries = 2;
        private const double EmptyWait = 60.0;
        private const double EmptyWaitMax = 600.0;
        /// <summary>An empty grant this long ago says nothing about now.</summary>
        private const double EmptyMemory = 900.0;
        /// <summary>The needs whose last grants started nothing: how many, when last, and not offered until when.</summary>
        private static readonly Dictionary<(WorkKey Key, object About), (int Count, double At, double Until)> emptied = new Dictionary<(WorkKey, object), (int, double, double)>();

        /// <summary>Grants this round that started nothing.</summary>
        internal static int EmptyGrants { get; private set; }

        /// <summary>The work, as it is offered now, may rest at all: a shared chore or help whose source has no wait of its own.</summary>
        private static bool MayRest(BoardJob job) => !job.OwnWait && job.Offer.Class >= WorkClass.Support && job.Offer.PinnedTo == 0;

        /// <summary>
        /// The need rests after empty grants. Offered as life, ship or station work, or pinned to its bot, it does not, and
        /// what is remembered of it as a chore is forgotten. No allocation.
        /// </summary>
        private static bool RestsEmpty(BoardJob job)
        {
            if (emptied.Count == 0 || !emptied.TryGetValue((job.Offer.Key, job.About), out var e)) { return false; }
            if (MayRest(job)) { return Timing.TotalTime < e.Until; }
            emptied.Remove((job.Offer.Key, job.About));
            return false;
        }

        /// <summary>A grant started something: the need has no empty grants behind it.</summary>
        private static void NoteStarted(BoardJob job) => emptied.Remove((job.Offer.Key, job.About));

        /// <summary>A grant of the job started nothing.</summary>
        private static void NoteEmpty(BoardJob job)
        {
            EmptyGrants++;
            if (job == null || !MayRest(job)) { return; }
            var key = (job.Offer.Key, job.About);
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
