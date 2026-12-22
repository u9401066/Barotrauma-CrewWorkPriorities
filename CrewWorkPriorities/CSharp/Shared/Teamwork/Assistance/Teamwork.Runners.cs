// contract 2.22.10.2 C0 (SPEC-2.22.10.2 §1.3, §2 C0 and K3.1; the scope proposal's WP-D): who may run an errand for a
// patient, and what the run costs that patient. Signature frozen at C0; owner after C0: K3, which fills the wait (a caregiver,
// a Treat or Surgery lease holder or the patient's planned surgeon costs the patient its absence, so it is chosen only when
// nobody else can go) and asks it in Resuscitation.HelpCost and the board's AppraiseHelp. K1's runner test
// (Teamwork.LifeSaver Usable) already calls it. C0 body: 2.22.10.1's test, no wait (behaviour-equal).
using Barotrauma;

namespace CrewWorkPriorities
{
    /// <summary>Teamwork's runner rule for medical errands (2.22.10.2 C0 contract, K3 fills).</summary>
    internal static partial class Teamwork
    {
        /// <summary>
        /// <paramref name="runner"/> may run an errand for <paramref name="patient"/>: a managed bot at home, able, not the patient,
        /// not badly hurt, not off duty, a hand free. <paramref name="waitSeconds"/>: what its run costs the patient in waiting
        /// (added to the runner's trip; 0 for an assistant or anyone the patient isn't waiting for). C0: always 0.
        /// </summary>
        internal static bool MayRun(Character runner, Character patient, out float waitSeconds)
        {
            waitSeconds = 0f;
            return runner != null && runner != patient && Config.IsManagedBot(runner) && WorldState.IsAvailable(runner) && HomeScope.IsAtHome(runner) &&
                !Casualty.IsWounded(runner) && !Triage.OffDuty(runner) && WorldState.HasHands(runner, both: false);
        }
    }
}
