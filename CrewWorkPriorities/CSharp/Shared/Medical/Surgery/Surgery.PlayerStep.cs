// 2.25.2 (a player's second): what the operation a player is doing needs next, by the same planner and step machine as the bots' own
// (PlanFor, Next), on the limbs he has open. His sedation and his place are his business: only the item counts here. Review P3: a
// second who isn't sure says nothing. The crew knows an operation only from medical.xml and only what it has seen on the patient, so
// it is silent about a transplant or an amputation (<Never>), while nobody examined the patient (a cause only a scanner shows),
// and about an open patient in whom it never saw anything of its own to cure; the closing suture is named only after such an
// operation is done.
using Barotrauma;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>A player's own operation, read (2.25.2).</summary>
    internal static partial class Surgery
    {
        /// <summary>The open patients in whom the crew saw something it knows how to cure there (until they are closed).</summary>
        private static readonly HashSet<Character> knownCuts = new HashSet<Character>();
        /// <summary>Sawed bones: an amputation is under way.</summary>
        private static readonly Identifier SawedBones = "sawedbones".ToIdentifier();

        /// <summary>
        /// The item the next step of a player's operation on this patient takes (empty: not cut open, one of ours operates, a step to
        /// wait for, or the crew isn't sure what he does); <paramref name="urgent"/>: the operation is one that can't wait.
        /// </summary>
        internal static Identifier PlayerStep(Character p, out bool urgent)
        {
            urgent = false;
            var rules = MedicalKnowledge.SurgeryRules;
            if (rules == null || p?.CharacterHealth == null) { return Identifier.Empty; }
            var open = ops.ContainsKey(p) || !SurgeryStatesOn(p) ? null : OpenLimbs(p, rules);
            if (open == null || open.Count == 0) { knownCuts.Remove(p); return Identifier.Empty; }
            if (!Examined(p) || NotOurs(p)) { return Identifier.Empty; }
            var plan = PlanFor(Findings(p, true), MedicalKnowledge.Operations, SettingOn, null);
            plan.Limbs.RemoveAll(l => !open.Contains(l.Limb));
            if (plan.Empty) { return knownCuts.Contains(p) ? rules.Close : Identifier.Empty; }
            if (knownCuts.Count > 16) { knownCuts.Clear(); }
            knownCuts.Add(p);
            urgent = plan.Urgent;
            var op = new Op { Patient = p, Plan = plan, Started = Timing.TotalTime };
            op.Progress.Opened.UnionWith(open);
            var view = ViewOf(op, danger: false);
            view.Numb = view.NumbToStart = view.Safe = view.Deep = true;
            var next = Next(plan, rules, op.Progress, view);
            return next.Move == Move.Use ? next.Step.Item : next.Move is Move.Close or Move.Done ? rules.Close : Identifier.Empty;
        }

        /// <summary>Open for something the crew never does: an organ to replace or taken out, a limb to take off.</summary>
        private static bool NotOurs(Character p)
        {
            foreach (var a in p.CharacterHealth.GetAllAfflictions())
            {
                if (a.Strength > 0f && (a.Identifier == SawedBones || MedicalKnowledge.NeverNeed(a.Identifier, a.Strength) != null)) { return true; }
            }
            return false;
        }
    }
}
