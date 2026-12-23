using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using System.Collections.Generic;
using System.Linq;

namespace CwpCrews
{
    /// <summary>The expressions of a step: what is set, emptied, changed or called.</summary>
    internal sealed partial class Rounds
    {
        /// <summary>What only asks: no work of the step's own.</summary>
        private static readonly HashSet<string> Asking = new HashSet<string>
        {
            "Clear", "Fill", "ToList", "ToArray", "Where", "Select", "Any", "All", "Count", "Contains", "ContainsKey", "TryGetValue", "IsNaN", "ForEach",
            "FirstOrDefault", "OrderBy", "Max", "Min", "Sum", "nameof", "Empty", "Equals",
        };

        private void Expression(SyntaxNode node, bool sure, Body body, SemanticModel model)
        {
            switch (node)
            {
                case AnonymousFunctionExpressionSyntax lambda:
                    // Kept for later (a report line, a registration); run now only where the collection does it.
                    if (lambda.Parent is ArgumentSyntax { Parent: { Parent: InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Name: { Identifier: { ValueText: "ForEach" } } } } } }) { Walk(lambda.Body, false, body, model); }
                    return;
                case ConditionalExpressionSyntax c:
                    Expression(c.Condition, sure, body, model);
                    Expression(c.WhenTrue, false, body, model);
                    Expression(c.WhenFalse, false, body, model);
                    return;
                case BinaryExpressionSyntax b when b.Kind() is SyntaxKind.LogicalAndExpression or SyntaxKind.LogicalOrExpression or SyntaxKind.CoalesceExpression:
                    Expression(b.Left, sure, body, model);
                    Expression(b.Right, false, body, model);
                    return;
                case AssignmentExpressionSyntax a:
                    Expression(a.Right, sure, body, model);
                    Assign(a.Left, a, Value(a.Right), sure, body, model);
                    return;
                case InvocationExpressionSyntax call:
                    Invoke(call, sure, body, model);
                    return;
                case BaseObjectCreationExpressionSyntax made when model.GetSymbolInfo(made).Symbol is IMethodSymbol constructor && source.Ours(constructor) && !constructor.IsImplicitlyDeclared:
                    foreach (var child in node.ChildNodes()) { Expression(child, sure, body, model); }
                    // One that only keeps what it is given ("new RiskRead(now, false)") is a value.
                    if (MayWrite(constructor.OriginalDefinition).Count > 0 || constructor.DeclaringSyntaxReferences.Any(r => r.GetSyntax().DescendantNodes().Any(n => n is InvocationExpressionSyntax))) { body.Steps.Add(new Work { At = made, Words = "makes a " + constructor.ContainingType.Name, Target = constructor.OriginalDefinition }); }
                    return;
                case SimpleNameSyntax name:
                    Name(name, sure, body);
                    return;
            }
            foreach (var child in node.ChildNodes()) { Expression(child, sure, body, model); }
        }

        /// <summary>a = b = 0: the value is 0.</summary>
        private static ExpressionSyntax Value(ExpressionSyntax e)
        {
            while (true)
            {
                if (e is ParenthesizedExpressionSyntax p) { e = p.Expression; }
                else if (e is AssignmentExpressionSyntax { RawKind: (int)SyntaxKind.SimpleAssignmentExpression } a) { e = a.Right; }
                else { return e; }
            }
        }

        private void Assign(ExpressionSyntax left, AssignmentExpressionSyntax a, ExpressionSyntax value, bool sure, Body body, SemanticModel model)
        {
            if (left is TupleExpressionSyntax places && value is TupleExpressionSyntax given && places.Arguments.Count == given.Arguments.Count)
            {
                for (int i = 0; i < places.Arguments.Count; i++) { Assign(places.Arguments[i].Expression, a, Value(given.Arguments[i].Expression), sure, body, model); }
                return;
            }
            var name = left is MemberAccessExpressionSyntax m ? m.Name : left as SimpleNameSyntax;
            var symbol = name == null ? null : model.GetSymbolInfo(name).Symbol;
            if (name != null && uses.TryGetValue(name, out var use))
            {
                bool plain = a.IsKind(SyntaxKind.SimpleAssignmentExpression), same = plain && first.Is(use.Field, value);
                body.Steps.Add(new Effect { Field = use.Field, Sure = sure, At = a, Doing = same ? Doing.First : plain ? Doing.Set : Doing.Part, Assigned = plain, Words = plain ? "= " + FirstValue.Short(value.ToString()) : FirstValue.Short(a.ToString()) });
                return;
            }
            // A property with code of its own.
            if (symbol is IPropertySymbol { SetMethod: not null } property && source.Ours(property) && CodeOf(property.SetMethod) != null)
            {
                Follow(property.SetMethod.OriginalDefinition, a, sure, body);
                return;
            }
            // x[0] = 0: one place of an array.
            if (left is ElementAccessExpressionSyntax { Expression: SimpleNameSyntax array, ArgumentList: { Arguments: { Count: 1 } index } } && uses.TryGetValue(array, out var whole) && whole.Field.Type is IArrayTypeSymbol of &&
                model.GetConstantValue(index[0].Expression) is { HasValue: true, Value: int at })
            {
                bool zero = a.IsKind(SyntaxKind.SimpleAssignmentExpression) && !Regrown(whole.Field) && first.StartsZero(whole.Field) && first.IsDefault(value, of.ElementType);
                body.Steps.Add(new Effect { Field = whole.Field, Sure = sure, At = a, Doing = Doing.Part, Place = zero ? at : -1, Words = FirstValue.Short(a.ToString()) });
                return;
            }
            int before = body.Steps.Count;
            Expression(left, sure, body, model);
            // Not a local, and not a part of a field (seen at its name): something else's.
            if (symbol is not ILocalSymbol && body.Steps.Count == before) { body.Steps.Add(new Work { At = a, Words = "sets " + FirstValue.Short(left.ToString()) }); }
        }

        /// <summary>A field named anywhere but left of "=": emptied, filled, changed, or only read.</summary>
        private void Name(SimpleNameSyntax name, bool sure, Body body)
        {
            if (!uses.TryGetValue(name, out var use) || (use.Use & (Use.Write | Use.Mutate | Use.Prune)) == 0) { return; }
            var f = use.Field;
            // "if (jobs.Count > 200)" only asks.
            if (use.Use == Use.Prune && (name.Parent is MemberAccessExpressionSyntax whole && whole.Name == name ? whole.Parent : name.Parent) is MemberAccessExpressionSyntax { Name: { Identifier: { ValueText: "Count" } } }) { return; }
            var call = name.Ancestors().TakeWhile(n => n is not StatementSyntax).OfType<InvocationExpressionSyntax>().FirstOrDefault();
            Effect Made(Doing doing, string words, bool assigned = false) => new Effect { Field = f, Sure = sure, At = (SyntaxNode)call ?? name, Doing = doing, Words = words, Assigned = assigned };
            if ((use.Use & Use.Clear) == 0)
            {
                var part = Made(Doing.Part, FirstValue.Short((call ?? name.Ancestors().OfType<ExpressionSyntax>().LastOrDefault(e => e.Span.Length < 200) ?? name).ToString()));
                part.Takes = Receiver(call) is ExpressionSyntax on && Same(on, name) && call.Expression.DescendantNodesAndSelf().OfType<SimpleNameSyntax>().Last().Identifier.ValueText is "Remove" or "RemoveAll" or "RemoveWhere" or "RemoveAt" or "RemoveRange" or "Dequeue" or "Pop" or "ExceptWith" or "IntersectWith" or "TrimExcess";
                body.Steps.Add(part);
                return;
            }
            if (call?.Expression is MemberAccessExpressionSyntax { Name: { Identifier: { ValueText: var fill } } } array && Facts.IsArrayClass(array.Expression))
            {
                var arguments = call.ArgumentList.Arguments;
                bool all = fill == "Fill" ? arguments.Count == 2 : arguments.Count == 1 || arguments.Count == 3 && arguments[1].ToString() == "0" && IsLength(arguments[2].Expression, name, f, source.Model(name.SyntaxTree));
                bool same = all && !Regrown(f) && (fill == "Fill" ? first.StartsFilled(f, arguments[1].Expression) : first.StartsZero(f));
                body.Steps.Add(Made(same ? Doing.First : all ? Doing.Set : Doing.Part, assigned: all && f.Initializer != null, words: all ? (fill == "Fill" ? "every place = " + arguments[1] : "every place zeroed") + (Regrown(f) ? ", at the length it has by then" : "") + $" (first value: {FirstValue.Words(f)})" : FirstValue.Short(call.ToString())));
                return;
            }
            bool asked = name.Ancestors().OfType<ConditionalAccessExpressionSyntax>().Any(c => c.Expression.Span.Contains(name.Span));
            body.Steps.Add(Made(first.StartsEmpty(f) ? Doing.First : Doing.Set, $"{(asked ? "emptied if there is one" : "emptied")} (first value: {FirstValue.Words(f)})"));
        }

        private void Invoke(InvocationExpressionSyntax call, bool sure, Body body, SemanticModel model)
        {
            foreach (var argument in call.ArgumentList.Arguments) { Expression(argument.Expression, sure, body, model); }
            if (call.Expression is MemberAccessExpressionSyntax on) { Expression(on.Expression, sure, body, model); }
            if (model.GetSymbolInfo(call).Symbol is not IMethodSymbol symbol) { return; }
            if (symbol.MethodKind == MethodKind.DelegateInvoke) { Delegate(call, sure, body, model); return; }
            var target = (symbol.ReducedFrom ?? symbol).OriginalDefinition;
            if (source.Ours(target)) { Follow(target, call, sure, body); return; }
            // "kinds.Add(7)" is what is done to the field (seen at its name), no work besides.
            if (Asking.Contains(symbol.Name) || Receiver(call) is ExpressionSyntax held && uses.TryGetValue(held is MemberAccessExpressionSyntax m ? m.Name : held, out var use) && (use.Use & (Use.Mutate | Use.Prune)) != 0) { return; }
            body.Steps.Add(new Work { At = call, Words = "calls " + FirstValue.Short(call.ToString()) });
        }

        /// <summary>What a method is called on ("x.Add(1)", "x?.Add(1)"); null: nothing.</summary>
        private static ExpressionSyntax Receiver(InvocationExpressionSyntax call) => call?.Expression switch
        {
            MemberAccessExpressionSyntax m => m.Expression,
            MemberBindingExpressionSyntax => call.Ancestors().OfType<ConditionalAccessExpressionSyntax>().First(c => c.WhenNotNull.Span.Contains(call.Span)).Expression,
            _ => null,
        };

        private static bool Same(ExpressionSyntax on, SimpleNameSyntax name) => on == name || on is MemberAccessExpressionSyntax m && m.Name == name;

        /// <summary>A method that sets back or forgets, or another part of the step's own class, is gone into. Anything else is work of its own; what it may write is asked of the call graph.</summary>
        private void Follow(IMethodSymbol target, SyntaxNode at, bool sure, Body body)
        {
            bool reset = facts.Resets.Contains(target) || target.Name.Contains("Reset") || target.Name.StartsWith("Clear") || target.Name.StartsWith("Forget") || target.MethodKind == MethodKind.PropertySet ||
                Source.Outer(target).Name == at.Ancestors().OfType<BaseTypeDeclarationSyntax>().LastOrDefault()?.Identifier.ValueText;
            if (reset && target.IsStatic && CodeOf(target) != null && !open.Contains(target)) { Add(body, target, sure); return; }
            // jobs.Clear(), machine?.Reset(): on the object a field holds.
            var on = Receiver(at as InvocationExpressionSyntax);
            var held = on is MemberAccessExpressionSyntax inner ? inner.Name : on as SimpleNameSyntax;
            body.Steps.Add(new Work { At = at, Words = $"calls {target.ContainingType.Name}.{target.Name}", Target = target, On = !target.IsStatic && held != null && uses.TryGetValue(held, out var use) ? use.Field : null });
        }

        /// <summary>RoundReset?.Invoke(): what Wiring put there, when that is one method.</summary>
        private void Delegate(InvocationExpressionSyntax call, bool sure, Body body, SemanticModel model)
        {
            var asked = call.Ancestors().OfType<ConditionalAccessExpressionSyntax>().FirstOrDefault(c => c.WhenNotNull.Span.Contains(call.Span))?.Expression;
            var place = asked ?? (call.Expression is MemberAccessExpressionSyntax { Name: { Identifier: { ValueText: "Invoke" } } } m ? m.Expression : call.Expression);
            var name = place is MemberAccessExpressionSyntax inner ? inner.Name : place as SimpleNameSyntax;
            var given = name != null && uses.TryGetValue(name, out var use) ? use.Field.References.Where(r => !r.Dev && r.Use == Use.Write).Select(r => r.Node.Ancestors().OfType<AssignmentExpressionSyntax>().First().Right).ToList() : null;
            if (given is { Count: 1 })
            {
                var there = source.Model(given[0].SyntaxTree);
                if (given[0] is LambdaExpressionSyntax lambda) { Walk(lambda.Body, sure, body, there); return; }
                if (there.GetSymbolInfo(given[0]).Symbol is IMethodSymbol target && target.IsStatic) { Add(body, target.OriginalDefinition, sure); return; }
            }
            body.Steps.Add(new Work { At = call, Words = "calls the delegate " + FirstValue.Short((place ?? call).ToString()) });
        }

        private HashSet<Field> Written(IMethodSymbol method)
        {
            if (!writes.TryGetValue(method, out var set)) { writes[method] = set = new HashSet<Field>(); }
            return set;
        }

        private readonly Dictionary<IMethodSymbol, Dictionary<Field, IMethodSymbol>> reach = new Dictionary<IMethodSymbol, Dictionary<Field, IMethodSymbol>>(SymbolEqualityComparer.Default);

        /// <summary>Every field a call may write, however far down, with the method that does.</summary>
        private Dictionary<Field, IMethodSymbol> MayWrite(IMethodSymbol method)
        {
            if (reach.TryGetValue(method, out var found)) { return found; }
            reach[method] = found = new Dictionary<Field, IMethodSymbol>();
            var seen = new HashSet<IMethodSymbol>(SymbolEqualityComparer.Default) { method };
            var queue = new Queue<IMethodSymbol>(seen);
            while (queue.Count > 0)
            {
                var m = queue.Dequeue();
                if (writes.TryGetValue(m, out var written)) { foreach (var f in written) { found.TryAdd(f, m); } }
                if (facts.Calls.TryGetValue(m, out var to)) { foreach (var t in to) { if (seen.Add(t)) { queue.Enqueue(t); } } }
            }
            return found;
        }
    }
}
