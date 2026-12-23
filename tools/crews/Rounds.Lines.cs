using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CwpCrews
{
    /// <summary>The steps line by line: what a new state makes needless, what is lost with the old one, what stands in the wrong step.</summary>
    internal sealed partial class Rounds
    {
        internal sealed class Statement
        {
            public string Of;
            public Phase Phase;
            public SyntaxNode Node;
            /// <summary>What it does, in words: the fields it changes and what it calls.</summary>
            public string Does;
            /// <summary>Why it must not stand there (null: it may).</summary>
            public string Fault;
        }

        /// <summary>
        /// Every statement a round's start runs, of the modules' steps and of the methods they call.
        /// </summary>
        /// <param name="crews">It is a crew's field.</param>
        /// <param name="renewed">It is a crew's and gets a new object each round.</param>
        public List<Statement> Statements(Func<Field, bool> crews, Func<Field, bool> renewed)
        {
            var found = new List<Statement>();
            var played = AlsoCalled();
            foreach (var root in Roots)
            {
                if (root.Given is LambdaExpressionSyntax lambda) { Split($"「{root.Module}」 {root.Phase}", root.Phase, lambda.Body, false); }
                else if (source.Model(root.Given.SyntaxTree).GetSymbolInfo(root.Given).Symbol is IMethodSymbol method) { Into(method.OriginalDefinition, root.Phase); }
            }
            return found;

            void Into(IMethodSymbol method, Phase phase)
            {
                string of = $"{Source.Chain(method.ContainingType)}.{method.Name}";
                if (bodies.ContainsKey(method) && CodeOf(method) is SyntaxNode code && !found.Any(s => s.Of == of && s.Phase == phase)) { Split(of, phase, code, played.ContainsKey(method)); }
            }

            void Split(string of, Phase phase, SyntaxNode code, bool play)
            {
                var model = source.Model(code.SyntaxTree);
                foreach (var node in code is BlockSyntax block ? block.Statements : (IEnumerable<SyntaxNode>)new[] { code })
                {
                    if (node is ReturnStatementSyntax { Expression: null } or LocalFunctionStatementSyntax) { continue; }
                    var body = new Body();
                    Walk(node, true, body, model);
                    // What a method also does while playing may set back what it likes.
                    found.Add(new Statement { Of = of, Phase = phase, Node = node, Does = Does(body), Fault = play ? null : Judge(phase, body, crews, renewed) });
                    foreach (var call in node.DescendantNodesAndSelf().OfType<InvocationExpressionSyntax>())
                    {
                        if (model.GetSymbolInfo(call).Symbol is IMethodSymbol target) { Into((target.ReducedFrom ?? target).OriginalDefinition, phase); }
                    }
                }
            }
        }

        private static string Does(Body body) => string.Join("; ", body.Steps.Select(s => s is Effect e ? $"{e.Field.Key} {(e.Doing == Doing.First ? "= its first value" : e.Words)}" : ((Work)s).Words).Distinct().Take(6));

        private string Judge(Phase phase, Body body, Func<Field, bool> crews, Func<Field, bool> renewed)
        {
            // "jobs.Clear()" on an object that is made anew, and that touches nothing but itself, is no work besides.
            var works = body.Steps.OfType<Work>().Where(w => !(w.On != null && renewed(w.On) && (w.Target == null || MayWrite(w.Target).Count == 0))).ToList();
            var effects = body.Effects.ToList();
            bool only = works.Count == 0 && effects.Count > 0 && effects.All(e => renewed(e.Field));
            switch (phase)
            {
                case Phase.Release:
                    return only ? $"it only changes the round's state ({effects[0].Field.Key}), which is thrown away right after: take it out" : null;
                case Phase.Begin:
                    return only && effects.All(e => e.Doing == Doing.First || e.Place >= 0 || e.Takes) ? $"it only gives {effects[0].Field.Key} the first value the new object has already: take it out" : null;
                default:
                    var touched = effects.Select(e => e.Field).Concat(works.Where(w => w.On != null).Select(w => w.On)).Concat(works.Where(w => w.Target != null).SelectMany(w => MayWrite(w.Target).Keys)).FirstOrDefault(crews);
                    return touched != null ? $"it changes a crew's state ({touched.Key}), and Reset runs once for everyone: Release, on the old round's state, or Begin, on the new one's" : null;
            }
        }

        /// <summary>The methods of the steps that something else calls too, while playing, and who does.</summary>
        public Dictionary<IMethodSymbol, string> AlsoCalled()
        {
            var called = new Dictionary<IMethodSymbol, string>(SymbolEqualityComparer.Default);
            foreach (var (from, to) in facts.Calls.OrderBy(c => $"{c.Key.ContainingType.Name}.{c.Key.Name}", StringComparer.Ordinal))
            {
                if (bodies.ContainsKey(from) || from.Name is "Register" || Source.Outer(from).Name.StartsWith("DevTest")) { continue; }
                foreach (var m in to.Where(m => bodies.ContainsKey(m) && m.MethodKind == MethodKind.Ordinary)) { called.TryAdd(m, $"{from.ContainingType.Name}.{from.Name}"); }
            }
            // And what those call.
            var queue = new Queue<IMethodSymbol>(called.Keys.ToList());
            while (queue.Count > 0)
            {
                var from = queue.Dequeue();
                if (!facts.Calls.TryGetValue(from, out var to)) { continue; }
                foreach (var m in to.Where(m => bodies.ContainsKey(m) && called.TryAdd(m, $"{from.ContainingType.Name}.{from.Name}"))) { queue.Enqueue(m); }
            }
            return called;
        }
    }
}
