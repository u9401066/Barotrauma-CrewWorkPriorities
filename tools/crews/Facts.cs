using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CwpCrews
{
    [Flags]
    internal enum Use
    {
        Read = 1, Write = 2, Update = 4, Ref = 8,
        /// <summary>Asked or changed by its key (TryGetValue, [key], Contains, Add, Remove…).</summary>
        ByKey = 16,
        /// <summary>Its contents changed (Add, Remove, Clear, [i] = …, or handed on by ref).</summary>
        Mutate = 32,
        /// <summary>Gone through or counted: the answer depends on every entry.</summary>
        Whole = 64,
        /// <summary>Handed on as an object (argument, return, alias): what happens to it isn't followed.</summary>
        Escape = 128,
        /// <summary>Emptied.</summary>
        Clear = 256,
        /// <summary>Gone through only to throw entries out.</summary>
        Prune = 512,
    }

    internal sealed class Reference
    {
        public IMethodSymbol Method;
        public Use Use;
        public SyntaxNode Node;
        /// <summary>In the test harness, which sets what it likes: not evidence.</summary>
        public bool Dev;
    }

    internal sealed class Field
    {
        public IFieldSymbol Symbol;
        public ISymbol Seen;
        public INamedTypeSymbol Outer;
        public string File, Area;
        public int Line;
        /// <summary>What it is given where it is declared (null: nothing, so its type's default).</summary>
        public ExpressionSyntax Initializer;
        /// <summary>The CrewState or SessionState it was moved into by convert ("" while it is a static field).</summary>
        public string State = "";
        public readonly List<Reference> References = new List<Reference>();
        public string Name => Symbol.AssociatedSymbol?.Name ?? Symbol.Name;
        /// <summary>The class it is declared in (for a moved one: where its property stands).</summary>
        public INamedTypeSymbol Holder => State.Length > 0 ? Symbol.ContainingType.ContainingType : Symbol.ContainingType;
        public string Key => $"{Holder.ToDisplayString(SymbolDisplayFormat.CSharpShortErrorMessageFormat)}.{Name}";
        public ITypeSymbol Type => Symbol.Type;
        /// <summary>Set once ("readonly", "{ get; }"), before and after convert.</summary>
        public bool Once => Symbol.IsReadOnly || State.Length > 0 && Seen is IPropertySymbol { SetMethod: null, ReturnsByRef: false };
    }

    /// <summary>
    /// Every static field with every place that touches it, and the call graph between the mod's methods. A field convert has
    /// moved into a CrewState or SessionState is found through the property it left behind, so every command gives the same
    /// answer before and after a conversion.
    /// </summary>
    internal sealed class Facts
    {
        public readonly Source Source;
        public readonly Dictionary<ISymbol, Field> Fields = new Dictionary<ISymbol, Field>(SymbolEqualityComparer.Default);
        public readonly Dictionary<IMethodSymbol, HashSet<IMethodSymbol>> Calls = new Dictionary<IMethodSymbol, HashSet<IMethodSymbol>>(SymbolEqualityComparer.Default);
        /// <summary>Call sites per target (for the cost of handing a crew on).</summary>
        public readonly Dictionary<IMethodSymbol, int> CallSites = new Dictionary<IMethodSymbol, int>(SymbolEqualityComparer.Default);
        /// <summary>Method groups and lambdas' uses as delegates per target.</summary>
        public readonly Dictionary<IMethodSymbol, int> AsDelegate = new Dictionary<IMethodSymbol, int>(SymbolEqualityComparer.Default);
        /// <summary>The places that name one of the mod's own properties.</summary>
        private readonly Dictionary<IPropertySymbol, List<SyntaxNode>> asked = new Dictionary<IPropertySymbol, List<SyntaxNode>>(SymbolEqualityComparer.Default);
        public IEnumerable<SyntaxNode> UsesOf(IPropertySymbol property) => asked.TryGetValue(property.OriginalDefinition, out var list) ? list : Enumerable.Empty<SyntaxNode>();
        public readonly Dictionary<IPropertySymbol, int> PropertySites = new Dictionary<IPropertySymbol, int>(SymbolEqualityComparer.Default);
        public readonly HashSet<IMethodSymbol> Resets = new HashSet<IMethodSymbol>(SymbolEqualityComparer.Default);
        public readonly HashSet<IMethodSymbol> Loads = new HashSet<IMethodSymbol>(SymbolEqualityComparer.Default);
        public readonly HashSet<IMethodSymbol> Wires = new HashSet<IMethodSymbol>(SymbolEqualityComparer.Default);
        private static readonly HashSet<string> KeyCalls = new HashSet<string> { "TryGetValue", "ContainsKey", "Contains", "GetValueOrDefault", "GetOrCreateValue", "GetValue", "TryAdd", "AddOrUpdate" };
        private static readonly HashSet<string> KeyChanges = new HashSet<string> { "Add", "Remove", "TryAdd", "GetOrCreateValue", "GetValue", "AddOrUpdate", "UnionWith", "ExceptWith" };
        private static readonly HashSet<string> ListChanges = new HashSet<string> { "Add", "AddRange", "Insert", "Remove", "RemoveAt", "RemoveAll", "RemoveRange", "RemoveWhere", "Sort", "Reverse", "Enqueue", "Dequeue", "Push", "Pop", "Clear", "UnionWith", "ExceptWith", "IntersectWith", "Append", "AppendLine", "Set", "SetAll", "TrimExcess", "Fill" };

        public Facts(Source source)
        {
            Source = source;
            foreach (var type in source.Types())
            {
                string state = StateName(type);
                foreach (var symbol in type.GetMembers().OfType<IFieldSymbol>())
                {
                    if (symbol.IsConst || type.TypeKind == TypeKind.Enum || symbol.IsStatic == (state != null)) { continue; }
                    ISymbol seen = state != null ? type.ContainingType.GetMembers(symbol.Name).OfType<IPropertySymbol>().FirstOrDefault() : symbol.AssociatedSymbol ?? symbol;
                    var where = seen?.DeclaringSyntaxReferences.FirstOrDefault()?.GetSyntax();
                    if (where == null) { continue; }
                    var field = new Field { Symbol = symbol, Seen = seen, Outer = Source.Outer(symbol), State = state ?? "" };
                    field.File = source.Path_(where.SyntaxTree);
                    field.Area = field.File.Split('/')[0];
                    field.Line = Source.Line(where);
                    if (state != null) { where = symbol.DeclaringSyntaxReferences[0].GetSyntax(); }
                    field.Initializer = where is VariableDeclaratorSyntax v ? v.Initializer?.Value : where is PropertyDeclarationSyntax p ? p.Initializer?.Value : null;
                    Fields[seen] = field;
                }
            }
            names = new HashSet<string>(Fields.Keys.Select(k => k.Name));
            // Each file on its own, put together in the files' order: the same answer on every run.
            foreach (var part in source.Trees.AsParallel().AsOrdered().Select(t => new Part(this, t)))
            {
                foreach (var (field, reference) in part.References) { field.References.Add(reference); }
                foreach (var (from, to) in part.Calls) { Call(from, to); }
                foreach (var m in part.Invoked) { Count(CallSites, m); }
                foreach (var m in part.Handed) { Count(AsDelegate, m); }
                foreach (var (p, at) in part.Asked)
                {
                    Count(PropertySites, p);
                    if (!asked.TryGetValue(p, out var list)) { asked[p] = list = new List<SyntaxNode>(); }
                    list.Add(at);
                }
                Resets.UnionWith(part.Resets);
                Loads.UnionWith(part.Loads);
                inResetLambda.UnionWith(part.InResetLambda);
                Modules.AddRange(part.Modules);
            }
            foreach (var type in source.Types())
            {
                foreach (var method in type.GetMembers().OfType<IMethodSymbol>())
                {
                    // Resets that no Module names (the board's RoundReset delegates, a part's own): by their name.
                    if (method.IsStatic && method.Parameters.Length == 0 && method.ReturnsVoid && (method.Name.StartsWith("Reset") || method.Name.StartsWith("NewRound") || method.Name == "RoundStarted")) { Resets.Add(method); }
                    if (method.Parameters.Any(p => p.Type.Name is "SectionReader")) { Loads.Add(method); }
                    // The settings' edit path writes them too.
                    if (method.MethodKind == MethodKind.StaticConstructor) { Wires.Add(method); }
                    if (method.Name is "Connect" or "Register" or "Use" or "Bind" or "BindSettings" or "Initialize" || type.Name is "Wiring" or "BoardKinds" or "RosterClaims" or "DomainList") { Wires.Add(method); }
                }
            }
            // "if (level is not the one I counted for) { forget; }": a round reset made in place.
            foreach (var marker in Fields.Values.Where(f => f.Type.Name is "Level" or "GameSession"))
            {
                foreach (var r in marker.References.Where(r => r.Method != null && (r.Use & Use.Write) != 0))
                {
                    foreach (var other in r.Node.Ancestors().OfType<BlockSyntax>().First().DescendantNodes().OfType<SimpleNameSyntax>()) { inResetLambda.Add(other); }
                    if (Calls.TryGetValue(r.Method, out var called)) { foreach (var m in called.Where(m => m.Name.StartsWith("Reset") || m.Name.StartsWith("Clear"))) { Resets.Add(m); } }
                }
            }
            Spread(Resets, m => m.Name.StartsWith("Reset") || m.Name.StartsWith("Clear") || m.Name.StartsWith("Forget") || m.Name.StartsWith("NewRound") || m.Name.StartsWith("RoundStart"), 6);
            Spread(Loads, m => m.Name.StartsWith("Load") || m.Name.StartsWith("Read") || m.Name.StartsWith("Parse") || m.Name.StartsWith("Apply"), 4);
        }

        /// <summary>"CrewState" or "SessionState" when convert made this class, null for any other.</summary>
        public static string StateName(INamedTypeSymbol type) =>
            type.Name is "CrewState" or "SessionState" && type.BaseType?.Name == "ModuleState" && type.ContainingType != null ? type.Name : null;

        private static void Count<T>(Dictionary<T, int> map, T one) where T : ISymbol => map[one] = map.TryGetValue(one, out int n) ? n + 1 : 1;

        /// <summary>Follows the calls out of a set: into the same class, or to a method whose name says it does the same.</summary>
        private void Spread(HashSet<IMethodSymbol> set, Func<IMethodSymbol, bool> same, int depth)
        {
            var edge = set.ToList();
            for (int d = 0; d < depth && edge.Count > 0; d++)
            {
                var next = new List<IMethodSymbol>();
                foreach (var m in edge)
                {
                    if (!Calls.TryGetValue(m, out var targets)) { continue; }
                    foreach (var t in targets) { if (same(t) && set.Add(t)) { next.Add(t); } }
                }
                edge = next;
            }
        }

        private readonly HashSet<string> names;
        private readonly HashSet<SyntaxNode> inResetLambda = new HashSet<SyntaxNode>();
        /// <summary>Every "new Module(…) { … }" of the source.</summary>
        public readonly List<BaseObjectCreationExpressionSyntax> Modules = new List<BaseObjectCreationExpressionSyntax>();

        public bool InReset(Reference r) => (r.Method != null && Resets.Contains(r.Method)) || inResetLambda.Contains(r.Node);

        private void Call(IMethodSymbol from, IMethodSymbol to)
        {
            if (from == null) { return; }
            to = to.OriginalDefinition;
            if (!Calls.TryGetValue(from, out var set)) { Calls[from] = set = new HashSet<IMethodSymbol>(SymbolEqualityComparer.Default); }
            set.Add(to);
        }

        /// <summary>What one file adds: found beside the others, added in the files' order.</summary>
        private sealed class Part
        {
            public readonly List<(Field, Reference)> References = new List<(Field, Reference)>();
            public readonly List<(IMethodSymbol, IMethodSymbol)> Calls = new List<(IMethodSymbol, IMethodSymbol)>();
            public readonly List<IMethodSymbol> Invoked = new List<IMethodSymbol>(), Handed = new List<IMethodSymbol>(), Resets = new List<IMethodSymbol>(), Loads = new List<IMethodSymbol>();
            public readonly List<(IPropertySymbol, SyntaxNode)> Asked = new List<(IPropertySymbol, SyntaxNode)>();
            public readonly List<SyntaxNode> InResetLambda = new List<SyntaxNode>();
            public readonly List<BaseObjectCreationExpressionSyntax> Modules = new List<BaseObjectCreationExpressionSyntax>();
            private readonly Source source;

            public Part(Facts facts, SyntaxTree tree)
            {
                source = facts.Source;
                var model = source.Model(tree);
                bool dev = source.Path_(tree).StartsWith("Dev/");
                foreach (var node in tree.GetRoot().DescendantNodes())
                {
                    if (node is SimpleNameSyntax name)
                    {
                        if (facts.names.Contains(name.Identifier.ValueText))
                        {
                            var symbol = model.GetSymbolInfo(name).Symbol;
                            if (symbol is IFieldSymbol or IPropertySymbol or IEventSymbol && facts.Fields.TryGetValue(symbol.OriginalDefinition, out var field) && !InNameof(name))
                            {
                                References.Add((field, new Reference { Method = MethodOf(model, name), Use = UseOf(name, field), Node = name, Dev = dev && field.Area != "Dev" }));
                                continue;
                            }
                        }
                        Method(model, name);
                    }
                    else if (node is BaseObjectCreationExpressionSyntax made)
                    {
                        if (model.GetSymbolInfo(made).Symbol is IMethodSymbol constructor && source.Ours(constructor)) { Call(MethodOf(model, node), constructor); }
                        Registered(model, made);
                    }
                }
            }

            private void Call(IMethodSymbol from, IMethodSymbol to) { if (from != null) { Calls.Add((from, to.OriginalDefinition)); } }

            private void Registered(SemanticModel model, BaseObjectCreationExpressionSyntax made)
            {
                var type = model.GetTypeInfo(made).Type;
                if (type?.Name == "Module" && made.Initializer != null)
                {
                    Modules.Add(made);
                    foreach (var a in made.Initializer.Expressions.OfType<AssignmentExpressionSyntax>().Where(a => a.Left.ToString() == "Reset"))
                    {
                        if (a.Right is LambdaExpressionSyntax lambda)
                        {
                            foreach (var call in lambda.DescendantNodes().OfType<InvocationExpressionSyntax>())
                            {
                                if (model.GetSymbolInfo(call).Symbol is IMethodSymbol m && source.Ours(m)) { Resets.Add(m.OriginalDefinition); }
                            }
                            foreach (var name in lambda.DescendantNodes().OfType<SimpleNameSyntax>()) { InResetLambda.Add(name); }
                        }
                        else
                        {
                            foreach (var name in a.Right.DescendantNodesAndSelf().OfType<SimpleNameSyntax>())
                            {
                                if (model.GetSymbolInfo(name).Symbol is IMethodSymbol m && source.Ours(m)) { Resets.Add(m.OriginalDefinition); }
                            }
                        }
                    }
                }
                if (type?.Name == "SettingsSection")
                {
                    foreach (var argument in made.ArgumentList?.Arguments ?? default)
                    {
                        foreach (var name in argument.DescendantNodes().OfType<SimpleNameSyntax>())
                        {
                            if (model.GetSymbolInfo(name) is var info && (info.Symbol ?? info.CandidateSymbols.FirstOrDefault()) is IMethodSymbol m && source.Ours(m)) { Loads.Add(m.OriginalDefinition); }
                        }
                    }
                }
            }

            private void Method(SemanticModel model, SimpleNameSyntax name)
            {
                // Only names that can be methods: bound once.
                var info = model.GetSymbolInfo(name);
                var symbol = info.Symbol ?? info.CandidateSymbols.FirstOrDefault();
                if (symbol is IPropertySymbol property && source.Ours(property))
                {
                    var from = MethodOf(model, name);
                    Asked.Add((property.OriginalDefinition, name));
                    if (property.GetMethod != null) { Call(from, property.GetMethod); }
                    if (property.SetMethod != null) { Call(from, property.SetMethod); }
                    return;
                }
                if (symbol is not IMethodSymbol method || !source.Ours(method)) { return; }
                method = (method.ReducedFrom ?? method).OriginalDefinition;
                var caller = MethodOf(model, name);
                Call(caller, method);
                SyntaxNode at = name.Parent is MemberAccessExpressionSyntax m && m.Name == name ? m : name.Parent is MemberBindingExpressionSyntax b ? b : name;
                bool invoked = at.Parent is InvocationExpressionSyntax i && i.Expression == at;
                (invoked ? Invoked : Handed).Add(method);
            }
        }

        private static bool InNameof(SyntaxNode node) =>
            node.Ancestors().OfType<InvocationExpressionSyntax>().Any(i => i.Expression is IdentifierNameSyntax { Identifier: { ValueText: "nameof" } });

        /// <summary>The method (or accessor) whose code this is; for an initializer the static constructor's stand-in: null.</summary>
        public static IMethodSymbol MethodOf(SemanticModel model, SyntaxNode node)
        {
            foreach (var a in node.Ancestors())
            {
                switch (a)
                {
                    case BaseMethodDeclarationSyntax or AccessorDeclarationSyntax: return model.GetDeclaredSymbol(a) as IMethodSymbol;
                    case PropertyDeclarationSyntax p when p.ExpressionBody != null && p.ExpressionBody.Span.Contains(node.Span): return (model.GetDeclaredSymbol(p) as IPropertySymbol)?.GetMethod;
                    case IndexerDeclarationSyntax x when x.ExpressionBody != null: return (model.GetDeclaredSymbol(x) as IPropertySymbol)?.GetMethod;
                    case BaseTypeDeclarationSyntax: return null;
                }
            }
            return null;
        }

        private static Use UseOf(SimpleNameSyntax name, Field field)
        {
            ExpressionSyntax at = name;
            while (at.Parent is MemberAccessExpressionSyntax up && up.Name == at || at.Parent is ParenthesizedExpressionSyntax || at.Parent is PostfixUnaryExpressionSyntax { RawKind: (int)SyntaxKind.SuppressNullableWarningExpression })
            {
                at = (ExpressionSyntax)at.Parent;
            }
            bool table = IsTable(field.Type);
            switch (at.Parent)
            {
                case AssignmentExpressionSyntax a when a.Left == at: return a.IsKind(SyntaxKind.SimpleAssignmentExpression) ? Use.Write : Use.Update | Use.Write | Use.Read;
                case PostfixUnaryExpressionSyntax: return Use.Update | Use.Write | Use.Read;
                case PrefixUnaryExpressionSyntax p when p.IsKind(SyntaxKind.PreIncrementExpression) || p.IsKind(SyntaxKind.PreDecrementExpression): return Use.Update | Use.Write | Use.Read;
                case ArgumentSyntax { RefKindKeyword: { RawKind: not 0 } } r when !r.RefKindKeyword.IsKind(SyntaxKind.InKeyword): return Use.Ref | Use.Write | Use.Read;
                case ArgumentSyntax { Parent: TupleExpressionSyntax { Parent: AssignmentExpressionSyntax t } tuple } when t.Left == tuple: return Use.Write;
                case ElementAccessExpressionSyntax e when e.Expression == at:
                    bool set = e.Parent is AssignmentExpressionSyntax ea && ea.Left == e || e.Parent is PostfixUnaryExpressionSyntax || e.Parent is PrefixUnaryExpressionSyntax || e.Parent is ArgumentSyntax { RefKindKeyword: { RawKind: not 0 } };
                    // A struct or an object in the array changed in place.
                    bool deep = e.Parent is MemberAccessExpressionSyntax em && em.Parent is AssignmentExpressionSyntax da && da.Left == em;
                    return Use.ByKey | (set || (deep && field.Type is IArrayTypeSymbol) ? Use.Mutate : Use.Read);
                case ForEachStatementSyntax f when f.Expression == at: return Prunes(f, name) ? Use.Prune : Use.Whole;
                case MemberAccessExpressionSyntax m when m.Expression == at: return MemberUse(m.Name.Identifier.ValueText, m, table, field, name);
                case ConditionalAccessExpressionSyntax c when c.Expression == at:
                    var binding = c.WhenNotNull.DescendantNodesAndSelf().OfType<MemberBindingExpressionSyntax>().FirstOrDefault();
                    return binding != null ? MemberUse(binding.Name.Identifier.ValueText, binding, table, field, name) : Use.Read;
            }
            // Array.Clear(x, …), Array.Fill(x, …): emptied.
            if (at.Parent is ArgumentSyntax { Parent: { Parent: InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax array } call } } given && IsArrayClass(array.Expression))
            {
                if (array.Name.Identifier.ValueText is "Clear" or "Fill" && call.ArgumentList.Arguments[0] == given) { return Use.Mutate | Use.Clear; }
                if (array.Name.Identifier.ValueText is "Sort" or "Copy" or "Resize") { return Use.Mutate; }
            }
            if (field.Type.IsValueType || field.Type.SpecialType == SpecialType.System_String || field.Type.TypeKind == TypeKind.Delegate) { return Use.Read; }
            // null tests don't hand the object on.
            if (at.Parent is BinaryExpressionSyntax or IsPatternExpressionSyntax) { return Use.Read; }
            return IsCollection(field.Type) ? Use.Escape : Use.Read;
        }

        /// <summary>"Array" or "System.Array".</summary>
        internal static bool IsArrayClass(ExpressionSyntax e) => e.ToString() is "Array" or "System.Array";

        private static Use MemberUse(string member, ExpressionSyntax access, bool table, Field field, SyntaxNode name)
        {
            if (!IsCollection(field.Type))
            {
                // x.Y = …: the object the field holds is changed in place.
                return access.Parent is AssignmentExpressionSyntax a && a.Left == access || access.Parent is PostfixUnaryExpressionSyntax ? Use.Mutate | Use.Read : Use.Read;
            }
            if (member == "Clear") { return Use.Mutate | Use.Clear; }
            if (member is "RemoveAll" or "RemoveWhere") { return Use.Mutate | Use.Prune; }
            // if (x.Count > 200) { x.Clear(); }: a cap, not an answer.
            if (member == "Count" && access.Parent is BinaryExpressionSyntax { Right: LiteralExpressionSyntax cap } && int.TryParse(cap.Token.ValueText, out int limit) && limit >= 32) { return Use.Prune; }
            if (table)
            {
                if (KeyChanges.Contains(member)) { return Use.ByKey | Use.Mutate; }
                if (KeyCalls.Contains(member)) { return Use.ByKey | Use.Read; }
                // x.Keys.Where(…).ToList().ForEach(k => x.Remove(k)): the same.
                if (access.Ancestors().OfType<InvocationExpressionSyntax>().Any(i => i.Expression is MemberAccessExpressionSyntax { Name: { Identifier: { ValueText: "ForEach" } } } && i.ArgumentList.ToString().Contains(((SimpleNameSyntax)name).Identifier.ValueText + ".Remove("))) { return Use.Prune; }
                // foreach (var dead in x.Keys.Where(…).ToList()) { x.Remove(dead); }
                var loop = access.Ancestors().OfType<ForEachStatementSyntax>().FirstOrDefault(f => f.Expression.Span.Contains(access.Span));
                if (loop != null && Prunes(loop, name)) { return Use.Prune; }
                return Use.Whole;
            }
            if (ListChanges.Contains(member)) { return Use.Mutate; }
            return Use.Whole;
        }

        /// <summary>The loop's body only throws entries of the same collection out (and frees what hung on them).</summary>
        private static bool Prunes(ForEachStatementSyntax loop, SyntaxNode name)
        {
            var body = loop.Statement is BlockSyntax b ? b.Statements.ToList() : new List<StatementSyntax> { loop.Statement };
            return body.Count <= 3 && body.Any(s => s.DescendantNodesAndSelf().OfType<InvocationExpressionSyntax>().Any(i =>
                i.Expression is MemberAccessExpressionSyntax { Name: { Identifier: { ValueText: "Remove" } } } m && m.Expression.ToString().EndsWith(((SimpleNameSyntax)name).Identifier.ValueText))) &&
                !loop.Statement.DescendantNodes().OfType<AssignmentExpressionSyntax>().Any();
        }

        public static bool IsTable(ITypeSymbol type) => type is INamedTypeSymbol n && n.TypeArguments.Length > 0 &&
            n.Name is "Dictionary" or "HashSet" or "SortedDictionary" or "SortedSet" or "ConditionalWeakTable" or "IReadOnlyDictionary" or "IDictionary" or "ConcurrentDictionary";

        public static bool IsCollection(ITypeSymbol type) => type is IArrayTypeSymbol || IsTable(type) || type is INamedTypeSymbol n &&
            (n.Name is "List" or "Queue" or "Stack" or "LinkedList" or "StringBuilder" or "BitArray" or "ImmutableArray" or "ImmutableHashSet" or "ImmutableDictionary" ||
             n.SpecialType != SpecialType.System_String && n.AllInterfaces.Any(i => i.SpecialType == SpecialType.System_Collections_IEnumerable));
    }
}
