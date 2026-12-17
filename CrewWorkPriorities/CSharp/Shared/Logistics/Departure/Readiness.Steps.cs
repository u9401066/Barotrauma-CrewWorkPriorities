using Barotrauma;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 2.22.2 (SPEC §3.3, ADDENDUM §25; switch &lt;RuntimeFixes snapshot&gt;): the checklist is built one requirement per frame
    /// instead of in one call (the 12-17 round: 102.3 ms in one departure check, 「出航安全檢查」). A reader asks for a list at
    /// most so old (<see cref="Fresh"/>); when there is none, a build starts and the module's beat advances it one step
    /// per frame (<see cref="Step"/>); the reader asks again on its next beat. It is said once per port stay, so a list a
    /// few frames late changes nothing. With the switch off everything is built at once, as before.
    /// </summary>
    internal static partial class Readiness
    {
        /// <summary>The build in progress (null: none).</summary>
        private static IEnumerator<int> stepping;
        /// <summary>The lists the build in progress fills.</summary>
        private static List<string> stepProblems, stepAll;
        /// <summary>The frame of the last step (game seconds; one step per frame).</summary>
        private static double lastStep = double.NaN;

        /// <summary>
        /// A list built at most <paramref name="maxAge"/> seconds ago (a copy); false, and a build is started when none is
        /// running, when there is none that fresh.
        /// </summary>
        internal static bool Fresh(double maxAge, out List<string> problems)
        {
            double now = Timing.TotalTime;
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
            problems = null;
            return false;
        }

        /// <summary>Advances the build in progress by one requirement, at most once per frame; done: it becomes the cached list.</summary>
        private static void Step()
        {
            if (stepping == null || Submarine.MainSub == null) { return; }
            double now = Timing.TotalTime;
            if (now == lastStep) { return; }
            lastStep = now;
            bool more;
            try { more = stepping.MoveNext(); }
            catch (Exception e)
            {
                ModLog.Error("Readiness.Step", e);
                stepping = null;
                return;
            }
            if (more) { return; }
            cachedProblems = stepProblems;
            cachedAt = now;
            stepping = null;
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
