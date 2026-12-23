using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace CwpCrews
{
    /// <summary>
    /// lookups compile.rsp hotpaths.txt: how many times a table is asked by its key in the bodies that run per frame (the hot
    /// paths and every patch body), with what they call in the mod down to three levels: the most a dense array could save there.
    /// A static count: a path not taken counts, a loop counts once.
    /// </summary>
    internal static class Lookups
    {
        public static int Run(string[] args)
        {
            var source = new Source(args[0]);
            var facts = new Facts(source);
            var sites = new Dictionary<IMethodSymbol, (int Single, int Pair, int Other, int State)>(SymbolEqualityComparer.Default);
            foreach (var f in facts.Fields.Values)
            {
                foreach (var r in f.References.Where(r => r.Method != null && !r.Dev))
                {
                    sites.TryGetValue(r.Method, out var n);
                    n.State++;
                    if ((r.Use & Use.ByKey) != 0 && Facts.IsTable(f.Type))
                    {
                        var key = ((INamedTypeSymbol)f.Type).TypeArguments[0];
                        if (key.IsTupleType) { n.Pair++; } else if (Classifier.EntityKind(key) != null) { n.Single++; } else { n.Other++; }
                    }
                    sites[r.Method] = n;
                }
            }
            Console.WriteLine($"by-key sites in the whole mod: entity {sites.Values.Sum(s => s.Single)}, pair {sites.Values.Sum(s => s.Pair)}, other {sites.Values.Sum(s => s.Other)}");
            var names = File.ReadAllLines(args[1]).Select(l => l.Split('#')[0].Trim()).Where(l => l.Contains('.')).ToHashSet();
            var hot = source.Types().SelectMany(t => t.GetMembers().OfType<IMethodSymbol>()).Where(m => names.Contains($"{Source.Outer(m).Name}.{m.Name}") || names.Contains(m.ContainingType.ToDisplayString(SymbolDisplayFormat.CSharpShortErrorMessageFormat) + "." + m.Name)).ToList();
            var patches = source.Types().SelectMany(t => t.GetMembers().OfType<IMethodSymbol>()).Where(m => m.IsStatic && (m.Name.EndsWith("Prefix") || m.Name.EndsWith("Postfix"))).ToList();
            foreach (var (label, list) in new[] { ("hot paths", hot), ("patch bodies", patches) })
            {
                int single = 0, pair = 0, other = 0, methods = 0;
                foreach (var root in list)
                {
                    var seen = new HashSet<IMethodSymbol>(SymbolEqualityComparer.Default) { root };
                    var edge = new List<IMethodSymbol> { root };
                    for (int depth = 0; depth < 3; depth++)
                    {
                        edge = edge.SelectMany(m => facts.Calls.TryGetValue(m, out var to) ? to : Enumerable.Empty<IMethodSymbol>()).Where(seen.Add).ToList();
                    }
                    var all = seen.Select(m => sites.TryGetValue(m, out var n) ? n : default).ToList();
                    single += all.Sum(n => n.Single); pair += all.Sum(n => n.Pair); other += all.Sum(n => n.Other); methods += all.Count(n => n.State > 0);
                }
                Console.WriteLine($"{label}: {list.Count} bodies; with three levels of calls: entity {single}, pair {pair}, other {other} by-key sites; methods that touch a static {methods}; per body {(double)(single + pair + other) / Math.Max(1, list.Count):0.0}");
            }
            return 0;
        }
    }
}
