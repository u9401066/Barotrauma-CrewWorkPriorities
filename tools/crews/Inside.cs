using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using System.Collections.Generic;
using System.Linq;

namespace CwpCrews
{
    /// <summary>
    /// Whether what hangs on a field changes though nothing sets the field: a list in an array ("kinds[k].Add(x)"), a table in an
    /// object whose fields are all readonly, a list that goes by another name first. The value is followed through locals, loops,
    /// "out", lambdas, LINQ, and the mod's own parameters, fields, properties and methods. What can't be followed counts as changed: a
    /// crew's state taken for a constant is shared by two crews without a word.
    /// </summary>
    internal sealed class Inside
    {
        private readonly Facts facts;
        private readonly Source source;
        /// <summary>Per local, parameter, property and method: where what it holds or gives is changed (null: nowhere).</summary>
        private readonly Dictionary<ISymbol, SyntaxNode> followed = new Dictionary<ISymbol, SyntaxNode>(SymbolEqualityComparer.Default);
        private readonly Dictionary<INamedTypeSymbol, bool> frozen = new Dictionary<INamedTypeSymbol, bool>(SymbolEqualityComparer.Default);
        /// <summary>What is being followed right now, and whether that came round to itself: "nowhere" is then only kept once all of it is known.</summary>
        private readonly HashSet<ISymbol> open = new HashSet<ISymbol>(SymbolEqualityComparer.Default);
        private bool round;

        public Inside(Facts facts)
        {
            this.facts = facts;
            source = facts.Source;
        }

        /// <summary>Where the field's list or table (or, with <paramref name="within"/>, only what stands in it) is changed, seen from everywhere the field is named; null: nowhere.</summary>
        public SyntaxNode Changed(Field f, bool within = false) => !(within ? Parts(f.Type).Any(p => Carries(p)) : Carries(f.Type)) ? null :
            f.References.Where(r => !r.Dev && r.Method?.MethodKind != MethodKind.StaticConstructor).Select(r => Changed((ExpressionSyntax)r.Node, within)).FirstOrDefault(at => at != null);

        /// <summary>A list, table or array, or something with one in it: what can change although nobody sets the variable.</summary>
        private static bool Carries(ITypeSymbol type, int depth = 0) => type != null && depth < 5 && (Mutable(type) || Parts(type).Any(p => Carries(p, depth + 1)));

        private static bool Mutable(ITypeSymbol type) => Facts.IsCollection(type) &&
            !(type.Name.StartsWith("Immutable") || type.Name.StartsWith("IReadOnly") || type.Name.StartsWith("ReadOnly") || type.Name is "IEnumerable" or "IOrderedEnumerable" or "IGrouping" or "ILookup" or "KeyCollection" or "ValueCollection");

        private static IEnumerable<ITypeSymbol> Parts(ITypeSymbol type) => type is IArrayTypeSymbol array ? new[] { array.ElementType } :
            type is INamedTypeSymbol { IsTupleType: true } tuple ? tuple.TupleElements.Select(e => e.Type) : type is INamedTypeSymbol n && n.TypeKind != TypeKind.Delegate ? n.TypeArguments : Enumerable.Empty<ITypeSymbol>();

        /// <summary>A class or struct of the mod's own whose objects can't change once made: every field is readonly, and nothing changes what the fields hold.</summary>
        public bool Frozen(INamedTypeSymbol type)
        {
            if (type == null || !source.Ours(type) || type.TypeKind is TypeKind.Interface) { return false; }
            type = type.OriginalDefinition;
            if (frozen.TryGetValue(type, out bool known)) { return known; }
            if (!open.Add(type)) { return round = true; }
            var above = type.BaseType;
            bool all = (above == null || above.SpecialType is SpecialType.System_Object or SpecialType.System_ValueType or SpecialType.System_Enum || Frozen(above)) &&
                type.GetMembers().OfType<IFieldSymbol>().Where(m => !m.IsStatic && !m.IsConst).All(m => m.IsReadOnly && Still(m));
            if (Settled(type) || !all) { frozen[type] = all; }
            return all;
        }

        /// <summary>What this readonly field of an object holds stays as its constructor made it.</summary>
        private bool Still(IFieldSymbol field)
        {
            if (field.Type is INamedTypeSymbol { TypeKind: TypeKind.Class } own && source.Ours(own)) { return !Changing(own); }
            if (!Carries(field.Type)) { return true; }
            var uses = field.AssociatedSymbol is IPropertySymbol property ? facts.UsesOf(property).OfType<ExpressionSyntax>() : facts.UsesOf(field);
            return uses.All(at => Facts.MethodOf(source.Model(at.SyntaxTree), at) is { MethodKind: MethodKind.Constructor } made && SymbolEqualityComparer.Default.Equals(made.ContainingType, field.ContainingType) || Changed(at) == null);
        }

        /// <summary>A class of the mod's own whose objects (or those of a class made from it) can change after they are made.</summary>
        public bool Changing(ITypeSymbol type) => type is INamedTypeSymbol { TypeKind: TypeKind.Class } own && source.Ours(own) &&
            (!Frozen(own) || source.Types().Any(d => SymbolEqualityComparer.Default.Equals(d.BaseType?.OriginalDefinition, own.OriginalDefinition) && !Frozen(d)));

        // ---- one value, on its way through the code ----

        /// <summary>Where the value this expression gives (or what stands in it) is changed; null: nowhere.</summary>
        private SyntaxNode Changed(ExpressionSyntax at) => Changed(at, false);

        private SyntaxNode Changed(ExpressionSyntax at, bool within)
        {
            while (at.Parent is MemberAccessExpressionSyntax up && up.Name == at || at.Parent is ParenthesizedExpressionSyntax or CastExpressionSyntax or PostfixUnaryExpressionSyntax { RawKind: (int)SyntaxKind.SuppressNullableWarningExpression }) { at = (ExpressionSyntax)at.Parent; }
            bool itself = !within && Mutable(TypeOf(at));
            switch (at.Parent)
            {
                case MemberAccessExpressionSyntax m when m.Expression == at: return Member(m.Name, m, itself);
                case ConditionalAccessExpressionSyntax c when c.Expression == at:
                    return c.WhenNotNull.DescendantNodesAndSelf().OfType<MemberBindingExpressionSyntax>().FirstOrDefault() is MemberBindingExpressionSyntax b ? Member(b.Name, b, itself) : c;
                case ConditionalAccessExpressionSyntax c: return Goes(c);
                case ElementAccessExpressionSyntax e when e.Expression == at: return Written(e) ? (itself ? e : null) : Goes(e);
                case AssignmentExpressionSyntax a: return a.Left == at ? null : Kept(Symbol(a.Left)) ? Follow(Symbol(a.Left)) : a.Left is IdentifierNameSyntax { Identifier: { ValueText: "_" } } ? null : a;
                case EqualsValueClauseSyntax { Parent: VariableDeclaratorSyntax v }: return Declared(v) is ISymbol made ? Follow(made) : v;
                case CommonForEachStatementSyntax f: return Loop(f);
                case ArgumentSyntax given: return Given(given);
                case ReturnStatementSyntax or ArrowExpressionClauseSyntax or YieldStatementSyntax: return Given(at);
                case AnonymousFunctionExpressionSyntax lambda: return Result(lambda);
                case BinaryExpressionSyntax two: return two.IsKind(SyntaxKind.CoalesceExpression) ? Goes(two) : null;
                case ConditionalExpressionSyntax c: return c.Condition == at ? null : Goes(c);
                case SwitchExpressionArmSyntax { Parent: SwitchExpressionSyntax s }: return Goes(s);
                case IsPatternExpressionSyntax or SwitchStatementSyntax or SwitchExpressionSyntax or CasePatternSwitchLabelSyntax: return Bound(at.Parent);
                case StatementSyntax or InterpolationSyntax or PrefixUnaryExpressionSyntax or WhenClauseSyntax or CatchFilterClauseSyntax or NameColonSyntax: return null;
                default: return at.Parent;
            }
        }

        /// <summary>The value of an expression made from it, when a list or table can still be in that.</summary>
        private SyntaxNode Goes(ExpressionSyntax e) => (Copies(e) ? Parts(TypeOf(e)).Any(p => Carries(p)) : Carries(TypeOf(e))) ? Changed(e) : null;

        /// <summary>"new List&lt;Row&gt;(rows)", "rows.Where(…).ToList()": a new list, of which only what stands in it is still the same.</summary>
        private bool Copies(ExpressionSyntax e) => e is BaseObjectCreationExpressionSyntax && Facts.IsCollection(TypeOf(e)) && !source.Ours(TypeOf(e)) ||
            e is InvocationExpressionSyntax call && Symbol(call) is IMethodSymbol m && (m.ContainingType.Name is "Enumerable" or "String" || m.Name is "ToArray" or "GetRange" or "FindAll" or "ConvertAll" or "Clone");

        /// <summary>A place that can be looked at everywhere it is named: a local, or a field or property of the mod.</summary>
        private bool Kept(ISymbol place) => place is ILocalSymbol || place is IFieldSymbol or IPropertySymbol { IsIndexer: false } && source.Ours(place);

        private SyntaxNode Member(SimpleNameSyntax name, ExpressionSyntax access, bool itself)
        {
            if (access.Parent is InvocationExpressionSyntax call && call.Expression == access) { return itself && Facts.Alters(name.Identifier.ValueText) && !Linq(call) ? call : Call(call); }
            return access.Parent is AssignmentExpressionSyntax a && a.Left == access ? a : Goes(access);
        }

        /// <summary>"names.Reverse()" on an array makes something new; on a list it turns the list.</summary>
        private bool Linq(InvocationExpressionSyntax call) => (source.Model(call.SyntaxTree).GetSymbolInfo(call).Symbol as IMethodSymbol)?.ContainingType.Name == "Enumerable";

        /// <summary>A call on the value: what its lambdas are given, what it gives out, what it gives back.</summary>
        private SyntaxNode Call(InvocationExpressionSyntax call)
        {
            var model = source.Model(call.SyntaxTree);
            if (model.GetSymbolInfo(call).Symbol is not IMethodSymbol method) { return call; }
            // An extension of the mod's own: its first parameter is the value.
            if (method.ReducedFrom is IMethodSymbol whole && source.Ours(whole) && Follow(whole.OriginalDefinition.Parameters[0]) is SyntaxNode own) { return own; }
            foreach (var argument in call.ArgumentList.Arguments)
            {
                if (argument.Expression is AnonymousFunctionExpressionSyntax lambda && model.GetSymbolInfo(lambda).Symbol is IMethodSymbol asked)
                {
                    foreach (var p in asked.Parameters.Where(p => Carries(p.Type))) { if (Follow(p) is SyntaxNode there) { return there; } }
                }
                if (argument.RefKindKeyword.IsKind(SyntaxKind.OutKeyword) && Carries(TypeOf(argument.Expression)))
                {
                    var given = argument.Expression is DeclarationExpressionSyntax { Designation: SingleVariableDesignationSyntax one } ? Declared(one) : argument.Expression is DeclarationExpressionSyntax ? null : Symbol(argument.Expression);
                    if (given is ILocalSymbol) { if (Follow(given) is SyntaxNode there) { return there; } }
                    else if (given is not IDiscardSymbol) { return argument; }
                }
            }
            return Goes(call);
        }

        /// <summary>Handed to a method: what that does with it, and what it gives back.</summary>
        private SyntaxNode Given(ArgumentSyntax argument)
        {
            // "out": the variable gets another value; "ref": anything may happen to it.
            if (argument.RefKindKeyword.IsKind(SyntaxKind.OutKeyword)) { return null; }
            if (argument.RefKindKeyword.IsKind(SyntaxKind.RefKeyword)) { return argument; }
            if (argument.Parent is BracketedArgumentListSyntax) { return null; }
            if (argument.Parent?.Parent is not ExpressionSyntax call || source.Model(call.SyntaxTree).GetSymbolInfo(call).Symbol is not IMethodSymbol method) { return argument; }
            var parameter = argument.NameColon != null ? method.Parameters.FirstOrDefault(p => p.Name == argument.NameColon.Name.Identifier.ValueText) :
                method.Parameters.ElementAtOrDefault(System.Math.Min(((ArgumentListSyntax)argument.Parent).Arguments.IndexOf(argument), method.Parameters.Length - 1));
            if (parameter == null) { return argument; }
            if (source.Ours(method))
            {
                var there = (method.ReducedFrom != null ? method.ReducedFrom.OriginalDefinition.Parameters[parameter.Ordinal + 1] : method.OriginalDefinition.Parameters[parameter.Ordinal]);
                return Follow(there);
            }
            // The game's and .NET's: Array.Clear(x), all.Add(x), anything else that isn't .NET's and is handed the thing itself.
            string to = method.Name;
            bool arrays = method.ContainingType.Name == "Array" && to is "Clear" or "Fill" or "Sort" or "Reverse" or "Resize" || to == "Copy" && parameter.Ordinal > 0;
            bool kept = method.MethodKind == MethodKind.Constructor ? Mutable(TypeOf(argument.Expression)) && !Facts.IsCollection(method.ContainingType) : Facts.Alters(to) && !method.IsStatic && to is not ("AddRange" or "UnionWith" or "ExceptWith" or "IntersectWith");
            if (arrays || kept || Mutable(parameter.Type) && method.ContainingNamespace?.ToString().StartsWith("System") != true) { return argument; }
            return Goes(call);
        }

        private SyntaxNode Loop(CommonForEachStatementSyntax loop)
        {
            var model = source.Model(loop.SyntaxTree);
            var made = loop is ForEachStatementSyntax each ? new[] { (ISymbol)model.GetDeclaredSymbol(each) } : ((ForEachVariableStatementSyntax)loop).Variable.DescendantNodesAndSelf().OfType<SingleVariableDesignationSyntax>().Select(d => model.GetDeclaredSymbol(d)).ToArray();
            return made.OfType<ILocalSymbol>().Where(l => Carries(l.Type)).Select(Follow).FirstOrDefault(at => at != null);
        }

        /// <summary>"x is { Count: > 0 } list": the names a pattern gives it.</summary>
        private SyntaxNode Bound(SyntaxNode pattern) => pattern.DescendantNodes(n => n is not BlockSyntax).OfType<SingleVariableDesignationSyntax>().Select(Declared).OfType<ILocalSymbol>()
            .Where(l => Carries(l.Type)).Select(Follow).FirstOrDefault(at => at != null);

        /// <summary>What a method or property gives back: every place that asks it.</summary>
        private SyntaxNode Given(ExpressionSyntax back)
        {
            if (back.Ancestors().FirstOrDefault(a => a is AnonymousFunctionExpressionSyntax or LocalFunctionStatementSyntax or MemberDeclarationSyntax) is var code && code is not MemberDeclarationSyntax) { return code is AnonymousFunctionExpressionSyntax lambda ? Result(lambda) : back; }
            var method = Facts.MethodOf(source.Model(back.SyntaxTree), back);
            if (method == null) { return back; }
            return Follow(method.AssociatedSymbol is IPropertySymbol property ? property : method);
        }

        /// <summary>What a lambda gives back goes where the call it is handed to gives it.</summary>
        private SyntaxNode Result(AnonymousFunctionExpressionSyntax lambda) =>
            lambda.Parent is ArgumentSyntax { Parent: { Parent: InvocationExpressionSyntax call } } && source.Model(call.SyntaxTree).GetSymbolInfo(call).Symbol is IMethodSymbol { ContainingType: { Name: "Enumerable" } } ? Goes(call) : !Carries(TypeOf(lambda.Body as ExpressionSyntax)) ? null : lambda;

        /// <summary>Every use of a local, parameter, property or method.</summary>
        private SyntaxNode Follow(ISymbol symbol)
        {
            symbol = symbol.OriginalDefinition;
            if (followed.TryGetValue(symbol, out var known)) { return known; }
            if (!open.Add(symbol)) { round = true; return null; }
            var changed = Uses(symbol).FirstOrDefault(at => at != null);
            if (Settled(symbol) || changed != null) { followed[symbol] = changed; }
            return changed;
        }

        /// <summary>Done with it: "nowhere" holds unless it leaned on something that is still being followed.</summary>
        private bool Settled(ISymbol symbol)
        {
            open.Remove(symbol);
            if (open.Count == 0) { round = false; return true; }
            return !round;
        }

        private IEnumerable<SyntaxNode> Uses(ISymbol symbol)
        {
            switch (symbol)
            {
                case IPropertySymbol or IFieldSymbol when facts.Fields.TryGetValue(symbol, out var other): return other.References.Where(r => !r.Dev).Select(r => Changed((ExpressionSyntax)r.Node));
                case IPropertySymbol property: return facts.UsesOf(property).OfType<ExpressionSyntax>().Select(Changed);
                case IFieldSymbol field: return facts.UsesOf(field).Select(Changed);
                case IMethodSymbol method:
                    return facts.UsesOf(method).Select(name =>
                    {
                        ExpressionSyntax at = name;
                        while (at.Parent is MemberAccessExpressionSyntax m && m.Name == at || at.Parent is MemberBindingExpressionSyntax) { at = (ExpressionSyntax)at.Parent; }
                        // Handed on as a delegate: who calls it isn't seen.
                        return at.Parent is InvocationExpressionSyntax call && call.Expression == at ? Goes(call) : name;
                    });
            }
            // A local's or parameter's code: the method, lambda or accessor it belongs to. A parameter without code (an interface's, a record's) can't be followed.
            var scope = symbol is IParameterSymbol { ContainingSymbol: IMethodSymbol of } ? Code(of) : symbol.DeclaringSyntaxReferences[0].GetSyntax().Ancestors().First(a => a is MemberDeclarationSyntax);
            if (scope == null) { return symbol.DeclaringSyntaxReferences.Select(r => r.GetSyntax()).DefaultIfEmpty(SyntaxFactory.IdentifierName(symbol.Name)); }
            return scope.DescendantNodesAndSelf().OfType<IdentifierNameSyntax>().Where(i => i.Identifier.ValueText == symbol.Name && SymbolEqualityComparer.Default.Equals(Symbol(i)?.OriginalDefinition, symbol)).Select(Changed);
        }

        private static SyntaxNode Code(IMethodSymbol method) => Rounds.CodeOf(method) ?? method.DeclaringSyntaxReferences.Select(r => r.GetSyntax()).FirstOrDefault(n => n is AnonymousFunctionExpressionSyntax or LocalFunctionStatementSyntax);

        private static bool Written(ElementAccessExpressionSyntax e) => e.Parent is AssignmentExpressionSyntax a && a.Left == e || e.Parent is PostfixUnaryExpressionSyntax { RawKind: (int)SyntaxKind.PostIncrementExpression or (int)SyntaxKind.PostDecrementExpression } ||
            e.Parent is PrefixUnaryExpressionSyntax { RawKind: (int)SyntaxKind.PreIncrementExpression or (int)SyntaxKind.PreDecrementExpression };

        private ISymbol Symbol(ExpressionSyntax e) => source.Model(e.SyntaxTree).GetSymbolInfo(e).Symbol;
        private ISymbol Declared(SyntaxNode node) => source.Model(node.SyntaxTree).GetDeclaredSymbol(node);
        private ITypeSymbol TypeOf(ExpressionSyntax e) => e == null ? null : source.Model(e.SyntaxTree).GetTypeInfo(e) is var info ? info.Type ?? info.ConvertedType : null;
    }
}
