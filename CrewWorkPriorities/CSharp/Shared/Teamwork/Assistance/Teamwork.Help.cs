// contract 2.22.8 C0 (SPEC-2.22.8 §3.6, D-8.18, §4.3); body K4. Teamwork's non-medical errands (take-over, supply, clear
// path, ammo share) as BoardJobs (Sub = ErrandSource.Teamwork 19, Support class, appraised by PickHelper's rules), the claim
// kept behind <BoardFixes helpboard="false">. App/BoardKinds adds HelpJobs to BoardJobs.Sources. C0: nothing (the claims run).
namespace CrewWorkPriorities
{
    /// <summary>2.22.8 (K4): Teamwork's help jobs on the board.</summary>
    internal static partial class Teamwork
    {
        /// <summary>Publishes this second's help jobs (a BoardJobs source). C0 stub: nothing.</summary>
        internal static void HelpJobs(double now)
        {
        }
    }
}
