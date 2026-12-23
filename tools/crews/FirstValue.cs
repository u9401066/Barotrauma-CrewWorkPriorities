using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace CwpCrews
{
    /// <summary>
    /// Whether what a line of a round's start puts into a field is exactly what the field had when the mod was loaded. Only what can be seen in the
    /// source counts: the same constant, the type's default, a new object made the same way, a collection that was empty at first
    /// and is emptied. "No" also means "can't be seen".
    /// </summary>
    internal sealed class FirstValue
    {
        private readonly Source source;

        public FirstValue(Source source) { this.source = source; }

        /// <summary>"field = value" gives the field its first value.</summary>
        public bool Is(Field field, ExpressionSyntax value)
        {
            var first = field.Initializer;
            if (IsDefault(value, field.Type)) { return first == null || IsDefault(first, field.Type); }
            if (first == null) { return false; }
            if (Constant(value, field.Type, out var now) && Constant(first, field.Type, out var then)) { return Equals(now, then); }
            return Made(first, value);
        }

        /// <summary>Words for the first value, for the report.</summary>
        public static string Words(Field field) => field.Initializer == null ? "default" : Short(field.Initializer.ToString());

        public static string Short(string text)
        {
            text = string.Join(" ", text.Split(new[] { ' ', '\r', '\n', '\t' }, StringSplitOptions.RemoveEmptyEntries));
            return text.Length > 90 ? text.Substring(0, 87) + "..." : text;
        }

        /// <summary>The field's first value is a new collection with nothing in it, so emptying it gives the first value back.</summary>
        public bool StartsEmpty(Field field) => Empty(field.Initializer);

        /// <summary>The field's first value is an array of new collections with nothing in them ("{ new List&lt;int&gt;(), new List&lt;int&gt;() }").</summary>
        public bool StartsWithEmpties(Field field) => (field.Initializer switch
        {
            ArrayCreationExpressionSyntax a => a.Initializer,
            ImplicitArrayCreationExpressionSyntax i => i.Initializer,
            _ => field.Initializer as InitializerExpressionSyntax,
        })?.Expressions is { Count: > 0 } lists && lists.All(Empty);

        private bool Empty(ExpressionSyntax value)
        {
            switch (value)
            {
                case BaseObjectCreationExpressionSyntax made:
                    return (made.Initializer == null || made.Initializer.Expressions.Count == 0) &&
                        (made.ArgumentList?.Arguments.All(a => IsSizeOrComparer(a.Expression)) ?? true);
                default: return false;
            }
        }

        /// <summary>The field's first value is a new array of default values.</summary>
        public bool StartsZero(Field field) => field.Type is IArrayTypeSymbol array && Entries(field.Initializer, array.ElementType) is (true, _);

        /// <summary>The field's first value is a new array with <paramref name="value"/> in every place.</summary>
        public bool StartsFilled(Field field, ExpressionSyntax value)
        {
            if (field.Type is not IArrayTypeSymbol array) { return false; }
            var (known, entries) = Entries(field.Initializer, array.ElementType);
            if (!known) { return entries != null && entries.All(e => Same(e, value, array.ElementType)); }
            return IsDefault(value, array.ElementType);
        }

        /// <summary>How many places the array has that the field is first given (-1: not seen).</summary>
        public int Length(Field field)
        {
            switch (field.Initializer)
            {
                case ArrayCreationExpressionSyntax { Initializer: null, Type: { RankSpecifiers: { Count: 1 } ranks } } made when ranks[0].Sizes.Count == 1:
                    return source.Model(made.SyntaxTree).GetConstantValue(ranks[0].Sizes[0]) is { HasValue: true, Value: int n } ? n : -1;
                case ArrayCreationExpressionSyntax { Initializer: { } list }: return list.Expressions.Count;
                case ImplicitArrayCreationExpressionSyntax i: return i.Initializer.Expressions.Count;
                case InitializerExpressionSyntax i: return i.Expressions.Count;
                default: return -1;
            }
        }

        /// <summary>(true, …): every entry the default; (false, list): these; (false, null): not known.</summary>
        private (bool, List<ExpressionSyntax>) Entries(ExpressionSyntax made, ITypeSymbol element)
        {
            InitializerExpressionSyntax list = null;
            switch (made)
            {
                case ArrayCreationExpressionSyntax a when a.Initializer == null: return (a.Type.RankSpecifiers[0].Sizes.All(s => s is not OmittedArraySizeExpressionSyntax) && a.Type.RankSpecifiers.Count == 1, null);
                case ArrayCreationExpressionSyntax a: list = a.Initializer; break;
                case ImplicitArrayCreationExpressionSyntax i: list = i.Initializer; break;
                case InitializerExpressionSyntax i: list = i; break;
                // Enumerable.Repeat(v, n).ToArray()
                case InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Name: { Identifier: { ValueText: "ToArray" } }, Expression: InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Name: { Identifier: { ValueText: "Repeat" } } } } repeat } }:
                    return (false, new List<ExpressionSyntax> { repeat.ArgumentList.Arguments[0].Expression });
            }
            if (list == null) { return (false, null); }
            return list.Expressions.All(e => IsDefault(e, element)) ? (true, null) : (false, list.Expressions.ToList());
        }

        private bool Same(ExpressionSyntax a, ExpressionSyntax b, ITypeSymbol type) =>
            IsDefault(a, type) && IsDefault(b, type) || Constant(a, type, out var x) && Constant(b, type, out var y) && Equals(x, y) || Made(a, b);

        private bool IsSizeOrComparer(ExpressionSyntax argument)
        {
            var type = source.Model(argument.SyntaxTree).GetTypeInfo(argument).Type;
            return type != null && (type.SpecialType == SpecialType.System_Int32 || type.Name.Contains("Comparer") || type.AllInterfaces.Any(i => i.Name is "IEqualityComparer" or "IComparer"));
        }

        public bool IsDefault(ExpressionSyntax value, ITypeSymbol type)
        {
            switch (value)
            {
                case ParenthesizedExpressionSyntax p: return IsDefault(p.Expression, type);
                case LiteralExpressionSyntax l when l.IsKind(SyntaxKind.DefaultLiteralExpression) || l.IsKind(SyntaxKind.NullLiteralExpression): return true;
                case DefaultExpressionSyntax: return true;
                case CastExpressionSyntax c when type.IsReferenceType: return IsDefault(c.Expression, type);
                case TupleExpressionSyntax t when type is INamedTypeSymbol { IsTupleType: true } tuple:
                    return t.Arguments.Count == tuple.TupleElements.Length && t.Arguments.Zip(tuple.TupleElements, (a, e) => IsDefault(a.Expression, e.Type)).All(x => x);
                case BaseObjectCreationExpressionSyntax o when type.IsValueType:
                    return (o.ArgumentList == null || o.ArgumentList.Arguments.Count == 0) && o.Initializer == null && type is INamedTypeSymbol s && s.InstanceConstructors.All(c => c.Parameters.Length > 0 || c.IsImplicitlyDeclared);
                // The game's names for the default of a struct.
                case MemberAccessExpressionSyntax { Name: { Identifier: { ValueText: "Zero" } } } z when type.Name is "Vector2" or "Vector3" or "Point" or "TimeSpan": return true;
                case MemberAccessExpressionSyntax { Name: { Identifier: { ValueText: "Empty" } } } i when type.Name == "Identifier": return true;
            }
            // A nullable's null is not its value's 0.
            if (type is INamedTypeSymbol { OriginalDefinition: { SpecialType: SpecialType.System_Nullable_T } }) { return false; }
            return type.IsValueType && Constant(value, type, out var constant) && IsZero(constant);
        }

        private static bool IsZero(object constant) => constant switch
        {
            bool b => !b,
            double d => BitConverter.DoubleToInt64Bits(d) == 0,
            float f => BitConverter.SingleToInt32Bits(f) == 0,
            decimal m => m == 0,
            _ => false,
        };

        /// <summary>The constant as the field's type holds it: 0, 0.0 and 0f are one double.</summary>
        private bool Constant(ExpressionSyntax value, ITypeSymbol type, out object constant)
        {
            constant = null;
            var known = source.Model(value.SyntaxTree).GetConstantValue(value);
            if (!known.HasValue || known.Value == null) { return false; }
            if (type is INamedTypeSymbol { OriginalDefinition: { SpecialType: SpecialType.System_Nullable_T } } nullable) { type = nullable.TypeArguments[0]; }
            constant = known.Value switch
            {
                string or bool => known.Value,
                char c => (decimal)c,
                double d when type.SpecialType == SpecialType.System_Single => (float)d,
                double or float when type.SpecialType == SpecialType.System_Double => System.Convert.ToDouble(known.Value, CultureInfo.InvariantCulture),
                double or float => known.Value,
                IConvertible n when type.SpecialType == SpecialType.System_Double => n.ToDouble(CultureInfo.InvariantCulture),
                IConvertible n when type.SpecialType == SpecialType.System_Single => n.ToSingle(CultureInfo.InvariantCulture),
                IConvertible n => n.ToDecimal(CultureInfo.InvariantCulture),
                _ => known.Value,
            };
            return true;
        }

        /// <summary>
        /// Both make a new object the same way: the same type, the same words, and every name in them something that never changes.
        /// </summary>
        private bool Made(ExpressionSyntax first, ExpressionSyntax value)
        {
            var a = source.Model(first.SyntaxTree).GetTypeInfo(first);
            var b = source.Model(value.SyntaxTree).GetTypeInfo(value);
            if (!SymbolEqualityComparer.Default.Equals(a.Type, b.Type)) { return false; }
            if (first is BaseObjectCreationExpressionSyntax x && value is BaseObjectCreationExpressionSyntax y)
            {
                // "new List<Job>()" and "new()".
                return Words(x.ArgumentList) == Words(y.ArgumentList) && Words(x.Initializer) == Words(y.Initializer) && Steady(x) && Steady(y);
            }
            // The one empty array of a type.
            if (EmptyArray(first) && EmptyArray(value)) { return true; }
            return first.NormalizeWhitespace().ToString() == value.NormalizeWhitespace().ToString() && Steady(first) && Steady(value);

            static string Words(SyntaxNode node) => node == null || node is ArgumentListSyntax { Arguments: { Count: 0 } } ? "" : node.NormalizeWhitespace().ToString();
        }

        private static bool EmptyArray(ExpressionSyntax e) => e is InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Name: { Identifier: { ValueText: "Empty" } } } array } && Facts.IsArrayClass(array.Expression);

        /// <summary>Every name in it is a type, a constant, or a readonly static value; no call, no field that changes.</summary>
        private bool Steady(ExpressionSyntax made)
        {
            var model = source.Model(made.SyntaxTree);
            foreach (var name in made.DescendantNodesAndSelf().OfType<SimpleNameSyntax>())
            {
                switch (model.GetSymbolInfo(name).Symbol)
                {
                    case ITypeSymbol or INamespaceSymbol: break;
                    case IFieldSymbol f when f.IsConst || f.IsReadOnly && f.IsStatic: break;
                    case IFieldSymbol or IPropertySymbol when name.Parent is AssignmentExpressionSyntax a && a.Left == name && a.Parent is InitializerExpressionSyntax: break;
                    default: return false;
                }
            }
            return true;
        }
    }
}
