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
        /// <summary>
        /// The class's file after this conversion: the moving fields put into their state, or taken out of the one they were in.
        /// Nothing else in it is touched. Gives back what the fields going back to static fields had there.
        /// </summary>
        private static Dictionary<Field, (string Comment, string Value, bool Once)> States(string root, INamedTypeSymbol module, Dictionary<Field, string> to, Dictionary<string, int> slots, Source source)
        {
            // Beside the class's own files (or where it stands already).
            var made = source.Types().FirstOrDefault(t => Facts.StateName(t) != null && SymbolEqualityComparer.Default.Equals(Source.Outer(t), module));
            string path = made != null ? source.Path_(made.DeclaringSyntaxReferences[0].SyntaxTree) :
                Path.Combine(to.Keys.GroupBy(f => Path.GetDirectoryName(f.File)).OrderByDescending(g => g.Count()).ThenBy(g => g.Key, StringComparer.Ordinal).First().Key, module.Name + ".CrewState.cs");
            path = Path.Combine(root, path);
            var file = new StateFile(File.Exists(path) ? File.ReadAllText(path) : null, module, Options);
            var back = new Dictionary<Field, (string, string, bool)>();
            var moved = new Dictionary<Field, string>();
            foreach (var f in to.Keys.Where(f => f.State.Length > 0))
            {
                var (comment, field, name) = file.Take(Source.Chain(f.Holder), f.State, f.Name) ?? throw new InvalidOperationException($"{f.Key} isn't found in {path}");
                bool once = field.Modifiers.Any(SyntaxKind.ReadOnlyKeyword);
                string value = name.Initializer?.Value.ToString().Replace("\r\n", "\n");
                if (to[f] == null) { back[f] = (comment, value, once); continue; }
                string after = field.GetTrailingTrivia().ToString().Trim();
                moved[f] = string.Concat(comment.Split('\n').Where(l => l.Length > 0).Select(l => "\u0001" + l + "\n")) + Member(field.Declaration.Type.ToString(), name.Identifier.Text, value, once, after);
            }
            foreach (var f in to.Keys.Where(f => f.State.Length == 0))
            {
                var where = f.Seen.DeclaringSyntaxReferences[0].GetSyntax();
                string type = where is VariableDeclaratorSyntax v ? ((VariableDeclarationSyntax)v.Parent).Type.ToString() : ((PropertyDeclarationSyntax)where).Type.ToString();
                string name = where is VariableDeclaratorSyntax d ? d.Identifier.Text : ((PropertyDeclarationSyntax)where).Identifier.Text;
                moved[f] = Member(type, name, f.Initializer?.ToString().Replace("\r\n", "\n"), f.Symbol.IsReadOnly && f.Symbol.AssociatedSymbol == null, Tag(where.AncestorsAndSelf().OfType<MemberDeclarationSyntax>().First()));
            }
            file.Using(moved.Keys.Select(f => f.Seen.DeclaringSyntaxReferences[0].SyntaxTree).Distinct().SelectMany(tree => tree.GetRoot().DescendantNodes(n => n is CompilationUnitSyntax or BaseNamespaceDeclarationSyntax).OfType<UsingDirectiveSyntax>()).Select(u => u.WithoutTrivia().ToString()));
            Holder(module);
            if (file.Tidy()) { File.Delete(path); } else { Write(path, file.Text); }
            return back;

            // A class's own fields first, in the order they are declared in, then those of the classes in it.
            void Holder(INamedTypeSymbol type)
            {
                foreach (string state in new[] { "CrewState", "SessionState" })
                {
                    var kept = moved.Keys.Where(f => to[f] == state && SymbolEqualityComparer.Default.Equals(f.Holder, type)).OrderBy(f => f.File, StringComparer.Ordinal).ThenBy(f => f.Seen.Locations[0].SourceSpan.Start).ToList();
                    if (kept.Count > 0) { file.Put(type, state, () => Slot($"{Source.Chain(type)}.{state}"), kept.Select(f => (moved[f], Under((f.State.Length > 0 ? f.Symbol : f.Seen).DeclaringSyntaxReferences[0].GetSyntax())))); }
                }
                foreach (var inner in moved.Keys.Select(f => Within(f.Holder, type)).Where(t => t != null).Distinct<INamedTypeSymbol>(SymbolEqualityComparer.Default).OrderBy(t => t.Name, StringComparer.Ordinal)) { Holder(inner); }
            }

            int Slot(string state) => slots.TryGetValue(state, out int slot) ? slot : slots[state] = slots.Count == 0 ? 0 : slots.Values.Max() + 1;
        }

        /// <summary>One field of a state; the lines after the first stay where they were written.</summary>
        private static string Member(string type, string name, string value, bool once, string after) =>
            $"public {(once ? "readonly " : "")}{type} {name}{(value == null ? "" : " = " + value.Replace("\n", "\n\u0001"))};{(string.IsNullOrEmpty(after) ? "" : " " + after)}";

        /// <summary>The reason a lint rule accepts the line ("// R36 kept doorboard 2.23"), right before or after a declaration: it goes with it. Null: none.</summary>
        internal static string Tag(SyntaxNode declared) => declared.GetLeadingTrivia().Reverse().TakeWhile(t => t.IsKind(SyntaxKind.WhitespaceTrivia) || t.IsKind(SyntaxKind.EndOfLineTrivia) || t.IsKind(SyntaxKind.SingleLineCommentTrivia))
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
