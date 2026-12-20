// 2.22.10 (K1, SPEC-2.22.10 §3.2 V1, V3): the kinds' registrations. Called by Analyzers.Check.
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
    /// CWP121 (V1, the board is the only broker): every <c>WorkKind</c> value except <c>None</c> has a <c>KindSpec</c>
    /// registration, an <c>Executor.Define(…)</c> in App/BoardKinds*.cs. CWP122 (V3, never a second casualty): every
    /// registered spec either is solved by the board (<c>Solver = KindSolver.Board</c> in its initializer: the clearing house
    /// prices each cell's risk and caps it with Risk.Cap) or carries <c>// V3 no-risk: &lt;why&gt;</c> on its Define line or
    /// the line above (an owner-solved kind: the board grants nothing the cap could refuse). A Define's kinds and solver are
    /// read from the spec it is given: a <c>new KindSpec(WorkKind.X)</c> there, or in the factory it calls (followed through
    /// up to <see cref="Depth"/> calls; a factory's <c>KindSpec(kind)</c> parameter is read at the call site).
    /// </summary>
    internal static class Cwp121
    {
        /// <summary>The rules run.</summary>
        public const bool On = true;

        /// <summary>The registration files (path prefix under the source root).</summary>
        private const string KindsFiles = "App/BoardKinds";
        /// <summary>The tag that excuses an owner-solved spec from CWP122.</summary>
        private const string NoRisk = "// V3 no-risk:";
        /// <summary>Factory calls followed from a Define's argument at most.</summary>
        private const int Depth = 4;

        /// <summary>One <c>new KindSpec(…)</c> found for a Define: its kinds (empty: not resolved) and whether the board solves it.</summary>
        private readonly struct Found
        {
            public readonly List<string> Kinds;
            public readonly bool Board;
            public Found(List<string> kinds, bool board) { Kinds = kinds; Board = board; }
        }

        /// <summary>Adds the problems of both rules; returns the Define calls looked at (the RULES line prints them and the kinds covered).</summary>
        public static int Check(Compilation compilation, IEnumerable<SyntaxTree> trees, string root, List<string> problems, out int kinds, out int tagged)
        {
            int defines = 0;
            kinds = 0;
            tagged = 0;
            var covered = new HashSet<string>(StringComparer.Ordinal);
            INamedTypeSymbol workKind = compilation.GetTypeByMetadataName("CrewWorkPriorities.WorkKind");
            foreach (var tree in trees)
            {
                string path = Path.GetRelativePath(root, tree.FilePath).Replace('\\', '/');
                if (!path.StartsWith(KindsFiles, StringComparison.Ordinal)) { continue; }
                var model = compilation.GetSemanticModel(tree);
                var text = tree.GetText();
                foreach (var call in tree.GetRoot().DescendantNodes().OfType<InvocationExpressionSyntax>())
                {
                    if (call.Expression is not MemberAccessExpressionSyntax m || m.Name.Identifier.Text != "Define" || m.Expression.ToString() != "Executor") { continue; }
                    if (call.ArgumentList.Arguments.Count != 1) { continue; }
                    defines++;
                    int line = tree.GetLineSpan(call.Span).StartLinePosition.Line;
                    string at = $"{path}:{line + 1}";
                    var found = new List<Found>();
                    Resolve(compilation, model, call.ArgumentList.Arguments[0].Expression, null, null, Depth, found);
                    if (found.Count == 0 || found.Any(f => f.Kinds.Count == 0))
                    {
                        problems.Add($"CWP121 {at}: cannot read the kind of {call.ArgumentList.Arguments[0]} (give the factory a new KindSpec(WorkKind.X))");
                        continue;
                    }
                    foreach (var f in found) { foreach (var k in f.Kinds) { covered.Add(k); } }
                    if (found.All(f => f.Board)) { continue; }
                    bool excused = Tagged(text, line) || (line > 0 && Tagged(text, line - 1));
                    if (excused) { tagged++; continue; }
                    problems.Add($"CWP122 {at}: {call.ArgumentList.Arguments[0]} ({string.Join(", ", found.SelectMany(f => f.Kinds))}) is not solved by the board and has no \"{NoRisk} <why>\": say why its risk is not capped");
                }
            }
            if (workKind == null)
            {
                problems.Add("CWP121: the enum CrewWorkPriorities.WorkKind is missing");
                return defines;
            }
            foreach (var member in workKind.GetMembers().OfType<IFieldSymbol>().Where(f => f.HasConstantValue))
            {
                if (member.Name == "None") { continue; }
                kinds++;
                if (!covered.Contains(member.Name)) { problems.Add($"CWP121: WorkKind.{member.Name} has no Executor.Define in {KindsFiles}*.cs (every kind needs its spec)"); }
            }
            return defines;
        }

        /// <summary>The line carries the no-risk tag with a reason.</summary>
        private static bool Tagged(Microsoft.CodeAnalysis.Text.SourceText text, int line)
        {
            string s = text.Lines[line].ToString();
            int i = s.IndexOf(NoRisk, StringComparison.Ordinal);
            return i >= 0 && s.Substring(i + NoRisk.Length).Trim().Length > 0;
        }

        /// <summary>
        /// The specs an expression gives: a <c>new KindSpec(…)</c> (its kind read here, or at <paramref name="site"/> when it is
        /// the factory's parameter), else the KindSpec factories it calls, followed <paramref name="depth"/> deep.
        /// </summary>
        private static void Resolve(Compilation compilation, SemanticModel model, SyntaxNode node, InvocationExpressionSyntax site, SemanticModel siteModel, int depth, List<Found> found)
        {
            if (node == null || depth < 0) { return; }
            var creations = node.DescendantNodesAndSelf().OfType<ObjectCreationExpressionSyntax>().Where(c => c.Type.ToString() == "KindSpec").ToList();
            if (creations.Count > 0)
            {
                foreach (var c in creations) { found.Add(new Found(KindsOf(model, c, site, siteModel), SolvedByBoard(c))); }
                return;
            }
            foreach (var call in node.DescendantNodesAndSelf().OfType<InvocationExpressionSyntax>())
            {
                if (model.GetSymbolInfo(call).Symbol is not IMethodSymbol method || method.ReturnType.Name != "KindSpec") { continue; }
                foreach (var reference in method.DeclaringSyntaxReferences)
                {
                    if (reference.GetSyntax() is not MethodDeclarationSyntax decl) { continue; }
                    SyntaxNode body = (SyntaxNode)decl.ExpressionBody ?? decl.Body;
                    Resolve(compilation, compilation.GetSemanticModel(decl.SyntaxTree), body, call, model, depth - 1, found);
                }
            }
        }

        /// <summary>The WorkKind members a creation names (its first argument; a parameter is read at the factory's call site).</summary>
        private static List<string> KindsOf(SemanticModel model, ObjectCreationExpressionSyntax creation, InvocationExpressionSyntax site, SemanticModel siteModel)
        {
            var kinds = new List<string>();
            var arg = creation.ArgumentList?.Arguments.FirstOrDefault()?.Expression;
            if (arg == null) { return kinds; }
            var symbol = model.GetSymbolInfo(arg).Symbol;
            if (symbol is IFieldSymbol field && field.ContainingType?.Name == "WorkKind") { kinds.Add(field.Name); }
            else if (symbol is IParameterSymbol parameter && site != null && siteModel != null && parameter.Ordinal < site.ArgumentList.Arguments.Count)
            {
                if (siteModel.GetSymbolInfo(site.ArgumentList.Arguments[parameter.Ordinal].Expression).Symbol is IFieldSymbol given && given.ContainingType?.Name == "WorkKind") { kinds.Add(given.Name); }
            }
            return kinds;
        }

        /// <summary>The creation's initializer sets <c>Solver = KindSolver.Board</c>.</summary>
        private static bool SolvedByBoard(ObjectCreationExpressionSyntax creation) =>
            creation.Initializer != null && creation.Initializer.Expressions.OfType<AssignmentExpressionSyntax>()
                .Any(a => a.Left.ToString() == "Solver" && a.Right.ToString().EndsWith("KindSolver.Board", StringComparison.Ordinal));
    }
}
