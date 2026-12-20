// target: CrewWorkPriorities/CSharp/Shared/Medical/Surgery/SurgeryJobs.cs (the spec's Surgery.Board.cs: a file is named after its type)
// contract 2.22.9 C0 (SPEC-2.22.9 §3.8, §4.3): the surgeon and the closer as BoardJobs (kind Job, Sub ErrandSource.Surgery
// and ErrandSource.SurgeryClose, keyed by the patient). Owner after C0: K2, which fills Offer (offer, wanted, appraise with
// SurgeonGate, act with AIObjectiveOperate, ended) and asks the integrator (NOTES) to call it from the board publishers.
// C0: nothing is published; the surgeon is still Surgery.Roster's pick.
namespace CrewWorkPriorities
{
    /// <summary>The surgery jobs on the work board (2.22.9 §3.8): the operation and the closing, each one BoardJob per patient.</summary>
    internal static class SurgeryJobs
    {
        /// <summary>The operate job's source number (kind Job's Sub).</summary>
        internal const int OperateSource = (int)ErrandSource.Surgery;
        /// <summary>The closer's job source number (kind Job's Sub).</summary>
        internal const int CloseSource = (int)ErrandSource.SurgeryClose;

        /// <summary>
        /// Publishes this second's surgery and closing jobs (BoardJobs.Publish), once a second from the board publishers. C0
        /// stub: publishes nothing (K2 fills it).
        /// </summary>
        internal static void Offer() { }
    }
}
