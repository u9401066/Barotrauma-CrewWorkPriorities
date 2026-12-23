using Barotrauma;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 2.22.1 (母港自主): the empties routine's part in the home loop. Read-only counters: the home backlog's "空罐" (trips
    /// under way, plus what the pass under way may still move: an item that waits in place for a refill shelf is no job),
    /// and for the docked summary what the last pass left waiting in place and the spent fuel rods with no way out (the
    /// rod's recycle recipe needs uranium; never scrapped by itself: the player decides, by the decon bin). Docked at home
    /// with &lt;HomeFixes stationtidy&gt;, the pass's console line leaves the waiting ones out (the summary says them once).
    /// </summary>
    internal static partial class Empties
    {
        /// <summary>The words of the plan that leaves a spent tank or cell in its cabinet for a shelf (Empties.Plan).</summary>
        private const string WaitWord = "原地等";
        /// <summary>A reactor's fuel (vanilla's tag): a spent one is a rod.</summary>
        private static readonly Identifier ReactorFuelTag = "reactorfuel".ToIdentifier();
        /// <summary>The last pass: left waiting in place, spent rods left, everything left.</summary>
        private static ref int lastWaiting => ref Mine.lastWaiting;
        private static ref int lastRods => ref Mine.lastRods;
        private static ref int lastLeft => ref Mine.lastLeft;

        /// <summary>Round start (from ResetPass): the counters, and the backlog's source (idempotent: the same name replaces).</summary>
        private static void ResetHome()
        {
            lastWaiting = lastRods = lastLeft = 0;
            HomeBacklog.Register("空罐", () => DueCount);
        }

        /// <summary>A pass ended: what it left waiting, the rods it couldn't place, everything it left.</summary>
        private static void NotePass(int waiting, int rods, int left)
        {
            lastWaiting = waiting;
            lastRods = rods;
            lastLeft = left;
        }

        /// <summary>The home backlog: trips under way, plus what the pass under way may still move (less what the last pass left).</summary>
        internal static int DueCount => !Settings.Enabled ? 0 : tripJobs.Count + (pass == null ? 0 : System.Math.Max(0, pass.Queue.Count - lastLeft));

        /// <summary>The docked summary: spent tanks and cells the last pass left in their cabinets for a refill shelf ("原地等").</summary>
        internal static int WaitingInPlace => Settings.Enabled ? lastWaiting : 0;

        /// <summary>The docked summary: spent fuel rods the last pass could neither recycle nor scrap (the player's call).</summary>
        internal static int SpentRodsLeft => Settings.Enabled ? lastRods : 0;

        /// <summary>The pass line leaves the waiting ones out: docked at home (2.22.9: stationtidy retired, always on).</summary>
        private static bool QuietWaiting => HomeScope.Joined;
    }
}
