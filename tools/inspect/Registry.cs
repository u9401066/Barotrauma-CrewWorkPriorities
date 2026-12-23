using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace CwpInspect
{
    /// <summary>
    /// What the mod really registers, read from the source: every module in its order (App/ModuleList.cs), with its
    /// per-bot hook, what it does at a round's start (Release, Reset, Begin), settings sections and Harmony patches.
    ///   registry &lt;src&gt; [order]               prints it; order: as lists (hooks, the three steps, settings sections, patches),
    ///                                        each in its order, whichever module is which (to compare before and after a refactoring)
    ///   patches &lt;src&gt; patchlist.txt [update]  patchlist.txt (for checkpatch.ps1) must match it; update: writes it
    /// Both fail when a patch names a host class and a method of another class: that compiles, but the patch isn't
    /// found in the game.
    /// 2.22.3 (C0): the source is parsed twice, as the server (SERVER) and as the client (CLIENT) build it; a patch found in
    /// only one parse is listed with its side, "[client] " or "[server] " (checkpatch.ps1 checks it against that side's game
    /// only); a module found in one parse only is merged in at its place in the list.
    /// </summary>
    internal static class Registry
    {
        internal sealed class Entry
        {
            public string Name, Tick = "-";
            /// <summary>What it does when a round starts, by step.</summary>
            public Dictionary<string, string> Round = new Dictionary<string, string>();
            /// <summary>The class whose Register() makes it.</summary>
            public string Owner;
            public List<string> Sections = new List<string>();
            public List<(string Line, string Priority)> Patches = new List<(string, string)>();
        }

        /// <summary>The steps of a round's start, in the order Modules.NewRound runs them for every module.</summary>
        internal static readonly string[] Steps = { "Release", "Reset", "Begin" };

        private static readonly List<string> problems = new List<string>();

        public static int Print(string[] args)
        {
            if (args.Length > 1 && args[1] == "order")
            {
                var all = Read(args[0]);
                foreach (var e in all.Where(e => e.Tick != "-")) { Console.WriteLine("tick " + e.Tick); }
                foreach (var step in Steps) { foreach (var e in all.Where(e => e.Round.ContainsKey(step))) { Console.WriteLine($"{step.ToLowerInvariant()} {e.Round[step]}"); } }
                foreach (var section in all.SelectMany(e => e.Sections)) { Console.WriteLine("section " + section); }
                foreach (var (line, priority) in all.SelectMany(e => e.Patches)) { Console.WriteLine($"patch {line}{(priority.Length > 0 ? " @" + priority : "")}"); }
                return Report();
            }
            foreach (var e in Read(args[0]))
            {
                Console.WriteLine($"MODULE {e.Name}\n  tick {e.Tick}{string.Concat(Steps.Where(e.Round.ContainsKey).Select(s => $"\n  {s.ToLowerInvariant()} {e.Round[s]}"))}\n  sections {string.Join(", ", e.Sections)}");
                foreach (var (line, priority) in e.Patches) { Console.WriteLine($"  patch {line}{(priority.Length > 0 ? " @" + priority : "")}"); }
            }
            return Report();
        }

        public static int Patches(string[] args)
        {
            var now = Read(args[0]).SelectMany(e => e.Patches.Select(p => p.Line)).ToList();
            var file = File.Exists(args[1]) ? File.ReadAllLines(args[1]).Where(l => l.Length > 0).ToList() : new List<string>();
            if (args.Length > 2 && args[2] == "update")
            {
                File.WriteAllText(args[1], string.Join("\n", now) + "\n", new UTF8Encoding(false));
                Console.WriteLine($"PATCHLIST written: {now.Count} entries");
                return Report();
            }
            foreach (var line in now.Except(file)) { problems.Add("not in patchlist.txt: " + line); }
            foreach (var line in file.Except(now)) { problems.Add("patchlist.txt only: " + line); }
            Console.WriteLine($"PATCHLIST registered={now.Count} listed={file.Count} differences={problems.Count}{(problems.Count > 0 ? " (if they are meant: inspect.ps1 update)" : "")}");
            return Report();
        }

        private static int Report()
        {
            var distinct = problems.Distinct().ToList();
            foreach (var p in distinct) { Console.WriteLine("PROBLEM " + p); }
            return distinct.Count == 0 ? 0 : 1;
        }

        /// <summary>The side prefix of a patch line found only in the client's parse.</summary>
        internal const string ClientOnly = "[client] ";
        /// <summary>The side prefix of a patch line found only in the server's parse.</summary>
        internal const string ServerOnly = "[server] ";

        /// <summary>
        /// Every module, in its order, from both parses (2.22.3): the server's list with the client-only modules merged in
        /// after their predecessor; a patch in one parse only carries its side's prefix.
        /// </summary>
        internal static List<Entry> Read(string src)
        {
            var server = Read(src, "SERVER");
            var client = Read(src, "CLIENT");
            var result = new List<Entry>(server);
            Entry previous = null;
            foreach (var c in client)
            {
                var s = result.FirstOrDefault(e => e.Name == c.Name);
                if (s == null)
                {
                    int at = previous == null ? 0 : result.IndexOf(previous) + 1;
                    s = new Entry { Name = c.Name, Owner = c.Owner, Tick = c.Tick, Round = c.Round, Sections = c.Sections };
                    s.Patches.AddRange(c.Patches.Select(p => (ClientOnly + p.Line, p.Priority)));
                    result.Insert(at, s);
                }
                else
                {
                    if (s.Tick == "-") { s.Tick = c.Tick; }
                    foreach (var step in c.Round) { s.Round.TryAdd(step.Key, step.Value); }
                    foreach (var section in c.Sections.Where(x => !s.Sections.Contains(x))) { s.Sections.Add(section); }
                    s.Patches = MergePatches(s.Patches, c.Patches);
                }
                previous = s;
            }
            // A module of the server's parse that the client's lacks keeps its place; its patches are server-only.
            foreach (var s in result.Where(e => !client.Any(c => c.Name == e.Name)))
            {
                s.Patches = s.Patches.Select(p => p.Line.StartsWith(ClientOnly) ? p : (Line: ServerOnly + p.Line, Priority: p.Priority)).ToList();
            }
            return result;
        }

        /// <summary>One module's patches of both parses: in both, unmarked; in one, with that side's prefix (the server's order, the client's merged in).</summary>
        private static List<(string Line, string Priority)> MergePatches(List<(string Line, string Priority)> server, List<(string Line, string Priority)> client)
        {
            var result = server.Select(p => client.Any(c => c.Line == p.Line) ? p : (Line: ServerOnly + p.Line, Priority: p.Priority)).ToList();
            int at = 0;
            foreach (var c in client)
            {
                int found = result.FindIndex(r => r.Line == c.Line);
                if (found >= 0) { at = found + 1; continue; }
                result.Insert(at++, (ClientOnly + c.Line, c.Priority));
            }
            return result;
        }

        /// <summary>Every module, in its order, as the build with <paramref name="symbol"/> (SERVER or CLIENT) sees the source.</summary>
        private static List<Entry> Read(string src, string symbol)
        {
            var options = CSharpParseOptions.Default.WithPreprocessorSymbols(symbol);
            var roots = Directory.GetFiles(src, "*.cs", SearchOption.AllDirectories).OrderBy(p => p, StringComparer.Ordinal)
                .Select(p => (Path: Path.GetRelativePath(src, p).Replace('\\', '/'), Root: CSharpSyntaxTree.ParseText(File.ReadAllText(p), options).GetCompilationUnitRoot())).ToList();
            var created = roots.SelectMany(r => r.Root.DescendantNodes().OfType<ObjectCreationExpressionSyntax>()
                .Where(o => o.Type.ToString() == "Module" && o.ArgumentList?.Arguments.Count == 1).Select(o => (r.Path, Node: o))).ToList();
            var list = roots.SelectMany(r => r.Root.DescendantNodes().OfType<ClassDeclarationSyntax>()).FirstOrDefault(c => c.Identifier.Text == "ModuleList");
            // Before 2.15 all of them were in one list.
            if (list == null) { return created.Select(c => Make(c.Path, c.Node, null)).ToList(); }
            var result = new List<Entry>();
            var used = new HashSet<SyntaxNode>();
            foreach (var call in list.DescendantNodes().OfType<InvocationExpressionSyntax>())
            {
                if (call.Expression is not MemberAccessExpressionSyntax { Expression: IdentifierNameSyntax owner } access || access.Name.Identifier.Text != "Register") { continue; }
                var entry = created.FirstOrDefault(c => c.Node.Ancestors().OfType<MethodDeclarationSyntax>().FirstOrDefault()?.Identifier.Text == "Register" &&
                    c.Node.Ancestors().OfType<ClassDeclarationSyntax>().Last().Identifier.Text == owner.Identifier.Text);
                if (entry.Node == null) { problems.Add($"ModuleList: {owner.Identifier.Text}.Register() makes no Module"); continue; }
                if (!used.Add(entry.Node)) { problems.Add($"ModuleList: {owner.Identifier.Text} is in there twice"); }
                result.Add(Make(entry.Path, entry.Node, owner.Identifier.Text));
            }
            foreach (var (path, node) in created.Where(c => !used.Contains(c.Node))) { problems.Add($"{path}: module {node.ArgumentList.Arguments[0]} isn't in ModuleList"); }
            foreach (var same in result.GroupBy(e => e.Name).Where(g => g.Count() > 1)) { problems.Add($"two modules are called {same.Key}"); }
            return result;
        }

        /// <param name="owner">The class the entry is in, if it's in its own class: names without a class are that one's.</param>
        private static Entry Make(string path, ObjectCreationExpressionSyntax node, string owner)
        {
            var entry = new Entry { Name = node.ArgumentList.Arguments[0].ToString().Trim('"'), Owner = owner };
            string Full(SyntaxNode code) => owner == null ? Flat(code)
                : Regex.Replace(Regex.Replace(Flat(code), @"^(?=\w+$)", owner + "."), @"(=> |\{ |, )(?=(?:Settings\.)?[A-Z]\w*(?:\(\)|\(m, c|\)))", "$1" + owner + ".");
            foreach (var part in node.Initializer?.Expressions.OfType<AssignmentExpressionSyntax>() ?? Enumerable.Empty<AssignmentExpressionSyntax>())
            {
                string name = part.Left.ToString();
                if (name == "Tick") { entry.Tick = Full(part.Right); }
                else if (Steps.Contains(name)) { entry.Round[name] = Full(part.Right); }
                else if (name == "Sections")
                {
                    entry.Sections.AddRange(part.Right.DescendantNodesAndSelf().OfType<ObjectCreationExpressionSyntax>().Where(o => o.Type.ToString() == "SettingsSection").Select(Full));
                }
                else if (name == "Patches")
                {
                    foreach (var call in part.Right.DescendantNodes().OfType<InvocationExpressionSyntax>().Where(c => c.Expression.ToString() == "p.Patch")) { entry.Patches.Add(Patch(path, call, owner)); }
                }
            }
            return entry;
        }

        private static string Flat(SyntaxNode node) => string.Join(" ", node.ToString().Split(new[] { ' ', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries));

        private static (string Line, string Priority) Patch(string path, InvocationExpressionSyntax call, string inside)
        {
            var positional = call.ArgumentList.Arguments.Where(a => a.NameColon == null).Select(a => a.Expression).ToList();
            var named = call.ArgumentList.Arguments.Where(a => a.NameColon != null).ToDictionary(a => a.NameColon.Name.Identifier.Text, a => a.Expression);
            string type = TypeOf(positional[0], call), method = Text(positional[1]), host = TypeOf(positional[2], call);
            string args = !named.TryGetValue("args", out var list) ? "*" : list.ToString() == "Type.EmptyTypes" ? "" :
                string.Join(",", list.DescendantNodes().OfType<TypeOfExpressionSyntax>().Select(t => Clr(t.Type) + (t.Parent is MemberAccessExpressionSyntax { Name: { Identifier: { Text: "MakeByRefType" } } } ? "&" : "")));
            var hooks = new List<string>();
            foreach (var kind in new[] { "prefix", "postfix", "transpiler", "finalizer" })
            {
                if (!named.TryGetValue(kind, out var hook)) { continue; }
                hooks.Add($"{kind}={Text(hook)}");
                // nameof(Other.Method) next to typeof(Host) compiles; Harmony then looks for Host.Method and finds nothing.
                string owner = hook is not InvocationExpressionSyntax { ArgumentList: { Arguments: { Count: 1 } } } nameOf ? host
                    : nameOf.ArgumentList.Arguments[0].Expression is MemberAccessExpressionSyntax member ? member.Expression.ToString() : inside ?? host;
                if (owner != host) { problems.Add($"{path}: {type}.{method} is hosted by {host}, but its {kind} is in {owner}"); }
            }
            string priority = named.TryGetValue("priority", out var p) ? p.ToString().Split('.').Last() : "";
            return ($"{type}|{method}|{args}|{host}|{string.Join(";", hooks)}", priority);
        }

        /// <summary>typeof(X), or a local variable set to it.</summary>
        private static string TypeOf(ExpressionSyntax expression, SyntaxNode call)
        {
            if (expression is IdentifierNameSyntax name)
            {
                var variable = call.Ancestors().SelectMany(a => a.ChildNodes()).SelectMany(n => n.DescendantNodesAndSelf().OfType<VariableDeclaratorSyntax>())
                    .FirstOrDefault(v => v.Identifier.Text == name.Identifier.Text);
                expression = variable?.Initializer?.Value ?? expression;
            }
            return expression is TypeOfExpressionSyntax typeOf ? Clr(typeOf.Type) : expression.ToString();
        }

        private static string Text(ExpressionSyntax expression) => expression switch
        {
            LiteralExpressionSyntax literal => literal.Token.ValueText,
            InvocationExpressionSyntax nameOf => nameOf.ArgumentList.Arguments[0].Expression.ToString().Split('.').Last(),
            _ => expression.ToString()
        };

        /// <summary>The name reflection gives a type.</summary>
        private static string Clr(TypeSyntax type)
        {
            string text = type.ToString().Split('.').Last();
            if (type is GenericNameSyntax generic) { return $"{generic.Identifier.Text}`{generic.TypeArgumentList.Arguments.Count}"; }
            return text switch { "bool" => "Boolean", "float" => "Single", "int" => "Int32", "double" => "Double", "string" => "String", "object" => "Object", _ => text };
        }
    }
}
