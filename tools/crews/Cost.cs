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
    /// cost compile.rsp tools/crews [patches.tsv]: what each way of holding a crew's state would change in the source. Ambient: the declarations
    /// of the crew's fields. Explicit: every method that touches such a field, directly or through what it calls, needs a crew
    /// (a parameter, or its class becomes an object), and every call of it hands one on.
    /// Also: who names "our" crew directly, and what the Harmony patches are handed to find a crew by.
    /// </summary>
    internal static class Cost
    {
        public static int Run(string[] args)
        {
            var known = new State(args[0], args[1]);
            var source = known.Source;
            var facts = known.Facts;
            var state = known.Crew.Select(v => v.Field).ToList();
            var touching = new HashSet<IMethodSymbol>(state.SelectMany(f => f.References).Where(r => r.Method != null && !r.Dev).Select(r => r.Method.OriginalDefinition), SymbolEqualityComparer.Default);
            Console.WriteLine($"state fields {state.Count} in {state.Select(f => f.Outer).Distinct(SymbolEqualityComparer.Default).Count()} classes and {state.Select(f => f.File).Distinct().Count()} files; declarations (lines) {state.Select(f => f.File + f.Line).Distinct().Count()}");
            Console.WriteLine($"references to them {state.Sum(f => f.References.Count(r => !r.Dev))} (outside their own class {state.Sum(f => f.References.Count(r => !r.Dev && r.Method != null && !SymbolEqualityComparer.Default.Equals(Source.Outer(r.Method), f.Outer)))})");

            // Upwards: who calls something that needs a crew.
            var callers = new Dictionary<IMethodSymbol, List<IMethodSymbol>>(SymbolEqualityComparer.Default);
            foreach (var (from, targets) in facts.Calls)
            {
                foreach (var to in targets)
                {
                    if (!callers.TryGetValue(to, out var list)) { callers[to] = list = new List<IMethodSymbol>(); }
                    list.Add(from);
                }
            }
            var need = new HashSet<IMethodSymbol>(touching, SymbolEqualityComparer.Default);
            var queue = new Queue<IMethodSymbol>(touching);
            while (queue.Count > 0)
            {
                if (!callers.TryGetValue(queue.Dequeue(), out var up)) { continue; }
                foreach (var m in up) { if (need.Add(m)) { queue.Enqueue(m); } }
            }
            need.RemoveWhere(m => Source.Outer(m).Name.StartsWith("DevTest"));
            var statics = need.Where(m => m.IsStatic).ToList();
            var properties = statics.Where(m => m.AssociatedSymbol is IPropertySymbol).Select(m => (IPropertySymbol)m.AssociatedSymbol).Distinct<IPropertySymbol>(SymbolEqualityComparer.Default).ToList();
            var methods = statics.Where(m => m.AssociatedSymbol == null && m.MethodKind == MethodKind.Ordinary).ToList();
            int all = source.Types().SelectMany(t => t.GetMembers().OfType<IMethodSymbol>()).Count(m => m.MethodKind == MethodKind.Ordinary && !Source.Outer(m).Name.StartsWith("DevTest"));
            Console.WriteLine($"methods in the mod {all}; that touch crew state themselves {touching.Count(m => m.AssociatedSymbol == null)}; that need a crew in the end: static methods {methods.Count}, static properties {properties.Count}, methods of objects {need.Count(m => !m.IsStatic)}");
            Console.WriteLine($"explicit: call sites to change {methods.Sum(m => facts.CallSites.TryGetValue(m, out int n) ? n : 0)}, property uses {properties.Sum(p => facts.PropertySites.TryGetValue(p, out int n) ? n : 0)}, method groups handed on as delegates {methods.Sum(m => facts.AsDelegate.TryGetValue(m, out int n) ? n : 0)}, plus the {state.Sum(f => f.References.Count(r => !r.Dev))} references");
            var lines = new HashSet<string>();
            var set = state.ToHashSet();
            foreach (var tree in source.Trees.Where(t => !source.Path_(t).StartsWith("Dev/")))
            {
                var model = source.Model(tree);
                foreach (var name in tree.GetRoot().DescendantNodes().OfType<SimpleNameSyntax>())
                {
                    var symbol = model.GetSymbolInfo(name).Symbol;
                    bool hit = symbol is IMethodSymbol m && need.Contains((m.ReducedFrom ?? m).OriginalDefinition) && m.IsStatic ||
                        symbol is IPropertySymbol p && p.IsStatic && (p.GetMethod != null && need.Contains(p.GetMethod.OriginalDefinition) || facts.Fields.TryGetValue(p.OriginalDefinition, out var pf) && set.Contains(pf)) ||
                        symbol is IFieldSymbol f && f.IsStatic && facts.Fields.TryGetValue(f.OriginalDefinition, out var ff) && set.Contains(ff);
                    if (hit) { lines.Add(source.At(name)); }
                }
            }
            Console.WriteLine($"explicit: lines touched {lines.Count + methods.Count} of {source.Trees.Where(t => !source.Path_(t).StartsWith("Dev/")).Sum(t => t.GetText().Lines.Count)} (uses {lines.Count}, signatures {methods.Count}) in {lines.Select(l => l.Split(':')[0]).Distinct().Count()} files");
            Ours(source);
            Patches(source, args.Length > 2 ? args[2] : null);
            return 0;
        }

        /// <summary>Direct words for "our" crew and for what the game has once.</summary>
        private static void Ours(Source source)
        {
            var words = new HashSet<string> { "MainSub", "OnOurTeam", "IsManagedBot", "IsCrewSub", "GameSession", "CharacterList", "ItemList", "IsAuthority", "Loaded", "IsCrew", "MainSubs", "Hull", "HullList", "GapList", "TotalTime", "StructureList", "WallList" };
            var count = new SortedDictionary<string, SortedDictionary<string, int>>(StringComparer.Ordinal);
            foreach (var tree in source.Trees)
            {
                string area = source.Path_(tree).Split('/')[0];
                if (area == "Dev") { continue; }
                var model = source.Model(tree);
                foreach (var name in tree.GetRoot().DescendantNodes().OfType<SimpleNameSyntax>())
                {
                    string text = name.Identifier.ValueText;
                    var symbol = words.Contains(text) || (text == "HomeScope") ? model.GetSymbolInfo(name).Symbol : null;
                    if (symbol == null) { continue; }
                    string what = symbol is INamedTypeSymbol t ? t.Name == "HomeScope" && area != "Crew" ? "HomeScope.*" : null : symbol is ILocalSymbol or IParameterSymbol ? null : $"{symbol.ContainingType?.Name}.{symbol.Name}";
                    if (what == null) { continue; }
                    if (!count.TryGetValue(what, out var by)) { count[what] = by = new SortedDictionary<string, int>(StringComparer.Ordinal); }
                    by[area] = by.TryGetValue(area, out int n) ? n + 1 : 1;
                }
            }
            foreach (var (what, by) in count.OrderByDescending(p => p.Value.Values.Sum()).Where(p => p.Value.Values.Sum() > 5))
            {
                Console.WriteLine($"names {what,-34} {by.Values.Sum(),5}  " + string.Join(" ", by.OrderByDescending(b => b.Value).Select(b => $"{b.Key} {b.Value}")));
            }
        }

        /// <summary>Every patch method, and the best thing in its parameters to find a crew by.</summary>
        private static void Patches(Source source, string file)
        {
            var rows = new List<string>();
            foreach (var tree in source.Trees.Where(t => !source.Path_(t).StartsWith("Dev/")))
            {
                var model = source.Model(tree);
                foreach (var call in tree.GetRoot().DescendantNodes().OfType<InvocationExpressionSyntax>())
                {
                    if (call.Expression is not MemberAccessExpressionSyntax { Name: { Identifier: { ValueText: "Patch" } } } access || model.GetTypeInfo(access.Expression).Type?.Name != "Patcher") { continue; }
                    var target = call.ArgumentList.Arguments[0].Expression is TypeOfExpressionSyntax typeOf ? model.GetTypeInfo(typeOf.Type).Type : null;
                    var owner = call.ArgumentList.Arguments.Select(a => a.Expression).OfType<TypeOfExpressionSyntax>().Skip(1).FirstOrDefault() is TypeOfExpressionSyntax second ? model.GetTypeInfo(second.Type).Type : null;
                    foreach (var a in call.ArgumentList.Arguments.Where(a => a.NameColon?.Name.Identifier.ValueText is "prefix" or "postfix" or "finalizer" or "transpiler"))
                    {
                        string name = a.Expression switch { LiteralExpressionSyntax l => l.Token.ValueText, InvocationExpressionSyntax n => n.ArgumentList.Arguments[0].ToString().Split('.').Last(), _ => a.Expression.ToString() };
                        var method = (owner ?? (ITypeSymbol)Source.Outer(model.GetDeclaredSymbol(call.Ancestors().OfType<BaseTypeDeclarationSyntax>().First())))?.GetMembers(name).OfType<IMethodSymbol>().FirstOrDefault();
                        string by = method == null ? "?" : By(method);
                        rows.Add($"{target?.Name}\t{call.ArgumentList.Arguments[1]}\t{a.NameColon.Name}\t{owner?.Name}.{name}\t{by}\t{(method == null ? "" : string.Join(", ", method.Parameters.Select(p => $"{p.Type.Name} {p.Name}")))}");
                    }
                }
            }
            foreach (var g in rows.GroupBy(r => r.Split('\t')[4]).OrderByDescending(g => g.Count())) { Console.WriteLine($"patches by {g.Key,-22} {g.Count()}"); }
            if (file != null) { File.WriteAllLines(file, rows); }
            // Objects of the mod that vanilla calls: objectives (they have their character) and others.
            var own = source.Types().Where(t => t.BaseType != null && !source.Ours(t.BaseType) && t.BaseType.SpecialType == SpecialType.None && t.BaseType.ContainingNamespace?.ToString().StartsWith("Barotrauma") == true).ToList();
            Console.WriteLine($"classes made from vanilla ones {own.Count}: " + string.Join(", ", own.GroupBy(t => t.BaseType.Name).OrderByDescending(g => g.Count()).Select(g => $"{g.Key} {g.Count()}")));
        }

        private static string By(IMethodSymbol method)
        {
            bool Is(IParameterSymbol p, string name) { for (var t = p.Type; t != null; t = t.BaseType) { if (t.Name == name) { return true; } } return false; }
            foreach (var (type, words) in new[] { ("AIObjective", "the bot (objective)"), ("AIController", "the bot (controller)"), ("AIObjectiveManager", "the bot (manager)"), ("CharacterHealth", "a patient"), ("Ragdoll", "a character"), ("AnimController", "a character"), ("Character", "a character"), ("SteeringManager", "the bot (steering)"), ("PathFinder", "the bot (steering)") })
            {
                if (method.Parameters.Any(p => Is(p, type))) { return words; }
            }
            foreach (var (type, words) in new[] { ("ItemComponent", "a device's sub"), ("Item", "an item"), ("Inventory", "an inventory"), ("Hull", "a room's sub"), ("Structure", "a wall's sub"), ("Submarine", "a sub"), ("Entity", "an entity") })
            {
                if (method.Parameters.Any(p => Is(p, type))) { return words; }
            }
            return "nothing (world or prefab)";
        }
    }
}
