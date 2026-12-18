// contract 2.22.5 C0 (SPEC-2.22.5 §3.4 R4, §4.3). Owner after fan-out: K4 (the bodies: one BoardJobs job per unresolved clue,
// Sub = ErrandSource.Investigation (22), Target = the clue's id, Act = AIObjectiveInvestigate, Ship or Rest layer by §3.4;
// the clue machine's Offer/Withdraw; the counts for the round line 查看). Wiring: Publish in BoardJobs.Sources
// (App/BoardKinds.cs). Only while <IncidentFixes survey> is on (K4); off, the 2.22.4 pick runs. C0 body: neutral.
using Barotrauma;

namespace CrewWorkPriorities
{
    /// <summary>查看 on the work board (2.22.5 R4): clues as board jobs instead of the investigation's own pick.</summary>
    internal static partial class Investigation
    {
        /// <summary>Clues this round (the round line's N).</summary>
        internal static int ClueCount { get; private set; }
        /// <summary>Clues looked at this round (看過).</summary>
        internal static int Looked { get; private set; }
        /// <summary>Clues that expired this round (過期; RESULT clue_expired).</summary>
        internal static int Expired { get; private set; }
        /// <summary>Rooms recovery's upkeep round visited first this round (事故後先巡).</summary>
        internal static int SurveyedFirst { get; private set; }

        /// <summary>Once a second (BoardJobs.Sources, phase 6): one survey job per unresolved clue. C0: none.</summary>
        internal static void Publish(double now)
        {
        }

        /// <summary>A clue in <paramref name="hull"/> was looked at after <paramref name="since"/> (recovery's Survey item). C0: false.</summary>
        internal static bool SeenIn(Hull hull, double since) => false;

        /// <summary>Round start: forgets the counts (K4 calls it from Investigation.Reset).</summary>
        internal static void ResetBoard()
        {
            ClueCount = 0;
            Looked = 0;
            Expired = 0;
            SurveyedFirst = 0;
        }
    }
}
