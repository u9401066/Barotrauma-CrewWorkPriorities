// contract 2.22.4 C0 (SPEC-2.22.4 §3.1, §4.4). Owner after fan-out: K2. Called by Analyzers.Check. 2.22.4 K2: on.
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace CwpInspect
{
    /// <summary>
    /// CWP101 (2.22.4): no literal dwell or timeout number in a MachineSpec Builder call outside Domain/Machines/Hysteresis.cs,
    /// CasualtyMachine.cs and named consts (the catalog's factories read named parameters). Builder calls that take a time
    /// (State, Watched, Dwell) are looked at: a numeric literal anywhere in their arguments is a problem (a const or a
    /// Hysteresis/parameter name is not a literal token).
    /// </summary>
    internal static class Cwp101
    {
        /// <summary>The rule runs.</summary>
        public const bool On = true;

        /// <summary>The Builder methods that take a time.</summary>
        private static readonly HashSet<string> Timed = new HashSet<string> { "State", "Watched", "Dwell" };

        /// <summary>The files where machine numbers live (relative to CSharp/Shared).</summary>
        private static readonly HashSet<string> Allowed = new HashSet<string> { "Domain/Machines/Hysteresis.cs", "Domain/Machines/CasualtyMachine.cs" };

        /// <summary>Adds one problem per literal found to <paramref name="problems"/>; returns the Builder calls looked at.</summary>
        public static int Check(Compilation compilation, IEnumerable<SyntaxTree> trees, string root, List<string> problems)
        {
            int looked = 0;
            foreach (var tree in trees)
            {
                string path = Path.GetRelativePath(root, tree.FilePath).Replace('\\', '/');
                var model = compilation.GetSemanticModel(tree);
                foreach (var call in tree.GetRoot().DescendantNodes().OfType<InvocationExpressionSyntax>())
                {
                    if (call.Expression is not MemberAccessExpressionSyntax access || !Timed.Contains(access.Name.Identifier.Text)) { continue; }
                    if (model.GetSymbolInfo(call).Symbol is not IMethodSymbol m || m.ContainingType?.Name != "Builder"
                        || m.ContainingType.ContainingType?.Name != "MachineSpec") { continue; }
                    looked++;
                    if (Allowed.Contains(path)) { continue; }
                    foreach (var token in call.ArgumentList.DescendantTokens().Where(t => t.IsKind(SyntaxKind.NumericLiteralToken)))
                    {
                        problems.Add($"CWP101 {path}:{tree.GetLineSpan(token.Span).StartLinePosition.Line + 1}: the machine time {token.Text} in Builder.{m.Name} — name it in Domain/Machines/Hysteresis.cs");
                    }
                }
            }
            return looked;
        }
    }
}
