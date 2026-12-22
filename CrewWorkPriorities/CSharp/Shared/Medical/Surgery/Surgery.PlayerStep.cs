// 2.25.2 (a player's second): what the operation a player is doing needs next, by the same planner and step machine as the bots' own
// (PlanFor, Next), on the limbs he has open. His sedation and his place are his business: only the item counts here. Nothing the
// crew knows of to cure in there: the suture that closes it.
using Barotrauma;

namespace CrewWorkPriorities
{
    /// <summary>A player's own operation, read (2.25.2).</summary>
    internal static partial class Surgery
    {
        /// <summary>The item the next step of a player's operation on this patient takes (empty: not cut open, one of ours operates, or a step to wait for).</summary>
        internal static Identifier PlayerStep(Character p)
        {
            var rules = MedicalKnowledge.SurgeryRules;
            if (rules == null || p?.CharacterHealth == null || ops.ContainsKey(p) || !SurgeryStatesOn(p)) { return Identifier.Empty; }
            var open = OpenLimbs(p, rules);
            if (open.Count == 0) { return Identifier.Empty; }
            var plan = PlanFor(Findings(p, Examined(p)), MedicalKnowledge.Operations, SettingOn, null);
            plan.Limbs.RemoveAll(l => !open.Contains(l.Limb));
            if (plan.Empty) { return rules.Close; }
            var op = new Op { Patient = p, Plan = plan, Started = Timing.TotalTime };
            op.Progress.Opened.UnionWith(open);
            var view = ViewOf(op, danger: false);
            view.Numb = view.NumbToStart = view.Safe = view.Deep = true;
            var next = Next(plan, rules, op.Progress, view);
            return next.Move == Move.Use ? next.Step.Item : next.Move is Move.Close or Move.Done ? rules.Close : Identifier.Empty;
        }
    }
}
