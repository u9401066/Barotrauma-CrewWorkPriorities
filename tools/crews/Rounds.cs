using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CwpCrews
{
    /// <summary>What a reset does to a field.</summary>
    internal enum Doing
    {
        /// <summary>Gives it exactly its first value.</summary>
        First,
        /// <summary>Gives it another value, whatever it held.</summary>
        Set,
        /// <summary>Changes a part of it, or something that can't be followed.</summary>
        Part,
    }

    /// <summary>How a field stands when every reset of the round has run.</summary>
    internal enum After
    {
        /// <summary>As the last round left it.</summary>
        Untouched,
        /// <summary>Exactly its first value.</summary>
        First,
        /// <summary>Another value, on every way.</summary>
        Set,
        /// <summary>Set, or changed in part, on some ways only.</summary>
        Sometimes,
        /// <summary>As the last round left it, until the code that uses it notices the new round itself and gives it its first value.</summary>
        Late,
    }

    /// <summary>One thing a reset does, in the order it does them.</summary>
    internal abstract class Step { public SyntaxNode At; }

    /// <summary>Something besides setting fields: it stays when the setting goes.</summary>
    internal sealed class Work : Step
    {
        public string Words;
        /// <summary>The mod's method it calls (null: the game's, or none).</summary>
        public IMethodSymbol Target;
        /// <summary>The field whose object it is called on ("jobs.Clear()"); null: none.</summary>
        public Field On;
    }

    /// <summary>One thing done to one field.</summary>
    internal sealed class Effect : Step
    {
        public Field Field;
        public Doing Doing;
        /// <summary>On every way through the resets (nothing throws).</summary>
        public bool Sure;
        /// <summary>For <see cref="Doing.Set"/> and <see cref="Doing.Part"/>: what it is given or what is done to it.</summary>
        public string Words;
        /// <summary>For Set: worked out anew ("x = now", every place of an array written), so the line does the same to a new object; not so for "emptied".</summary>
        public bool Assigned;
        /// <summary>For Part: only this place of the array gets its first value (-1: not that).</summary>
        public int Place = -1;
        /// <summary>For Part: only takes something out, which does nothing to an empty list.</summary>
        public bool Takes;
        public Effect With(bool sure) => sure || !Sure ? this : new Effect { Field = Field, Doing = Doing, At = At, Words = Words, Assigned = Assigned, Place = Place, Takes = Takes };
    }

    /// <summary>
    /// The round's resets, followed statement by statement in the order they run (ModuleList), as Modules.ResetAll does at the
    /// start of a round. For each field: does the round start with exactly the value the mod was loaded with? Then a new state
    /// object does the same and the line can go. What isn't seen to be so is said, never assumed.
    /// </summary>
    internal sealed partial class Rounds
    {
        /// <summary>What one method does, in order.</summary>
        internal sealed class Body
        {
            public readonly List<Step> Steps = new List<Step>();
            public IEnumerable<Effect> Effects => Steps.OfType<Effect>();
            public IEnumerable<Work> Works => Steps.OfType<Work>();
        }

        private readonly Facts facts;
        private readonly Source source;
        private readonly FirstValue first;
        private readonly Dictionary<SyntaxNode, (Field Field, Use Use)> uses = new Dictionary<SyntaxNode, (Field, Use)>();
        private readonly Dictionary<IMethodSymbol, Body> bodies = new Dictionary<IMethodSymbol, Body>(SymbolEqualityComparer.Default);
        private readonly HashSet<IMethodSymbol> open = new HashSet<IMethodSymbol>(SymbolEqualityComparer.Default);
        private readonly Dictionary<IMethodSymbol, HashSet<Field>> writes = new Dictionary<IMethodSymbol, HashSet<Field>>(SymbolEqualityComparer.Default);

        /// <summary>The resets in the order they run: the module's name and what its Reset does.</summary>
        public readonly List<(string Module, SyntaxNode Node, Body Body)> Roots = new List<(string, SyntaxNode, Body)>();
        /// <summary>Everything that happens to each field, in order.</summary>
        private readonly Dictionary<Field, List<Effect>> of = new Dictionary<Field, List<Effect>>();
        /// <summary>What the resets call that isn't a reset and may write a field after its last setting.</summary>
        private readonly Dictionary<Field, string> doubts = new Dictionary<Field, string>();

        public Rounds(Facts facts)
        {
            this.facts = facts;
            source = facts.Source;
            first = new FirstValue(source);
            foreach (var field in facts.Fields.Values)
            {
                foreach (var r in field.References)
                {
                    uses[r.Node] = (field, r.Use);
                    if (r.Method != null && (r.Use & (Use.Write | Use.Mutate)) != 0) { Written(r.Method).Add(field); }
                }
            }
            foreach (var made in Ordered())
            {
                var model = source.Model(made.SyntaxTree);
                var reset = made.Initializer.Expressions.OfType<AssignmentExpressionSyntax>().FirstOrDefault(a => a.Left.ToString() == "Reset")?.Right;
                if (reset == null) { continue; }
                string name = made.ArgumentList?.Arguments.FirstOrDefault()?.Expression is LiteralExpressionSyntax l ? l.Token.ValueText : "?";
                var body = new Body();
                if (reset is LambdaExpressionSyntax lambda) { Walk(lambda.Body, true, body, model); }
                else if (model.GetSymbolInfo(reset).Symbol is IMethodSymbol method) { Add(body, method.OriginalDefinition, true); }
                else { body.Steps.Add(new Work { At = reset, Words = "not followed: " + FirstValue.Short(reset.ToString()) }); }
                Roots.Add((name, made, body));
            }
            Marks();
            foreach (var step in Roots.SelectMany(root => root.Body.Steps))
            {
                if (step is Effect e)
                {
                    if (!of.TryGetValue(e.Field, out var list)) { of[e.Field] = list = new List<Effect>(); }
                    list.Add(e);
                    if (e.Sure && e.Doing != Doing.Part) { doubts.Remove(e.Field); }
                }
                else if (step is Work { Target: not null } w)
                {
                    foreach (var (f, where) in MayWrite(w.Target)) { if (of.ContainsKey(f)) { doubts.TryAdd(f, $"{w.Target.ContainingType.Name}.{w.Target.Name}, called at {source.At(w.At)}, may write it after that (in {where.ContainingType.Name}.{where.Name})"); } }
                }
            }
        }

        /// <summary>
        /// "if (countsOf != level) { countsOf = level; counts.Clear(); }": a class without a reset of its own that notices the new
        /// round by a mark. What it sets back there on every way is as good as reset; the mark goes with it.
        /// </summary>
        private void Marks()
        {
            foreach (var mark in facts.Fields.Values)
            {
                foreach (var r in mark.References.Where(r => !r.Dev && r.Use == Use.Write && r.Method != null && !bodies.ContainsKey(r.Method)))
                {
                    var set = r.Node.Ancestors().OfType<AssignmentExpressionSyntax>().FirstOrDefault();
                    if (set?.Parent is not ExpressionStatementSyntax { Parent: BlockSyntax block } statement || !IsRound(set.Right) || CodeOf(r.Method) is not SyntaxNode code) { continue; }
                    // The mark is asked in the same method: "mark != level", "ReferenceEquals(level, mark)".
                    if (!mark.References.Any(o => o.Use == Use.Read && code.Span.Contains(o.Node.Span) && o.Node.SyntaxTree == code.SyntaxTree)) { continue; }
                    var body = new Body();
                    var statements = block.Parent is IfStatementSyntax ? block.Statements.ToList() : block.Statements.Where(s => s.SpanStart >= statement.SpanStart).ToList();
                    bool sure = true;
                    foreach (var s in statements) { sure = Walk(s, sure, body, source.Model(block.SyntaxTree)); }
                    string where = $"{r.Method.ContainingType.Name}.{r.Method.Name}, {source.At(set)}";
                    late.TryAdd(mark, where);
                    foreach (var e in body.Effects.Where(e => e.Sure && e.Doing == Doing.First)) { late.TryAdd(e.Field, where); }
                }
            }
        }

        /// <summary>Level.Loaded, WorldState.RoundStart, the game session, or a local holding one: another one each round.</summary>
        private bool IsRound(ExpressionSyntax value)
        {
            var name = value is MemberAccessExpressionSyntax m ? m.Name : value as SimpleNameSyntax;
            var symbol = name == null ? null : source.Model(value.SyntaxTree).GetSymbolInfo(name).Symbol;
            if (symbol is ILocalSymbol local && local.DeclaringSyntaxReferences[0].GetSyntax() is VariableDeclaratorSyntax { Initializer: not null } v) { return IsRound(v.Initializer.Value); }
            return symbol?.ContainingType?.Name + "." + symbol?.Name is "Level.Loaded" or "WorldState.RoundStart" or "GameMain.GameSession";
        }

        private readonly Dictionary<Field, string> late = new Dictionary<Field, string>();

        /// <summary>Where the class itself notices the new round and sets the field back; null: nowhere.</summary>
        public string LateAt(Field field) => late.TryGetValue(field, out var where) ? where : null;

        /// <summary>What may still write the field after its last setting, in words; null: nothing found.</summary>
        public string Doubt(Field field) => doubts.TryGetValue(field, out var words) ? words : null;

        /// <summary>The modules with a reset, as ModuleList names them; any other after them.</summary>
        private IEnumerable<BaseObjectCreationExpressionSyntax> Ordered()
        {
            var order = new Dictionary<ISymbol, int>(SymbolEqualityComparer.Default);
            var list = source.Types().FirstOrDefault(t => t.Name == "ModuleList");
            foreach (var call in list?.DeclaringSyntaxReferences.SelectMany(r => r.GetSyntax().DescendantNodes().OfType<InvocationExpressionSyntax>()) ?? Enumerable.Empty<InvocationExpressionSyntax>())
            {
                if (source.Model(call.SyntaxTree).GetSymbolInfo(call).Symbol is IMethodSymbol { Name: "Register" } register) { order.TryAdd(register.OriginalDefinition, order.Count); }
            }
            return facts.Modules.Select(m => (m, By: Facts.MethodOf(source.Model(m.SyntaxTree), m))).Where(m => m.By != null)
                .OrderBy(m => order.TryGetValue(m.By, out int at) ? at : int.MaxValue).Select(m => m.m);
        }

        /// <summary>Everything the resets do to the field, in order.</summary>
        public IReadOnlyList<Effect> Of(Field field) => of.TryGetValue(field, out var list) ? list : Array.Empty<Effect>();

        /// <summary>
        /// How the field stands after all of it, and what decided that. Once a reset has surely set a field, what the resets do to
        /// it later is work of theirs that stays and finds the same value in a new object: First or Set is final.
        /// </summary>
        public (After After, Effect By) Final(Field field)
        {
            Effect by = null, set = null;
            var places = new HashSet<int>();
            foreach (var e in Of(field))
            {
                if (e.Sure && e.Doing == Doing.First) { return (After.First, e); }
                if (e.Sure && e.Doing == Doing.Set && e.Assigned) { set = e; }
                if (e.Sure && e.Place >= 0 && places.Add(e.Place) && first.Length(field) == places.Count) { return (After.First, e); }
                by = e;
            }
            if (set != null) { return (After.Set, set); }
            return late.ContainsKey(field) ? (After.Late, null) : (by == null ? After.Untouched : After.Sometimes, by);
        }

        /// <summary>What the resets do to the field after they set it back (a file read into it again), in words; null: nothing.</summary>
        public string Then(Field field)
        {
            var (after, by) = Final(field);
            var later = after is After.First or After.Set ? Of(field).SkipWhile(e => e != by).Skip(1).Where(e => e.Doing != Doing.First).Select(e => $"{e.Words} ({source.At(e.At)})").Distinct().Take(2).ToList() : null;
            return later is { Count: > 0 } ? string.Join("; ", later) : null;
        }

        /// <summary>
        /// What must be decided by a person (rounds.txt): the round doesn't surely start the field anew, so a new object each
        /// round could be a change.
        /// </summary>
        public bool Open(Field field) => Final(field).After is After.Untouched or After.Sometimes;

        // ---- one method ----

        private Body BodyOf(IMethodSymbol method)
        {
            if (bodies.TryGetValue(method, out var known)) { return known; }
            var body = new Body();
            var code = CodeOf(method);
            if (code == null || !open.Add(method)) { return body; }
            Walk(code, true, body, source.Model(code.SyntaxTree));
            open.Remove(method);
            return bodies[method] = body;
        }

        /// <summary>The method's block or expression, null when it has none in the mod.</summary>
        internal static SyntaxNode CodeOf(IMethodSymbol method) => method.DeclaringSyntaxReferences.Select(r => r.GetSyntax() switch
        {
            BaseMethodDeclarationSyntax m => (SyntaxNode)m.Body ?? m.ExpressionBody?.Expression,
            AccessorDeclarationSyntax a => (SyntaxNode)a.Body ?? a.ExpressionBody?.Expression,
            _ => null,
        }).FirstOrDefault(c => c != null);

        private void Add(Body to, IMethodSymbol method, bool sure)
        {
            var from = BodyOf(method);
            foreach (var step in from.Steps) { to.Steps.Add(step is Effect e ? e.With(sure) : step); }
        }

        /// <summary>A block, a statement or an expression; false when the code after it may not run (a return on some way).</summary>
        private bool Walk(SyntaxNode node, bool sure, Body body, SemanticModel model)
        {
            switch (node)
            {
                case null or LocalFunctionStatementSyntax: return sure;
                case BlockSyntax block:
                    foreach (var s in block.Statements) { sure = Walk(s, sure, body, model); }
                    return sure;
                case IfStatementSyntax i:
                    Walk(i.Condition, sure, body, model);
                    var then = new Body();
                    Walk(i.Statement, true, then, model);
                    var other = new Body();
                    Walk(i.Else?.Statement, true, other, model);
                    foreach (var step in then.Steps) { body.Steps.Add(step is Effect e ? e.With(sure && (Both(e, other) || Guards(i.Condition, e))) : step); }
                    foreach (var step in other.Steps) { body.Steps.Add(step is Effect e ? e.With(sure && Both(e, then)) : step); }
                    return sure && !Leaves(i);
                case ForStatementSyntax f:
                    if (Whole(f, sure, body, model)) { return sure; }
                    foreach (var v in f.Declaration?.Variables ?? default) { Walk(v.Initializer?.Value, sure, body, model); }
                    Walk(f.Condition, sure, body, model);
                    Walk(f.Statement, false, body, model);
                    return sure && !Leaves(f.Statement);
                case ForEachStatementSyntax { Expression: ImplicitArrayCreationExpressionSyntax { Initializer: { Expressions: var lists } } } each when Emptying(each) && lists.All(x => uses.ContainsKey(x is MemberAccessExpressionSyntax m ? m.Name : x)):
                    // foreach (var set in new[] { sent, held }) { set.Clear(); }
                    foreach (var x in lists)
                    {
                        var f = uses[x is MemberAccessExpressionSyntax m ? m.Name : x].Field;
                        body.Steps.Add(new Effect { Field = f, Sure = sure, At = x, Doing = first.StartsEmpty(f) ? Doing.First : Doing.Set, Words = $"emptied (first value: {FirstValue.Words(f)})" });
                    }
                    return sure;
                case ForEachStatementSyntax each when Emptying(each) && uses.TryGetValue(each.Expression is MemberAccessExpressionSyntax of ? of.Name : each.Expression, out var lists) && lists.Field.Type is IArrayTypeSymbol:
                    // foreach (var keys in openKeys) { keys.Clear(); }: an array of lists, each emptied.
                    body.Steps.Add(new Effect { Field = lists.Field, Sure = sure, At = each, Doing = !Regrown(lists.Field) && first.StartsWithEmpties(lists.Field) ? Doing.First : Doing.Set, Words = $"each emptied (first value: {FirstValue.Words(lists.Field)})" });
                    return sure;
                case CommonForEachStatementSyntax f:
                    Walk(f.Expression, sure, body, model);
                    Walk(f.Statement, false, body, model);
                    return sure && !Leaves(f.Statement);
                case WhileStatementSyntax or DoStatementSyntax or SwitchStatementSyntax or SwitchSectionSyntax:
                    foreach (var child in node.ChildNodes()) { Walk(child, false, body, model); }
                    return sure && !Leaves(node);
                case TryStatementSyntax t:
                    bool after = Walk(t.Block, sure, body, model);
                    foreach (var c in t.Catches) { Walk(c.Block, false, body, model); }
                    Walk(t.Finally?.Block, after, body, model);
                    return after;
                case ReturnStatementSyntax or ThrowStatementSyntax:
                    foreach (var child in node.ChildNodes()) { Walk(child, sure, body, model); }
                    return false;
                case StatementSyntax:
                    foreach (var child in node.ChildNodes()) { sure = Walk(child, sure, body, model); }
                    return sure;
                default:
                    Expression(node, sure, body, model);
                    return sure;
            }
        }

        /// <summary>The other branch of an if does the same to the field.</summary>
        private static bool Both(Effect e, Body other) => e.Doing != Doing.Part && other.Effects.Any(o => o.Sure && o.Field == e.Field && o.Doing == e.Doing);

        /// <summary>A way out of the method (not of a lambda in it).</summary>
        private static bool Leaves(SyntaxNode node) =>
            node.DescendantNodesAndSelf(n => n is not (AnonymousFunctionExpressionSyntax or LocalFunctionStatementSyntax)).Any(n => n is ReturnStatementSyntax or ThrowStatementSyntax);

        /// <summary>"if (x != null) { x = null; }": the condition only asks whether the field has its first value already.</summary>
        private bool Guards(ExpressionSyntax condition, Effect e)
        {
            if (e.Doing != Doing.First) { return false; }
            while (condition is ParenthesizedExpressionSyntax p) { condition = p.Expression; }
            bool Asks(ExpressionSyntax x) => uses.TryGetValue(x is MemberAccessExpressionSyntax m ? m.Name : x, out var u) && u.Field == e.Field;
            switch (condition)
            {
                case BinaryExpressionSyntax { Left: MemberAccessExpressionSyntax { Name: { Identifier: { ValueText: "Count" or "Length" } } } count, Right: LiteralExpressionSyntax { Token: { ValueText: "0" } } } b when b.IsKind(SyntaxKind.GreaterThanExpression) || b.IsKind(SyntaxKind.NotEqualsExpression): return Asks(count.Expression);
                case BinaryExpressionSyntax b when b.IsKind(SyntaxKind.NotEqualsExpression): return Asks(b.Left) && first.Is(e.Field, b.Right);
                case IsPatternExpressionSyntax { Pattern: UnaryPatternSyntax { Pattern: ConstantPatternSyntax c } } n: return Asks(n.Expression) && first.Is(e.Field, c.Expression);
                case IsPatternExpressionSyntax { Pattern: DeclarationPatternSyntax } n: return Asks(n.Expression) && e.Field.Initializer == null;
                case PrefixUnaryExpressionSyntax { Operand: InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Name: { Identifier: { ValueText: "IsNaN" } } } } ask }: return Asks(ask.ArgumentList.Arguments[0].Expression) && e.Field.Initializer?.ToString() is "double.NaN" or "float.NaN";
                case SimpleNameSyntax or MemberAccessExpressionSyntax: return Asks(condition) && e.Field.Initializer == null;
            }
            return false;
        }

        private static bool Emptying(ForEachStatementSyntax each)
        {
            var only = each.Statement is BlockSyntax { Statements: { Count: 1 } } b ? b.Statements[0] : each.Statement;
            return only.ToString() == each.Identifier.ValueText + ".Clear();";
        }

        /// <summary>for (int i = 0; i &lt; x.Length; i++) { x[i] = v; }.</summary>
        private bool Whole(ForStatementSyntax f, bool sure, Body body, SemanticModel model)
        {
            if (f.Declaration?.Variables.Count != 1 || f.Declaration.Variables[0].Initializer?.Value.ToString() != "0" || f.Condition is not BinaryExpressionSyntax { RawKind: (int)SyntaxKind.LessThanExpression } end) { return false; }
            string i = f.Declaration.Variables[0].Identifier.ValueText;
            var found = new List<Effect>();
            foreach (var s in f.Statement is BlockSyntax b ? b.Statements.ToList() : new List<StatementSyntax> { f.Statement })
            {
                if (s is not ExpressionStatementSyntax { Expression: AssignmentExpressionSyntax { RawKind: (int)SyntaxKind.SimpleAssignmentExpression, Left: ElementAccessExpressionSyntax { Expression: SimpleNameSyntax name } place } set }) { return false; }
                if (place.ArgumentList.Arguments.Count != 1 || place.ArgumentList.Arguments[0].ToString() != i || !uses.TryGetValue(name, out var use) || use.Field.Type is not IArrayTypeSymbol) { return false; }
                bool all = IsLength(end.Right, name, use.Field, model);
                found.Add(new Effect { Field = use.Field, At = set, Sure = sure, Doing = all && !Regrown(use.Field) && first.StartsFilled(use.Field, set.Right) ? Doing.First : all ? Doing.Set : Doing.Part, Assigned = all, Words = $"every place = {FirstValue.Short(set.Right.ToString())}" });
            }
            body.Steps.AddRange(found);
            return found.Count > 0;
        }

        /// <summary>"x.Length", or the constant the array was made with.</summary>
        private bool IsLength(ExpressionSyntax end, SimpleNameSyntax array, Field field, SemanticModel model) =>
            end.ToString() == array + ".Length" || model.GetConstantValue(end) is { HasValue: true, Value: int n } && !Regrown(field) && first.Length(field) == n;

        /// <summary>Another array is put into the field while playing: emptied, it still has its new length.</summary>
        private static bool Regrown(Field f) => !f.Once && f.References.Any(r => !r.Dev && (r.Use & Use.Write) != 0);
    }
}
