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
            /// <summary>
            /// Puts something into a new round's state that a new object hasn't ("x = now", "round++", "kinds.Add(7)"), or sets back what
            /// such a line changed: after the new objects are made (or, for "x = now", as the field's first value).
            /// </summary>
            After,
            /// <summary>Works on what the old round left (ends its leases, puts its things down) or outlives the round: before the new objects are made.</summary>
            Before,
            /// <summary>Does both: run before, what it puts into the state is lost with the old object; run after, it finds nothing of the old round. To be split, or looked at.</summary>
            Both,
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
            string old = null;
            foreach (var step in body.Steps)
            {
                // "jobs.Clear()" on an object that is made anew, and that touches nothing but itself.
                if (step is Work w && !(w.On != null && renewed(w.On) && MayWrite(w.Target).Count == 0)) { old ??= w.Words; }
                if (step is Effect e && !renewed(e.Field)) { old ??= $"{e.Field.Key} is not made anew"; }
            }
            var put = body.Effects.FirstOrDefault(e => renewed(e.Field) && Needed.Contains((e.Field, e.At)));
            string now = put == null ? null : $"{put.Field.Key} {put.Words}";
            if (old != null) { return now == null ? (Line.Before, old) : (Line.Both, $"{old}; and {now}"); }
            if (now != null) { return (Line.After, now); }
            // Nothing is done to a field: a condition, a local, a loop over what is left.
            return body.Steps.Count == 0 ? (Line.Before, "only reads") : (Line.Goes, "");
        }

        private HashSet<(Field, SyntaxNode)> needed;

        /// <summary>
        /// What the resets do to a field that a new object doesn't make needless: from the first thing on, in the order they run, that
        /// leaves the field with anything but its first value. ("limit = 0; limit += 3; … limit = 0;": the first can go, not the last.)
        /// </summary>
        private HashSet<(Field, SyntaxNode)> Needed
        {
            get
            {
                if (needed != null) { return needed; }
                needed = new HashSet<(Field, SyntaxNode)>();
                foreach (var (field, all) in of)
                {
                    bool other = false;
                    foreach (var e in all)
                    {
                        other |= !(e.Doing == Doing.First || e.Place >= 0 || e.Takes && first.StartsEmpty(field) || e.Doing == Doing.Set && !e.Assigned && field.Initializer == null);
                        if (other) { needed.Add((field, e.At)); }
                    }
                }
                return needed;
            }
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
