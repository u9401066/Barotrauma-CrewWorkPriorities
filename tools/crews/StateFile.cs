using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace CwpCrews
{
    /// <summary>
    /// One Class.CrewState.cs while convert changes it: fields are put in and taken out where they stand, and everything else in
    /// the file (a comment, a member or an #if somebody wrote there) stays as it is.
    /// </summary>
    internal sealed class StateFile
    {
        /// <summary>The file's text, with "\n" at the line ends.</summary>
        public string Text { get; private set; }
        private readonly CSharpParseOptions options;

        /// <param name="text">What the file holds; null: there is none yet.</param>
        /// <param name="module">The class the file is about.</param>
        public StateFile(string text, INamedTypeSymbol module, CSharpParseOptions options)
        {
            this.options = options;
            Text = text?.Replace("\r\n", "\n") ?? $"\nnamespace CrewWorkPriorities\n{{\n    /// <summary>What <see cref=\"{module.Name}\"/> keeps for one crew (written by inspect.ps1 crews convert; the fields are described where they were declared).</summary>\n{Head(module, "    ")}}}\n";
        }

        private SyntaxNode Root => CSharpSyntaxTree.ParseText(Text, options).GetRoot();

        /// <summary>"internal static partial class X { }", empty.</summary>
        private static string Head(INamedTypeSymbol type, string pad)
        {
            string tag = type.DeclaringSyntaxReferences.Select(r => Convert.Tag(r.GetSyntax())).FirstOrDefault(t => t != null);
            string access = type.DeclaredAccessibility switch { Accessibility.Public => "public", Accessibility.Private => "private", _ => "internal" };
            return (tag == null ? "" : $"{pad}{tag}\n") + $"{pad}{access} {(type.IsStatic ? "static " : type.IsSealed ? "sealed " : "")}partial class {type.Name}\n{pad}{{\n{pad}}}\n";
        }

        /// <summary>The using lines the fields' types need, those that aren't there yet.</summary>
        public void Using(IEnumerable<string> lines)
        {
            var had = Root.DescendantNodes(n => n is CompilationUnitSyntax or BaseNamespaceDeclarationSyntax).OfType<UsingDirectiveSyntax>().ToList();
            var missing = lines.Except(had.Select(u => u.WithoutTrivia().ToString())).OrderBy(u => u.Contains('=')).ThenBy(u => u.TrimEnd(';'), StringComparer.Ordinal).ToList();
            if (missing.Count == 0) { return; }
            int at = had.Count == 0 ? 0 : EndOfLine(had[^1].Span.End);
            Text = Text.Insert(at, string.Concat(missing.Select(u => u + "\n")));
        }

        /// <summary>
        /// Puts fields into a class's CrewState or SessionState, after those that are there; makes the state (with this slot) and
        /// the classes around it where they are missing.
        /// </summary>
        public void Put(INamedTypeSymbol holder, string state, Func<int> slot, IEnumerable<(string Lines, string Only)> members)
        {
            var around = new List<INamedTypeSymbol>();
            for (var t = holder; t != null; t = t.ContainingType) { around.Insert(0, t); }
            string pad = "    ";
            TypeDeclarationSyntax up = null;
            foreach (var type in around)
            {
                if (up != null && Find(Source.Chain(type)) == null) { Into(up, Head(type, pad), apart: true); }
                up = Find(Source.Chain(type)) ?? throw new InvalidOperationException($"{Source.Chain(type)} isn't in its own CrewState file");
                pad += "    ";
            }
            string chain = Source.Chain(holder);
            if (Find($"{chain}.{state}") == null)
            {
                bool session = state == "SessionState";
                Into(up, (session ? $"{pad}/// <summary>What the crew the mod acts for now keeps from round to round (<see cref=\"Crews\"/>).</summary>\n"
                        : $"{pad}/// <summary>The state of the crew the mod acts for now (<see cref=\"Crews\"/>).</summary>\n") +
                    $"{pad}private static {state} {Convert.Way(state)} => System.Runtime.CompilerServices.Unsafe.As<{state}>(Crews.Now[{state}.Slot]);\n\n" +
                    (session ? $"{pad}/// <summary>One crew's, from load to unload.</summary>\n" : $"{pad}/// <summary>One crew's, for a round.</summary>\n") +
                    $"{pad}private sealed class {state} : ModuleState\n{pad}{{\n{pad}    public const int Slot = {slot()};\n{pad}}}\n", apart: true);
            }
            var text = new StringBuilder();
            string under = null;
            foreach (var (lines, only) in members)
            {
                if (only != under) { if (under != null) { text.Append("#endif\n"); } if (only != null) { text.Append($"#if {only}\n"); } under = only; }
                text.Append(string.Concat(lines.Split('\n').Select(l => l.Length == 0 || l[0] == '\u0001' ? l.TrimStart('\u0001') + "\n" : $"{pad}    {l}\n")));
            }
            if (under != null) { text.Append("#endif\n"); }
            Into(Find($"{chain}.{state}"), text.ToString(), apart: false);
        }

        /// <summary>Takes a field out: its declaration, with the comment lines right above it; null when it isn't there.</summary>
        public (string Comment, FieldDeclarationSyntax Field, VariableDeclaratorSyntax Name)? Take(string chain, string state, string name)
        {
            var field = Find($"{chain}.{state}")?.Members.OfType<FieldDeclarationSyntax>().FirstOrDefault(f => f.Declaration.Variables.Any(v => v.Identifier.ValueText == name));
            if (field == null) { return null; }
            var one = field.Declaration.Variables.First(v => v.Identifier.ValueText == name);
            if (field.Declaration.Variables.Count > 1)
            {
                Text = Text.Remove(field.SpanStart, field.Span.Length).Insert(field.SpanStart, field.WithoutTrivia().WithDeclaration(field.Declaration.WithVariables(field.Declaration.Variables.Remove(one))).ToString());
                return ("", field, one);
            }
            int start = Above(field), line = StartOfLine(field.SpanStart);
            string comment = Text.Substring(start, line - start);
            Text = Text.Remove(start, EndOfLine(field.Span.End) - start);
            return (comment, field, one);
        }

        /// <summary>A state without a field is no state: it goes, with the property that leads to it, and then what is empty around it. True when nothing is left.</summary>
        public bool Tidy()
        {
            while (true)
            {
                var types = Root.DescendantNodes().OfType<TypeDeclarationSyntax>().ToList();
                var state = types.FirstOrDefault(t => t.Identifier.ValueText is "CrewState" or "SessionState" && t.Members.All(m => m is FieldDeclarationSyntax f && f.Modifiers.Any(SyntaxKind.ConstKeyword)));
                if (state != null)
                {
                    string around = Convert.Chain((TypeDeclarationSyntax)state.Parent), way = Convert.Way(state.Identifier.ValueText);
                    Out(state);
                    if (Find(around).Members.OfType<PropertyDeclarationSyntax>().FirstOrDefault(p => p.Identifier.ValueText == way) is PropertyDeclarationSyntax leads) { Out(leads); }
                    continue;
                }
                var empty = types.FirstOrDefault(t => t.Members.Count == 0 && t.Parent is TypeDeclarationSyntax);
                if (empty == null) { return types.All(t => t.Members.Count == 0); }
                Out(empty);
            }
        }

        private void Out(MemberDeclarationSyntax member)
        {
            int start = Above(member), end = EndOfLine(member.Span.End);
            // With the empty line that set it apart.
            if (start > 1 && Text[start - 1] == '\n' && Text[start - 2] == '\n') { start--; }
            Text = Text.Remove(start, end - start);
        }

        private TypeDeclarationSyntax Find(string chain) => Root.DescendantNodes().OfType<TypeDeclarationSyntax>().FirstOrDefault(t => Convert.Chain(t) == chain);

        /// <summary>Lines before a class's closing brace.</summary>
        private void Into(TypeDeclarationSyntax type, string lines, bool apart)
        {
            type = Find(Convert.Chain(type));
            Text = Text.Insert(StartOfLine(type.CloseBraceToken.SpanStart), (apart && type.Members.Count > 0 ? "\n" : "") + lines);
        }

        private int StartOfLine(int at) => at == 0 ? 0 : Text.LastIndexOf('\n', at - 1) + 1;
        private int EndOfLine(int at) => Text.IndexOf('\n', at) is var end && end < 0 ? Text.Length : end + 1;

        /// <summary>Where the comment lines right above a member begin (its own line, when there are none).</summary>
        private int Above(SyntaxNode member)
        {
            int start = StartOfLine(member.SpanStart);
            while (start > 0)
            {
                int line = StartOfLine(start - 1);
                if (!Text.Substring(line, start - line).TrimStart().StartsWith("//")) { break; }
                start = line;
            }
            return start;
        }
    }
}
