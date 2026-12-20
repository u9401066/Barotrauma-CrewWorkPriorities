using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace CwpInspect
{
    /// <summary>
    /// The semantic rules (2.22 design §3.6), run inside the structure check on the same compilation, so check-all runs
    /// them; each finding is printed as "PROBLEM CWPnnn path:line: …".
    ///   CWP100: no float literal 59 &lt; x &lt; 60 outside Foundation/Priorities/Bands.cs (comments and strings are not tokens
    ///           of code, so they are left alone): the executor's band is named there (Bands.X), so a new value is seen in
    ///           review and the table stays complete.
    ///   CWP102 (2.22.2, ADDENDUM §8): no float literal other than 0, 1 and 0.5 in the cost model's files (Value.cs,
    ///           Risk.cs, Stake*.cs, ClearingHouse.Layers.cs, PathCache.cs, HazardMap.cs, Dispatch.Board.cs): every number
    ///           of the model is a named weight in Domain/Scheduling/Weights.cs.
    ///   CWP200: the ship domains (Board/Domains): (a) the note of Stage.Partial/NotCovered/Vanilla/Off is a compile-time
    ///           constant (a literal or a const), so cwp_matrix prints what the code says; (b) every concrete ShipDomain
    ///           is created in DomainList.Create, so the host runs it and the matrix lists it; (c) no stage method of a
    ///           domain is only a throw (a cell that does nothing says why with Stage.NotCovered instead).
    ///   CWP120 (2.22.8, SPEC-2.22.8 §3.10): a door or reactor write point only in its single writer's files (Analyzers/CWP120.cs);
    ///           2.22.10: the helm's (Navigation/Helm/ only) and the pumps' (no CWP writer).
    ///   CWP121, CWP122 (2.22.10, SPEC-2.22.10 §3.2 V1, V3): every WorkKind has a Define; every spec is board-solved or says
    ///           "// V3 no-risk: why" (Analyzers/CWP121.cs). CWP123 (V9): file writers and host paths (Analyzers/CWP123.cs).
    /// Chosen over a csc -analyzer DLL: this tool already builds the full compilation and semantic model, rebuilds itself
    /// when its source changes and runs in check-all, so the rules need no second project pinned to the SDK's Roslyn.
    /// </summary>
    internal static class Analyzers
    {
        /// <summary>The one file the executor's band literals may be in.</summary>
        private const string BandsFile = "Foundation/Priorities/Bands.cs";
        /// <summary>CWP102: the cost model's files, by name (Stake*.cs by prefix).</summary>
        private static readonly HashSet<string> ModelFiles = new HashSet<string>(StringComparer.Ordinal)
            { "Value.cs", "Risk.cs", "ClearingHouse.Layers.cs", "PathCache.cs", "HazardMap.cs", "Dispatch.Board.cs" };
        /// <summary>The Stage factories whose first string parameter is the note.</summary>
        private static readonly HashSet<string> NoteFactories = new HashSet<string>(StringComparer.Ordinal) { "Partial", "NotCovered", "Vanilla", "Off" };
        /// <summary>The five stage methods of a ShipDomain.</summary>
        private static readonly HashSet<string> StageMethods = new HashSet<string>(StringComparer.Ordinal) { "Prepare", "Detect", "Respond", "Recover", "Report" };

        /// <summary>Runs CWP100, CWP102, CWP200 (and 2.22.4's CWP101, CWP103 when on) over the mod's own files; returns the problems and prints one summary line.</summary>
        public static List<string> Check(Compilation compilation, IEnumerable<SyntaxTree> trees, string root)
        {
            var problems = new List<string>();
            int literals = 0, notes = 0, model102 = 0;
            var domains = new Dictionary<INamedTypeSymbol, string>(SymbolEqualityComparer.Default);
            var created = new HashSet<INamedTypeSymbol>(SymbolEqualityComparer.Default);
            bool createFound = false;
            foreach (var tree in trees)
            {
                string path = Path.GetRelativePath(root, tree.FilePath).Replace('\\', '/');
                var model = compilation.GetSemanticModel(tree);
                var rootNode = tree.GetRoot();
                string At(SyntaxNode node) => $"{path}:{tree.GetLineSpan(node.Span).StartLinePosition.Line + 1}";

                // CWP100
                foreach (var token in rootNode.DescendantTokens().Where(t => t.IsKind(SyntaxKind.NumericLiteralToken)))
                {
                    double? value = token.Value switch { float f => f, double d => d, decimal m => (double)m, _ => null };
                    if (value is not double v || v <= 59.0 || v >= 60.0) { continue; }
                    literals++;
                    if (path == BandsFile) { continue; }
                    problems.Add($"CWP100 {path}:{tree.GetLineSpan(token.Span).StartLinePosition.Line + 1}: the priority literal {token.Text} — name it in {BandsFile} and use Bands.X (run inspect.ps1 bands for the table)");
                }

                // CWP102 (2.22.2): the cost model's numbers are named weights.
                string file = Path.GetFileName(path);
                if (ModelFiles.Contains(file) || (file.StartsWith("Stake", StringComparison.Ordinal) && path.StartsWith("Domain/", StringComparison.Ordinal)))
                {
                    model102++;
                    foreach (var token in rootNode.DescendantTokens().Where(t => t.IsKind(SyntaxKind.NumericLiteralToken)))
                    {
                        double? value = token.Value switch { float f => f, double d => d, decimal m => (double)m, _ => null };
                        if (value is not double v || v == 0.0 || v == 1.0 || v == 0.5) { continue; }
                        problems.Add($"CWP102 {path}:{tree.GetLineSpan(token.Span).StartLinePosition.Line + 1}: the number {token.Text} in the cost model — name it in Domain/Scheduling/Weights.cs");
                    }
                }

                // CWP200 (a): the notes.
                foreach (var call in rootNode.DescendantNodes().OfType<InvocationExpressionSyntax>())
                {
                    if (model.GetSymbolInfo(call).Symbol is not IMethodSymbol m || !NoteFactories.Contains(m.Name) || m.ContainingType?.ToDisplayString() != "CrewWorkPriorities.Stage") { continue; }
                    var note = m.Parameters.FirstOrDefault(p => p.Type.SpecialType == SpecialType.System_String);
                    if (note == null) { continue; }
                    var arg = call.ArgumentList.Arguments.FirstOrDefault(a => a.NameColon?.Name.Identifier.Text == note.Name)
                        ?? (note.Ordinal < call.ArgumentList.Arguments.Count && call.ArgumentList.Arguments[note.Ordinal].NameColon == null ? call.ArgumentList.Arguments[note.Ordinal] : null);
                    notes++;
                    if (arg != null && model.GetConstantValue(arg.Expression).HasValue) { continue; }
                    problems.Add($"CWP200 {At(call)}: the note of Stage.{m.Name} must be a string literal or a const (cwp_matrix prints what the code says)");
                }

                // CWP200 (b) and (c): the domains, and what DomainList.Create creates.
                foreach (var cls in rootNode.DescendantNodes().OfType<ClassDeclarationSyntax>())
                {
                    if (model.GetDeclaredSymbol(cls) is not INamedTypeSymbol type || !IsDomain(type)) { continue; }
                    if (!type.IsAbstract && !domains.ContainsKey(type)) { domains[type] = At(cls); }
                    foreach (var method in cls.Members.OfType<MethodDeclarationSyntax>())
                    {
                        if (!StageMethods.Contains(method.Identifier.Text) || !method.Modifiers.Any(SyntaxKind.OverrideKeyword)) { continue; }
                        bool onlyThrow = method.ExpressionBody?.Expression is ThrowExpressionSyntax ||
                            (method.Body != null && method.Body.Statements.Count == 1 && method.Body.Statements[0] is ThrowStatementSyntax);
                        if (onlyThrow) { problems.Add($"CWP200 {At(method)}: {type.Name}.{method.Identifier.Text} is only a throw: return Stage.NotCovered(\"why\") instead"); }
                    }
                }
                foreach (var method in rootNode.DescendantNodes().OfType<MethodDeclarationSyntax>())
                {
                    if (method.Identifier.Text != "Create" || model.GetDeclaredSymbol(method)?.ContainingType?.ToDisplayString() != "CrewWorkPriorities.DomainList") { continue; }
                    createFound = true;
                    foreach (var made in method.DescendantNodes().OfType<BaseObjectCreationExpressionSyntax>())
                    {
                        if (model.GetTypeInfo(made).Type is INamedTypeSymbol t) { created.Add(t); }
                    }
                }
            }
            foreach (var (type, at) in domains.Where(d => !created.Contains(d.Key)))
            {
                problems.Add($"CWP200 {at}: the ship domain {type.Name} is not created in DomainList.Create{(createFound ? "" : " (no DomainList.Create found)")}: the host would never run it");
            }
            // 2.22.4 (C0): the machine rules (Analyzers/CWP101.cs, CWP103.cs; off until K2 writes them).
            var treeList = trees as IReadOnlyCollection<SyntaxTree> ?? trees.ToList();
            int builders = Cwp101.On ? Cwp101.Check(compilation, treeList, root, problems) : 0;
            int tracked = Cwp103.On ? Cwp103.Check(compilation, treeList, root, problems) : 0;
            // 2.22.8 (C0, SPEC-2.22.8 §3.10): the single-writer rule (Analyzers/CWP120.cs).
            int writes = Cwp120.On ? Cwp120.Check(compilation, treeList, root, problems) : 0;
            // 2.22.10 (K1, SPEC-2.22.10 §3.2): the kinds' registrations (V1, V3) and the host files (V9).
            int kinds = 0, tagged = 0, pending = 0;
            int defines = Cwp121.On ? Cwp121.Check(compilation, treeList, root, problems, out kinds, out tagged) : 0;
            int fileWrites = Cwp123.On ? Cwp123.Check(compilation, treeList, root, problems, out pending) : 0;
            string machineRules = $"CWP101 {(Cwp101.On ? $"builder calls={builders}" : "off")} CWP103 {(Cwp103.On ? $"tracked={tracked}" : "off")}" +
                $" CWP120 {(Cwp120.On ? $"write points={writes}" : "off")}" +
                $" CWP121/122 {(Cwp121.On ? $"defines={defines} kinds={kinds} no-risk={tagged}" : "off")}" +
                $" CWP123 {(Cwp123.On ? $"file writes={fileWrites} pending={pending}" : "off")}";
            Console.WriteLine($"RULES CWP100 band literals={literals} (only in {BandsFile}) CWP102 model files={model102} CWP200 notes={notes} domains={domains.Count} created={created.Count(domains.ContainsKey)} {machineRules} problems={problems.Count}");
            return problems;
        }

        /// <summary>The type derives from CrewWorkPriorities.ShipDomain.</summary>
        private static bool IsDomain(INamedTypeSymbol type)
        {
            for (var t = type.BaseType; t != null; t = t.BaseType)
            {
                if (t.ToDisplayString() == "CrewWorkPriorities.ShipDomain") { return true; }
            }
            return false;
        }
    }
}
