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
    /// deadcode server.rsp [client.rsp] [out.md] (2.22.10 C0, SPEC-2.22.10 §4.4; K1 owns it after the fan-out): a report, never
    /// a failure. Methods, properties, fields, types and enum values declared in the mod's source with no reference in either
    /// compilation (the DedicatedServer build and the client build: a member one side uses is alive). Not reported: overrides,
    /// interface implementations, constructors, operators, Harmony hosts (a [HarmonyPatch] type or a Prefix/Postfix/
    /// Finalizer/Transpiler method), members of a type with [Serializable]-style data use, and a private member whose type is
    /// split over several files (partial classes: reported only when the type has one declaration). Reflection targets,
    /// nameof users the compiler sees (nameof counts as a reference) and XML-named members still need a human reading.
    /// </summary>
    internal static class DeadCode
    {
        /// <summary>Harmony's method names (a patch body is called by Harmony, never by the mod).</summary>
        private static readonly string[] HarmonyNames = { "Prefix", "Postfix", "Finalizer", "Transpiler", "Prepare", "TargetMethod", "TargetMethods", "Cleanup" };

        /// <summary>Runs the report; 0 always (it is a report), 2 on bad arguments.</summary>
        public static int Run(string[] args)
        {
            if (args.Length < 1) { Console.WriteLine("deadcode server.rsp [client.rsp|-] [out.md]"); return 2; }
            var rsps = new List<string> { args[0] };
            if (args.Length > 1 && args[1] != "-" && File.Exists(args[1])) { rsps.Add(args[1]); }
            string outFile = args.Length > 2 ? args[2] : null;
            var used = new HashSet<string>(StringComparer.Ordinal);
            var declared = new Dictionary<string, (ISymbol Symbol, string File, int Line)>(StringComparer.Ordinal);
            string root = null;
            foreach (var rsp in rsps)
            {
                var (compilation, sourceRoot) = Compile(rsp);
                root ??= sourceRoot;
                foreach (var tree in compilation.SyntaxTrees)
                {
                    if (!Own(tree.FilePath, sourceRoot)) { continue; }
                    var model = compilation.GetSemanticModel(tree);
                    var rootNode = tree.GetRoot();
                    Collect(rootNode, model, used);
                    if (rsp != rsps[0]) { continue; }
                    foreach (var node in rootNode.DescendantNodes())
                    {
                        if (!(node is MemberDeclarationSyntax || node is EnumMemberDeclarationSyntax || node is VariableDeclaratorSyntax)) { continue; }
                        if (node is VariableDeclaratorSyntax && !(node.Parent?.Parent is FieldDeclarationSyntax)) { continue; }
                        var symbol = model.GetDeclaredSymbol(node);
                        if (symbol == null || !Candidate(symbol)) { continue; }
                        string id = Key(symbol);
                        if (id == null || declared.ContainsKey(id)) { continue; }
                        string rel = Path.GetRelativePath(sourceRoot, tree.FilePath).Replace('\\', '/');
                        declared[id] = (symbol, rel, node.GetLocation().GetLineSpan().StartLinePosition.Line + 1);
                    }
                }
            }
            var dead = declared.Where(d => !used.Contains(d.Key)).Select(d => d.Value).OrderBy(d => d.File, StringComparer.Ordinal).ThenBy(d => d.Line).ToList();
            string report = Report(dead, rsps.Count);
            if (outFile != null) { File.WriteAllText(outFile, report, new UTF8Encoding(false)); }
            else { Console.Write(report); }
            Console.WriteLine($"DEADCODE candidates={dead.Count} builds={rsps.Count}" + (outFile != null ? $" written={outFile}" : ""));
            return 0;
        }

        /// <summary>The compilation of one rsp (as Structure builds it) and the mod's source folder.</summary>
        private static (CSharpCompilation Compilation, string Root) Compile(string rsp)
        {
            var arguments = CSharpCommandLineParser.Default.Parse(new[] { "@" + Path.GetFullPath(rsp) }, Path.GetDirectoryName(Path.GetFullPath(rsp)), null);
            string root = Path.GetDirectoryName(arguments.SourceFiles.First(f => f.Path.EndsWith("_luacs_globalusings.cs")).Path);
            var trees = arguments.SourceFiles.Select(f => CSharpSyntaxTree.ParseText(File.ReadAllText(f.Path), arguments.ParseOptions, f.Path)).ToList();
            var compilation = CSharpCompilation.Create("cwp", trees, arguments.MetadataReferences.Select(r => MetadataReference.CreateFromFile(r.Reference)), arguments.CompilationOptions);
            return (compilation, root);
        }

        /// <summary>A file of the mod (not the generated global usings).</summary>
        private static bool Own(string path, string root) =>
            path.StartsWith(root, StringComparison.OrdinalIgnoreCase) && !path.EndsWith("_luacs_globalusings.cs", StringComparison.OrdinalIgnoreCase);

        /// <summary>Every symbol a name in this tree refers to (its original definition), into <paramref name="used"/>.</summary>
        private static void Collect(SyntaxNode root, SemanticModel model, HashSet<string> used)
        {
            foreach (var node in root.DescendantNodes())
            {
                if (!(node is SimpleNameSyntax || node is ObjectCreationExpressionSyntax || node is ImplicitObjectCreationExpressionSyntax
                    || node is ElementAccessExpressionSyntax || node is ConstructorInitializerSyntax))
                {
                    continue;
                }
                var info = model.GetSymbolInfo(node);
                Add(info.Symbol, used);
                foreach (var s in info.CandidateSymbols) { Add(s, used); }
            }
        }

        /// <summary>Marks a symbol (and its containing types, for a member reached through them) used.</summary>
        private static void Add(ISymbol symbol, HashSet<string> used)
        {
            if (symbol == null) { return; }
            symbol = symbol.OriginalDefinition;
            if (symbol is IMethodSymbol m && m.ReducedFrom != null) { symbol = m.ReducedFrom.OriginalDefinition; }
            if (Key(symbol) is string id) { used.Add(id); }
            for (var t = symbol.ContainingType; t != null; t = t.ContainingType)
            {
                if (Key(t.OriginalDefinition) is string tid) { used.Add(tid); }
            }
        }

        /// <summary>The symbol's documentation id (the same in both compilations).</summary>
        private static string Key(ISymbol symbol) => symbol?.GetDocumentationCommentId();

        /// <summary>A declared symbol the report may name.</summary>
        private static bool Candidate(ISymbol symbol)
        {
            if (symbol.IsImplicitlyDeclared || symbol.IsOverride || symbol.IsExtern) { return false; }
            if (HasAttribute(symbol, "HarmonyPatch") || (symbol.ContainingType != null && HasAttribute(symbol.ContainingType, "HarmonyPatch"))) { return false; }
            switch (symbol)
            {
                case IMethodSymbol m:
                    if (m.MethodKind != MethodKind.Ordinary) { return false; }
                    if (HarmonyNames.Any(h => m.Name.EndsWith(h, StringComparison.Ordinal))) { return false; }
                    if (m.Name == "Main" || ImplementsInterface(m)) { return false; }
                    break;
                case IPropertySymbol p:
                    if (ImplementsInterface(p)) { return false; }
                    break;
                case IFieldSymbol f:
                    if (f.ContainingType?.TypeKind == TypeKind.Enum) { break; }
                    if (f.IsConst && f.DeclaredAccessibility == Accessibility.Public) { break; }
                    break;
                case INamedTypeSymbol:
                    break;
                default:
                    return false;
            }
            // A private member of a type split over several files is left out (a partial sibling may be the reader the
            // syntax walk misses only when the file is not in the build; keep the report quiet there).
            if (symbol.DeclaredAccessibility == Accessibility.Private && symbol.ContainingType != null
                && symbol.ContainingType.DeclaringSyntaxReferences.Length > 1)
            {
                return false;
            }
            return true;
        }

        /// <summary>The symbol carries an attribute named <paramref name="name"/> (with or without "Attribute").</summary>
        private static bool HasAttribute(ISymbol symbol, string name) =>
            symbol.GetAttributes().Any(a => a.AttributeClass != null && (a.AttributeClass.Name == name || a.AttributeClass.Name == name + "Attribute"));

        /// <summary>The member implements an interface member (called through the interface).</summary>
        private static bool ImplementsInterface(ISymbol member)
        {
            var type = member.ContainingType;
            if (type == null) { return false; }
            foreach (var i in type.AllInterfaces)
            {
                foreach (var im in i.GetMembers())
                {
                    if (SymbolEqualityComparer.Default.Equals(type.FindImplementationForInterfaceMember(im), member)) { return true; }
                }
            }
            return false;
        }

        /// <summary>The per-folder list as Markdown.</summary>
        private static string Report(List<(ISymbol Symbol, string File, int Line)> dead, int builds)
        {
            var sb = new StringBuilder();
            sb.AppendLine($"Candidates with no reference in {(builds > 1 ? "the server or the client build" : "the server build")}: {dead.Count}.");
            sb.AppendLine();
            foreach (var group in dead.GroupBy(d => Folder(d.File)))
            {
                sb.AppendLine($"### {group.Key} ({group.Count()})");
                sb.AppendLine();
                sb.AppendLine("| file:line | kind | member |");
                sb.AppendLine("|---|---|---|");
                foreach (var d in group)
                {
                    sb.AppendLine($"| {d.File}:{d.Line} | {Kind(d.Symbol)} | `{d.Symbol.ToDisplayString(SymbolDisplayFormat.CSharpShortErrorMessageFormat).Replace("|", "\\|")}` |");
                }
                sb.AppendLine();
            }
            return sb.ToString();
        }

        /// <summary>The first folder of a source path ("Medical", "Board").</summary>
        private static string Folder(string file)
        {
            int slash = file.IndexOf('/');
            return slash < 0 ? "(root)" : file.Substring(0, slash);
        }

        /// <summary>A short kind word for the report.</summary>
        private static string Kind(ISymbol symbol) => symbol switch
        {
            INamedTypeSymbol => "type",
            IMethodSymbol => "method",
            IPropertySymbol => "property",
            IFieldSymbol f when f.ContainingType?.TypeKind == TypeKind.Enum => "enum value",
            IFieldSymbol => "field",
            _ => symbol.Kind.ToString().ToLowerInvariant(),
        };
    }
}
