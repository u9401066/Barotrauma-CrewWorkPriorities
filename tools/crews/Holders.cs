using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CwpCrews
{
    /// <summary>
    /// Who else holds on to a list, table or object of the crew's state: "settings.extra = rows", or a method that keeps what it is
    /// handed. When the state is made anew each round, such a holder still has the old round's object, so both must live equally
    /// long. (A method that only uses what it is handed, and a lambda, which asks the field each time, hold nothing.)
    /// </summary>
    internal static class Holders
    {
        /// <summary>(field, who holds it, where).</summary>
        public static List<(Field Field, string By, Field Holder, SyntaxNode At)> Find(Facts facts, IEnumerable<Field> state)
        {
            var source = facts.Source;
            var found = new List<(Field, string, Field, SyntaxNode)>();
            var keeps = new Dictionary<IParameterSymbol, (string, Field)>(SymbolEqualityComparer.Default);
            foreach (var f in state.Where(f => !f.Type.IsValueType && f.Type.SpecialType != SpecialType.System_String && f.Type.TypeKind != TypeKind.Delegate && (Facts.IsCollection(f.Type) || source.Ours(f.Type))))
            {
                foreach (var node in f.References.Where(r => !r.Dev).Select(r => r.Node).Concat(Through(facts, f)))
                {
                    ExpressionSyntax at = (ExpressionSyntax)node;
                    while (at.Parent is MemberAccessExpressionSyntax up && up.Name == at || at.Parent is ParenthesizedExpressionSyntax or CastExpressionSyntax || at.Parent is ConditionalExpressionSyntax c && c.Condition != at || at.Parent is BinaryExpressionSyntax { RawKind: (int)SyntaxKind.CoalesceExpression }) { at = (ExpressionSyntax)at.Parent; }
                    var model = source.Model(at.SyntaxTree);
                    if (at.Parent is AssignmentExpressionSyntax a && a.Right == at && Keeper(facts, model, a.Left, f) is (string, Field) left) { found.Add((f, left.Item1, left.Item2, a)); }
                    if (at.Parent is ArgumentSyntax argument && Parameter(model, argument) is IParameterSymbol parameter && source.Ours(parameter.ContainingSymbol) && KeptBy(parameter) is (string, Field) by) { found.Add((f, by.Item1, by.Item2, argument)); }
                }
            }
            return found;

            // What the method does with the parameter: "extra = given;".
            (string, Field)? KeptBy(IParameterSymbol p)
            {
                p = p.OriginalDefinition;
                if (keeps.TryGetValue(p, out var known)) { return known.Item1 == null ? null : known; }
                keeps[p] = default;
                foreach (var code in p.ContainingSymbol.DeclaringSyntaxReferences.Select(r => r.GetSyntax()))
                {
                    var model = source.Model(code.SyntaxTree);
                    foreach (var a in code.DescendantNodes().OfType<AssignmentExpressionSyntax>())
                    {
                        var right = a.Right is BinaryExpressionSyntax { RawKind: (int)SyntaxKind.CoalesceExpression } b ? b.Left : a.Right;
                        if (right is IdentifierNameSyntax name && name.Identifier.ValueText == p.Name && SymbolEqualityComparer.Default.Equals(model.GetSymbolInfo(name).Symbol, p) && Keeper(facts, model, a.Left, null) is (string, Field) by) { return keeps[p] = by; }
                    }
                }
                return null;
            }
        }

        /// <summary>The uses of "Rows => rows": the same object under another name.</summary>
        private static IEnumerable<SyntaxNode> Through(Facts facts, Field f)
        {
            if (f.State.Length > 0) { yield break; }
            foreach (var r in f.References.Where(r => !r.Dev && r.Method?.AssociatedSymbol is IPropertySymbol && r.Node.Parent is ArrowExpressionClauseSyntax))
            {
                foreach (var node in facts.UsesOf((IPropertySymbol)r.Method.AssociatedSymbol)) { yield return node; }
            }
        }

        private static (string, Field)? Keeper(Facts facts, SemanticModel model, ExpressionSyntax left, Field itself)
        {
            var name = left is MemberAccessExpressionSyntax m ? m.Name : left is ElementAccessExpressionSyntax e ? (e.Expression as SimpleNameSyntax ?? (e.Expression as MemberAccessExpressionSyntax)?.Name) : left as SimpleNameSyntax;
            var symbol = name == null ? null : model.GetSymbolInfo(name).Symbol;
            if (symbol is not (IFieldSymbol or IPropertySymbol)) { return null; }
            facts.Fields.TryGetValue(symbol.OriginalDefinition, out var holder);
            return holder != null && holder == itself ? null : (holder?.Key ?? $"{symbol.ContainingType.Name}.{symbol.Name} of an object", holder);
        }

        private static IParameterSymbol Parameter(SemanticModel model, ArgumentSyntax argument)
        {
            if (argument.Parent is not ArgumentListSyntax { Parent: ExpressionSyntax call } list || model.GetSymbolInfo(call).Symbol is not IMethodSymbol method) { return null; }
            if (argument.NameColon != null) { return method.Parameters.FirstOrDefault(p => p.Name == argument.NameColon.Name.Identifier.ValueText); }
            int at = list.Arguments.IndexOf(argument);
            return at < method.Parameters.Length ? method.Parameters[at] : null;
        }
    }
}
