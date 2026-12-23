using Mono.Cecil;
using Mono.Cecil.Cil;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace CwpCrews
{
    /// <summary>
    /// waits before.dll after.dll (both from restore): the methods inspect's compare calls changed, looked at again. A value stored
    /// through a reference waits in a local where it waited on the stack before, so the numbers and the order of the locals differ.
    /// Without the locals and the dup, a method must have the same instructions with the same operands in the same order, every jump
    /// going to the same place. How a class's first values are made (their order, a delegate kept or made) isn't judged here: the
    /// start command compares the values themselves. Anything else is a difference.
    /// </summary>
    internal static class Waits
    {
        public static int Run(string[] args)
        {
            var old = Methods(args[0]);
            var now = Methods(args[1]);
            int first = 0, differ = 0;
            foreach (var (name, before) in old.OrderBy(p => p.Key, StringComparer.Ordinal))
            {
                bool start = before.IsConstructor && before.IsStatic || before.Name.StartsWith("<.cctor>");
                if (start && !(now.TryGetValue(name, out var made) && Words(made).SequenceEqual(Words(before)))) { first++; continue; }
                if (!now.TryGetValue(name, out var after)) { differ++; Console.WriteLine($"gone      {name}"); continue; }
                var a = Words(before);
                var b = Words(after);
                if (a.SequenceEqual(b)) { continue; }
                differ++;
                int at = Enumerable.Range(0, Math.Min(a.Count, b.Count)).FirstOrDefault(i => a[i] != b[i], Math.Min(a.Count, b.Count));
                Console.WriteLine($"different {name} at {at}: {(at < a.Count ? a[at] : "end")} / {(at < b.Count ? b[at] : "end")}");
            }
            foreach (var name in now.Keys.Where(n => !old.ContainsKey(n))) { differ++; Console.WriteLine($"new       {name}"); }
            Console.WriteLine($"WAITS methods={old.Count} classes whose first values are made another way={first} different={differ}");
            return differ == 0 ? 0 : 1;
        }

        private static Dictionary<string, MethodDefinition> Methods(string file)
        {
            var module = ModuleDefinition.ReadModule(file, new ReaderParameters { AssemblyResolver = new DefaultAssemblyResolver() });
            var found = new Dictionary<string, MethodDefinition>();
            foreach (var m in module.GetTypes().SelectMany(t => t.Methods).Where(m => m.HasBody))
            {
                // The compiler numbers its own names by position: the same content under another number is found by the order.
                string name = Plain(m.FullName);
                for (int n = 1; !found.TryAdd(n == 1 ? name : $"{name} ({n})", m); n++) { }
            }
            return found;
        }

        private static bool Waiting(Instruction i) => i.OpCode == OpCodes.Dup || i.OpCode == OpCodes.Nop || i.OpCode.Name.StartsWith("ldloc") || i.OpCode.Name.StartsWith("stloc");

        private static List<string> Words(MethodDefinition method)
        {
            var kept = new Dictionary<Instruction, int>();
            int n = 0;
            // A jump to a waiting instruction goes to the next one that does something.
            foreach (var i in method.Body.Instructions) { kept[i] = n; if (!Waiting(i)) { n++; } }
            return method.Body.Instructions.Where(i => !Waiting(i)).Select(i => i.OpCode.Name + " " + i.Operand switch
            {
                null => "",
                Instruction to => "->" + kept[to],
                Instruction[] all => "->" + string.Join(",", all.Select(t => kept[t])),
                VariableDefinition => "local",
                MemberReference m => Plain(m.FullName),
                _ => i.Operand.ToString(),
            }).ToList();
        }

        private static string Plain(string name) => Regex.Replace(name, @"(<>c__DisplayClass|>[a-z]__|<>9__|__|\|)\d+(_\d+)?", "$1#");
    }
}
