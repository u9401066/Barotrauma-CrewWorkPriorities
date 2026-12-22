using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace CwpInspect
{
    /// <summary>The texts command's step from an expression to where its text comes from.</summary>
    internal static partial class Texts
    {
        private sealed partial class Flow
        {
            private readonly HashSet<(SyntaxNode, string)> seenNodes = new HashSet<(SyntaxNode, string)>();
            private readonly HashSet<string> seenSymbols = new HashSet<string>(StringComparer.Ordinal);
            private readonly Dictionary<ISymbol, int> symbolIds = new Dictionary<ISymbol, int>(SymbolEqualityComparer.Default);
            /// <summary>What is left to look at, by how many symbols it is away from the sink (the nearest first, so a text's distance is its least).</summary>
            private readonly List<Queue<(ExpressionSyntax, string)>> todo = new List<Queue<(ExpressionSyntax, string)>>();
            /// <summary>The distance of what is being looked at.</summary>
            private int depth;
            private List<INamedTypeSymbol> types;

            /// <summary>Library calls whose result is made of their receiver's and arguments' text.</summary>
            private static readonly HashSet<string> textCalls = new HashSet<string>(StringComparer.Ordinal)
            {
                "ToString", "Format", "Join", "Concat", "Trim", "TrimStart", "TrimEnd", "Replace", "Substring", "PadLeft", "PadRight", "Select", "SelectMany",
                "ToList", "ToArray", "Append", "Prepend", "Aggregate", "Union", "GetValueOrDefault", "Insert", "Zip", "DefaultIfEmpty",
            };

            /// <summary>Library calls that hand on their receiver's items (their arguments are tests or counts).</summary>
            private static readonly HashSet<string> passCalls = new HashSet<string>(StringComparer.Ordinal)
            {
                "Where", "Take", "Skip", "TakeLast", "OrderBy", "OrderByDescending", "ThenBy", "ThenByDescending", "Distinct", "Reverse", "First", "FirstOrDefault",
                "Last", "LastOrDefault", "Dequeue", "Pop", "Peek", "OfType", "Cast", "Remove", "ElementAt",
            };

            private void Later(ExpressionSyntax e, string kind, int further = 0)
            {
                if (e == null) { return; }
                while (todo.Count <= depth + further) { todo.Add(new Queue<(ExpressionSyntax, string)>()); }
                todo[depth + further].Enqueue((e, kind));
            }

            /// <summary>Looks at everything, the nearest first.</summary>
            private void Follow()
            {
                for (depth = 0; depth < todo.Count; depth++)
                {
                    while (todo[depth].Count > 0)
                    {
                        var (e, kind) = todo[depth].Dequeue();
                        if (seenNodes.Add((e, kind))) { Visit(e, kind); }
                    }
                }
            }

            /// <summary>One expression whose value is shown: a literal is recorded, anything else leads to its sources.</summary>
            private void Visit(ExpressionSyntax e, string kind)
            {
                if (IsDev(e)) { return; }
                switch (e)
                {
                    case LiteralExpressionSyntax l when l.IsKind(SyntaxKind.StringLiteralExpression): Keep(e, l.Token.ValueText, "", kind); return;
                    case InterpolatedStringExpressionSyntax: Compose(e, kind); return;
                    case BinaryExpressionSyntax b when b.IsKind(SyntaxKind.AddExpression): Compose(e, kind); return;
                    case BinaryExpressionSyntax b when b.IsKind(SyntaxKind.CoalesceExpression): Later(b.Left, kind); Later(b.Right, kind); return;
                    case ParenthesizedExpressionSyntax p: Later(p.Expression, kind); return;
                    case CastExpressionSyntax c: Later(c.Expression, kind); return;
                    case ConditionalExpressionSyntax c: Later(c.WhenTrue, kind); Later(c.WhenFalse, kind); return;
                    case SwitchExpressionSyntax s: foreach (var arm in s.Arms) { Later(arm.Expression, kind); } return;
                    case TupleExpressionSyntax t: foreach (var a in t.Arguments) { Later(a.Expression, kind); } return;
                    case AssignmentExpressionSyntax a: Later(a.Right, kind); return;
                    case InitializerExpressionSyntax i: foreach (var x in i.Expressions) { Later(x, kind); } return;
                    case ArrayCreationExpressionSyntax a: Later(a.Initializer, kind); return;
                    case ImplicitArrayCreationExpressionSyntax a: Later(a.Initializer, kind); return;
                    case BaseObjectCreationExpressionSyntax o:
                        if (o.ArgumentList != null && Holds(models[o.SyntaxTree].GetTypeInfo(o).Type)) { foreach (var a in o.ArgumentList.Arguments) { Later(a.Expression, kind); } }
                        Later(o.Initializer, kind);
                        return;
                    case AnonymousFunctionExpressionSyntax f:
                        Later(f.ExpressionBody, kind);
                        Returns(f.Block, kind);
                        return;
                    case ConditionalAccessExpressionSyntax c: Later(c.WhenNotNull, kind); return;
                    case ElementAccessExpressionSyntax x: Later(x.Expression, kind); return;
                    case PostfixUnaryExpressionSyntax u: Later(u.Operand, kind); return;
                    case InvocationExpressionSyntax i: Call(i, kind); return;
                    case IdentifierNameSyntax or MemberAccessExpressionSyntax or MemberBindingExpressionSyntax: Name(e, kind); return;
                }
            }

            /// <summary>A type whose constructor arguments are its text (Worded, a tuple, a list, a builder).</summary>
            private static bool Holds(ITypeSymbol t) => t != null && (t.IsTupleType || t.Name is "Worded" or "StringBuilder" or "String" or "List" or "HashSet");

            /// <summary>
            /// An interpolated string or a sum: one template over the whole sum, "[n]" for every value (numbered as the string
            /// handler sees them), and every value is followed too.
            /// </summary>
            private void Compose(ExpressionSyntax e, string kind)
            {
                var parts = new List<ExpressionSyntax>();
                void Flat(ExpressionSyntax x)
                {
                    if (x is BinaryExpressionSyntax b && b.IsKind(SyntaxKind.AddExpression)) { Flat(b.Left); Flat(b.Right); }
                    else if (x is ParenthesizedExpressionSyntax p && (p.Expression is InterpolatedStringExpressionSyntax || p.Expression.IsKind(SyntaxKind.AddExpression))) { Flat(p.Expression); }
                    else { parts.Add(x); }
                }
                Flat(e);
                var template = new StringBuilder();
                var holes = new List<string>();
                void Hole(ExpressionSyntax x)
                {
                    template.Append('[').Append(holes.Count).Append(']');
                    holes.Add(x.ToString().Replace("\r", "").Replace("\n", " "));
                    Later(x, kind);
                }
                foreach (var part in parts)
                {
                    if (part is LiteralExpressionSyntax l && l.Token.Value is string or char) { template.Append(((LiteralExpressionSyntax)part).Token.Value); }
                    else if (part is InterpolatedStringExpressionSyntax i)
                    {
                        foreach (var content in i.Contents)
                        {
                            if (content is InterpolatedStringTextSyntax t) { template.Append(t.TextToken.ValueText.Replace("{{", "{").Replace("}}", "}")); }
                            else if (content is InterpolationSyntax h) { Hole(h.Expression); }
                        }
                    }
                    else { Hole(part); }
                }
                Keep(e, template.ToString(), string.Join(" | ", holes), kind);
            }

            private void Keep(SyntaxNode n, string template, string holes, string kind)
            {
                string file = Relative(n);
                int line = n.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
                Record(template, holes, file.Contains('/') ? file.Substring(0, file.IndexOf('/')) : "App", $"{file}:{line}", kind, depth);
            }

            /// <summary>The values a body returns or yields (not those of a function inside it).</summary>
            private void Returns(SyntaxNode body, string kind, int further = 0)
            {
                if (body == null) { return; }
                foreach (var n in body.DescendantNodesAndSelf(x => x == body || !(x is AnonymousFunctionExpressionSyntax || x is LocalFunctionStatementSyntax)))
                {
                    if (n is ReturnStatementSyntax r) { Later(r.Expression, kind, further); }
                    else if (n is YieldStatementSyntax y) { Later(y.Expression, kind, further); }
                }
            }

            /// <summary>
            /// A call: our own method's returned values (Lines.Get has its own ids: only its values are followed, as a sink), a
            /// delegate's lambdas, or a library call on text (Join, Trim, Select…): its receiver, arguments and lambdas.
            /// </summary>
            private void Call(InvocationExpressionSyntax i, string kind)
            {
                var model = models[i.SyntaxTree];
                if (!(model.GetSymbolInfo(i).Symbol is IMethodSymbol symbol)) { return; }
                if (symbol.ContainingType?.Name == "PhraseBook" && symbol.Name is "Said" or "Text") { Later(i.ArgumentList.Arguments[0].Expression, kind); return; }
                if (symbol.ContainingType?.Name == "LineText" && i.Expression is MemberAccessExpressionSyntax noted) { Later(noted.Expression, kind); return; }
                if (symbol.ContainingType?.Name == "SpokenLines" && symbol.Name == "Out") { Later(i.ArgumentList.Arguments[1].Expression, kind); return; }
                if (symbol.ContainingType?.Name is "Lines" || (symbol.ContainingType?.Name is "Worded" && symbol.Name == "Line")) { return; }
                var access = i.Expression as MemberAccessExpressionSyntax;
                if (symbol.MethodKind == MethodKind.DelegateInvoke)
                {
                    if (i.Expression is MemberBindingExpressionSyntax) { Later((i.Ancestors().OfType<ConditionalAccessExpressionSyntax>().FirstOrDefault())?.Expression, kind); }
                    else { Later(access?.Name.Identifier.Text == "Invoke" ? access.Expression : i.Expression, kind); }
                    return;
                }
                if (symbol.Locations.Any(l => l.IsInSource)) { Member(symbol.ReducedFrom ?? symbol, kind); return; }
                bool all = textCalls.Contains(symbol.Name);
                if (!all && !passCalls.Contains(symbol.Name)) { return; }
                if (access != null && !(model.GetSymbolInfo(access.Expression).Symbol is ITypeSymbol)) { Later(access.Expression, kind); }
                if (all) { foreach (var a in i.ArgumentList.Arguments) { Later(a.Expression, kind); } }
            }

            /// <summary>A name: the symbol's sources; for a tuple's element or a pair's part, what it is read from.</summary>
            private void Name(ExpressionSyntax e, string kind)
            {
                var symbol = models[e.SyntaxTree].GetSymbolInfo(e).Symbol;
                if (symbol == null) { return; }
                bool tuple = symbol.ContainingType?.IsTupleType == true;
                if (!tuple && symbol.Locations.Any(l => l.IsInSource)) { Member(symbol, kind); return; }
                if (e is MemberAccessExpressionSyntax m && (tuple || symbol.Name is "Key" or "Value")) { Later(m.Expression, kind); }
            }

            /// <summary>What a symbol of our source holds or returns: assignments, arguments, initializers, bodies, overrides.</summary>
            private void Member(ISymbol symbol, string kind)
            {
                symbol = symbol.OriginalDefinition;
                // The machinery of the languages itself (Phrase, LineText…) hands on what it was given: the calls above are the ends.
                if (symbol is ITypeSymbol || symbol.Locations.Any(l => l.SourceTree?.FilePath.Replace('\\', '/').Contains("/Foundation/Languages/") == true)) { return; }
                if (!symbolIds.TryGetValue(symbol, out int id)) { symbolIds[symbol] = id = symbolIds.Count; }
                if (!seenSymbols.Add(id + kind)) { return; }
                if (into.TryGetValue(symbol, out var list)) { foreach (var e in list) { Later(e, kind, 1); } }
                if (outputs.TryGetValue(symbol, out var from)) { foreach (var p in from) { Member(p, kind); } }
                foreach (var r in symbol.DeclaringSyntaxReferences)
                {
                    switch (r.GetSyntax())
                    {
                        case MethodDeclarationSyntax m: Body(m.ExpressionBody, m.Body, kind); break;
                        case LocalFunctionStatementSyntax f: Body(f.ExpressionBody, f.Body, kind); break;
                        case PropertyDeclarationSyntax p:
                            var get = p.AccessorList?.Accessors.FirstOrDefault(a => a.IsKind(SyntaxKind.GetAccessorDeclaration));
                            Body(p.ExpressionBody, null, kind);
                            Body(get?.ExpressionBody, get?.Body, kind);
                            break;
                        case ParameterSyntax x when x.Ancestors().TakeWhile(a => !(a is MemberDeclarationSyntax)).Take(2).Any(a => a is AnonymousFunctionExpressionSyntax): Lambda(x, kind); break;
                    }
                }
                if (symbol.IsAbstract || symbol.IsVirtual) { Overrides(symbol, kind); }
            }

            private void Body(ArrowExpressionClauseSyntax arrow, BlockSyntax block, string kind)
            {
                Later(arrow?.Expression, kind, 1);
                Returns(block, kind, 1);
            }

            /// <summary>A lambda's parameter in list.Select(x => …): the values come from the list.</summary>
            private void Lambda(ParameterSyntax p, string kind)
            {
                var call = p.Ancestors().OfType<InvocationExpressionSyntax>().FirstOrDefault(c => c.ArgumentList.Span.Contains(p.Span));
                if (call?.Expression is MemberAccessExpressionSyntax m) { Later(m.Expression, kind); }
            }

            /// <summary>The overrides of a virtual or abstract member.</summary>
            private void Overrides(ISymbol symbol, string kind)
            {
                types ??= compilation.SyntaxTrees.SelectMany(t => t.GetRoot().DescendantNodes().OfType<TypeDeclarationSyntax>().Select(d => models[t].GetDeclaredSymbol(d)))
                    .OfType<INamedTypeSymbol>().Distinct<INamedTypeSymbol>(SymbolEqualityComparer.Default).ToList();
                foreach (var m in types.SelectMany(t => t.GetMembers(symbol.Name)))
                {
                    for (var up = Base(m); up != null; up = Base(up))
                    {
                        if (SymbolEqualityComparer.Default.Equals(up.OriginalDefinition, symbol)) { Member(m, kind); break; }
                    }
                }
            }

            private static ISymbol Base(ISymbol m) => (m as IMethodSymbol)?.OverriddenMethod ?? (ISymbol)(m as IPropertySymbol)?.OverriddenProperty;
        }
    }
}
