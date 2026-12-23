using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using System.Collections.Generic;
using System.Linq;

namespace CwpCrews
{
    /// <summary>
    /// The first values that ask for a crew's state, of whatever class. They are worked out while the crew's new objects are made: Crews.Now
    /// is the last round's then, and null while the mod loads. The clock, the settings and the world may be asked. A lambda or a
    /// method handed on is asked later, when the objects are there.
    /// </summary>
    internal static class Asks
    {
        /// <summary>(the field, whose first value asks, and the crew's field it comes to, through these methods).</summary>
        public static IEnumerable<(Field Field, Field Asked, string Through)> Find(State state)
        {
            var asking = Asking(state);
            foreach (var v in state.Crew.Where(v => v.Field.State.Length > 0))
            {
                if (Of(state, asking, v.Field) is (Field asked, string through)) { yield return (v.Field, asked, through); }
            }
        }

        /// <summary>The methods that touch a crew's field, each with the first.</summary>
        public static Dictionary<IMethodSymbol, Field> Asking(State state)
        {
            var asking = new Dictionary<IMethodSymbol, Field>(SymbolEqualityComparer.Default);
            foreach (var v in state.Crew)
            {
                foreach (var r in v.Field.References.Where(r => r.Method != null)) { asking.TryAdd(r.Method, v.Field); }
            }
            return asking;
        }

        /// <summary>The crew's field that this one's first value comes to (null: none), wherever this one stands.</summary>
        public static (Field Asked, string Through)? Of(State state, Dictionary<IMethodSymbol, Field> asking, Field field)
        {
            if (field.Initializer == null) { return null; }
            var model = state.Source.Model(field.Initializer.SyntaxTree);
            foreach (var node in field.Initializer.DescendantNodesAndSelf(n => n is not AnonymousFunctionExpressionSyntax))
            {
                var symbol = node is SimpleNameSyntax or BaseObjectCreationExpressionSyntax ? model.GetSymbolInfo(node).Symbol?.OriginalDefinition : null;
                if (symbol == null || !state.Source.Ours(symbol)) { continue; }
                if (state.Facts.Fields.TryGetValue(symbol, out var direct) && state.Of(direct).Crews) { return (direct, ""); }
                var method = symbol switch
                {
                    IMethodSymbol m when node is BaseObjectCreationExpressionSyntax || Called(node) => (m.ReducedFrom ?? m).OriginalDefinition,
                    IPropertySymbol p => p.GetMethod,
                    _ => null,
                };
                if (method != null && Reach(state.Facts, asking, method) is (Field asked, IMethodSymbol by)) { return (asked, $" in {by.ContainingType.Name}.{by.Name}"); }
            }
            return null;
        }

        private static bool Called(SyntaxNode name) =>
            (name.Parent is MemberAccessExpressionSyntax m && m.Name == name ? m : name) is var at && at.Parent is InvocationExpressionSyntax call && call.Expression == at;

        /// <summary>The first crew's field a method touches, however far down.</summary>
        private static (Field, IMethodSymbol)? Reach(Facts facts, Dictionary<IMethodSymbol, Field> asking, IMethodSymbol from)
        {
            var seen = new HashSet<IMethodSymbol>(SymbolEqualityComparer.Default) { from };
            var queue = new Queue<IMethodSymbol>(seen);
            while (queue.Count > 0)
            {
                var m = queue.Dequeue();
                if (asking.TryGetValue(m, out var field)) { return (field, m); }
                if (facts.Calls.TryGetValue(m, out var to)) { foreach (var t in to) { if (seen.Add(t)) { queue.Enqueue(t); } } }
            }
            return null;
        }
    }
}
