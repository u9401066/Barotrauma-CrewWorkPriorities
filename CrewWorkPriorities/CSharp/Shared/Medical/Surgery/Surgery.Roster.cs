// 2.21.1 (7a): who examines and reports through the roster. 2.22.9 (SPEC-2.22.9 §3.8, D-6.16): the surgeon's and the closer's
// picks (PickSurgeon, PickCloser with RosterSweep.PickWithFloor), the legacy free and <CareFixes surgeryroster> are deleted:
// who operates and who closes is the work board's grant (SurgeryJobs). Left here: the free tests of the scanner's examining
// and of the bedside speaker (Roster.Free: a free test, not a pick) and the reactor hand-over line of a granted surgeon.
using Barotrauma;
using Microsoft.Xna.Framework;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Surgery's free tests through the roster (2.21.1, 7a): the medic whose scanner examines in passing and the one who says
    /// a patient is ready by the bed are asked through Roster.Free with work at the patient's room. A reactor warden the
    /// board grants an operation (its tether dropped by the grant, Leases.Admit's GrantAndDropTether) says so on the radio
    /// ("先去開刀，反應爐交給[who]。"), naming whoever holds the tether's task a few seconds later.
    /// </summary>
    internal static partial class Surgery
    {
        private const string ExamSite = "Surgery.Examine", ReadySite = "Surgery.BedReady";
        /// <summary>Seconds after a hand-over the line waits for someone to take the tether's task before it says nobody did.</summary>
        private const double HandoffWait = 5.0;
        /// <summary>A hand-over named within this many seconds of the grant counts as the same assignment (同一次分派).</summary>
        private const double SameSolve = 1.5;

        /// <summary>A tether handed over for an operation: its task's key, its label and when (the line is said once someone holds it, or after <see cref="HandoffWait"/>).</summary>
        private static readonly Dictionary<Character, (WorkKey Key, string Label, double At)> handoffs = new Dictionary<Character, (WorkKey, string, double)>();

        /// <summary>
        /// Surgery's need: work in the patient's room, on the main sub, both hands (orders, wounds and tools stay the site's own
        /// gates). Life when <paramref name="life"/> (an urgent operation, a patient with a death clock), else Support: an
        /// operation that can wait never reaches the life floor, so it never takes the reactor's warden.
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

        /// <summary>
        /// The board granted <paramref name="bot"/> a surgery job and dropped its tether (<paramref name="key"/>, <paramref name="label"/>)
        /// for it: the radio line waits for the tether's next holder (<see cref="SayHandoffs"/>).
        /// </summary>
        internal static void NoteHandoff(Character bot, WorkKey key, string label, double now)
        {
            if (bot == null) { return; }
            if (handoffs.Count > 16) { handoffs.Clear(); }
            handoffs[bot] = (key, label, now);
            Audit.Count(Audit.Mechanism.Surgery, "顧爐的人去開刀（工作板放下栓繩）");
        }

        /// <summary>
        /// Once a second: a warden that went to operate says who took its tether's task ("先去開刀，反應爐交給[who]。"), or after
        /// <see cref="HandoffWait"/> s that it was handed over ("先去開刀，反應爐先交出去。"); one that got the task straight back
        /// says nothing (one console line names the warden's bid).
        /// </summary>
        private static void SayHandoffs(double now)
        {
            if (handoffs.Count == 0) { return; }
            foreach (var (bot, h) in handoffs.ToList())
            {
                var next = Leases.Holder(h.Key)?.Bot;
                bool named = next != null && next != bot;
                if (!named && next != bot && now - h.At < HandoffWait) { continue; }
                handoffs.Remove(bot);
                if (bot.Removed || bot.IsDead) { continue; }
                if (next == bot)
                {
                    // The warden's bid gave the tether straight back (it was nearest the reactor): nothing was handed over, nothing to say.
                    Audit.Count(Audit.Mechanism.Surgery, "交出栓繩又接回");
                    Log.Detail(LogArea.Medical, $"[CWP 手術] {bot.Name} 交出{h.Label}後又接回來了（機制：燃料留守的出價），不說交接", Color.LightBlue);
                    continue;
                }
                string text = named ? Lines.Get("care.surgery.handoff", "先去開刀，反應爐交給[who]。", ("who", next.DisplayName))
                    : Lines.Get("care.surgery.handoff.none", "先去開刀，反應爐先交出去。");
                Speech.Say(bot, Talk.Report, Topic.Medic, text, $"cwpophandoff{bot.ID}", 60f);
                // 2.22.9 (§10.1): the F3 line of the hand-over; the same solve when the next holder was granted at once.
                string when = !named ? "還沒有人接" : now - h.At <= SameSolve ? "同一次分派" : $"{now - h.At:0} 秒後";
                Log.Detail(LogArea.Medical, $"[CWP 手術] {h.Label}的 {bot.Name} 去開刀 → {(named ? $"交給 {next.Name}" : "交出去了")}（{when}）", Color.LightBlue);
            }
        }
    }
}
