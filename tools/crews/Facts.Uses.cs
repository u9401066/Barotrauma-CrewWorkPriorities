using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using System.Collections.Generic;
using System.Linq;

namespace CwpCrews
{
    /// <summary>What one place in the code does to the field it names.</summary>
    internal sealed partial class Facts
    {
        private static readonly HashSet<string> KeyCalls = new HashSet<string> { "TryGetValue", "ContainsKey", "Contains", "GetValueOrDefault", "GetOrCreateValue", "GetValue", "TryAdd", "AddOrUpdate" };
        private static readonly HashSet<string> KeyChanges = new HashSet<string> { "Add", "Remove", "TryAdd", "GetOrCreateValue", "GetValue", "AddOrUpdate", "UnionWith", "ExceptWith" };
        private static readonly HashSet<string> ListChanges = new HashSet<string> { "Add", "AddRange", "Insert", "Remove", "RemoveAt", "RemoveAll", "RemoveRange", "RemoveWhere", "Sort", "Reverse", "Enqueue", "Dequeue", "Push", "Pop", "Clear", "UnionWith", "ExceptWith", "IntersectWith", "Append", "AppendLine", "Set", "SetAll", "TrimExcess", "Fill" };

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
                // "ref var box = ref boxes[i]": what is done through the reference isn't followed.
                case RefExpressionSyntax: return Use.Ref | Use.Write | Use.Read;
                case ArgumentSyntax { Parent: TupleExpressionSyntax { Parent: AssignmentExpressionSyntax t } tuple } when t.Left == tuple: return Use.Write;
                case ElementAccessExpressionSyntax e when e.Expression == at:
                    bool set = e.Parent is AssignmentExpressionSyntax ea && ea.Left == e || e.Parent is PostfixUnaryExpressionSyntax || e.Parent is PrefixUnaryExpressionSyntax || e.Parent is RefExpressionSyntax || e.Parent is ArgumentSyntax { RefKindKeyword: { RawKind: not 0 } };
                    // A struct or an object in the array changed in place.
                    bool deep = e.Parent is MemberAccessExpressionSyntax em && em.Parent is AssignmentExpressionSyntax da && da.Left == em;
                    // kinds[k].Add(x), kinds[k][i] = x: the list in it changed in place.
                    bool inner = IsCollection(InIt(field.Type)) && (e.Parent is MemberAccessExpressionSyntax { Parent: InvocationExpressionSyntax } im && InIt(field.Type) is not IArrayTypeSymbol && Alters(im.Name.Identifier.ValueText) ||
                        e.Parent is ElementAccessExpressionSyntax ie && (ie.Parent is AssignmentExpressionSyntax ia && ia.Left == ie || ie.Parent is PostfixUnaryExpressionSyntax or PrefixUnaryExpressionSyntax { RawKind: (int)SyntaxKind.PreIncrementExpression or (int)SyntaxKind.PreDecrementExpression }));
                    return Use.ByKey | (set || inner || (deep && field.Type is IArrayTypeSymbol) ? Use.Mutate : Use.Read);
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

        /// <summary>A call that changes the collection it is made on.</summary>
        internal static bool Alters(string member) => ListChanges.Contains(member) || KeyChanges.Contains(member);

        /// <summary>What stands in an array, a list, or a table under a key (null: nothing of the kind).</summary>
        private static ITypeSymbol InIt(ITypeSymbol type) => type is IArrayTypeSymbol array ? array.ElementType : (type as INamedTypeSymbol)?.TypeArguments.LastOrDefault();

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
