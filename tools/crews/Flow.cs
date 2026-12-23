using Mono.Cecil;
using Mono.Cecil.Cil;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CwpCrews
{
    /// <summary>
    /// Whether two pieces of compiled code do the same though their values wait in other places. Both are walked at once: at each
    /// instruction that does something, it is known which places (stack and locals of the one, stack and locals of the other) surely
    /// hold the same value; loading, storing and doubling only move values about. Where two ways meet, only what is the same on
    /// both stays the same, until nothing changes any more. The two do the same when every instruction is given the same values.
    /// A local whose address is taken ("out x", a struct's own methods) belongs to one such local of the other piece: whoever is
    /// handed the address reads what stands in it, and leaves something else there.
    /// </summary>
    internal sealed class Flow
    {
        /// <summary>One of the two pieces.</summary>
        private sealed class Side
        {
            public readonly IList<Instruction> Code;
            public readonly MethodBody Body;
            /// <summary>The instructions that do something, in order, and the place of each among them; for one that only moves a value: the place of the next that doesn't.</summary>
            public readonly List<Instruction> Steps = new List<Instruction>();
            public readonly Dictionary<Instruction, int> At = new Dictionary<Instruction, int>();
            public readonly Dictionary<Instruction, int> Index = new Dictionary<Instruction, int>();
            public readonly List<ExceptionHandler> Tries;

            public Side(MethodDefinition method, IList<Instruction> code)
            {
                Code = code;
                Body = method?.Body;
                for (int n = 0; n < code.Count; n++)
                {
                    Index[code[n]] = n;
                    At[code[n]] = Steps.Count;
                    if (!Moves(code[n])) { Steps.Add(code[n]); }
                }
                Tries = Body?.ExceptionHandlers.Where(h => Index.ContainsKey(h.TryStart)).ToList() ?? new List<ExceptionHandler>();
            }

            /// <summary>Only moves a value.</summary>
            public static bool Moves(Instruction i) => i.OpCode == OpCodes.Nop || i.OpCode == OpCodes.Dup || i.OpCode == OpCodes.Ldloc || i.OpCode == OpCodes.Stloc;
        }

        /// <summary>What each place holds, as numbers: the same number, surely the same value.</summary>
        private sealed class Held
        {
            public List<int> StackA = new List<int>(), StackB = new List<int>();
            public int[] LocalsA, LocalsB;
            public Held Copy(bool stack = true) => new Held { StackA = stack ? StackA.ToList() : new List<int>(), StackB = stack ? StackB.ToList() : new List<int>(), LocalsA = (int[])LocalsA.Clone(), LocalsB = (int[])LocalsB.Clone() };
            public IEnumerable<int> All => StackA.Concat(LocalsA).Concat(StackB).Concat(LocalsB);
            public int Fresh => System.Math.Max(0, All.DefaultIfEmpty(0).Max()) + 1;
        }

        private readonly Waits same;
        private readonly Side a, b;
        private readonly Held[] before;
        private readonly Queue<int> open = new Queue<int>();
        /// <summary>The locals whose address is taken, those of the first piece and what they are in the other.</summary>
        private readonly List<(int A, int B)> taken = new List<(int, int)>();
        /// <summary>What each address stands for: one taken local, or a part of it, or (where two ways met) one of several. Its number is below every value's.</summary>
        private readonly List<List<(int Local, bool Part)>> addresses = new List<List<(int, bool)>>();
        private readonly Dictionary<int, int> parts = new Dictionary<int, int>();
        /// <summary>The address a call at this step gives back, when it was handed one.</summary>
        private readonly Dictionary<int, int> backs = new Dictionary<int, int>();
        private static bool IsAddress(int number) => number < 0;
        private List<(int Local, bool Part)> Locals(int number) => IsAddress(number) ? addresses[-1 - number] : new List<(int, bool)>();
        private int Address(IEnumerable<(int, bool)> of) { addresses.Add(of.Distinct().ToList()); return -addresses.Count; }
        private int PartOf(int address) => parts.TryGetValue(address, out int part) ? part : parts[address] = Address(Locals(address).Select(l => (l.Local, true)));
        private bool Alike(Held held, int local) => held.LocalsA[taken[local].A] == held.LocalsB[taken[local].B];
        /// <summary>Ways that don't fit each other at all.</summary>
        private string broken;

        public Flow(Waits same, MethodDefinition of, IList<Instruction> first, MethodDefinition with, IList<Instruction> second)
        {
            this.same = same;
            a = new Side(of, first);
            b = new Side(with, second);
            before = new Held[a.Steps.Count];
        }

        /// <summary>null: they do the same; else what differs first.</summary>
        public string Difference()
        {
            if (Words() is string word) { return word; }
            if (a.Steps.Count == 0) { return null; }
            var begin = new Held { LocalsA = Zero(a), LocalsB = Zero(b) };
            Enter(begin, a.Code[0], b.Code[0]);
            while (open.Count > 0 && broken == null) { Step(open.Dequeue()); }
            if (broken != null) { return broken; }
            for (int n = 0; n < before.Length; n++)
            {
                if (before[n] == null) { continue; }
                int takes = Takes(a, a.Steps[n]);
                for (int k = 1; k <= takes; k++)
                {
                    int given = before[n].StackA[^k];
                    if (given == before[n].StackB[^k] && Reads(a.Steps[n], takes - k) && Locals(given).Any(l => !Alike(before[n], l.Local))) { return $"at {n}, {Said(a.Steps[n])}: the local it is handed may hold another value"; }
                    if (given != before[n].StackB[^k]) { return $"at {n}, {Said(a.Steps[n])}: it may be given another value ({(takes == 1 ? "its value" : $"the {(k == 1 ? "last" : $"{k}. from the last")} of {takes}")})"; }
                }
            }
            return null;
        }

        /// <summary>The same instructions, jumps and tries, apart from what only moves values.</summary>
        private string Words()
        {
            var locals = new Dictionary<VariableDefinition, VariableDefinition>();
            for (int n = 0; n < Math.Max(a.Steps.Count, b.Steps.Count); n++)
            {
                if (n >= a.Steps.Count || n >= b.Steps.Count) { return $"at {n}: {(n < a.Steps.Count ? Said(a.Steps[n]) : "end")} / {(n < b.Steps.Count ? Said(b.Steps[n]) : "end")}"; }
                var (x, y) = (a.Steps[n], b.Steps[n]);
                string no = $"at {n}: {Said(a, x)} / {Said(b, y)}";
                if (x.OpCode != y.OpCode) { return no; }
                switch (x.Operand)
                {
                    case Instruction to:
                        if (!a.At.TryGetValue(to, out int here) || !b.At.TryGetValue((Instruction)y.Operand, out int there) || here != there) { return no; }
                        break;
                    case Instruction[] all:
                        if (!all.Select(t => a.At.GetValueOrDefault(t, -1)).SequenceEqual(((Instruction[])y.Operand).Select(t => b.At.GetValueOrDefault(t, -2)))) { return no; }
                        break;
                    case VariableDefinition v:
                        var w = (VariableDefinition)y.Operand;
                        if (locals.TryGetValue(v, out var known) ? known != w : locals.ContainsValue(w)) { return no; }
                        if (same.Types(v.VariableType, w.VariableType) is string type) { return $"{no}: {type}"; }
                        if (locals.TryAdd(v, w)) { taken.Add((v.Index, w.Index)); Address(new[] { (taken.Count - 1, false) }); }
                        break;
                    default:
                        if (same.Operands(x, y) is string operand) { return $"at {n}, {x.OpCode.Name}: {operand}"; }
                        break;
                }
            }
            var (h, g) = (a.Tries, b.Tries);
            if (h.Count != g.Count) { return $"{h.Count} / {g.Count} tries"; }
            for (int i = 0; i < h.Count; i++)
            {
                if (h[i].HandlerType != g[i].HandlerType || Places(a, h[i]) != Places(b, g[i])) { return $"a try at {Places(a, h[i])} / {Places(b, g[i])}"; }
                if (same.Types(h[i].CatchType, g[i].CatchType) is string caught) { return "a catch: " + caught; }
            }
            return null;
        }

        private static int Place(Side s, Instruction i) => i == null ? s.Steps.Count : s.At[i];
        private static string Places(Side s, ExceptionHandler h) => $"{Place(s, h.TryStart)}-{Place(s, h.TryEnd)} {h.HandlerType} {(h.FilterStart == null ? "" : Place(s, h.FilterStart) + " ")}{Place(s, h.HandlerStart)}-{Place(s, h.HandlerEnd)}";

        private static string Said(Instruction i) => $"{i.OpCode.Name} {(i.Operand is Instruction or Instruction[] ? "" : i.Operand)}".Trim();
        private static string Said(Side s, Instruction i) => i.Operand is Instruction to ? $"{i.OpCode.Name} to {s.At.GetValueOrDefault(to, -1)} of {s.Steps.Count}" : Said(i);

        /// <summary>Every local starts as zeros.</summary>
        private static int[] Zero(Side s) => new int[s.Body?.Variables.Count ?? 0];

        /// <summary>The state goes on at these two places: each side's moves are made up to its next step.</summary>
        private void Enter(Held held, Instruction x, Instruction y)
        {
            int n = Move(a, x, held.StackA, held.LocalsA), m = Move(b, y, held.StackB, held.LocalsB);
            if (n != m) { broken ??= $"a way goes on at {n} / {m}"; return; }
            if (n < before.Length) { Meet(n, held); }
        }

        private static int Move(Side s, Instruction from, List<int> stack, int[] locals)
        {
            int n = s.Index[from];
            for (; n < s.Code.Count && Side.Moves(s.Code[n]); n++)
            {
                var i = s.Code[n];
                if (i.OpCode == OpCodes.Nop) { continue; }
                if (i.OpCode == OpCodes.Dup) { stack.Add(stack[^1]); continue; }
                int local = ((VariableDefinition)i.Operand).Index;
                if (i.OpCode == OpCodes.Ldloc) { stack.Add(locals[local]); continue; }
                locals[local] = stack[^1];
                stack.RemoveAt(stack.Count - 1);
            }
            return n < s.Code.Count ? s.At[s.Code[n]] : s.Steps.Count;
        }

        /// <summary>Another way comes to step n: two places stay the same only when they are on both ways.</summary>
        private void Meet(int n, Held held)
        {
            var known = before[n];
            if (known != null && (known.StackA.Count != held.StackA.Count || known.StackB.Count != held.StackB.Count)) { broken ??= $"two ways come to {n} with other stacks"; return; }
            var numbers = new Dictionary<(int, int), int>();
            int values = 0;
            int Number(int was, int now)
            {
                if (numbers.TryGetValue((was, now), out int k)) { return k; }
                if (!IsAddress(was) && !IsAddress(now)) { return numbers[(was, now)] = values++; }
                // An address keeps its number while it covers what comes in; two that were one and are no more get two.
                bool covers = IsAddress(was) && !numbers.ContainsValue(was) && !Locals(now).Except(Locals(was)).Any();
                return numbers[(was, now)] = covers ? was : Address(Locals(was).Concat(Locals(now)));
            }
            var with = known ?? held;
            var met = new Held
            {
                StackA = with.StackA.Zip(held.StackA, Number).ToList(), LocalsA = with.LocalsA.Zip(held.LocalsA, Number).ToArray(),
                StackB = with.StackB.Zip(held.StackB, Number).ToList(), LocalsB = with.LocalsB.Zip(held.LocalsB, Number).ToArray(),
            };
            if (known != null && known.All.SequenceEqual(met.All)) { return; }
            before[n] = met;
            open.Enqueue(n);
        }

        private void Step(int n)
        {
            var (x, y) = (a.Steps[n], b.Steps[n]);
            var state = before[n];
            Thrown(n, state);
            var after = state.Copy();
            int takes = Takes(a, x);
            var given = after.StackA.Skip(after.StackA.Count - takes).ToList();
            after.StackA.RemoveRange(after.StackA.Count - takes, takes);
            after.StackB.RemoveRange(after.StackB.Count - takes, takes);
            int fresh = after.Fresh;
            if (x.OpCode == OpCodes.Ldloca || x.OpCode == OpCodes.Ldflda && IsAddress(given[0]))
            {
                // The taken locals' own addresses came first, in their order.
                int address = x.OpCode == OpCodes.Ldflda ? PartOf(given[0]) : -1 - taken.FindIndex(t => t.A == ((VariableDefinition)x.Operand).Index);
                after.StackA.Add(address);
                after.StackB.Add(address);
            }
            else
            {
                bool by = x.OpCode.FlowControl == FlowControl.Call && x.Operand is MethodReference { ReturnType: ByReferenceType };
                if (by && given.SelectMany(Locals).ToList() is { Count: > 0 } refs)
                {
                    // "ref M(ref x)": what it gives back may be a part of x.
                    var these = refs.Select(l => (l.Local, true)).ToList();
                    if (!backs.TryGetValue(n, out int back) || these.Except(Locals(back)).Any()) { backs[n] = back = Address(these); }
                    after.StackA.Add(back);
                    after.StackB.Add(back);
                }
                else { for (int k = Restore.Pushes(x); k > 0; k--) { after.StackA.Add(++fresh); after.StackB.Add(fresh); } }
                bool wrote = false;
                for (int k = 0; k < given.Count; k++)
                {
                    var into = Writes(x) ? Locals(given[k]) : new List<(int Local, bool Part)>();
                    foreach (var (local, part) in into)
                    {
                        // All of it written anew: the same, whatever stood there.
                        bool alike = Alike(after, local) || into.Count == 1 && !part && x.OpCode != OpCodes.Stfld && !Reads(x, k);
                        after.LocalsA[taken[local].A] = ++fresh;
                        after.LocalsB[taken[local].B] = alike ? fresh : ++fresh;
                        wrote = true;
                    }
                }
                // It may throw when it has written.
                if (wrote) { Thrown(n, after); }
            }
            if (x.OpCode.Code is Code.Leave or Code.Leave_S) { Enter(after.Copy(stack: false), (Instruction)x.Operand, (Instruction)y.Operand); return; }
            if (x.OpCode == OpCodes.Endfinally)
            {
                // Back to where the try was left for.
                foreach (var (h, g) in a.Tries.Zip(b.Tries).Where(p => p.First.HandlerType == ExceptionHandlerType.Finally && n >= Place(a, p.First.HandlerStart) && n < Place(a, p.First.HandlerEnd)))
                {
                    for (int k = Place(a, h.TryStart); k < Place(a, h.TryEnd); k++)
                    {
                        if (a.Steps[k].OpCode.Code is Code.Leave or Code.Leave_S && a.At[(Instruction)a.Steps[k].Operand] is int to && (to < Place(a, h.TryStart) || to >= Place(a, h.TryEnd))) { Enter(after.Copy(stack: false), (Instruction)a.Steps[k].Operand, (Instruction)b.Steps[k].Operand); }
                    }
                }
                return;
            }
            if (x.Operand is Instruction target) { Enter(after.Copy(), target, (Instruction)y.Operand); }
            if (x.Operand is Instruction[] targets) { for (int k = 0; k < targets.Length; k++) { Enter(after.Copy(), targets[k], ((Instruction[])y.Operand)[k]); } }
            if (x.OpCode.FlowControl is FlowControl.Branch or FlowControl.Return or FlowControl.Throw) { return; }
            int i = a.Index[x] + 1, j = b.Index[y] + 1;
            if (i < a.Code.Count && j < b.Code.Count) { Enter(after, a.Code[i], b.Code[j]); }
        }

        /// <summary>Whatever throws at step n goes on in the handlers around it, with the locals as they are.</summary>
        private void Thrown(int n, Held state)
        {
            foreach (var (h, g) in a.Tries.Zip(b.Tries))
            {
                if (n < Place(a, h.TryStart) || n >= Place(a, h.TryEnd)) { continue; }
                foreach (var (into, there) in new[] { (h.FilterStart, g.FilterStart), (h.HandlerStart, g.HandlerStart) }.Where(p => p.Item1 != null))
                {
                    var caught = state.Copy(stack: false);
                    if (h.HandlerType is ExceptionHandlerType.Catch or ExceptionHandlerType.Filter) { int thrown = caught.Fresh; caught.StackA.Add(thrown); caught.StackB.Add(thrown); }
                    Enter(caught, into, there);
                }
            }
        }

        /// <summary>Handed an address, the instruction may write there.</summary>
        private static bool Writes(Instruction i) => i.OpCode.FlowControl == FlowControl.Call || i.OpCode == OpCodes.Stfld || i.OpCode == OpCodes.Initobj || i.OpCode == OpCodes.Stobj || i.OpCode.Name.StartsWith("stind") || i.OpCode == OpCodes.Cpobj;

        /// <summary>Handed an address as its value number <paramref name="at"/> (0: the first), the instruction may read what stands there: not for "out", a constructor's own object, or a plain store.</summary>
        private static bool Reads(Instruction i, int at)
        {
            if (i.OpCode == OpCodes.Ldflda || i.OpCode == OpCodes.Stfld || i.OpCode == OpCodes.Initobj || i.OpCode == OpCodes.Stobj || i.OpCode.Name.StartsWith("stind")) { return false; }
            if (i.Operand is not MethodReference m || i.OpCode.FlowControl != FlowControl.Call) { return true; }
            bool own = m.HasThis && i.OpCode != OpCodes.Newobj;
            if (own && at == 0) { return m.Name != ".ctor"; }
            return m.Parameters.ElementAtOrDefault(at - (own ? 1 : 0)) is not { IsOut: true, IsIn: false };
        }

        /// <summary>How many values the instruction takes from the stack.</summary>
        private static int Takes(Side s, Instruction i) => i.OpCode == OpCodes.Ret ? (s.Body.Method.ReturnType.FullName.StartsWith("System.Void") ? 0 : 1) : Restore.Pops(i);
    }
}
