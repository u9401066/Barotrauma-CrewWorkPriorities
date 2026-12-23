using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CwpCrews
{
    /// <summary>
    /// Who else holds on to a list, table or object of the crew's state. When the state is made anew each round, such a holder still has
    /// the old round's object, so both must live equally long. An object is followed from where the field is asked:
    ///   "settings.extra = rows", rows.Add(claims), and a method that does that with what it is handed;
    ///   "Hauled = claims.Contains": the delegate holds the object it is called on;
    ///   "var list = hauls; Register(() => list.Count)": the lambda (or a local function) holds what it caught.
    /// Who only uses it on the spot holds nothing (list.Any(claims.Contains)), and neither does a lambda that names the field: it asks
    /// each time. Not followed: what a method gives back, and the things that stand in a list.
    /// </summary>
    internal sealed class Holders
    {
        /// <summary>(field, who holds it, where, whether that one outlives the round).</summary>
        public static List<(Field Field, string By, SyntaxNode At, bool Beyond)> Find(State state)
        {
            var found = new List<(Field, string, SyntaxNode, bool)>();
            void Look(Field f, IEnumerable<SyntaxNode> nodes)
            {
                foreach (var node in nodes) { if (new Holders(state, f).Fate((ExpressionSyntax)node) is { } by) { found.Add((f, by.By, by.At, by.Beyond)); } }
            }
            var fields = state.Crew.Select(v => v.Field).ToList();
            foreach (var f in fields.Where(f => !f.Type.IsValueType && f.Type.SpecialType != SpecialType.System_String && f.Type.TypeKind != TypeKind.Delegate && (Facts.IsCollection(f.Type) || state.Source.Ours(f.Type))))
            {
                Look(f, f.References.Where(r => !r.Dev).Select(r => r.Node).Concat(Through(state.Facts, f)));
            }
            // "var s = Mine; Register(() => s.rows.Count)": all of the round's object, said with its first field.
            foreach (var own in fields.Where(f => f.State == "CrewState").GroupBy(f => f.Holder, SymbolEqualityComparer.Default).Select(g => g.First()))
            {
                Look(own, own.Holder.GetMembers(Convert.Way("CrewState")).OfType<IPropertySymbol>().SelectMany(state.Facts.UsesOf));
            }
            return found;
        }

        private readonly State state;
        private readonly Source source;
        private readonly Field itself;
        /// <summary>The locals and parameters followed already.</summary>
        private readonly HashSet<ISymbol> seen = new HashSet<ISymbol>(SymbolEqualityComparer.Default);

        private Holders(State state, Field itself)
        {
            this.state = state;
            this.itself = itself;
            source = state.Source;
        }

        /// <summary>Who keeps this value for longer than the statement it stands in (null: nobody).</summary>
        private (string By, SyntaxNode At, bool Beyond)? Fate(ExpressionSyntax at)
        {
            while (Around(at) is ExpressionSyntax around) { at = around; }
            var model = source.Model(at.SyntaxTree);
            switch (at.Parent)
            {
                // claims.Contains, not claims.Contains(x).
                case MemberAccessExpressionSyntax group when group.Expression == at && group.Parent is not InvocationExpressionSyntax && model.GetSymbolInfo(group).Symbol is IMethodSymbol:
                    return Fate(group);
                case AssignmentExpressionSyntax a when a.Right == at:
                    return Local(model, a.Left) is ILocalSymbol set ? Kept(set) : Keeper(model, a.Left, a);
                case EqualsValueClauseSyntax { Parent: VariableDeclaratorSyntax made }:
                    return model.GetDeclaredSymbol(made) is ILocalSymbol local ? Kept(local) : null;
                case ArgumentSyntax argument when Called(model, argument) is IMethodSymbol method:
                    if (source.Ours(method)) { return Parameter(method, argument) is IParameterSymbol p && Kept(p) is { } by ? (by.By, argument, by.Beyond) : null; }
                    // rows.Add(claims)
                    if (method.Name is "Add" or "TryAdd" or "Insert" or "Enqueue" or "Push" or "AddLast" or "AddFirst" && argument.Parent.Parent is InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax rows }) { return Keeper(model, rows.Expression, argument); }
                    // .NET uses a predicate on the spot; what the game or LuaCs is handed, it keeps.
                    return Delegated(at, model) && method.ContainingNamespace?.ToDisplayString().StartsWith("System") == false ? ($"{method.ContainingType.Name}.{method.Name}", argument, true) : null;
            }
            return null;
        }

        /// <summary>What is still the same value, or has it in it: "(x)", "a.x", "x ?? y", "(name, x)", "new[] { x }".</summary>
        private static ExpressionSyntax Around(ExpressionSyntax at) => at.Parent switch
        {
            MemberAccessExpressionSyntax up when up.Name == at => up,
            ParenthesizedExpressionSyntax or CastExpressionSyntax => (ExpressionSyntax)at.Parent,
            ConditionalExpressionSyntax c when c.Condition != at => c,
            BinaryExpressionSyntax { RawKind: (int)SyntaxKind.CoalesceExpression } b => b,
            ArgumentSyntax { Parent: TupleExpressionSyntax tuple } => tuple,
            InitializerExpressionSyntax { Parent: ExpressionSyntax made } i when !i.IsKind(SyntaxKind.ObjectInitializerExpression) => made,
            _ => null,
        };

        /// <summary>Who keeps what a local or a parameter holds: any use of it, and any lambda or local function that caught it.</summary>
        private (string By, SyntaxNode At, bool Beyond)? Kept(ISymbol name)
        {
            name = name.OriginalDefinition;
            if (!seen.Add(name)) { return null; }
            (string, SyntaxNode, bool)? found = null;
            var inside = name is IParameterSymbol p ? p.ContainingSymbol.DeclaringSyntaxReferences.Select(r => r.GetSyntax()) : name.DeclaringSyntaxReferences.Select(r => (SyntaxNode)r.GetSyntax().FirstAncestorOrSelf<MemberDeclarationSyntax>());
            foreach (var code in inside.Where(c => c != null))
            {
                var model = source.Model(code.SyntaxTree);
                foreach (var use in code.DescendantNodes().OfType<IdentifierNameSyntax>().Where(n => n.Identifier.ValueText == name.Name && SymbolEqualityComparer.Default.Equals(model.GetSymbolInfo(n).Symbol?.OriginalDefinition, name)))
                {
                    var caught = use.Ancestors().TakeWhile(x => x != code).OfType<AnonymousFunctionExpressionSyntax>().LastOrDefault(l => !name.DeclaringSyntaxReferences.Any(r => l.Span.Contains(r.Span)));
                    var by = Fate(caught ?? (ExpressionSyntax)use);
                    // Caught by a local function: whoever is given that one has it.
                    if (by?.Beyond != true && use.Ancestors().TakeWhile(x => x != code).OfType<LocalFunctionStatementSyntax>().LastOrDefault(l => !name.DeclaringSyntaxReferences.Any(r => l.Span.Contains(r.Span))) is { } function) { by = Kept(model.GetDeclaredSymbol(function)) ?? by; }
                    if (by?.Beyond == true) { return by; }
                    found ??= by;
                }
            }
            return found;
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

        /// <summary>The field or property that is given it (null: something else, or the field itself).</summary>
        private (string By, SyntaxNode At, bool Beyond)? Keeper(SemanticModel model, ExpressionSyntax left, SyntaxNode at)
        {
            var name = left is MemberAccessExpressionSyntax m ? m.Name : left is ElementAccessExpressionSyntax e ? (e.Expression as SimpleNameSyntax ?? (e.Expression as MemberAccessExpressionSyntax)?.Name) : left as SimpleNameSyntax;
            var symbol = name == null ? null : model.GetSymbolInfo(name).Symbol?.OriginalDefinition;
            if (symbol is not (IFieldSymbol or IPropertySymbol or IEventSymbol)) { return null; }
            if (state.Facts.Fields.TryGetValue(symbol, out var holder)) { return holder == itself ? null : (holder.Key, at, Outlives(holder)); }
            // One of the game's objects (or LuaCs itself): nobody here says how long it lives.
            string what = $"{symbol.ContainingType.Name}.{symbol.Name}";
            if (!source.Ours(symbol)) { return (what, at, true); }
            // One of the mod's own objects lives as long as the field it stands in.
            var kept = state.All.Select(v => v.Field).Where(f => Mentions(f.Type, symbol.ContainingType)).OrderByDescending(Outlives).FirstOrDefault();
            return kept == null ? (what + " of an object", at, false) : ($"{what} of an object in {kept.Key}", at, Outlives(kept));
        }

        private bool Outlives(Field f) => !state.Of(f).Crews || state.Lasts(f);

        /// <summary>The type is this one, a list or table of it, or of what it can stand for (a base class, an interface).</summary>
        private static bool Mentions(ITypeSymbol type, INamedTypeSymbol one) => type switch
        {
            IArrayTypeSymbol array => Mentions(array.ElementType, one),
            INamedTypeSymbol { TypeKind: TypeKind.Delegate } => false,
            INamedTypeSymbol named => SymbolEqualityComparer.Default.Equals(named.OriginalDefinition, one) || named.TypeArguments.Any(t => Mentions(t, one)) ||
                named.TypeKind == TypeKind.Interface && named.ContainingAssembly == one.ContainingAssembly && one.AllInterfaces.Contains(named, SymbolEqualityComparer.Default) ||
                named.TypeKind == TypeKind.Class && one.BaseType is { SpecialType: not SpecialType.System_Object } up && Mentions(named, up.OriginalDefinition),
            _ => false,
        };

        private static ILocalSymbol Local(SemanticModel model, ExpressionSyntax left) => left is IdentifierNameSyntax ? model.GetSymbolInfo(left).Symbol as ILocalSymbol : null;

        private static bool Delegated(ExpressionSyntax at, SemanticModel model) => at is AnonymousFunctionExpressionSyntax || model.GetTypeInfo(at).ConvertedType?.TypeKind == TypeKind.Delegate;

        private static IMethodSymbol Called(SemanticModel model, ArgumentSyntax argument) =>
            argument.Parent is ArgumentListSyntax { Parent: ExpressionSyntax or ConstructorInitializerSyntax } list ? model.GetSymbolInfo(list.Parent).Symbol as IMethodSymbol : null;

        private static IParameterSymbol Parameter(IMethodSymbol method, ArgumentSyntax argument)
        {
            // Called on an object, "x.Keep(rows)" leaves out the first of "Keep(this X x, List<Row> rows)".
            var all = (method.ReducedFrom ?? method).Parameters;
            if (argument.NameColon != null) { return all.FirstOrDefault(p => p.Name == argument.NameColon.Name.Identifier.ValueText); }
            int at = ((ArgumentListSyntax)argument.Parent).Arguments.IndexOf(argument) + (method.ReducedFrom != null ? 1 : 0);
            return at < all.Length ? all[at] : null;
        }
    }
}
