using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>One crew member as the caregiver order sees it for one patient (plain values, built once a second by Patients.Board).</summary>
    internal readonly struct CareMember
    {
        /// <summary>The member's entity id.</summary>
        public readonly int Id;
        /// <summary>A caregiver: a medic, or the acting medic (WorldState.IsCaregiver).</summary>
        public readonly bool Caregiver;
        /// <summary>The acting medic (no medic available, the best first-aider stands in).</summary>
        public readonly bool Acting;
        /// <summary>Its profile lets it treat others (firstaid="true").</summary>
        public readonly bool FirstAid;
        /// <summary>Medical skill.</summary>
        public readonly float Medical;
        /// <summary>Vanilla's rescue distance to the patient in pixels (climbing counts double), as MedicDuty.MedicFirst measures.</summary>
        public readonly float Distance;
        /// <summary>Walking seconds to the patient plus the mind's personal term (0 at strength 0 and for an urgent patient).</summary>
        public readonly float Cost;
        /// <summary>
        /// Entity id of the patient it is treating right now (0: none). For this row's own patient only when it is at them
        /// (holding them, or within the handoff range): one still walking or fetching something is ranked like anyone else.
        /// </summary>
        public readonly int Treating;
        /// <summary>A caregiver free for this patient as MedicDuty.HasFreeMedicFor sees one (no order but first aid, not busy with something else).</summary>
        public readonly bool Free;
        /// <summary>May take this patient at all: fit, on duty, the rescue gate lets it go, the home scope allows it, it knows of them.</summary>
        public readonly bool Feasible;
        /// <summary>For a passenger or dweller: the passengers' rule lets it treat them (Passengers.MayTreat).</summary>
        public readonly bool MayTreatOutsider;

        /// <summary>Builds a member row.</summary>
        public CareMember(int id, bool caregiver, bool acting, bool firstAid, float medical, float distance, float cost, int treating, bool free, bool feasible, bool mayTreatOutsider)
        {
            Id = id;
            Caregiver = caregiver;
            Acting = acting;
            FirstAid = firstAid;
            Medical = medical;
            Distance = distance;
            Cost = cost;
            Treating = treating;
            Free = free;
            Feasible = feasible;
            MayTreatOutsider = mayTreatOutsider;
        }
    }

    /// <summary>One patient as the caregiver order sees them (plain values).</summary>
    internal readonly struct CarePatient
    {
        /// <summary>The patient's entity id.</summary>
        public readonly int Id;
        /// <summary>Their life is at stake now (Patients.IsUrgent or NeedsNoItem): the Life class.</summary>
        public readonly bool Life;
        /// <summary>The nearest one goes rather than the medic (a player, a passenger or dweller in care, or urgent: MedicDuty.MedicFirst).</summary>
        public readonly bool NearestFirst;
        /// <summary>A passenger or a dweller (Passengers.MayTreat decides who may treat them).</summary>
        public readonly bool Outsider;

        /// <summary>Builds a patient row.</summary>
        public CarePatient(int id, bool life, bool nearestFirst, bool outsider)
        {
            Id = id;
            Life = life;
            NearestFirst = nearestFirst;
            Outsider = outsider;
        }
    }

    /// <summary>
    /// The caregiver order of 2.21.0's Treat kind, on plain rows (no game type): whom the owner asks first for a patient.
    /// With &lt;Medical caregivers="profile"&gt; (the default) it is 2.20.7's precedence, which until now came out of each
    /// bot's own first-aid veto (FirstAidRules.RescueValidTargetPostfix): a caregiver already treating the patient keeps them,
    /// then a free caregiver (the acting medic is one; for the nearest-first patients only one no farther than the nearest
    /// first-aider or 150 px, MedicDuty.MedicFirst), a first-aider already at it (it gave way to a free caregiver in 2.20.7),
    /// the nearest first-aider not busy with someone else (lowest id on a tie), a first-aider busy with someone else, and
    /// last a caregiver busy with someone else. "At it" is being at the patient, not on the way. With
    /// caregivers="skill" (opt-in) the best medical skill among the free caregivers and first-aiders goes, and only for a
    /// life with none of them free the others (MedicalKnowledge.Limits still caps what a low skill gives).
    /// </summary>
    internal static partial class Patients
    {
        /// <summary>&lt;Medical caregivers="skill"&gt;: by medical skill instead of 2.20.7's order (false = "profile", the default and 2.20.7).</summary>
        public static bool CaregiversBySkill;

        /// <summary>Within this distance (px) of the patient a medic goes rather than a nearer first-aider (MedicDuty's handoff range).</summary>
        internal const float HandoffRange = 150f;

        /// <summary>Why the members in <see cref="CareOrder"/> are where they are (one word per step, Traditional Chinese, for the journal).</summary>
        internal enum CareStep
        {
            /// <summary>Already treating this patient: a caregiver (profile), anyone (skill).</summary>
            Sticky,
            /// <summary>A free caregiver.</summary>
            FreeCaregiver,
            /// <summary>The acting medic (2.21.0 review: a free one is a free caregiver, a busy or far one a busy caregiver; kept for the words).</summary>
            Acting,
            /// <summary>A first-aider already treating this patient (it backs off for a free caregiver, as in 2.20.7).</summary>
            StickyHelper,
            /// <summary>The nearest first-aider not busy with someone else.</summary>
            Helper,
            /// <summary>A first-aider busy with someone else (after the free ones).</summary>
            BusyHelper,
            /// <summary>The best medical skill (caregivers="skill").</summary>
            Skill,
            /// <summary>Someone without first aid in the profile (caregivers="skill", a life with nobody else free).</summary>
            Anyone,
            /// <summary>A caregiver busy with someone else (last).</summary>
            BusyCaregiver,
        }

        /// <summary>The journal's words for a step.</summary>
        internal static string StepText(CareStep step) => step switch
        {
            CareStep.Sticky => "原本就在處理",
            CareStep.FreeCaregiver => "有空的醫官",
            CareStep.Acting => "代理醫官",
            CareStep.StickyHelper => "急救員原本就在處理",
            CareStep.Helper => "最近的急救員",
            CareStep.BusyHelper => "急救員在忙別人",
            CareStep.Skill => "最會醫的有空的人",
            CareStep.Anyone => "沒有醫官也沒有急救員有空，最會醫的人",
            _ => "醫官在忙別人，排在最後",
        };

        /// <summary>
        /// Every feasible member for <paramref name="patient"/>, in the order the owner asks them (the first is the pick),
        /// each with the step that put it there. Deterministic: ties by lower id. Pure.
        /// </summary>
        internal static List<(int Id, CareStep Step)> CareOrder(in CarePatient patient, IReadOnlyList<CareMember> members, bool bySkill)
        {
            var order = new List<(int, CareStep)>();
            int pid = patient.Id;
            bool nearestFirst = patient.NearestFirst;
            var feasible = new List<CareMember>();
            foreach (var m in members)
            {
                if (m.Id != patient.Id && m.Feasible && (!patient.Outsider || m.MayTreatOutsider)) { feasible.Add(m); }
            }
            if (feasible.Count == 0) { return order; }
            var taken = new HashSet<int>();
            void Add(IEnumerable<CareMember> rows, CareStep step)
            {
                foreach (var m in rows)
                {
                    if (taken.Add(m.Id)) { order.Add((m.Id, step)); }
                }
            }
            if (bySkill)
            {
                // 1. Whoever is at it keeps it (caregivers first, then the lower id).
                Add(Sorted(feasible, m => m.Treating == pid, m => m.Caregiver ? 0f : 1f), CareStep.Sticky);
                // 2-4 by skill: the free caregivers and first-aiders, best medical skill first.
                int before = order.Count;
                Add(Sorted(feasible, m => (m.Caregiver || m.FirstAid) && Idle(m, pid), m => -m.Medical, m => m.Cost), CareStep.Skill);
                // A life with none of them free: the others, best skill first.
                if (patient.Life && order.Count == before) { Add(Sorted(feasible, m => !m.Caregiver && !m.FirstAid && Idle(m, pid), m => -m.Medical, m => m.Cost), CareStep.Anyone); }
            }
            else
            {
                // 1. A caregiver at it keeps it.
                Add(Sorted(feasible, m => m.Treating == pid && m.Caregiver, m => m.Distance), CareStep.Sticky);
                // The nearest first-aider free for this patient: one busy with someone else isn't coming (in 2.20.7 MedicFirst
                // weighed the medic against the first-aider about to take the patient, never one at another's side), so it
                // doesn't push a medic on its way down the order below itself.
                float nearestHelper = float.PositiveInfinity;
                foreach (var m in feasible)
                {
                    if (!m.Caregiver && m.FirstAid && Idle(m, pid)) { nearestHelper = Math.Min(nearestHelper, m.Distance); }
                }
                // 2. A free caregiver, the acting medic too (WorldState.IsCaregiver); for a nearest-first patient only one as close
                // as the nearest free first-aider (MedicDuty.MedicFirst). A busy or far one, acting or not, comes last (2.20.7's
                // HasFreeMedicFor asked the same of the acting medic: a far one never kept a near first-aider off an urgent patient).
                Add(Sorted(feasible, m => m.Caregiver && m.Free && (!nearestFirst || m.Distance <= Math.Max(nearestHelper, HandoffRange)), m => m.Distance), CareStep.FreeCaregiver);
                // 3. A first-aider at it keeps it unless a caregiver is free for the patient (2.20.7: it backs off then; lowest id among several).
                Add(Sorted(feasible, m => m.Treating == pid && !m.Caregiver, m => 0f), CareStep.StickyHelper);
                // 4. The nearest first-aider not busy with someone else (lowest id on a tie), then those who are.
                Add(Sorted(feasible, m => !m.Caregiver && m.FirstAid && Idle(m, pid), m => m.Cost), CareStep.Helper);
                Add(Sorted(feasible, m => !m.Caregiver && m.FirstAid, m => m.Cost), CareStep.BusyHelper);
            }
            // Last: a caregiver busy with someone else (in 2.20.7 the medic came once it was done).
            Add(Sorted(feasible, m => m.Caregiver, m => m.Distance), CareStep.BusyCaregiver);
            return order;
        }

        /// <summary>The pick: the first of <see cref="CareOrder"/> (0: nobody can). Pure.</summary>
        internal static int PickCaregiver(in CarePatient patient, IReadOnlyList<CareMember> members, bool bySkill)
        {
            var order = CareOrder(patient, members, bySkill);
            return order.Count == 0 ? 0 : order[0].Id;
        }

        /// <summary>Not treating anyone, or only this patient.</summary>
        private static bool Idle(in CareMember m, int patient) => m.Treating == 0 || m.Treating == patient;

        /// <summary>The rows that pass, ordered by the keys and then by the lower id.</summary>
        private static IEnumerable<CareMember> Sorted(List<CareMember> rows, Func<CareMember, bool> where, Func<CareMember, float> key, Func<CareMember, float> then = null)
        {
            var picked = new List<CareMember>();
            foreach (var m in rows)
            {
                if (where(m)) { picked.Add(m); }
            }
            picked.Sort((a, b) =>
            {
                int c = key(a).CompareTo(key(b));
                if (c == 0 && then != null) { c = then(a).CompareTo(then(b)); }
                return c != 0 ? c : a.Id.CompareTo(b.Id);
            });
            return picked;
        }
    }
}
