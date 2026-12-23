using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CwpCrews
{
    /// <summary>The resets line by line: which statements a new state object makes needless, and what stays.</summary>
    internal sealed partial class Rounds
    {
        internal enum Line
        {
            /// <summary>Only sets back what a new object has anyway: it can go.</summary>
            Goes,
            /// <summary>Gives a new round's first value that isn't the field's ("x = now"): after the new objects are made, or as the field's first value.</summary>
            After,
            /// <summary>Works on what the old round left (ends its leases, puts its things down) or outlives the round: before the new objects are made.</summary>
            Before,
        }

        internal sealed class Statement
        {
            public string Of;
            public SyntaxNode Node;
            public Line Line;
            public string Why;
            /// <summary>The fields it does something to.</summary>
            public List<Field> Fields;
        }

        /// <summary>
        /// Every top statement of every method the round's resets run. <paramref name="renewed"/>: the field gets a new object
        /// each round (it is a crew's, and not kept for the session).
        /// </summary>
        public List<Statement> Statements(Func<Field, bool> renewed)
        {
            var found = new List<Statement>();
            foreach (var (module, node, _) in Roots)
            {
                var reset = ((BaseObjectCreationExpressionSyntax)node).Initializer.Expressions.OfType<AssignmentExpressionSyntax>().First(a => a.Left.ToString() == "Reset").Right;
                if (reset is LambdaExpressionSyntax lambda) { Split($"「{module}」 Reset", lambda.Body); }
            }
            foreach (var method in bodies.Keys.OrderBy(m => source.At(CodeOf(m)), StringComparer.Ordinal)) { Split($"{Source.Chain(method.ContainingType)}.{method.Name}", CodeOf(method)); }
            return found;

            void Split(string of, SyntaxNode code)
            {
                var model = source.Model(code.SyntaxTree);
                foreach (var node in code is BlockSyntax block ? block.Statements : (IEnumerable<SyntaxNode>)new[] { code })
                {
                    if (node is ReturnStatementSyntax { Expression: null } or LocalFunctionStatementSyntax) { continue; }
                    var body = new Body();
                    Walk(node, true, body, model);
                    var (line, why) = Judge(body, renewed);
                    found.Add(new Statement { Of = of, Node = node, Line = line, Why = why, Fields = body.Effects.Select(e => e.Field).ToList() });
                }
            }
        }

        private (Line, string) Judge(Body body, Func<Field, bool> renewed)
        {
            foreach (var step in body.Steps)
            {
                if (step is Work w)
                {
                    // "jobs.Clear()" on an object that is made anew, and that touches nothing but itself.
                    if (w.On != null && renewed(w.On) && MayWrite(w.Target).Count == 0) { continue; }
                    return (Line.Before, w.Words);
                }
                var e = (Effect)step;
                if (!renewed(e.Field)) { return (Line.Before, $"{e.Field.Key} is not made anew"); }
            }
            var set = body.Effects.FirstOrDefault(e => e.Doing == Doing.Set && e.Assigned);
            if (set != null) { return (Line.After, $"{set.Field.Key} {set.Words}"); }
            // Nothing is done to a field: a condition, a local, a loop over what is left.
            return body.Steps.Count == 0 ? (Line.Before, "only reads") : (Line.Goes, "");
        }

        /// <summary>Who else calls a method of the round's resets while playing (it stays for them).</summary>
        public Dictionary<IMethodSymbol, string> AlsoCalled()
        {
            var called = new Dictionary<IMethodSymbol, string>(SymbolEqualityComparer.Default);
            foreach (var (from, to) in facts.Calls.OrderBy(c => $"{c.Key.ContainingType.Name}.{c.Key.Name}", StringComparer.Ordinal))
            {
                if (bodies.ContainsKey(from) || from.Name is "Register" || Source.Outer(from).Name.StartsWith("DevTest")) { continue; }
                foreach (var m in to.Where(m => bodies.ContainsKey(m) && m.MethodKind == MethodKind.Ordinary)) { called.TryAdd(m, $"{from.ContainingType.Name}.{from.Name}"); }
            }
            return called;
        }
    }
}
