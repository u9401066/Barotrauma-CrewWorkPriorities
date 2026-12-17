using Mono.Cecil;
using Mono.Cecil.Cil;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace CwpInspect
{
    /// <summary>
    /// bands mod.dll: the priority table read from the compiled IL (2.22 design §3.7). Lists every float constant in
    /// [40, 70) the build uses as an objective priority, by value, with the name <c>Foundation/Priorities/Bands.cs</c> gives
    /// it and the methods that use it; the run-time sums on the toppriority setting (Config.TopPriority ± x, 59 ± x by
    /// default), which are documented in Bands.cs but stay sums; and a count of the other floats in that range.
    ///
    /// How a priority is told from another float: the IL is followed from the constant to the instruction that takes it
    /// off the stack (simulating the stack depth along the straight-line code, through unconditional branches), and that
    /// consumer decides. A priority is a constant that ends up (through + − × ÷, Math.Min/Max/Clamp, a local, or the result
    /// of a call it is an argument of, at most four steps) in a field or property whose name says priority, ceiling, band or
    /// …Cap; a parameter so named; or the return value of a method so named. Everything else (seconds, percentages,
    /// distances, comparisons in checks) is "other". The compiler folds const arithmetic, so
    /// <c>AIObjectiveManager.LowestOrderPriority - 0.1f</c> is the constant 59.9 here, and a <c>Bands.X</c> use is the same
    /// constant as the literal it replaced: the table is by value, which is what the game sees.
    /// Exit code 0 (a report; CWP100 in the structure check is what keeps new 59.x literals out of the source).
    /// </summary>
    internal static class Bands
    {
        private const float Low = 40f, High = 70f;
        private const int MaxHops = 4;
        private static readonly Regex PriorityName = new Regex(@"(?i:priority|ceiling|band)|Cap(?![a-z])", RegexOptions.Compiled);

        /// <summary>One use of a constant: where, and what took it.</summary>
        private sealed class Use
        {
            public float Value;
            public string Method, How;
            public bool Priority;
        }

        public static int Run(string[] args)
        {
            if (args.Length < 1) { Console.WriteLine("bands mod.dll"); return 2; }
            var resolver = new DefaultAssemblyResolver();
            resolver.AddSearchDirectory(Path.GetDirectoryName(Path.GetFullPath(args[0])));
            foreach (var extra in args.Skip(1).Where(Directory.Exists)) { resolver.AddSearchDirectory(extra); }
            var module = ModuleDefinition.ReadModule(args[0], new ReaderParameters { AssemblyResolver = resolver });
            var names = new Dictionary<float, List<string>>();
            var uses = new List<Use>();
            var sums = new List<(float Offset, string Method)>();
            var consts = new List<(float Value, string Field, bool Priority)>();
            foreach (var type in module.GetTypes())
            {
                bool bandsType = type.Name == "Bands";
                foreach (var field in type.Fields.Where(f => f.HasConstant && f.Constant is float))
                {
                    float v = (float)field.Constant;
                    if (bandsType) { (names.TryGetValue(v, out var l) ? l : names[v] = new List<string>()).Add("Bands." + field.Name); }
                    else if (v >= Low && v < High) { consts.Add((v, $"{Owner(type)}::{field.Name}", PriorityName.IsMatch(field.Name))); }
                }
                foreach (var method in type.Methods.Where(m => m.HasBody))
                {
                    foreach (var ins in method.Body.Instructions)
                    {
                        if (ins.OpCode.Code == Code.Ldsfld && ins.Operand is FieldReference f && f.Name == "TopPriority" && ins.Next?.OpCode.Code == Code.Ldc_R4 &&
                            ins.Next.Next is Instruction op && (op.OpCode.Code == Code.Add || op.OpCode.Code == Code.Sub))
                        {
                            float x = (float)ins.Next.Operand;
                            sums.Add((op.OpCode.Code == Code.Add ? x : -x, Where(method)));
                        }
                        if (ins.OpCode.Code != Code.Ldc_R4) { continue; }
                        float value = (float)ins.Operand;
                        if (float.IsNaN(value) || value < Low || value >= High) { continue; }
                        string how = Follow(method, ins, 1, 0, new HashSet<Instruction>());
                        uses.Add(new Use { Value = value, Method = Where(method), How = how ?? "other", Priority = how != null });
                    }
                }
            }

            static string V(float v) => v.ToString("0.###", CultureInfo.InvariantCulture);
            string Name(float v) => names.TryGetValue(v, out var l) ? string.Join(" = ", l) : "(no name)";
            var priorities = uses.Where(u => u.Priority).ToList();
            var values = priorities.Select(u => u.Value).Concat(consts.Where(c => c.Priority).Select(c => c.Value)).Distinct().OrderByDescending(v => v).ToList();
            Console.WriteLine("Priority constants in the IL (by value; Bands name; where):");
            foreach (var v in values)
            {
                var at = priorities.Where(u => u.Value == v).Select(u => $"{u.Method} [{u.How}]").Distinct().OrderBy(s => s, StringComparer.Ordinal).ToList();
                var fields = consts.Where(c => c.Priority && c.Value == v).Select(c => $"const {c.Field}").ToList();
                Console.WriteLine($"  {V(v),-7} {Name(v)}");
                foreach (var s in fields.Concat(at)) { Console.WriteLine($"          {s}"); }
            }
            Console.WriteLine("Sums on the toppriority setting (59 at its default; read at run time, documented in Bands.cs, not constants):");
            foreach (var g in sums.GroupBy(s => s.Offset).OrderByDescending(g => g.Key))
            {
                Console.WriteLine($"  TopPriority {(g.Key >= 0 ? "+" : "−")} {V(Math.Abs(g.Key)),-5} ({V(59f + g.Key)} by default): {string.Join(", ", g.Select(s => s.Method).Distinct().OrderBy(s => s, StringComparer.Ordinal))}");
            }
            var unused = names.Keys.Where(v => !values.Contains(v)).OrderByDescending(v => v).ToList();
            foreach (var v in unused) { Console.WriteLine($"  documented only: {V(v),-7} {Name(v)} (no constant use in the IL: a sum or a default)"); }
            Console.WriteLine("Other uses of values in (59, 60) (comparisons and checks, not written as a priority):");
            foreach (var g in uses.Where(u => !u.Priority && u.Value > 59f && u.Value < 60f).GroupBy(u => u.Value).OrderByDescending(g => g.Key))
            {
                Console.WriteLine($"  {V(g.Key),-7} {Name(g.Key)}: {string.Join(", ", g.Select(u => u.Method).Distinct().OrderBy(m => m, StringComparer.Ordinal))}");
            }
            var other = uses.Where(u => !u.Priority).GroupBy(u => u.Value).OrderBy(g => g.Key).Select(g => $"{V(g.Key)}×{g.Count()}").ToList();
            Console.WriteLine($"Other floats in [{V(Low)}, {V(High)}) (not priorities): {string.Join(" ", other)}");
            // The executor's band (59, 60) is what Bands.cs names in full (CWP100 keeps its literals there); below it, named as found.
            var band = values.Where(v => v > 59f && v < 60f).ToList();
            int unnamed = band.Count(v => !names.ContainsKey(v));
            Console.WriteLine($"BANDS priority values={values.Count} in (59, 60)={band.Count} unnamed there={unnamed} uses={priorities.Count} sums={sums.Count} other={uses.Count - priorities.Count}");
            return 0;
        }

        /// <summary>
        /// Follows the value pushed by <paramref name="from"/> (at <paramref name="depth"/> from the top of the stack) to the
        /// instruction that takes it; returns how it is a priority, or null when it isn't one.
        /// </summary>
        private static string Follow(MethodDefinition method, Instruction from, int depth, int hops, HashSet<Instruction> seen)
        {
            if (hops > MaxHops) { return null; }
            var ins = from.Next;
            for (int steps = 0; ins != null && steps < 256; steps++)
            {
                if (!seen.Add(ins)) { return null; }
                int pops = Pops(ins, method), pushes = Pushes(ins);
                if (pops >= depth && pops > 0) { return Consumed(method, ins, pops - depth, hops, seen); }
                depth = depth - pops + pushes;
                var flow = ins.OpCode.FlowControl;
                if (flow == FlowControl.Return || flow == FlowControl.Throw) { return null; }
                ins = flow == FlowControl.Branch && ins.Operand is Instruction target ? target : ins.Next;
            }
            return null;
        }

        /// <summary>What <paramref name="ins"/> does with the value it takes as its <paramref name="arg"/>-th operand (0: the deepest).</summary>
        private static string Consumed(MethodDefinition method, Instruction ins, int arg, int hops, HashSet<Instruction> seen)
        {
            switch (ins.OpCode.Code)
            {
                case Code.Stfld:
                case Code.Stsfld:
                    var field = (FieldReference)ins.Operand;
                    return PriorityName.IsMatch(field.Name) ? $"field {Owner(field.DeclaringType)}::{Clean(field.Name)}" : null;
                case Code.Ret:
                    return PriorityName.IsMatch(method.Name) ? $"returned by {Clean(method.Name)}" : null;
                case Code.Add: case Code.Sub: case Code.Mul: case Code.Div: case Code.Neg:
                case Code.Conv_R4: case Code.Conv_R8: case Code.Conv_R_Un:
                    return Then(method, ins, hops, seen, "arithmetic");
                case Code.Stloc: case Code.Stloc_S: case Code.Stloc_0: case Code.Stloc_1: case Code.Stloc_2: case Code.Stloc_3:
                    int index = LocalIndex(ins);
                    foreach (var load in method.Body.Instructions.Where(i => LoadsLocal(i, index)))
                    {
                        if (Follow(method, load, 1, hops + 1, new HashSet<Instruction>(seen)) is string viaLocal) { return "local → " + viaLocal; }
                    }
                    return null;
                case Code.Call: case Code.Callvirt: case Code.Newobj:
                    var callee = (MethodReference)ins.Operand;
                    int p = arg - (callee.HasThis && ins.OpCode.Code != Code.Newobj ? 1 : 0);
                    if (p < 0) { return null; }
                    if (callee.Name.StartsWith("set_") && PriorityName.IsMatch(callee.Name)) { return $"property {Owner(callee.DeclaringType)}::{callee.Name.Substring(4)}"; }
                    string param = ParameterName(callee, p);
                    if (param != null && PriorityName.IsMatch(param)) { return $"argument {param} of {Owner(callee.DeclaringType)}::{callee.Name}"; }
                    bool passes = callee.DeclaringType.Name is "Math" or "MathF" or "MathHelper" && callee.Name is "Min" or "Max" or "Clamp";
                    if (callee.ReturnType.MetadataType == MetadataType.Void && ins.OpCode.Code != Code.Newobj) { return null; }
                    return Then(method, ins, hops, seen, passes ? callee.Name : $"{callee.Name}()");
                default:
                    return null;
            }
        }

        /// <summary>The result of <paramref name="ins"/> followed on (one hop more).</summary>
        private static string Then(MethodDefinition method, Instruction ins, int hops, HashSet<Instruction> seen, string step) =>
            Follow(method, ins, 1, hops + 1, seen) is string next ? $"{step} → {next}" : null;

        /// <summary>A parameter's name, from the callee's definition when it resolves (a member reference has none).</summary>
        private static string ParameterName(MethodReference callee, int index)
        {
            MethodDefinition def = null;
            try { def = callee.Resolve(); } catch (AssemblyResolutionException) { }
            var parameters = def?.Parameters ?? callee.Parameters;
            return index < parameters.Count && !string.IsNullOrEmpty(parameters[index].Name) ? parameters[index].Name : null;
        }

        private static int LocalIndex(Instruction ins) => ins.OpCode.Code switch
        {
            Code.Stloc_0 => 0, Code.Stloc_1 => 1, Code.Stloc_2 => 2, Code.Stloc_3 => 3,
            _ => ((VariableDefinition)ins.Operand).Index
        };

        private static bool LoadsLocal(Instruction ins, int index) => ins.OpCode.Code switch
        {
            Code.Ldloc_0 => index == 0, Code.Ldloc_1 => index == 1, Code.Ldloc_2 => index == 2, Code.Ldloc_3 => index == 3,
            Code.Ldloc or Code.Ldloc_S => ((VariableDefinition)ins.Operand).Index == index,
            _ => false
        };

        /// <summary>How many values an instruction takes off the stack.</summary>
        private static int Pops(Instruction ins, MethodDefinition method)
        {
            switch (ins.OpCode.StackBehaviourPop)
            {
                case StackBehaviour.Pop0: return 0;
                case StackBehaviour.Pop1: case StackBehaviour.Popi: case StackBehaviour.Popref: return 1;
                case StackBehaviour.Pop1_pop1: case StackBehaviour.Popi_pop1: case StackBehaviour.Popi_popi: case StackBehaviour.Popi_popi8:
                case StackBehaviour.Popi_popr4: case StackBehaviour.Popi_popr8: case StackBehaviour.Popref_pop1: case StackBehaviour.Popref_popi: return 2;
                case StackBehaviour.Popi_popi_popi: case StackBehaviour.Popref_popi_popi: case StackBehaviour.Popref_popi_popi8:
                case StackBehaviour.Popref_popi_popr4: case StackBehaviour.Popref_popi_popr8: case StackBehaviour.Popref_popi_popref: return 3;
                case StackBehaviour.PopAll: return 1000;
                case StackBehaviour.Varpop:
                    if (ins.OpCode.Code == Code.Ret) { return method.ReturnType.MetadataType == MetadataType.Void ? 0 : 1; }
                    if (ins.Operand is MethodReference m) { return m.Parameters.Count + (m.HasThis && ins.OpCode.Code != Code.Newobj ? 1 : 0); }
                    if (ins.Operand is CallSite site) { return site.Parameters.Count + 1; }
                    return 0;
                default: return 0;
            }
        }

        /// <summary>How many values an instruction leaves on the stack.</summary>
        private static int Pushes(Instruction ins)
        {
            switch (ins.OpCode.StackBehaviourPush)
            {
                case StackBehaviour.Push0: return 0;
                case StackBehaviour.Push1_push1: return 2;
                case StackBehaviour.Varpush:
                    if (ins.OpCode.Code == Code.Newobj) { return 1; }
                    return ins.Operand is MethodReference m && m.ReturnType.MetadataType != MetadataType.Void ? 1 : ins.Operand is CallSite s && s.ReturnType.MetadataType != MetadataType.Void ? 1 : 0;
                default: return 1;
            }
        }

        /// <summary>"Type::Method" of a method, closures and lambdas under the type they were written in.</summary>
        private static string Where(MethodDefinition method) => $"{Owner(method.DeclaringType)}::{Clean(method.Name)}";

        /// <summary>A type's name with its outer types (Gunnery/Settings), compiler-made ones left out.</summary>
        private static string Owner(TypeReference type)
        {
            var parts = new List<string>();
            for (var t = type; t != null; t = t.DeclaringType)
            {
                if (!t.Name.StartsWith("<")) { parts.Insert(0, t.Name); }
            }
            return string.Join("/", parts);
        }

        /// <summary>A member name without the compiler's decorations (backing fields, lambdas: &lt;get_X&gt;b__1_0 → get_X).</summary>
        private static string Clean(string name)
        {
            var m = Regex.Match(name, "^<([^>]+)>");
            return m.Success ? m.Groups[1].Value : name;
        }
    }
}
