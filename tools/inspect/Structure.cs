using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace CwpInspect
{
    /// <summary>
    /// structure compile.rsp structure.txt MODULES.md [update]: does the source still follow the structure in
    /// structure.txt (layers, file names and lengths, summaries) and the semantic rules (CWP100, CWP200: Analyzers.cs),
    /// and does the module index match it? update: writes the
    /// index. compile.rsp is what build.ps1 gave the compiler (work\csc_luacs_DedicatedServer.rsp): run a build first.
    /// Which type uses which comes from the compiler, so a call through a variable counts as well.
    /// 2.22.3 (C0): MODULES.md "-" checks a second build's source (the client's, work\csc_luacs_Barotrauma.rsp) without the
    /// index and without the unused-exception list (an exception may be one side's only); a file whose code is all for the
    /// other side (a whole-file #if CLIENT in the server's build) has no type to name.
    /// </summary>
    internal static class Structure
    {
        private sealed class OwnType
        {
            public string Name, Summary = "";
            public readonly SortedSet<string> Files = new SortedSet<string>(StringComparer.Ordinal);
            public string Folder => Files.Count == 0 ? "" : Path.GetDirectoryName(Files.First()).Replace('\\', '/');
        }

        private sealed class Rules
        {
            public readonly Dictionary<string, int> Layer = new Dictionary<string, int>();
            public readonly List<List<string>> Layers = new List<List<string>>();
            public readonly Dictionary<string, string> About = new Dictionary<string, string>();
            public readonly Dictionary<string, string> Allowed = new Dictionary<string, string>();
            public readonly Dictionary<string, string> Long = new Dictionary<string, string>();
            public readonly Dictionary<string, string> Pure = new Dictionary<string, string>();
            public readonly HashSet<string> Used = new HashSet<string>();
            public int Lines = int.MaxValue;

            public Rules(string file)
            {
                foreach (var raw in File.ReadAllLines(file))
                {
                    string line = raw.Trim();
                    if (line.Length == 0 || line.StartsWith("#")) { continue; }
                    var halves = line.Split('|', 2).Select(h => h.Trim()).ToArray();
                    var words = halves[0].Split(' ', StringSplitOptions.RemoveEmptyEntries);
                    string note = halves.Length > 1 ? halves[1] : "";
                    switch (words[0])
                    {
                        case "layer":
                            foreach (var area in words.Skip(1)) { Layer[area] = Layers.Count; }
                            Layers.Add(words.Skip(1).ToList());
                            break;
                        case "about": About[words[1]] = note; break;
                        case "allow": Allowed[$"{words[1]} {words[2]}"] = note; break;
                        case "long": Long[words[1]] = note; break;
                        case "lines": Lines = int.Parse(words[1]); break;
                        case "pure": Pure[words[1]] = note; break;
                        default: throw new InvalidDataException("structure.txt: " + line);
                    }
                }
            }
        }

        public static int Run(string[] args)
        {
            if (args.Length < 3) { Console.WriteLine("structure compile.rsp structure.txt MODULES.md [update]"); return 2; }
            var problems = new List<string>();
            var rules = new Rules(args[1]);
            var arguments = CSharpCommandLineParser.Default.Parse(new[] { "@" + Path.GetFullPath(args[0]) }, Path.GetDirectoryName(Path.GetFullPath(args[0])), null);
            string root = Path.GetDirectoryName(arguments.SourceFiles.First(f => f.Path.EndsWith("_luacs_globalusings.cs")).Path);
            var options = arguments.ParseOptions.WithDocumentationMode(DocumentationMode.Parse);
            var trees = arguments.SourceFiles.Select(f => CSharpSyntaxTree.ParseText(File.ReadAllText(f.Path), options, f.Path)).ToList();
            var compilation = CSharpCompilation.Create("cwp", trees, arguments.MetadataReferences.Select(r => MetadataReference.CreateFromFile(r.Reference)), arguments.CompilationOptions);
            var errors = compilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).ToList();
            if (errors.Count > 0) { problems.Add($"doesn't compile ({errors.Count}): {errors[0]}"); }
            // 2.22.0: the semantic rules CWP100 and CWP200 (Analyzers.cs) on the same compilation.
            problems.AddRange(Analyzers.Check(compilation, trees.Where(t => !t.FilePath.EndsWith("_luacs_globalusings.cs")), root));

            var impure = new SortedSet<string>(StringComparer.Ordinal);
            var types = new SortedDictionary<string, OwnType>(StringComparer.Ordinal);
            // 2.22.3 review (spec-8): the types of whole-file #if CLIENT files, for the index (the server's build has none).
            var clientTypes = new SortedDictionary<string, OwnType>(StringComparer.Ordinal);
            var uses = new SortedDictionary<string, SortedSet<string>>(StringComparer.Ordinal);
            foreach (var tree in trees.Where(t => !t.FilePath.EndsWith("_luacs_globalusings.cs")))
            {
                string path = Path.GetRelativePath(root, tree.FilePath).Replace('\\', '/');
                string[] parts = Path.GetFileNameWithoutExtension(path).Split('.');
                int lines = tree.GetText().Lines.Count;
                if (lines > rules.Lines)
                {
                    if (rules.Long.ContainsKey(path)) { rules.Used.Add(path); }
                    else { problems.Add($"{path}: {lines} lines (at most {rules.Lines}): split it, or give the reason in structure.txt (long {path} | …)"); }
                }
                var declared = tree.GetRoot().DescendantNodes(n => n is CompilationUnitSyntax || n is BaseNamespaceDeclarationSyntax)
                    .OfType<MemberDeclarationSyntax>().Where(m => m is BaseTypeDeclarationSyntax || m is DelegateDeclarationSyntax).ToList();
                bool otherSide = declared.Count == 0 && tree.GetRoot().DescendantTrivia().Any(t => t.IsKind(SyntaxKind.DisabledTextTrivia));
                if (!otherSide && !declared.Any(d => NameOf(d) == parts[0])) { problems.Add($"{path}: no type {parts[0]} in it (files are called Type.cs or Type.Part.cs)"); }
                if (otherSide && args[2] != "-") { ClientTypes(tree, options, path, parts, clientTypes); }
                if (parts.Length > 2) { problems.Add($"{path}: more than one part in the name"); }
                foreach (var d in declared)
                {
                    string name = NameOf(d), summary = Summary(d);
                    if (!types.TryGetValue(name, out var type)) { types[name] = type = new OwnType { Name = name }; }
                    type.Files.Add(path);
                    if (summary.Length == 0) { problems.Add($"{path}: {name} has no summary"); }
                    // The whole class is described where it's called like the class, the other files each say what their part does.
                    if (type.Summary.Length == 0 || (parts[0] == name && parts.Length == 1)) { type.Summary = summary; }
                    var model = compilation.GetSemanticModel(tree);
                    string area = Area(Path.GetDirectoryName(path).Replace('\\', '/'));
                    bool pure = rules.Pure.ContainsKey(area);
                    foreach (var node in d.DescendantNodes().OfType<SimpleNameSyntax>())
                    {
                        var info = model.GetSymbolInfo(node);
                        var symbol = info.Symbol ?? info.CandidateSymbols.FirstOrDefault();
                        // A pure area (structure.txt "pure"), checked before the filter below drops what isn't CWP's own.
                        if (pure && Impure(symbol, compilation) is string what) { impure.Add($"{area}: {name} uses {what}"); }
                        var top = symbol is INamedTypeSymbol own ? own : symbol?.ContainingType;
                        while (top?.ContainingType != null) { top = top.ContainingType; }
                        if (top == null || !SymbolEqualityComparer.Default.Equals(top.ContainingAssembly, compilation.Assembly) || top.Name == name || top.IsAnonymousType) { continue; }
                        if (!uses.TryGetValue(name, out var set)) { uses[name] = set = new SortedSet<string>(StringComparer.Ordinal); }
                        set.Add(top.Name);
                    }
                }
                foreach (var member in tree.GetRoot().DescendantNodes().OfType<MemberDeclarationSyntax>())
                {
                    if (Summaries(member).Count() > 1)
                    {
                        problems.Add($"{path}:{tree.GetLineSpan(member.Span).StartLinePosition.Line + 1}: two summaries on {NameOf(member)} (one of them belongs to something else)");
                    }
                }
            }

            problems.AddRange(impure);
            foreach (var type in types.Values)
            {
                var folders = type.Files.Select(f => Path.GetDirectoryName(f).Replace('\\', '/')).Distinct().ToList();
                if (folders.Count > 1) { problems.Add($"{type.Name} is spread over {string.Join(" and ", folders)}"); }
                if (!rules.Layer.ContainsKey(Area(type.Folder))) { problems.Add($"{type.Files.First()}: {Area(type.Folder)} isn't in any layer of structure.txt"); }
            }
            int pairs = 0;
            foreach (var (from, targets) in uses)
            {
                foreach (var to in targets.Where(types.ContainsKey))
                {
                    pairs++;
                    string a = Area(types[from].Folder), b = Area(types[to].Folder);
                    if (!rules.Layer.TryGetValue(a, out int low) || !rules.Layer.TryGetValue(b, out int high) || high <= low) { continue; }
                    if (rules.Allowed.ContainsKey($"{from} {to}")) { rules.Used.Add($"{from} {to}"); }
                    else { problems.Add($"{from} ({a}) uses {to} ({b}): a lower layer doesn't know the ones above it (App/Wiring.cs connects them)"); }
                }
            }
            bool second = args[2] == "-";
            foreach (var unused in rules.Allowed.Keys.Select(k => "allow " + k).Concat(rules.Long.Keys.Select(k => "long " + k)).Where(k => !second && !rules.Used.Contains(k.Substring(k.IndexOf(' ') + 1))))
            {
                problems.Add($"structure.txt: \"{unused}\" isn't needed anymore");
            }

            string index = second ? null : Index(root, rules, types, clientTypes, uses);
            if (index != null && args.Length > 3 && args[3] == "update")
            {
                File.WriteAllText(args[2], index, new UTF8Encoding(false));
                Console.WriteLine("INDEX written: " + args[2]);
            }
            else if (index != null && (!File.Exists(args[2]) || File.ReadAllText(args[2]).Replace("\r\n", "\n") != index))
            {
                problems.Add($"{Path.GetFileName(args[2])} doesn't match the source: run inspect.ps1 update");
            }
            foreach (var p in problems) { Console.WriteLine("PROBLEM " + p); }
            Console.WriteLine($"STRUCTURE{(second ? " (second build)" : "")} files={trees.Count - 1} types={types.Count} uses={pairs} exceptions={rules.Allowed.Count + rules.Long.Count} problems={problems.Count}");
            return problems.Count == 0 ? 0 : 1;
        }

        private static string Area(string folder) => folder.Split('/')[0];

        /// <summary>
        /// 2.22.3 review (spec-8): a file all of whose code is for the client (whole-file #if CLIENT, so the server's build has
        /// no type in it) parsed again as the client builds it: its types, with their summaries and files, for the index
        /// (syntax only: no uses; the client's own structure run checks its rules).
        /// </summary>
        private static void ClientTypes(SyntaxTree tree, CSharpParseOptions options, string path, string[] parts, SortedDictionary<string, OwnType> clientTypes)
        {
            var client = options.WithPreprocessorSymbols(options.PreprocessorSymbolNames.Where(s => s != "SERVER").Append("CLIENT"));
            var parsed = CSharpSyntaxTree.ParseText(File.ReadAllText(tree.FilePath), client, tree.FilePath);
            var declared = parsed.GetRoot().DescendantNodes(n => n is CompilationUnitSyntax || n is BaseNamespaceDeclarationSyntax)
                .OfType<MemberDeclarationSyntax>().Where(m => m is BaseTypeDeclarationSyntax || m is DelegateDeclarationSyntax);
            foreach (var d in declared)
            {
                string name = NameOf(d);
                if (!clientTypes.TryGetValue(name, out var type)) { clientTypes[name] = type = new OwnType { Name = name }; }
                type.Files.Add(path);
                if (type.Summary.Length == 0 || (parts[0] == name && parts.Length == 1)) { type.Summary = Summary(d); }
            }
        }

        /// <summary>
        /// What a pure area (structure.txt "pure") may not use, or null: a symbol of an assembly that is neither this
        /// compilation nor the base class library (System*, mscorlib, netstandard): a game type; and from the BCL the clock
        /// and chance (System.Random, DateTime.Now/UtcNow/Today, DateTimeOffset.Now/UtcNow, Environment.TickCount(64),
        /// System.Diagnostics.Stopwatch): pure rules take the time and seeds as parameters.
        /// </summary>
        private static string Impure(ISymbol symbol, Compilation compilation)
        {
            if (symbol == null || symbol is INamespaceSymbol || symbol is ITypeParameterSymbol || symbol is ILocalSymbol || symbol is IParameterSymbol
                || symbol is IRangeVariableSymbol || symbol is ILabelSymbol || symbol is IDiscardSymbol) { return null; }
            var type = symbol as INamedTypeSymbol ?? symbol.ContainingType;
            while (type?.ContainingType != null) { type = type.ContainingType; }
            var assembly = type?.ContainingAssembly ?? symbol.ContainingAssembly;
            string full = type?.OriginalDefinition.ToDisplayString() ?? "";
            if (full == "System.Random" || full == "System.Diagnostics.Stopwatch") { return $"{full} (no chance or clock in pure rules: pass seeds and times in)"; }
            if ((full == "System.DateTime" || full == "System.DateTimeOffset") && (symbol.Name == "Now" || symbol.Name == "UtcNow" || symbol.Name == "Today"))
            {
                return $"{full}.{symbol.Name} (no clock in pure rules: take now as a parameter)";
            }
            if (full == "System.Environment" && symbol.Name.StartsWith("TickCount")) { return $"{full}.{symbol.Name} (no clock in pure rules: take now as a parameter)"; }
            if (assembly == null || SymbolEqualityComparer.Default.Equals(assembly, compilation.Assembly)) { return null; }
            string name = assembly.Name ?? "";
            if (name.StartsWith("System") || name == "mscorlib" || name == "netstandard") { return null; }
            return $"{(full.Length > 0 ? full : symbol.ToDisplayString())} (a game type, from {name})";
        }

        private static string NameOf(MemberDeclarationSyntax m) => m switch
        {
            BaseTypeDeclarationSyntax t => t.Identifier.Text,
            DelegateDeclarationSyntax d => d.Identifier.Text,
            MethodDeclarationSyntax x => x.Identifier.Text,
            PropertyDeclarationSyntax x => x.Identifier.Text,
            BaseFieldDeclarationSyntax x => string.Join(",", x.Declaration.Variables.Select(v => v.Identifier.Text)),
            _ => m.Kind().ToString()
        };

        private static IEnumerable<XmlElementSyntax> Summaries(SyntaxNode node) => node.GetLeadingTrivia().Select(t => t.GetStructure()).OfType<DocumentationCommentTriviaSyntax>()
            .SelectMany(d => d.Content.OfType<XmlElementSyntax>()).Where(x => x.StartTag.Name.ToString() == "summary");

        private static string Summary(SyntaxNode node)
        {
            var summary = Summaries(node).LastOrDefault();
            if (summary == null) { return ""; }
            string text = "";
            foreach (var part in summary.Content)
            {
                text += part switch
                {
                    XmlEmptyElementSyntax see => see.Attributes.OfType<XmlCrefAttributeSyntax>().Select(a => "`" + a.Cref.ToString().Split('(')[0] + "`").FirstOrDefault() ??
                        see.Attributes.OfType<XmlNameAttributeSyntax>().Select(a => "`" + a.Identifier + "`").FirstOrDefault() ?? "",
                    _ => part.ToString()
                };
            }
            return string.Join(" ", text.Split('\n').Select(l => l.Trim().TrimStart('/').Trim()).Where(l => l.Length > 0)).Replace("&lt;", "<").Replace("&gt;", ">").Replace("&amp;", "&");
        }

        // ---------------------------------------------------------------- the module index

        private static string Index(string root, Rules rules, SortedDictionary<string, OwnType> types, SortedDictionary<string, OwnType> clientTypes,
            SortedDictionary<string, SortedSet<string>> uses)
        {
            var modules = Registry.Read(root).Where(m => m.Owner != null).ToLookup(m => m.Owner);
            var clientOnly = new HashSet<string>(clientTypes.Keys.Where(k => !types.ContainsKey(k)), StringComparer.Ordinal);
            var folders = types.Values.Concat(clientTypes.Values.Where(t => clientOnly.Contains(t.Name))).ToLookup(t => t.Folder);
            var links = new Dictionary<string, SortedSet<string>>();
            var users = new Dictionary<string, SortedSet<string>>();
            foreach (var (from, targets) in uses)
            {
                foreach (var to in targets.Where(types.ContainsKey))
                {
                    string a = types[from].Folder, b = types[to].Folder;
                    if (a == b) { continue; }
                    (links.TryGetValue(a, out var l) ? l : links[a] = new SortedSet<string>(StringComparer.Ordinal)).Add(b);
                    (users.TryGetValue(b, out var u) ? u : users[b] = new SortedSet<string>(StringComparer.Ordinal)).Add(a);
                }
            }
            static string Cell(string text) => text.Replace("|", "\\|").Replace("<", "\\<");
            var sb = new StringBuilder();
            sb.Append("# Module index\n\n");
            sb.Append("<!-- Generated by \"tools/inspect.ps1 update\" from the source; don't edit. The pre-commit hook (INSPECT) and check-all.ps1 fail when it's out of date. -->\n\n");
            sb.Append("Generated from the source: every submodule (folder) of `CrewWorkPriorities/CSharp/Shared`, what its classes are for,\n");
            sb.Append("what they register in the game, and which other submodules they use. How it all fits together is in\n");
            sb.Append("[ARCHITECTURE.md](ARCHITECTURE.md).\n\n");
            sb.Append("- **Registers** is what the class adds to the module list (`App/ModuleList.cs`): its name in the game's reports,\n");
            sb.Append("  *tick* (runs whenever a bot re-ranks its work), what it does when a round starts (*release* on the crew's old state,\n");
            sb.Append("  *reset* what every crew shares, *begin* on the new state; most need none), its elements in `priorities.xml` and the\n");
            sb.Append("  number of vanilla methods it patches (listed in `tools/patchlist.txt`).\n");
            sb.Append("- **Uses / used by**: a change here can reach the submodules under *used by*.\n");
            sb.Append("- *(client only)*: the class is in whole-file `#if CLIENT` files (the game client's build; the dedicated server\n");
            sb.Append("  has none of it). Its uses aren't listed.\n\n");
            for (int layer = 0; layer < rules.Layers.Count; layer++)
            {
                sb.Append($"- Layer {layer + 1}: {string.Join(", ", rules.Layers[layer].Select(a => $"[{a}](#{a.ToLowerInvariant()})"))}\n");
            }
            foreach (var area in rules.Layers.SelectMany(l => l))
            {
                sb.Append($"\n## {area}\n");
                if (rules.About.TryGetValue(area, out var about)) { sb.Append($"\n{about}\n"); }
                if (rules.Pure.TryGetValue(area, out var pureNote)) { sb.Append($"\nPure (checked by inspect): {pureNote}.\n"); }
                foreach (var folder in folders.Where(f => Area(f.Key) == area).OrderBy(f => f.Key, StringComparer.Ordinal))
                {
                    if (folder.Key != area) { sb.Append($"\n### {folder.Key}\n"); }
                    sb.Append("\n| Class | What it does | Registers |\n|---|---|---|\n");
                    foreach (var type in folder.OrderBy(t => t.Name, StringComparer.Ordinal))
                    {
                        string registers = string.Join("<br>", modules[type.Name].Select(m => string.Join(", ", new[]
                        {
                            m.Name,
                            m.Tick != "-" ? "tick" : null,
                            m.Round.Count > 0 ? string.Join(", ", Registry.Steps.Where(m.Round.ContainsKey).Select(s => s.ToLowerInvariant())) : null,
                            m.Sections.Count > 0 ? string.Join(" ", m.Sections.Select(s => $"`<{s.Split('"')[1]}>`")) : null,
                            m.Patches.Count > 0 ? $"{m.Patches.Count} {(m.Patches.Count == 1 ? "patch" : "patches")}" : null
                        }.Where(x => x != null))));
                        string side = clientOnly.Contains(type.Name) ? " *(client only)*" : "";
                        sb.Append($"| `{type.Name}`{(type.Files.Count > 1 ? $" ({type.Files.Count} files)" : "")}{side} | {Cell(type.Summary)} | {registers} |\n");
                    }
                    if (links.TryGetValue(folder.Key, out var to)) { sb.Append($"\nUses: {string.Join(", ", to)}\n"); }
                    if (users.TryGetValue(folder.Key, out var by)) { sb.Append($"\nUsed by: {string.Join(", ", by)}\n"); }
                }
            }
            return sb.ToString();
        }
    }
}
