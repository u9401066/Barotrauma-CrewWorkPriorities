// 2.21.1 (7a): who examines and reports through the roster. 2.22.9 (SPEC-2.22.9 §3.8, D-6.16): the surgeon's and the closer's
// picks (PickSurgeon, PickCloser with RosterSweep.PickWithFloor), the legacy free and <CareFixes surgeryroster> are deleted:
// who operates and who closes is the work board's grant (SurgeryJobs). Left here: the free tests of the scanner's examining
// and of the bedside speaker (Roster.Free: a free test, not a pick).
using Barotrauma;
using Microsoft.Xna.Framework;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Surgery's free tests through the roster (2.21.1, 7a): the medic whose scanner examines in passing and the one who says
    /// a patient is ready by the bed are asked through Roster.Free with work at the patient's room.
    /// </summary>
    internal static partial class Surgery
    {
        private const string ExamSite = "Surgery.Examine", ReadySite = "Surgery.BedReady";
        /// <summary>
        /// Surgery's need: work in the patient's room, on the main sub, both hands (orders, wounds and tools stay the site's own
        /// gates). Life when <paramref name="life"/> (an urgent operation, a patient with a death clock), else Support: an
        /// operation that can wait never reaches the life floor, so it never takes the ship's watch ashore.
        /// </summary>
        private static FreeNeed SurgeryNeed(Character p, bool life) =>
            new FreeNeed(WorkKind.Errand, life ? WorkClass.Life : WorkClass.Support, float.NaN, p?.CurrentHull, FreeFlags.MainSub | FreeFlags.BothHands | FreeFlags.AllowOrdered, FreeClaims.None);

        /// <summary>The patient has a death clock (Triage: finite seconds to death): the surgery job's Life class with an urgent plan.</summary>
        internal static bool Dying(Character p) => p != null && !double.IsInfinity(Triage.Of(p).Death) && !double.IsNaN(Triage.Of(p).Death);

        /// <summary>A caregiver whose scanner may examine patients in passing now (the roster's free test; it goes nowhere for it).</summary>
        private static bool ExamFree(Character m) =>
            Roster.Free(m, new FreeNeed(WorkKind.Errand, WorkClass.Support, float.NaN, null, FreeFlags.MainSub | FreeFlags.AllowOrdered, FreeClaims.None), ExamSite);

        /// <summary>
        /// Who says a patient is ready for surgery by the bed: the surgery job's lease holder, else a caregiver the roster finds
        /// free for the operation (one who would come), else the first able caregiver (the news is said either way).
        /// </summary>
        private static Character ReadySpeaker(Character patient)
        {
            bool Able(Character c) => Config.IsManagedBot(c) && WorldState.IsCaregiver(c) && !c.IsIncapacitated;
            if (SurgeryJobs.HolderOf(patient) is Character holder && Able(holder)) { return holder; }
            var need = SurgeryNeed(patient, Dying(patient));
            return Character.CharacterList.FirstOrDefault(c => Able(c) && c != patient && Roster.WhyNot(c, need, ReadySite) == null)
                ?? Character.CharacterList.FirstOrDefault(Able);
        }
    }
}
