// contract 2.22.4 C0 (SPEC-2.22.4 §3.1, §4.4). Owner after fan-out: K2. Called by Analyzers.Check. 2.22.4 K2: on.
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace CwpInspect
{
    /// <summary>
    /// CWP103 (2.22.4): every <c>new Tracked&lt;…&gt;</c> passes a spec built by a MachineCatalog factory (no ad-hoc spec
    /// escapes the machine checker). The factories are the methods MachineCatalog.All() calls; a Tracked's first argument
    /// must be a call of one of them.
    /// </summary>
    internal static class Cwp103
    {
        /// <summary>The rule runs.</summary>
        public const bool On = true;

        /// <summary>Adds one problem per ad-hoc spec to <paramref name="problems"/>; returns the Tracked creations looked at.</summary>
        public static int Check(Compilation compilation, IEnumerable<SyntaxTree> trees, string root, List<string> problems)
        {
            var factories = new HashSet<IMethodSymbol>(SymbolEqualityComparer.Default);
            bool catalog = false;
            foreach (var tree in trees)
            {
                var model = compilation.GetSemanticModel(tree);
                foreach (var method in tree.GetRoot().DescendantNodes().OfType<MethodDeclarationSyntax>())
                {
                    if (method.Identifier.Text != "All" || model.GetDeclaredSymbol(method)?.ContainingType?.ToDisplayString() != "CrewWorkPriorities.MachineCatalog") { continue; }
                    catalog = true;
                    foreach (var call in method.DescendantNodes().OfType<InvocationExpressionSyntax>())
                    {
                        if (model.GetSymbolInfo(call).Symbol is IMethodSymbol m && m.ReturnType.Name == "MachineSpec") { factories.Add(m.OriginalDefinition); }
                    }
                }
            }
            if (!catalog) { problems.Add("CWP103: MachineCatalog.All not found: the machine checker has no list"); }
            int looked = 0;
            foreach (var tree in trees)
            {
                string path = Path.GetRelativePath(root, tree.FilePath).Replace('\\', '/');
                var model = compilation.GetSemanticModel(tree);
                foreach (var made in tree.GetRoot().DescendantNodes().OfType<BaseObjectCreationExpressionSyntax>())
                {
                    if (model.GetTypeInfo(made).Type is not INamedTypeSymbol t || t.Name != "Tracked" || t.ContainingNamespace?.ToDisplayString() != "CrewWorkPriorities") { continue; }
                    looked++;
                    var first = made.ArgumentList?.Arguments.FirstOrDefault()?.Expression;
                    if (first is InvocationExpressionSyntax call && model.GetSymbolInfo(call).Symbol is IMethodSymbol m && factories.Contains(m.OriginalDefinition)) { continue; }
                    problems.Add($"CWP103 {path}:{tree.GetLineSpan(made.Span).StartLinePosition.Line + 1}: a Tracked built from {first?.ToString() ?? "nothing"} — build its spec with a factory MachineCatalog.All() lists, so the checker sees it");
                }
            }
            return looked;
        }
    }
}
