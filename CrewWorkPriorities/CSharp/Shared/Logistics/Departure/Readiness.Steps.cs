using Barotrauma;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 2.22.2 (SPEC §3.3, ADDENDUM §25; switch &lt;RuntimeFixes snapshot&gt;): the checklist is built one requirement per frame
    /// instead of in one call (the 12-17 round: 102.3 ms in one departure check, 「出航安全檢查」). A reader asks for a list at
    /// most so old (<see cref="Fresh"/>); when there is none, a build starts and the module's beat advances it one step
    /// per frame (<see cref="Step"/>); the reader asks again on its next beat. It is said once per port stay, so a list a
    /// few frames late changes nothing. With the switch off everything is built at once, as before. 2.22.4 (K1, §3.6 task 6;
    /// &lt;RuntimeFixes slicer&gt;): while the frame driver runs, the build is a spread job (several requirements a frame within
    /// &lt;RuntimeFixes slicedms&gt;, in the frame's headroom) instead of one requirement per module beat.
    /// </summary>
    internal static partial class Readiness
    {
        /// <summary>The build in progress (null: none).</summary>
        private static ref IEnumerator<int> stepping => ref Mine.stepping;
        /// <summary>The lists the build in progress fills.</summary>
        private static ref List<string> stepProblems => ref Mine.stepProblems;
        private static ref List<string> stepAll => ref Mine.stepAll;
        /// <summary>The frame of the last step (game seconds; one step per frame).</summary>
        private static ref double lastStep => ref Mine.lastStep;

        /// <summary>
        /// A list built at most <paramref name="maxAge"/> seconds ago (a copy); false, and a build is started when none is
        /// running, when there is none that fresh.
        /// </summary>
        internal static bool Fresh(double maxAge, out List<string> problems)
        {
            double now = GameClock.Now;
            if (cachedProblems != null && now >= cachedAt && now - cachedAt <= maxAge)
            {
                problems = cachedProblems.ToList();
                return true;
            }
            if (stepping == null)
            {
                stepProblems = new List<string>();
                stepAll = new List<string>();
                stepping = Build(stepProblems, stepAll).GetEnumerator();
            }
            // 2.22.4: with the frame driver running, the build is its spread job (said once; Step keeps it going otherwise).
            if (Spread.Active && !Spread.Running(JobName)) { Spread.Add(JobName, Job, 0f, JobFresh); }
            problems = null;
            return false;
        }

        /// <summary>The spread job's name: its time counts where the module's did (「出港前整備」).</summary>
        private const string JobName = "出港前整備";
        /// <summary>A build longer than this (game seconds) is counted stale: the departure check's age limit.</summary>
        private const double JobFresh = 10.0;

        /// <summary>
        /// Advances the build in progress by one requirement, at most once per frame; done: it becomes the cached list. 2.22.4:
        /// while the frame driver runs the build is its spread job instead (started here if a build began before the driver).
        /// </summary>
        private static void Step()
        {
            if (stepping == null || Submarine.MainSub == null) { return; }
            if (Spread.Active)
            {
                if (!Spread.Running(JobName)) { Spread.Add(JobName, Job, 0f, JobFresh); }
                return;
            }
            double now = GameClock.Now;
            if (now == lastStep) { return; }
            lastStep = now;
            StepOnce(now);
        }

        /// <summary>The build as a spread job: one requirement per MoveNext until it is done (or gone).</summary>
        private static IEnumerator Job()
        {
            while (StepOnce(GameClock.Now)) { yield return null; }
        }

        /// <summary>One requirement of the build in progress; false when there is none left (done: the cached list; failed: dropped).</summary>
        private static bool StepOnce(double now)
        {
            if (stepping == null || Submarine.MainSub == null) { return false; }
            bool more;
            try { more = stepping.MoveNext(); }
            catch (Exception e)
            {
                ModLog.Error("Readiness.Step", e);
                stepping = null;
                return false;
            }
            if (more) { return true; }
            cachedProblems = stepProblems;
            cachedAt = now;
            stepping = null;
            return false;
        }

        /// <summary>Round start: no build carried over.</summary>
        private static void ResetSteps()
        {
            stepping = null;
            stepProblems = stepAll = null;
            lastStep = double.NaN;
        }
    }
}
