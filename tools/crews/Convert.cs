using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace CwpCrews
{
    /// <summary>
    /// convert compile.rsp tools/crews Shared-folder [Class | Area/ …]: moves the crew's fields of the named classes or areas
    /// (none named: of all; inspect.ps1 asks for "all") out of the static fields into objects, one per class and crew, in Class.CrewState.cs: CrewState, made
    /// anew each round, and SessionState for what rounds.txt keeps for the session. Where a field was declared a property of the
    /// same name stays ("static ref double next => ref Mine.next;"), so no use of it changes. Comments, order and everything
    /// else stay as they are; what can't be converted is left alone and said. The Shared folder is changed in place.
    ///
    /// It can be run again at any time, on newer source too: a class that has its state objects gets its new fields added to
    /// them, a field whose decision changed moves between the two, one that is no crew's any more (crews.txt, or its uses, say so)
    /// becomes the static field it was, slots keep their numbers, what somebody wrote into the state's file stays, and with
    /// nothing to do no file is written.
    /// </summary>
    internal static partial class Convert
    {
        public static int Run(string[] args)
        {
            var state = new State(args[0], args[1]);
            string root = Path.GetFullPath(args[2]);
            var wanted = args.Skip(3).ToHashSet();
            var said = new List<string>();
            var slots = Slots.Read(state.Source).ToDictionary(s => s.Name, s => s.Slot);
            // CrewState, SessionState, or null: a static field.
            string Should(Field f) => !state.Of(f).Crews ? null : state.Decisions.Session(f) ? "SessionState" : "CrewState";
            var work = state.All.Select(v => v.Field).Where(f => f.State.Length > 0 || Should(f) != null && f.Area is not ("Dev" or "Domain" or "Foundation"))
                .Where(f => wanted.Count == 0 || wanted.Contains(f.Outer.Name) || wanted.Contains(f.Area + "/"))
                .Where(f => f.State != (Should(f) ?? "") && Movable(f, state, said)).ToList();
            foreach (var name in wanted.Where(w => !state.All.Any(v => v.Field.Outer.Name == w || v.Field.Area + "/" == w))) { said.Add($"{name}: no such class or area"); }
            int lines = 0, files = 0;
            foreach (var module in work.GroupBy(f => f.Outer.Name).OrderBy(g => g.Key, StringComparer.Ordinal))
            {
                var back = States(root, module.First().Outer, module.ToDictionary(f => f, Should), slots, state.Source);
                foreach (var file in module.GroupBy(f => f.File)) { lines += Declarations(Path.Combine(root, file.Key), file.ToDictionary(f => f, Should), back); }
                foreach (var owner in module.GroupBy(f => f.Holder, SymbolEqualityComparer.Default)) { MakePartial(root, (INamedTypeSymbol)owner.Key, state.Source); }
                files++;
            }
            if (work.Count > 0) { WriteCrews(root); }
            foreach (var s in said) { Console.WriteLine("left  " + s); }
            foreach (var f in Directory.GetFiles(root, "*.cs", SearchOption.AllDirectories).Where(f => File.ReadLines(f).Count() > 400)) { Console.WriteLine($"long  {Path.GetRelativePath(root, f)}: {File.ReadLines(f).Count()} lines (split it by hand)"); }
            Console.WriteLine($"CONVERT fields moved={work.Count(f => f.State.Length == 0)} changed place={work.Count(f => f.State.Length > 0 && Should(f) != null)} moved back={work.Count(f => Should(f) == null)} left={said.Count} classes={files} declaration lines rewritten={lines}");
            return 0;
        }

        /// <summary>What would mean something else, or not compile, as a property into an object.</summary>
        private static bool Movable(Field f, State state, List<string> said)
        {
            if (f.State.Length > 0)
            {
                if (f.Seen is IPropertySymbol) { return true; }
                said.Add($"{f.Key}: stands in {f.State} without a property of its name, move it by hand");
                return false;
            }
            string no = null;
            bool made = f.Holder.GetTypeMembers().Any(t => Facts.StateName(t) != null);
            if (f.Symbol.AssociatedSymbol is IEventSymbol) { no = "an event"; }
            else if (!made && new[] { "Mine", "Lasting", "CrewState", "SessionState" }.Any(n => f.Holder.GetMembers(n).Length > 0)) { no = "its class has a Mine, Lasting, CrewState or SessionState of its own"; }
            else if (f.Holder.GetTypeMembers().Any(t => Facts.StateName(t) != null && t.GetMembers(f.Name).Length > 0)) { no = "its state has a field of that name already"; }
            else if (f.Symbol.IsVolatile) { no = "volatile"; }
            else if (f.Symbol.GetAttributes().Length > 0 && f.Symbol.AssociatedSymbol == null) { no = "has attributes"; }
            else if (f.Holder.IsGenericType) { no = "in a generic class"; }
            else if (f.Holder.TypeKind != TypeKind.Class) { no = "not in a class"; }
            else if (f.Initializer != null)
            {
                // The first value is made when the crew is made, not when the class is first used: it may not ask for anything
                // that changes in between or that belongs to a crew.
                var model = state.Source.Model(f.Initializer.SyntaxTree);
                foreach (var node in f.Initializer.DescendantNodesAndSelf().OfType<SimpleNameSyntax>())
                {
                    if (node.Ancestors().OfType<LambdaExpressionSyntax>().Any(l => f.Initializer.Span.Contains(l.Span))) { continue; }
                    var symbol = model.GetSymbolInfo(node).Symbol;
                    if (symbol is IFieldSymbol or IPropertySymbol && symbol.IsStatic && state.Facts.Fields.TryGetValue(symbol.OriginalDefinition, out var other) && !other.Once) { no = $"its first value reads {other.Key}"; }
                    if (symbol is IPropertySymbol { IsStatic: true } p && !state.Facts.Fields.ContainsKey(p) && !(p.ContainingType.IsValueType || p.Name is "Empty" or "Ordinal" or "OrdinalIgnoreCase" or "Default" or "Instance")) { no = $"its first value asks {p.ContainingType.Name}.{p.Name}"; }
                }
            }
            if (no == null) { return true; }
            said.Add($"{f.Key}: {no}");
            return false;
        }

        /// <summary>The property that leads into the object: Mine for CrewState, Lasting for SessionState.</summary>
        internal static string Way(string state) => state == "SessionState" ? "Lasting" : "Mine";

        /// <summary>
        /// Rewrites the declarations in one file; returns how many lines that touched. <paramref name="fields"/>: the state each
        /// goes to (null: a static field again, with what it had in the state).
        /// </summary>
        private static int Declarations(string path, Dictionary<Field, string> fields, Dictionary<Field, (string Comment, string Value, bool Once)> back)
        {
            string text = File.ReadAllText(path);
            var root = CSharpSyntaxTree.ParseText(text, Options).GetRoot();
            var changes = new List<TextChange>();
            int lines = 0;
            foreach (var type in fields.Keys.GroupBy(f => Source.Chain(f.Holder)))
            {
                var names = type.ToDictionary(f => f.Name);
                foreach (var member in root.DescendantNodes().OfType<TypeDeclarationSyntax>().Where(d => Chain(d) == type.Key).SelectMany(d => d.Members))
                {
                    if (member is FieldDeclarationSyntax field && field.Modifiers.Any(SyntaxKind.StaticKeyword) && field.Declaration.Variables.Any(v => names.ContainsKey(v.Identifier.ValueText)))
                    {
                        string indent = Indent(text, field.SpanStart);
                        string modifiers = string.Join(" ", field.Modifiers.Where(m => !m.IsKind(SyntaxKind.ReadOnlyKeyword)).Select(m => m.Text));
                        bool once = field.Modifiers.Any(SyntaxKind.ReadOnlyKeyword);
                        string t = field.Declaration.Type.ToString();
                        var stays = field.Declaration.Variables.Where(v => !names.ContainsKey(v.Identifier.ValueText)).ToList();
                        var parts = new List<string>();
                        if (stays.Count > 0) { parts.Add($"{string.Join(" ", field.Modifiers.Select(m => m.Text))} {t} {string.Join(", ", stays.Select(v => v.ToString()))};"); }
                        foreach (var v in field.Declaration.Variables.Where(v => names.ContainsKey(v.Identifier.ValueText)))
                        {
                            string n = v.Identifier.Text;
                            var f = names[v.Identifier.ValueText];
                            string way = Way(fields[f]);
                            parts.Add(!once ? $"{modifiers} ref {t} {n} => ref {way}.{n};" : f.Type.IsValueType ? $"{modifiers} ref readonly {t} {n} => ref {way}.{n};" : $"{modifiers} {t} {n} => {way}.{n};");
                        }
                        changes.Add(new TextChange(field.Span, string.Join(newline + indent, parts)));
                        lines += parts.Count;
                    }
                    else if (member is PropertyDeclarationSyntax property && names.TryGetValue(property.Identifier.ValueText, out var moved))
                    {
                        string way = Way(fields[moved]);
                        if (fields[moved] == null) { changes.Add(new TextChange(property.Span, Static(property, back[moved], Indent(text, property.SpanStart)))); }
                        else if (moved.State.Length > 0)
                        {
                            // Its decision changed: the other object.
                            foreach (var name in property.DescendantNodes().OfType<IdentifierNameSyntax>().Where(i => i.Identifier.ValueText == Way(moved.State) && i.Parent is MemberAccessExpressionSyntax)) { changes.Add(new TextChange(name.Span, way)); }
                        }
                        else if (property.AccessorList != null)
                        {
                            string n = property.Identifier.Text;
                            var set = property.AccessorList.Accessors.FirstOrDefault(a => !a.IsKind(SyntaxKind.GetAccessorDeclaration));
                            string list = set == null ? $"=> {way}.{n};" : $"{{ get => {way}.{n}; {string.Concat(set.Modifiers.Select(m => m.Text + " "))}set => {way}.{n} = value; }}";
                            changes.Add(new TextChange(TextSpan.FromBounds(property.AccessorList.SpanStart, property.Span.End), list));
                        }
                        lines++;
                    }
                }
            }
            Write(path, SourceText.From(text).WithChanges(changes).ToString());
            return lines;
        }

        /// <summary>The declaration as it was before it led into a state: "static ref double next => ref Mine.next;" is "static double next;" again.</summary>
        private static string Static(PropertyDeclarationSyntax property, (string Comment, string Value, bool Once) was, string indent)
        {
            var type = property.Type as RefTypeSyntax;
            string modifiers = string.Join(" ", property.Modifiers.Select(m => m.Text)), name = property.Identifier.Text;
            string comment = string.Concat(was.Comment.Split('\n').Where(l => l.Trim().Length > 0).Select(l => l.Trim() + "\n" + indent));
            string value = was.Value == null ? "" : " = " + was.Value;
            if (type != null || was.Once) { return $"{comment}{modifiers} {(was.Once ? "readonly " : "")}{(type?.Type ?? property.Type)} {name}{value};"; }
            var set = property.AccessorList?.Accessors.FirstOrDefault(a => !a.IsKind(SyntaxKind.GetAccessorDeclaration));
            return $"{comment}{modifiers} {property.Type} {name} {{ get; {(set == null ? "" : string.Concat(set.Modifiers.Select(m => m.Text + " ")) + set.Keyword.Text + "; ")}}}{(value.Length == 0 ? "" : value + ";")}";
        }

        private static readonly CSharpParseOptions Options = new CSharpParseOptions(LanguageVersion.Preview, preprocessorSymbols: new[] { "SERVER" });

        /// <summary>The source's line ends, as the last file read has them: a new file gets the same.</summary>
        private static string newline = "\n";

        /// <summary>Writes a file as it was written before (its line ends, with a BOM or without), and not at all when nothing changed.</summary>
        private static void Write(string path, string text)
        {
            bool bom = false;
            if (File.Exists(path))
            {
                string old = File.ReadAllText(path);
                if (old.Contains('\n')) { newline = old.Contains("\r\n") ? "\r\n" : "\n"; }
                bom = File.ReadAllBytes(path).Take(3).SequenceEqual(new byte[] { 0xEF, 0xBB, 0xBF });
                text = text.Replace("\r\n", "\n").Replace("\n", newline);
                if (old == text) { return; }
            }
            else { text = text.Replace("\r\n", "\n").Replace("\n", newline); }
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, text, new UTF8Encoding(bom));
        }

        private static string Indent(string text, int at)
        {
            int start = text.LastIndexOf('\n', at) + 1, end = start;
            while (end < text.Length && (text[end] == ' ' || text[end] == '\t')) { end++; }
            return text.Substring(start, end - start);
        }

        internal static string Chain(TypeDeclarationSyntax type) => type.Parent is TypeDeclarationSyntax up ? Chain(up) + "." + type.Identifier.ValueText : type.Identifier.ValueText;

        /// <summary>The class (and those around it) gets another part.</summary>
        private static void MakePartial(string root, INamedTypeSymbol type, Source source)
        {
            for (var t = type; t != null; t = t.ContainingType)
            {
                string chain = Source.Chain(t);
                foreach (var reference in t.DeclaringSyntaxReferences)
                {
                    string path = Path.Combine(root, source.Path_(reference.SyntaxTree));
                    string text = File.ReadAllText(path);
                    var open = CSharpSyntaxTree.ParseText(text, Options).GetRoot().DescendantNodes().OfType<TypeDeclarationSyntax>().FirstOrDefault(d => Chain(d) == chain && !d.Modifiers.Any(SyntaxKind.PartialKeyword));
                    if (open != null) { Write(path, text.Insert(open.Keyword.SpanStart, "partial ")); }
                }
            }
        }
    }
}
