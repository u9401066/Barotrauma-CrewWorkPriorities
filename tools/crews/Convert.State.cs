using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace CwpCrews
{
    /// <summary>The files convert writes: Class.CrewState.cs per class, and Foundation/Crews once.</summary>
    internal static partial class Convert
    {
        private static void WriteState(string root, string module, Dictionary<Field, string> fields, Dictionary<string, int> slots, Source source)
        {
            // Beside the class's own files (or where it stands already).
            string folder = fields.Keys.Where(f => f.State.Length > 0).Select(f => Path.GetDirectoryName(source.Path_(f.Symbol.DeclaringSyntaxReferences[0].SyntaxTree))).FirstOrDefault() ??
                fields.Keys.GroupBy(f => Path.GetDirectoryName(f.File)).OrderByDescending(g => g.Count()).ThenBy(g => g.Key, StringComparer.Ordinal).First().Key;
            var usings = new SortedSet<string>(StringComparer.Ordinal);
            var text = new StringBuilder();
            foreach (var tree in fields.Keys.Select(f => f.Seen.DeclaringSyntaxReferences[0].SyntaxTree).Distinct())
            {
                foreach (var u in tree.GetRoot().DescendantNodes(n => n is CompilationUnitSyntax or BaseNamespaceDeclarationSyntax).OfType<UsingDirectiveSyntax>()) { usings.Add(u.WithoutTrivia().ToString()); }
            }
            foreach (var u in usings.OrderBy(u => u.Contains("=")).ThenBy(u => u.TrimEnd(';'), StringComparer.Ordinal)) { text.Append(u).Append('\n'); }
            text.Append("\nnamespace CrewWorkPriorities\n{\n");
            Type(fields.Keys.First().Outer, 1, true);
            text.Append("}\n");
            Write(Path.Combine(root, folder, module + ".CrewState.cs"), text.ToString());

            void Type(INamedTypeSymbol type, int depth, bool top)
            {
                string pad = new string(' ', depth * 4);
                var own = fields.Keys.Where(f => SymbolEqualityComparer.Default.Equals(f.Holder, type)).OrderBy(f => f.File, StringComparer.Ordinal).ThenBy(f => f.Seen.Locations[0].SourceSpan.Start).ToList();
                var inner = fields.Keys.Select(f => Within(f.Holder, type)).Where(t => t != null).Distinct<INamedTypeSymbol>(SymbolEqualityComparer.Default).OrderBy(t => t.Name, StringComparer.Ordinal).ToList();
                if (top) { text.Append($"{pad}/// <summary>What <see cref=\"{type.Name}\"/> keeps for one crew (written by inspect.ps1 crews convert; the fields are described where they were declared).</summary>\n"); }
                if (type.DeclaringSyntaxReferences.Select(r => Tag(r.GetSyntax())).FirstOrDefault(t => t != null) is string tag) { text.Append($"{pad}{tag}\n"); }
                string access = type.DeclaredAccessibility switch { Accessibility.Public => "public", Accessibility.Private => "private", _ => "internal" };
                text.Append($"{pad}{access} {(type.IsStatic ? "static " : type.IsSealed ? "sealed " : "")}partial class {type.Name}\n{pad}{{\n");
                bool first = true;
                foreach (string state in new[] { "CrewState", "SessionState" })
                {
                    var kept = own.Where(f => fields[f] == state).ToList();
                    if (kept.Count == 0) { continue; }
                    if (!first) { text.Append('\n'); }
                    first = false;
                    Object(type, state, kept, pad + "    ");
                }
                foreach (var t in inner)
                {
                    if (!first) { text.Append('\n'); }
                    first = false;
                    Type(t, depth + 1, false);
                }
                text.Append($"{pad}}}\n");
            }

            void Object(INamedTypeSymbol type, string state, List<Field> kept, string pad)
            {
                string key = $"{Source.Chain(type)}.{state}";
                if (!slots.TryGetValue(key, out int slot)) { slots[key] = slot = slots.Count == 0 ? 0 : slots.Values.Max() + 1; }
                bool session = state == "SessionState";
                text.Append(session ? $"{pad}/// <summary>What the crew the mod acts for now keeps from round to round (<see cref=\"Crews\"/>).</summary>\n"
                    : $"{pad}/// <summary>The state of the crew the mod acts for now (<see cref=\"Crews\"/>).</summary>\n");
                text.Append($"{pad}private static {state} {Way(state)} => System.Runtime.CompilerServices.Unsafe.As<{state}>(Crews.Now[{state}.Slot]);\n\n");
                text.Append(session ? $"{pad}/// <summary>One crew's, from load to unload.</summary>\n" : $"{pad}/// <summary>One crew's, for a round.</summary>\n");
                text.Append($"{pad}private sealed class {state} : ModuleState\n{pad}{{\n{pad}    public const int Slot = {slot};\n");
                string under = null;
                foreach (var f in kept)
                {
                    var where = (f.State.Length > 0 ? f.Symbol : f.Seen).DeclaringSyntaxReferences[0].GetSyntax();
                    string t = where is VariableDeclaratorSyntax v ? ((VariableDeclarationSyntax)v.Parent).Type.ToString() : ((PropertyDeclarationSyntax)where).Type.ToString();
                    bool once = f.State.Length > 0 ? f.Symbol.IsReadOnly : f.Symbol.IsReadOnly && f.Symbol.AssociatedSymbol == null;
                    string name = where is VariableDeclaratorSyntax d ? d.Identifier.Text : ((PropertyDeclarationSyntax)where).Identifier.Text;
                    // Declared for the server or the client only: here too.
                    string only = Under(where);
                    if (only != under) { if (under != null) { text.Append("#endif\n"); } if (only != null) { text.Append($"#if {only}\n"); } under = only; }
                    text.Append($"{pad}    public {(once ? "readonly " : "")}{t} {name}{(f.Initializer != null ? " = " + f.Initializer.ToString().Replace("\r\n", "\n") : "")};{(Tag(where.AncestorsAndSelf().OfType<MemberDeclarationSyntax>().First()) is string because ? " " + because : "")}\n");
                }
                if (under != null) { text.Append("#endif\n"); }
                text.Append($"{pad}}}\n");
            }
        }

        /// <summary>The reason a lint rule accepts the line ("// R36 kept doorboard 2.23"), right before or after a declaration: it goes with it. Null: none.</summary>
        private static string Tag(SyntaxNode declared) => declared.GetLeadingTrivia().Reverse().TakeWhile(t => t.IsKind(SyntaxKind.WhitespaceTrivia) || t.IsKind(SyntaxKind.EndOfLineTrivia) || t.IsKind(SyntaxKind.SingleLineCommentTrivia))
            .Concat(declared.GetTrailingTrivia()).Where(t => t.IsKind(SyntaxKind.SingleLineCommentTrivia)).Select(t => t.ToString().Trim()).FirstOrDefault(t => System.Text.RegularExpressions.Regex.IsMatch(t, @"^// (R|V)\d+ "));

        /// <summary>The #if a declaration stands under (null: none; an #else isn't followed).</summary>
        private static string Under(SyntaxNode node)
        {
            var open = new Stack<string>();
            foreach (var trivia in node.SyntaxTree.GetRoot().DescendantTrivia().TakeWhile(t => t.SpanStart < node.SpanStart))
            {
                if (trivia.GetStructure() is IfDirectiveTriviaSyntax i) { open.Push(i.Condition.ToString()); }
                else if (trivia.IsKind(SyntaxKind.EndIfDirectiveTrivia)) { open.Pop(); }
            }
            return open.Count == 0 ? null : string.Join(" && ", open.Reverse());
        }

        /// <summary>The class nested directly in <paramref name="around"/> on the way to <paramref name="type"/>; null: not inside it.</summary>
        private static INamedTypeSymbol Within(INamedTypeSymbol type, INamedTypeSymbol around)
        {
            for (var t = type; t?.ContainingType != null; t = t.ContainingType) { if (SymbolEqualityComparer.Default.Equals(t.ContainingType, around)) { return t; } }
            return null;
        }

        /// <summary>Written once; from then on it is source like any other.</summary>
        private static void WriteCrews(string root)
        {
            string folder = Path.Combine(root, "Foundation", "Crews");
            if (!File.Exists(Path.Combine(folder, "Crews.cs"))) { Write(Path.Combine(folder, "Crews.cs"), CrewsSource); }
            if (!File.Exists(Path.Combine(folder, "ModuleState.cs"))) { Write(Path.Combine(folder, "ModuleState.cs"), StateSource); }
        }

        private const string StateSource = @"namespace CrewWorkPriorities
{
    /// <summary>
    /// What one class keeps for one crew: a nested CrewState (new each round) or SessionState (from load to unload) with a Slot
    /// of its own in <see cref=""Crews.Now""/>. Written by tools/crews (inspect.ps1 crews convert), which adds new fields too.
    /// </summary>
    internal abstract class ModuleState
    {
    }
}
";

        private const string CrewsSource = @"using System;
using System.Collections.Generic;
using System.Reflection;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The crews' states: an object per class and crew, found by the class's slot. <see cref=""Now""/> is the crew the mod acts
    /// for. With one crew it is set once and never changes, so every module works as it did with static fields.
    /// The slots are looked at once, here: two classes with the same slot, or a state that can't be made, stop the mod from
    /// loading, so the unchecked cast in each class's Mine and Lasting is never wrong.
    /// </summary>
    internal static class Crews
    {
        private static readonly Type[] kinds = Find();

        /// <summary>The states of the crew the mod acts for.</summary>
        internal static ModuleState[] Now = Make();

        /// <summary>A new crew's states, all as at the start of the first round.</summary>
        internal static ModuleState[] Make()
        {
            var made = new ModuleState[kinds.Length];
            for (int i = 0; i < kinds.Length; i++) { if (kinds[i] != null) { made[i] = (ModuleState)Activator.CreateInstance(kinds[i], nonPublic: true); } }
            return made;
        }

        private static Type[] Find()
        {
            var found = new List<Type>();
            foreach (var type in typeof(Crews).Assembly.GetTypes())
            {
                if (type.IsAbstract || !typeof(ModuleState).IsAssignableFrom(type)) { continue; }
                int slot = (int)type.GetField(""Slot"", BindingFlags.Public | BindingFlags.Static).GetRawConstantValue();
                while (found.Count <= slot) { found.Add(null); }
                if (found[slot] != null) { throw new InvalidOperationException($""[CWP] {type.FullName} and {found[slot].FullName} have the same crew slot {slot}""); }
                found[slot] = type;
            }
            return found.ToArray();
        }
    }
}
";
    }
}
