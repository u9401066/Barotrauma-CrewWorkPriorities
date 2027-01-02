using Barotrauma;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The operation's step machine, pure: what to do next follows from what is on the patient now (<see cref="OpView"/>:
    /// the surgical states per limb, the afflictions, numb, safe) and what this operation did so far
    /// (<see cref="OpProgress"/>: limbs opened and closed, operations given up, an abort). One limb at a time: open it
    /// (scalpel, wait, hemostat, wait, retractors, wait), each operation's steps (a state step such as the drill waits
    /// for its state, a cure step repeats until what it cures is gone, a state that is the cure itself, the abdominal
    /// wash, waits until what it cures is gone), then close it with the suture. Danger with a limb
    /// open, or losing the safe conditions before retracting, aborts; an abort only closes, every limb this operation
    /// opened, and then stops. Nothing here touches the game: <see cref="AIObjectiveOperate"/> does what it says.
    /// </summary>
    internal static partial class Surgery
    {
        internal enum Move { Use, Wait, Numb, Close, Abort, Stop, Done }

        /// <summary>What is on the patient now, as the step machine needs it.</summary>
        internal sealed class OpView
        {
            /// <summary>Strength per affliction and limb (LimbType.None: not on a limb).</summary>
            public readonly Dictionary<(Identifier, LimbType), float> Levels = new Dictionary<(Identifier, LimbType), float>();
            /// <summary>Numb enough to go on (analgesia ≥ 2 or unconscious), and to start a limb (more analgesia, or unconscious).</summary>
            public bool Numb, NumbToStart;
            /// <summary>Safe surgery (by a bed) or unconscious; deep: unconscious enough to operate away from a bed.</summary>
            public bool Safe, Deep, InPlace;
            /// <summary>Why to stop now (danger, an order, worse), or null.</summary>
            public string Danger;

            public float Get(Identifier id, LimbType limb) =>
                Math.Max(Levels.TryGetValue((id, Normalise(limb)), out float l) ? l : 0f, Levels.TryGetValue((id, LimbType.None), out float g) ? g : 0f);

            public void Set(Identifier id, LimbType limb, float strength)
            {
                var key = (id, limb == LimbType.None ? LimbType.None : Normalise(limb));
                Levels[key] = Math.Max(strength, Levels.TryGetValue(key, out float had) ? had : 0f);
            }
        }

        /// <summary>What this operation did so far (kept across vanilla's resets of the objective).</summary>
        internal sealed class OpProgress
        {
            public readonly HashSet<LimbType> Opened = new HashSet<LimbType>(), Closed = new HashSet<LimbType>();
            /// <summary>Operations given up (a step without effect too often, an item missing): the limb is closed without them.</summary>
            public readonly HashSet<string> Failed = new HashSet<string>();
            /// <summary>Uses that worked per step key (a cure step such as the tweezers has a most).</summary>
            public readonly Dictionary<string, int> Uses = new Dictionary<string, int>();
            public string Aborting;
            /// <summary>Only closing (someone else's operation, or a close-up job).</summary>
            public bool CloseOnly;
        }

        /// <summary>The next thing to do.</summary>
        internal readonly struct StepMove
        {
            public readonly Move Move;
            public readonly LimbType Limb;
            public readonly MedicalKnowledge.OpStepRow Step;
            public readonly MedicalKnowledge.OperationRow Op;
            public readonly string Why;

            public StepMove(Move move, LimbType limb = LimbType.None, MedicalKnowledge.OpStepRow step = null, MedicalKnowledge.OperationRow op = null, string why = null)
            {
                Move = move;
                Limb = limb;
                Step = step;
                Op = op;
                Why = why;
            }

            /// <summary>The step's key for counting its uses and waits ("Torso:advscalpel").</summary>
            public string Key => $"{Limb}:{Step?.Item.Value ?? Move.ToString()}";

            public override string ToString() => $"{Move}{(Limb != LimbType.None ? "@" + Limb : "")}{(Step != null ? " " + Step.Item : "")}{(Why != null ? "（" + Why + "）" : "")}";
        }

        /// <summary>Every state that means a limb is open (the opening's states and the operations' own, such as drilled bones).</summary>
        internal static HashSet<Identifier> OpenStates(OpPlan plan, MedicalKnowledge.SurgeryRulesRow rules) =>
            rules.Open.Select(s => s.State).Concat(plan.Ops.SelectMany(o => o.Steps).Select(s => s.State)).Where(s => !s.IsEmpty).ToHashSet();

        internal static bool IsOpen(OpView v, LimbType limb, IEnumerable<Identifier> states) => states.Any(s => v.Get(s, limb) > 0.1f);

        /// <summary>One of the operation's afflictions is there at this strength (on that limb, or not on a limb).</summary>
        internal static bool Present(MedicalKnowledge.OperationRow op, OpView v, LimbType limb, float least) => op.Afflictions.Any(a => v.Get(a, limb) >= least);

        /// <summary>The next move (see the class summary).</summary>
        internal static StepMove Next(OpPlan plan, MedicalKnowledge.SurgeryRulesRow rules, OpProgress pr, OpView v)
        {
            var states = OpenStates(plan, rules);
            bool anyOpen = pr.Opened.Any(l => IsOpen(v, l, states));
            if (pr.Aborting == null && !pr.CloseOnly && v.Danger != null) { return new StepMove(anyOpen ? Move.Abort : Move.Stop, why: v.Danger); }
            if (pr.Aborting != null || pr.CloseOnly)
            {
                foreach (var limb in pr.Opened.OrderBy(l => l))
                {
                    if (IsOpen(v, limb, states)) { return new StepMove(Move.Close, limb, why: pr.Aborting); }
                }
                return new StepMove(Move.Stop, why: pr.Aborting ?? "都縫好了");
            }
            foreach (var lp in plan.Limbs)
            {
                var limb = lp.Limb;
                if (pr.Closed.Contains(limb)) { continue; }
                var pending = lp.Ops.Where(o => !pr.Failed.Contains(o.Id)).ToList();
                if (!IsOpen(v, limb, states))
                {
                    // Opened by us and closed since (the suture's check came later): done with this limb.
                    if (pr.Opened.Contains(limb)) { continue; }
                    if (!pending.Any(o => Present(o, v, limb, o.From))) { continue; }
                    if (!v.NumbToStart) { return new StepMove(Move.Numb, limb, why: "開刀前要先止痛"); }
                    if (!v.Safe) { return new StepMove(Move.Stop, limb, why: "不在病床旁，病人也沒有昏迷：撐開時會創傷性休克"); }
                    if (v.InPlace && !v.Deep) { return new StepMove(Move.Stop, limb, why: "不在病床旁，病人昏得不夠深"); }
                    return new StepMove(Move.Use, limb, rules.Open[0]);
                }
                for (int i = 0; i < rules.Open.Count; i++)
                {
                    var s = rules.Open[i];
                    float level = v.Get(s.State, limb);
                    if (level < 1f)
                    {
                        if (Unsafe(s, v) is string why) { return new StepMove(Move.Abort, limb, s, why: why); }
                        if (!v.Numb) { return new StepMove(Move.Numb, limb, s, why: "止痛退了"); }
                        // The first step finds the limb open already only when someone else opened it.
                        return new StepMove(Move.Use, limb, s);
                    }
                    if (level < rules.Ready) { return new StepMove(Move.Wait, limb, s); }
                }
                foreach (var op in pending)
                {
                    foreach (var st in op.Steps)
                    {
                        var key = $"{limb}:{st.Item.Value}";
                        if (!st.State.IsEmpty)
                        {
                            // A state step (the drill) only while what the operation cures is still there.
                            if (!Present(op, v, limb, op.Steps.Where(x => x.Cures.Length > 0).Select(x => x.Until).DefaultIfEmpty(1f).Min())) { break; }
                            float level = v.Get(st.State, limb);
                            if (level < 1f)
                            {
                                // A state that is the cure itself (the abdominal wash) is made at most Repeat times.
                                if (st.Cures.Length > 0 && pr.Uses.TryGetValue(key, out int made) && made >= st.Repeat) { break; }
                                if (Unsafe(st, v) is string why) { return new StepMove(Move.Abort, limb, st, op, why); }
                                if (!v.Numb) { return new StepMove(Move.Numb, limb, st, op, "止痛退了"); }
                                return new StepMove(Move.Use, limb, st, op);
                            }
                            // Its state is the cure (Neurotrauma clears the infection once the wash is full, and the suture
                            // would clear the wash): wait until what it cures is gone (checked above), not for the state.
                            if (st.Cures.Length > 0 || level < rules.Ready) { return new StepMove(Move.Wait, limb, st, op); }
                            continue;
                        }
                        if (!st.Cures.Any(c => v.Get(c, limb) >= st.Until)) { continue; }
                        // Used as often as it may be: the rest is left as it is (the limb is closed).
                        if (pr.Uses.TryGetValue(key, out int used) && used >= st.Repeat) { break; }
                        if (Unsafe(st, v) is string unsafeWhy) { return new StepMove(Move.Abort, limb, st, op, unsafeWhy); }
                        if (!v.Numb) { return new StepMove(Move.Numb, limb, st, op, "止痛退了"); }
                        return new StepMove(Move.Use, limb, st, op);
                    }
                }
                return new StepMove(Move.Close, limb);
            }
            return new StepMove(Move.Done);
        }

        /// <summary>Why this step mustn't be done now (Neurotrauma's shock rules), or null.</summary>
        private static string Unsafe(MedicalKnowledge.OpStepRow s, OpView v) =>
            !s.Safe ? null : !v.Safe ? "安全條件不成立（離開病床範圍、病人醒來）" : v.InPlace && !v.Deep ? "不在病床旁，病人昏得不夠深" : null;

        /// <summary>Only undo a provisional first cut with no open state. Clamps and other open wounds still need closing.</summary>
        internal static bool UndoMissedCut(StepMove move, OpPlan plan, MedicalKnowledge.SurgeryRulesRow rules, OpProgress pr, OpView v)
        {
            if (move.Move != Move.Use || move.Step != rules.Open[0] || pr.Closed.Contains(move.Limb) ||
                IsOpen(v, move.Limb, OpenStates(plan, rules))) { return false; }
            return pr.Opened.Remove(move.Limb);
        }

        /// <summary>Closing the skin does not prove a cure. Check each planned procedure against its own endpoint.</summary>
        internal static bool SurgeryResults(OpPlan plan, OpProgress pr, OpView v, out List<string> results)
        {
            results = new List<string>();
            bool complete = pr.Aborting == null && pr.Failed.Count == 0;
            foreach (var limb in plan.Limbs)
            {
                foreach (var op in limb.Ops)
                {
                    bool failed = pr.Failed.Contains(op.Id);
                    float until = op.Steps.Where(s => s.Cures.Length > 0).Select(s => s.Until).DefaultIfEmpty(1f).Min();
                    bool remains = Present(op, v, limb.Limb, until);
                    results.Add($"{op.Name}{(failed ? " 放棄" : remains ? " ✗ 還在" : " ✓")}");
                    if (failed || remains) { complete = false; }
                }
            }
            return complete;
        }

        /// <summary>
        /// Whether a use worked, a second later: a state step's state is there, a cure step's afflictions went down, the
        /// suture closed the limb. Tools that silently do nothing (a condition unmet) fail this.
        /// </summary>
        internal static bool Worked(StepMove m, float before, float after, MedicalKnowledge.SurgeryRulesRow rules) =>
            m.Move == Move.Close ? after <= 0.1f
            : m.Step != null && !m.Step.State.IsEmpty ? after >= 1f
            : after < before - 0.5f || after < (m.Step?.Until ?? 1f);
    }
}
