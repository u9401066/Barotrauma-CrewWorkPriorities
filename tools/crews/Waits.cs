using Mono.Cecil;
using Mono.Cecil.Cil;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CwpCrews
{
    /// <summary>
    /// waits before.dll after.dll (both from restore): whether every method does the same, whatever a value waits in. A value stored
    /// through a reference waits in a local where it waited on the stack before, so the numbers and the order of the locals differ,
    /// and inspect's compare says "changed". Here a method must have the same instructions with the same operands in the same order,
    /// every jump and every try going to the same place, and each instruction must be given the same values: Flow follows them
    /// through locals and stack, so another local read is a difference.
    ///
    /// A constructor makes the first values one after the other, and convert moves some of the static ones: constructors are
    /// compared field by field, each with the code that makes its value. The start command then compares the values themselves.
    /// The compiler's own names (lambdas, closures, iterators) are numbered by position: they are the same when their code is, and
    /// each stands for one other throughout.
    /// </summary>
    internal sealed class Waits
    {
        public static int Run(string[] args)
        {
            var old = Read(args[0]);
            var now = Read(args[1]);
            var same = new Waits();
            int differ = 0, starts = 0;
            foreach (var (name, before) in old.OrderBy(p => p.Key, StringComparer.Ordinal))
            {
                now.TryGetValue(name, out var after);
                if (before.IsConstructor) { starts++; }
                string why = before.IsConstructor && (before.IsStatic || after != null) ? same.Values(before, after) : after == null ? "gone" : same.Bodies(before, after);
                if (why == null) { continue; }
                differ++;
                Console.WriteLine($"different {name} {why}");
            }
            foreach (var (name, made) in now.Where(n => !old.ContainsKey(n.Key)).OrderBy(p => p.Key, StringComparer.Ordinal))
            {
                if (made.IsConstructor && made.IsStatic) { starts++; if (same.Values(null, made) is not string why) { continue; } Console.WriteLine($"different {name} {why}"); }
                else { Console.WriteLine($"new       {name}"); }
                differ++;
            }
            Console.WriteLine($"WAITS methods={old.Count} constructors={starts} lambdas and closures={same.alike.Count(a => a.Key is MethodDefinition)} different={differ}");
            return differ == 0 ? 0 : 1;
        }

        /// <summary>The methods a person wrote; the compiler's own are looked at where they are used.</summary>
        private static Dictionary<string, MethodDefinition> Read(string file) => ModuleDefinition.ReadModule(file).GetTypes().Where(t => !Generated(t)).SelectMany(t => t.Methods)
            .Where(m => m.HasBody && !Generated(m.Name)).ToDictionary(m => m.FullName + (m.HasGenericParameters ? "`" + m.GenericParameters.Count : ""));

        // ---- the compiler's own names ----

        /// <summary>The compiler's own members and types: which of the new build stands for which of the old, one for one.</summary>
        private readonly Dictionary<MemberReference, MemberReference> alike = new Dictionary<MemberReference, MemberReference>(), back = new Dictionary<MemberReference, MemberReference>();

        private static bool Generated(string name) => name.StartsWith("<") && !name.StartsWith("<PrivateImplementationDetails>") && !name.StartsWith("<Module>");
        private static bool Generated(TypeReference type) => type != null && (Generated(type.Name) || Generated(type.DeclaringType));

        /// <summary>The name without the numbers the compiler gives: "&lt;Tick&gt;b__12_0", "&lt;&gt;c__DisplayClass3_1".</summary>
        private static string Plain(string name)
        {
            int at = name.LastIndexOf('>') + 1;
            return name.Substring(0, at) + new string(name.Skip(at).Where(c => !char.IsDigit(c) && c != '_').ToArray());
        }

        private bool Pair(MemberReference a, MemberReference b, out bool known)
        {
            known = alike.TryGetValue(a, out var there);
            if (known || back.ContainsKey(b)) { return there == b; }
            alike[a] = b;
            back[b] = a;
            return true;
        }

        /// <summary>null when both references mean the same; else what differs.</summary>
        internal string Types(TypeReference a, TypeReference b)
        {
            if (a == null || b == null) { return a == b ? null : "a type is missing"; }
            string no = $"{a.FullName} / {b.FullName}";
            if (a.GetType() != b.GetType() && (a is TypeSpecification or GenericParameter || b is TypeSpecification or GenericParameter)) { return no; }
            switch (a)
            {
                case GenericInstanceType x when x.GenericArguments.Count == ((GenericInstanceType)b).GenericArguments.Count: return Types(x.ElementType, b.GetElementType()) ?? x.GenericArguments.Zip(((GenericInstanceType)b).GenericArguments, Types).FirstOrDefault(w => w != null);
                case GenericInstanceType: return no;
                case ArrayType x when x.Rank != ((ArrayType)b).Rank: return no;
                case TypeSpecification x: return Types(x.ElementType, ((TypeSpecification)b).ElementType);
                case GenericParameter x: return x.Position == ((GenericParameter)b).Position && x.Type == ((GenericParameter)b).Type ? null : no;
            }
            if (!Generated(a) && !Generated(b)) { return a.FullName == b.FullName ? null : no; }
            // The class of the lambdas that need no closure holds nothing: a moved first value's lambda came with one of its own.
            if (Lambdas(a) && Lambdas(b)) { return Types(a.DeclaringType, b.DeclaringType); }
            if (Plain(a.Name) != Plain(b.Name) || Types(a.DeclaringType, b.DeclaringType) != null || !Pair(a, b, out bool known)) { return no; }
            if (known || a is not TypeDefinition { Name: var name } from || b is not TypeDefinition to || !name.Contains(">d__")) { return null; }
            // An iterator runs through its interface: nobody names its methods.
            var there = to.Methods.Where(m => m.HasBody).ToDictionary(m => m.FullName.Substring(m.FullName.IndexOf("::")));
            foreach (var m in from.Methods.Where(m => m.HasBody && !Generated(m.Name)))
            {
                string why = there.TryGetValue(m.FullName.Substring(m.FullName.IndexOf("::")), out var other) ? Bodies(m, other) : "gone";
                if (why != null) { return $"in {m.FullName}: {why}"; }
            }
            return null;
        }

        private static bool Lambdas(TypeReference type) => type.Name == "<>c" || type.Name.StartsWith(Restore.Lambdas);

        private string Fields(FieldReference a, FieldReference b)
        {
            string no = $"{a.FullName} / {b.FullName}";
            if (Types(a.DeclaringType, b.DeclaringType) is string of) { return of; }
            if (Types(a.FieldType, b.FieldType) is string type) { return type; }
            if (!Generated(a.Name) || a.Name.EndsWith("k__BackingField")) { return a.Name == b.Name ? null : no; }
            return Plain(a.Name) == Plain(b.Name) && (a.Name == "<>9" || Pair(a, b, out _)) ? null : no;
        }

        private string Methods(MethodReference a, MethodReference b)
        {
            string no = $"{a.FullName} / {b.FullName}";
            if (a is GenericInstanceMethod x)
            {
                return b is GenericInstanceMethod y && x.GenericArguments.Count == y.GenericArguments.Count ? Methods(x.ElementMethod, y.ElementMethod) ?? x.GenericArguments.Zip(y.GenericArguments, Types).FirstOrDefault(w => w != null) : no;
            }
            if (b is GenericInstanceMethod || a.HasThis != b.HasThis || a.Parameters.Count != b.Parameters.Count) { return no; }
            string why = Types(a.DeclaringType, b.DeclaringType) ?? Types(a.ReturnType, b.ReturnType) ?? a.Parameters.Zip(b.Parameters, (p, q) => Types(p.ParameterType, q.ParameterType)).FirstOrDefault(w => w != null);
            if (why != null) { return why; }
            if (!Generated(a.Name)) { return a.Name == b.Name ? null : no; }
            if (Plain(a.Name) != Plain(b.Name)) { return no; }
            var (from, to) = (a.Resolve(), b.Resolve());
            if (from == null || to == null || !Pair(from, to, out bool known)) { return no; }
            return known ? null : Bodies(from, to) is string inside ? $"in {from.FullName}: {inside}" : null;
        }

        // ---- the code ----

        /// <summary>null when the methods do the same; else the first difference.</summary>
        private string Bodies(MethodDefinition a, MethodDefinition b) => new Flow(this, a, a.Body.Instructions, b, b.Body.Instructions).Difference();

        internal string Operands(Instruction a, Instruction b) => (a.Operand, b.Operand) switch
        {
            (null, null) => null,
            (MethodReference x, MethodReference y) => Methods(x, y),
            (FieldReference x, FieldReference y) => Fields(x, y),
            (TypeReference x, TypeReference y) => Types(x, y),
            (ParameterDefinition x, ParameterDefinition y) => x.Index == y.Index ? null : $"{x.Name} / {y.Name}",
            (CallSite x, CallSite y) => x.FullName == y.FullName ? null : $"{x} / {y}",
            _ => Equals(a.Operand, b.Operand) ? null : $"{a.Operand} / {b.Operand}",
        };

        /// <summary>
        /// The first values a constructor gives (static: all; else those before the class below is called), field by field, and
        /// what else it does. null: the same, whatever the order; a missing constructor gives none.
        /// </summary>
        private string Values(MethodDefinition a, MethodDefinition b)
        {
            var (x, restX) = Split(a);
            var (y, restY) = Split(b);
            foreach (var (field, code) in x)
            {
                if (!y.TryGetValue(field, out var other)) { return $"{field}: no first value now"; }
                if (new Flow(this, a, code, b, other).Difference() is string why) { return $"{field}, its first value: {why}"; }
            }
            if (y.Keys.FirstOrDefault(k => !x.ContainsKey(k)) is string added) { return $"{added}: a first value it had not"; }
            bool Nothing(List<Instruction> rest) => rest.All(i => i.OpCode == OpCodes.Ret || i.OpCode == OpCodes.Nop);
            return Nothing(restX) && Nothing(restY) ? null : a == null || b == null ? "does more than give first values" : new Flow(this, a, restX, b, restY).Difference();
        }

        /// <summary>Each run of instructions that ends in storing a field with nothing left on the stack; the rest from the first other thing on.</summary>
        private static (Dictionary<string, List<Instruction>> Values, List<Instruction> After) Split(MethodDefinition method)
        {
            var values = new Dictionary<string, List<Instruction>>();
            if (method == null) { return (values, new List<Instruction>()); }
            var all = method.Body.Instructions.ToList();
            var depth = Restore.Depths(method.Body);
            int start = 0;
            for (int i = 0; i < all.Count; i++)
            {
                var last = all[i];
                if (last.OpCode != (method.IsStatic ? OpCodes.Stsfld : OpCodes.Stfld) || last.Operand is not FieldReference f || Generated(f.Name) && !f.Name.EndsWith("k__BackingField") || f.DeclaringType.GetElementType() != method.DeclaringType || i + 1 >= all.Count || !depth.TryGetValue(all[i + 1], out int left) || left != 0) { continue; }
                var run = all.GetRange(start, i + 1 - start);
                // A jump out of it or into it, or a call of the class below on the way: no first value.
                bool Inside(Instruction to) => run.Contains(to);
                if (run.Any(r => r.Operand is Instruction to && !Inside(to) || r.Operand is Instruction[] many && !many.All(Inside)) || !method.IsStatic && run.Any(r => r.OpCode == OpCodes.Call && r.Operand is MethodReference { Name: ".ctor" } c && (c.DeclaringType.GetElementType() == method.DeclaringType || c.DeclaringType.FullName == method.DeclaringType.BaseType?.FullName))) { break; }
                if (!values.TryAdd(f.Name, run)) { break; }
                start = i + 1;
            }
            return (values, all.GetRange(start, all.Count - start));
        }
    }
}
