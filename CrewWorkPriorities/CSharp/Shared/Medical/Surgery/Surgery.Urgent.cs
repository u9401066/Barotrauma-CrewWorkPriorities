// 2.22.10.2 K2 (SPEC-2.22.10.2 §2 K2.1, <CareFixes urgentonly>; WHY item 1 as corrected by CHALLENGE-1/2): a patient who is down
// or on a death deadline is operated on for what kills them only. The 12-21 plan put a non-urgent fixation of the ribs on the
// torso with the tamponade's drainage, and every extra row adds tools to fetch and minutes under the knife. The cut happens in
// TryStart, before the items are counted (ItemsFor) and fetched (ToFetch): the sutures follow the limbs that remain.
using Barotrauma;
using Microsoft.Xna.Framework;
using System.Collections.Generic;
using System.Text;

namespace CrewWorkPriorities
{
    /// <summary>urgentonly: only the urgent operations for a patient whose life is short (2.22.10.2 K2).</summary>
    internal static partial class Surgery
    {
        /// <summary>The last dropped list said per patient (the line is said once per change).</summary>
        private static readonly Dictionary<Character, string> urgentSaid = new Dictionary<Character, string>();

        /// <summary>
        /// Why <paramref name="p"/>'s life is short in words ("倒下", "傷勢預測約 40 秒", "期限約 95 秒"), or null: not down, no
        /// death forecast, no deadline (a hold's lapse, the round's end: Triage.Deadline).
        /// </summary>
        internal static string ShortLife(Character p)
        {
            if (p == null) { return null; }
            if (p.IsIncapacitated) { return "倒下"; }
            if (Dying(p)) { return $"傷勢預測約 {Triage.Of(p).Death:0} 秒"; }
            double deadline = Triage.Deadline(p);
            return deadline < double.PositiveInfinity ? $"期限約 {deadline:0} 秒" : null;
        }

        /// <summary>
        /// With &lt;CareFixes urgentonly&gt; on, a plan that has an urgent operation, for a patient with a short life
        /// (<see cref="ShortLife"/>): the plan of its urgent operations only (a non-urgent one on the same limb goes too, limbs
        /// left empty go, so their sutures do), the dropped ones in <see cref="OpPlan.Skipped"/>; the Key line once per change.
        /// Otherwise the plan as it is. <paramref name="cut"/>: something was dropped.
        /// </summary>
        internal static OpPlan UrgentOnly(Character p, OpPlan plan, out bool cut)
        {
            cut = false;
            if (!Fixes.CareUrgentOnly.On || plan == null || plan.Empty || !plan.Urgent || ShortLife(p) is not string why) { return plan; }
            var kept = KeepUrgent(plan, out var dropped);
            if (dropped == null) { return plan; }
            cut = true;
            string names = dropped.ToString();
            if (!urgentSaid.TryGetValue(p, out var said) || said != names)
            {
                if (urgentSaid.Count > 32) { urgentSaid.Clear(); }
                urgentSaid[p] = names;
                Log.Key(LogArea.Medical, $"[CWP 手術] {p.Name} 拿掉不急的術式：{names}（{why}，只做救命的：{kept.Names}；<CareFixes urgentonly>）", Color.Orange);
            }
            return kept;
        }

        /// <summary>The plan's urgent operations only, limb by limb (null <paramref name="dropped"/>: nothing to drop).</summary>
        internal static OpPlan KeepUrgent(OpPlan plan, out StringBuilder dropped)
        {
            dropped = null;
            var kept = new OpPlan();
            kept.Skipped.AddRange(plan.Skipped);
            foreach (var lp in plan.Limbs)
            {
                var limb = new LimbPlan { Limb = lp.Limb };
                foreach (var row in lp.Ops)
                {
                    if (row.Urgent)
                    {
                        limb.Ops.Add(row);
                        continue;
                    }
                    dropped = dropped == null ? new StringBuilder() : dropped.Append('、');
                    dropped.Append(row.Name).Append('（').Append(LimbName(lp.Limb)).Append('）');
                    kept.Skipped.Add($"{row.Name}（不急，先救命）");
                }
                if (limb.Ops.Count > 0) { kept.Limbs.Add(limb); }
            }
            return kept;
        }

        /// <summary>
        /// 2.22.10.2 integration (SPEC-2.22.10.2 K5.4, &lt;CareFixes clinic&gt;): the plan without its non-urgent operations on an
        /// affliction the player has queued at the outpost's clinic (<see cref="OutpostClinic.Queued"/>; false with the switch off,
        /// so the plan is as it was). Urgent ones stay: the clinic is the player's choice, a life is not waited for. The dropped ones
        /// go in <see cref="OpPlan.Skipped"/> ("已在診所排了"). Asked by TryStart only for a plan with a non-urgent operation.
        /// </summary>
        internal static OpPlan ClinicQueued(Character p, OpPlan plan)
        {
            if (!Fixes.CareClinic.On || p == null || plan == null || !HasNonUrgent(plan)) { return plan; }
            OpPlan kept = null;
            foreach (var lp in plan.Limbs)
            {
                foreach (var row in lp.Ops)
                {
                    if (row.Urgent || !QueuedAny(p, row.Afflictions)) { continue; }
                    kept ??= new OpPlan();
                    kept.Skipped.Add($"{row.Name}（{LimbName(lp.Limb)}，已在診所排了，不急的刀不開）");
                }
            }
            if (kept == null) { return plan; }
            kept.Skipped.AddRange(plan.Skipped);
            foreach (var lp in plan.Limbs)
            {
                var limb = new LimbPlan { Limb = lp.Limb };
                foreach (var row in lp.Ops)
                {
                    if (row.Urgent || !QueuedAny(p, row.Afflictions)) { limb.Ops.Add(row); }
                }
                if (limb.Ops.Count > 0) { kept.Limbs.Add(limb); }
            }
            return kept;
        }

        /// <summary>One of <paramref name="afflictions"/> of <paramref name="p"/> is queued at the outpost's clinic.</summary>
        private static bool QueuedAny(Character p, Identifier[] afflictions)
        {
            foreach (var a in afflictions)
            {
                if (OutpostClinic.Queued(p, a)) { return true; }
            }
            return false;
        }

        /// <summary>The plan has an operation that isn't urgent (the self-check: none under urgentonly).</summary>
        internal static bool HasNonUrgent(OpPlan plan)
        {
            if (plan == null) { return false; }
            foreach (var lp in plan.Limbs)
            {
                foreach (var row in lp.Ops)
                {
                    if (!row.Urgent) { return true; }
                }
            }
            return false;
        }
    }
}
