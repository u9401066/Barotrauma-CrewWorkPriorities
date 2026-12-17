using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace CwpInspect
{
    /// <summary>
    /// settings &lt;src&gt; &lt;out.tsv&gt; (2.22.3 §3.1 item 4; owner K4): a static list of every setting key read from the source:
    /// the Fixes Add/AddKept/AddNumber literal calls, Config.RootAttributes (with their type and range from Schema's Root(…)
    /// extras), the other declared extras (new SettingInfo { Section = …, Attr = … }), and each new SettingsSection("&lt;Section&gt;",
    /// X.Load) with the SectionReader calls inside X.Load and inside the methods it hands its reader to
    /// (r.Bool/Float/Int/Choice/Ids/Text/Priority("name", default…)); a default, bound or word that is not a constant is written
    /// as "?". A read whose name is not a constant (Fixes.Read's loop over its own registry) is counted, not listed. The source
    /// is read twice, as the server (SERVER) and the client (CLIENT) build it; the first sighting of a key wins, declared
    /// before read, as in Schema. The first line lists the window's tabs (enum SettingTab). The label checker
    /// (tools/settings_labels.py) reads the list.
    /// </summary>
    internal static class Settings
    {
        /// <summary>The SectionReader methods that record a setting, and the type each records.</summary>
        private static readonly Dictionary<string, string> Reads = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["Bool"] = "bool", ["Float"] = "float", ["Int"] = "int", ["Choice"] = "choice", ["Ids"] = "ids", ["Text"] = "text", ["Priority"] = "float",
        };

        /// <summary>One key of the list.</summary>
        private sealed class Row
        {
            public string Key, Label, Source, Section, Attr, Type, Default = "?", Min = "", Max = "", Choices = "", Words = "", Where;
        }

        /// <summary>The rows, in the order first seen.</summary>
        private static readonly List<Row> rows = new List<Row>();
        /// <summary>The keys already listed.</summary>
        private static readonly HashSet<string> keys = new HashSet<string>(StringComparer.Ordinal);
        /// <summary>Reads whose name is not a constant (where).</summary>
        private static readonly SortedSet<string> dynamic = new SortedSet<string>(StringComparer.Ordinal);
        /// <summary>The source folder (for relative paths).</summary>
        private static string root;

        /// <summary>Runs the subcommand: writes the list, prints one summary line; 2 on wrong arguments, 1 when nothing was found.</summary>
        public static int Run(string[] args)
        {
            if (args.Length < 2) { Console.WriteLine("settings <src> <out.tsv>"); return 2; }
            root = Path.GetFullPath(args[0]);
            var files = Directory.GetFiles(root, "*.cs", SearchOption.AllDirectories).OrderBy(p => p, StringComparer.Ordinal).ToList();
            var references = References().ToList();
            var tabs = new List<string>();
            foreach (var symbol in new[] { "SERVER", "CLIENT" })
            {
                var options = CSharpParseOptions.Default.WithLanguageVersion(LanguageVersion.Latest).WithPreprocessorSymbols(symbol);
                var trees = files.Select(p => CSharpSyntaxTree.ParseText(File.ReadAllText(p), options, p)).ToList();
                var compilation = CSharpCompilation.Create("cwp-settings", trees, references, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
                Declared(compilation, trees);
                Sections(compilation, trees);
                if (tabs.Count == 0) { tabs = EnumMembers(trees, "SettingTab"); }
            }
            var sb = new StringBuilder();
            sb.Append("#tabs\t").Append(string.Join(",", tabs.Select(t => t.ToLowerInvariant()))).Append('\n');
            sb.Append("key\tlabel\tsource\tsection\tattr\ttype\tdefault\tmin\tmax\tchoices\twords\twhere\n");
            foreach (var r in rows)
            {
                sb.Append(string.Join("\t", new[] { r.Key, r.Label, r.Source, r.Section, r.Attr, r.Type, r.Default, r.Min, r.Max, r.Choices, r.Words, r.Where }.Select(Clean))).Append('\n');
            }
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(args[1])));
            File.WriteAllText(args[1], sb.ToString(), new UTF8Encoding(false));
            foreach (var where in dynamic) { Console.WriteLine("DYNAMIC " + where + " (a read whose name is not a constant: not listed)"); }
            var by = rows.GroupBy(r => r.Source).ToDictionary(g => g.Key, g => g.Count());
            int Count(string source) => by.TryGetValue(source, out int n) ? n : 0;
            Console.WriteLine($"SETTINGS keys={rows.Count} (fixes {Count("fixes")}, root {Count("root")}, declared {Count("declared")}, read {Count("read")}) " +
                $"sections={rows.Where(r => r.Section.Length > 0).Select(r => r.Section).Distinct(StringComparer.OrdinalIgnoreCase).Count()} tabs={tabs.Count} " +
                $"dynamic={dynamic.Count} -> {args[1]}");
            return rows.Count == 0 ? 1 : 0;
        }

        /// <summary>The runtime's own assemblies (enough to bind the source's own types; the game's types stay unresolved).</summary>
        private static IEnumerable<MetadataReference> References()
        {
            string dir = Path.GetDirectoryName(typeof(object).Assembly.Location);
            return Directory.GetFiles(dir, "*.dll").Where(IsManaged).Select(p => (MetadataReference)MetadataReference.CreateFromFile(p));
        }

        /// <summary>A loadable managed assembly (the runtime folder also holds native dlls).</summary>
        private static bool IsManaged(string path)
        {
            try
            {
                System.Reflection.AssemblyName.GetAssemblyName(path);
                return true;
            }
            catch (Exception) { return false; }
        }

        /// <summary>A field without tabs or line breaks.</summary>
        private static string Clean(string s) => (s ?? "").Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ');

        /// <summary>Adds a row unless its key is known (first sighting wins).</summary>
        private static void Add(string source, string section, string attr, string type, string def, string min, string max, string choices, string words, SyntaxNode at)
        {
            string key = section.Length == 0 ? attr.ToLowerInvariant() : section.ToLowerInvariant() + "." + attr.ToLowerInvariant();
            if (!keys.Add(key)) { return; }
            rows.Add(new Row
            {
                Key = key, Label = section.Length == 0 ? "cwp.setting.root." + attr.ToLowerInvariant() : "cwp.setting." + key, Source = source,
                Section = section, Attr = attr, Type = type, Default = def ?? "?", Min = min ?? "", Max = max ?? "", Choices = choices ?? "", Words = words ?? "",
                Where = Where(at),
            });
        }

        /// <summary>file:line of a node, relative to the source folder.</summary>
        private static string Where(SyntaxNode node) =>
            Path.GetRelativePath(root, node.SyntaxTree.FilePath).Replace('\\', '/') + ":" + (node.GetLocation().GetLineSpan().StartLinePosition.Line + 1);

        // ------------------------------------------------------------------ declared: Fixes, root attributes, extras

        /// <summary>Fixes' Add/AddKept/AddNumber calls (declaration order by file), the root attributes, and the SettingInfo extras.</summary>
        private static void Declared(Compilation compilation, List<SyntaxTree> trees)
        {
            foreach (var tree in trees)
            {
                var model = compilation.GetSemanticModel(tree);
                foreach (var call in tree.GetRoot().DescendantNodes().OfType<InvocationExpressionSyntax>())
                {
                    if (call.Expression is not IdentifierNameSyntax id || !(id.Identifier.Text is "Add" or "AddKept" or "AddNumber")) { continue; }
                    if (Method(model, call) is not IMethodSymbol m || m.ContainingType?.Name != "Fixes") { continue; }
                    var a = call.ArgumentList.Arguments;
                    string section = Str(model, a, 0), attr = Str(model, a, 1);
                    if (section == null || attr == null) { continue; }
                    if (m.Name == "AddNumber") { Add("fixes", section, attr, "float", Const(model, a, 2), Const(model, a, 3), Const(model, a, 4), "", "", call); }
                    else { Add("fixes", section, attr, "bool", Const(model, a, 2), "", "", "", Str(model, a, 3) ?? "", call); }
                }
            }
            var extras = new Dictionary<string, (string Type, string Def, string Min, string Max, string Words, SyntaxNode At)>(StringComparer.Ordinal);
            foreach (var tree in trees)
            {
                var model = compilation.GetSemanticModel(tree);
                foreach (var call in tree.GetRoot().DescendantNodes().OfType<InvocationExpressionSyntax>())
                {
                    // Schema.Extras' local function Root(attr, SettingType.X, "default", min, max, "words").
                    if (call.Expression is not IdentifierNameSyntax { Identifier.Text: "Root" } || call.ArgumentList.Arguments.Count < 6) { continue; }
                    var a = call.ArgumentList.Arguments;
                    if (Str(model, a, 0) is string attr && a[1].Expression is MemberAccessExpressionSyntax type)
                    {
                        extras[attr] = (type.Name.Identifier.Text.ToLowerInvariant(), Str(model, a, 2) ?? "?", Const(model, a, 3), Const(model, a, 4), Str(model, a, 5) ?? "", call);
                    }
                }
            }
            foreach (var tree in trees)
            {
                var model = compilation.GetSemanticModel(tree);
                foreach (var field in tree.GetRoot().DescendantNodes().OfType<VariableDeclaratorSyntax>())
                {
                    if (field.Identifier.Text != "RootAttributes" || field.Parent?.Parent is not FieldDeclarationSyntax || field.Initializer == null) { continue; }
                    foreach (var literal in field.Initializer.Value.DescendantNodes().OfType<LiteralExpressionSyntax>())
                    {
                        if (model.GetConstantValue(literal).Value is not string attr) { continue; }
                        if (extras.TryGetValue(attr, out var e)) { Add("root", "", attr, e.Type, e.Def, e.Min, e.Max, "", e.Words, e.At); }
                        else { Add("root", "", attr, "?", "?", "", "", "", "", literal); }
                    }
                }
            }
            foreach (var tree in trees)
            {
                var model = compilation.GetSemanticModel(tree);
                foreach (var creation in tree.GetRoot().DescendantNodes().OfType<ObjectCreationExpressionSyntax>())
                {
                    if (creation.Type.ToString() != "SettingInfo" || creation.Initializer == null) { continue; }
                    var init = new Dictionary<string, ExpressionSyntax>(StringComparer.Ordinal);
                    foreach (var x in creation.Initializer.Expressions.OfType<AssignmentExpressionSyntax>())
                    {
                        if (x.Left is IdentifierNameSyntax left) { init[left.Identifier.Text] = x.Right; }
                    }
                    string Get(string name) => init.TryGetValue(name, out var v) && model.GetConstantValue(v).Value is object o ? Format(o) : null;
                    if (Get("Section") is not string section || Get("Attr") is not string attr) { continue; }
                    string type = init.TryGetValue("Type", out var t) && t is MemberAccessExpressionSyntax mt ? mt.Name.Identifier.Text.ToLowerInvariant() : "?";
                    Add("declared", section, attr, type, Get("Default") ?? "?", Get("Min") ?? "", Get("Max") ?? "", "", Get("Words") ?? "", creation);
                }
            }
        }

        // ------------------------------------------------------------------ reads: each section's loader

        /// <summary>Every new SettingsSection("Tag", load) and the SectionReader reads its load reaches.</summary>
        private static void Sections(Compilation compilation, List<SyntaxTree> trees)
        {
            foreach (var tree in trees)
            {
                var model = compilation.GetSemanticModel(tree);
                foreach (var creation in tree.GetRoot().DescendantNodes().OfType<ObjectCreationExpressionSyntax>())
                {
                    if (!IsType(creation, model, "SettingsSection") || creation.ArgumentList == null || creation.ArgumentList.Arguments.Count < 2) { continue; }
                    if (Str(model, creation.ArgumentList.Arguments, 0) is not string tag) { continue; }
                    var load = creation.ArgumentList.Arguments[1].Expression;
                    var seen = new HashSet<string>(StringComparer.Ordinal);
                    if (load is AnonymousFunctionExpressionSyntax lambda) { Walk(compilation, lambda, tag, new Dictionary<string, object>(), seen); }
                    else if (Method(model, load) is IMethodSymbol m) { Follow(compilation, m, tag, new Dictionary<string, object>(), seen); }
                }
            }
        }

        /// <summary>Walks a source method's body with its constant arguments bound by parameter name (each method once per tag and binding).</summary>
        private static void Follow(Compilation compilation, IMethodSymbol method, string tag, Dictionary<string, object> bound, HashSet<string> seen)
        {
            string id = method.ToDisplayString() + "|" + tag + "|" + string.Join(",", bound.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => p.Key + "=" + p.Value));
            if (!seen.Add(id)) { return; }
            foreach (var reference in method.DeclaringSyntaxReferences)
            {
                var node = reference.GetSyntax();
                SyntaxNode body = node switch
                {
                    MethodDeclarationSyntax d => (SyntaxNode)d.Body ?? d.ExpressionBody,
                    LocalFunctionStatementSyntax f => (SyntaxNode)f.Body ?? f.ExpressionBody,
                    _ => null,
                };
                if (body != null) { Walk(compilation, body, tag, bound, seen); }
            }
        }

        /// <summary>The reads in a body (lambdas and local functions included), and the calls that hand a reader on.</summary>
        private static void Walk(Compilation compilation, SyntaxNode body, string tag, Dictionary<string, object> bound, HashSet<string> seen)
        {
            var model = compilation.GetSemanticModel(body.SyntaxTree);
            foreach (var call in body.DescendantNodesAndSelf().OfType<InvocationExpressionSyntax>())
            {
                if (call.Expression is MemberAccessExpressionSyntax access && Reads.TryGetValue(access.Name.Identifier.Text, out string type) && IsType(access.Expression, model, "SectionReader"))
                {
                    Read(model, call, access, type, ReaderTag(model, access.Expression) ?? tag, bound);
                    continue;
                }
                if (Method(model, call) is not IMethodSymbol callee || callee.DeclaringSyntaxReferences.Length == 0) { continue; }
                var args = call.ArgumentList.Arguments;
                string handed = null;
                var calleeBound = new Dictionary<string, object>(StringComparer.Ordinal);
                for (int i = 0; i < args.Count && i < callee.Parameters.Length; i++)
                {
                    var p = args[i].NameColon != null ? callee.Parameters.FirstOrDefault(x => x.Name == args[i].NameColon.Name.Identifier.Text) : callee.Parameters[i];
                    if (p == null) { continue; }
                    if (p.Type.Name == "SectionReader") { handed = ReaderTag(model, args[i].Expression) ?? tag; }
                    else if (Value(model, args[i].Expression, bound) is object v) { calleeBound[p.Name] = v; }
                }
                if (handed != null) { Follow(compilation, callee, handed, calleeBound, seen); }
            }
        }

        /// <summary>One typed read: its name, default, bounds and words; a name that is not a constant is counted as dynamic.</summary>
        private static void Read(SemanticModel model, InvocationExpressionSyntax call, MemberAccessExpressionSyntax access, string type, string tag, Dictionary<string, object> bound)
        {
            var a = call.ArgumentList.Arguments;
            var names = a.Count == 0 ? null : Value(model, a[0].Expression, bound) is string one ? new List<string> { one } : LoopNames(model, a[0].Expression);
            if (names == null)
            {
                dynamic.Add(Where(call));
                return;
            }
            foreach (var name in names) { Read(model, call, access.Name.Identifier.Text, type, tag, name, bound); }
        }

        /// <summary>One typed read of a known name.</summary>
        private static void Read(SemanticModel model, InvocationExpressionSyntax call, string method, string type, string tag, string name, Dictionary<string, object> bound)
        {
            var a = call.ArgumentList.Arguments;
            string def = method == "Text" ? "" : a.Count > 1 ? (Value(model, a[1].Expression, bound) is object d ? Format(d) : "?") : method == "Ids" ? "" : "?";
            string min = "", max = "", choices = "";
            if (method == "Priority")
            {
                min = "1";
                max = "?";
            }
            else if ((method == "Float" || method == "Int") && a.Count >= 4)
            {
                min = Value(model, a[2].Expression, bound) is object lo ? Format(lo) : "?";
                max = Value(model, a[3].Expression, bound) is object hi ? Format(hi) : "?";
            }
            else if (method == "Choice")
            {
                var words = a.Skip(2).Select(x => Value(model, x.Expression, bound) as string).ToList();
                choices = words.Count == 0 || words.Any(w => w == null) ? "?" : string.Join(",", words);
            }
            Add("read", tag, name, type, def, min, max, choices, "", call);
        }

        // ------------------------------------------------------------------ helpers

        /// <summary>The method a call or method group names (the only candidate when binding failed on an unresolved game type).</summary>
        private static IMethodSymbol Method(SemanticModel model, SyntaxNode node)
        {
            var info = model.GetSymbolInfo(node);
            if (info.Symbol is IMethodSymbol m) { return m; }
            var candidates = info.CandidateSymbols.OfType<IMethodSymbol>().ToList();
            if (candidates.Count == 0) { return null; }
            return candidates.Select(c => c.OriginalDefinition).Distinct(SymbolEqualityComparer.Default).Count() == 1 ? candidates[0] : null;
        }

        /// <summary>The expression is of the named source type (or creates one).</summary>
        private static bool IsType(SyntaxNode node, SemanticModel model, string name)
        {
            if (node is ObjectCreationExpressionSyntax created)
            {
                string written = created.Type.ToString();
                return written == name || written.EndsWith("." + name, StringComparison.Ordinal);
            }
            return node is ExpressionSyntax e && model.GetTypeInfo(e).Type?.Name == name;
        }

        /// <summary>The tag of a reader made on the spot (new SectionReader("Home", …)); null otherwise.</summary>
        private static string ReaderTag(SemanticModel model, ExpressionSyntax reader) =>
            reader is ObjectCreationExpressionSyntax created && IsType(created, model, "SectionReader") && created.ArgumentList?.Arguments.Count > 0
                ? model.GetConstantValue(created.ArgumentList.Arguments[0].Expression).Value as string
                : null;

        /// <summary>A constant, or a parameter bound to a constant by the call that led here; null otherwise.</summary>
        private static object Value(SemanticModel model, ExpressionSyntax e, Dictionary<string, object> bound)
        {
            var c = model.GetConstantValue(e);
            if (c.HasValue) { return c.Value; }
            if (e is IdentifierNameSyntax id && model.GetSymbolInfo(id).Symbol is IParameterSymbol p && bound.TryGetValue(p.Name, out var v)) { return v; }
            return null;
        }

        /// <summary>
        /// The names a foreach variable takes when it loops over a field initialised with constant strings (Refuel's
        /// LegacySettings.Attributes); null otherwise.
        /// </summary>
        private static List<string> LoopNames(SemanticModel model, ExpressionSyntax e)
        {
            if (e is not IdentifierNameSyntax id || model.GetSymbolInfo(id).Symbol is not ILocalSymbol local) { return null; }
            if (local.DeclaringSyntaxReferences.FirstOrDefault()?.GetSyntax() is not ForEachStatementSyntax loop) { return null; }
            if (model.GetSymbolInfo(loop.Expression).Symbol is not IFieldSymbol field) { return null; }
            if (field.DeclaringSyntaxReferences.FirstOrDefault()?.GetSyntax() is not VariableDeclaratorSyntax declarator || declarator.Initializer == null) { return null; }
            var fieldModel = model.Compilation.GetSemanticModel(declarator.SyntaxTree);
            var items = declarator.Initializer.Value switch
            {
                InitializerExpressionSyntax list => list.Expressions,
                ArrayCreationExpressionSyntax array when array.Initializer != null => array.Initializer.Expressions,
                ImplicitArrayCreationExpressionSyntax array => array.Initializer.Expressions,
                _ => default,
            };
            var names = items.Select(x => fieldModel.GetConstantValue(x).Value as string).ToList();
            return names.Count == 0 || names.Any(n => n == null) ? null : names;
        }

        /// <summary>The string constant of argument <paramref name="i"/> (null: none or not one).</summary>
        private static string Str(SemanticModel model, SeparatedSyntaxList<ArgumentSyntax> a, int i) =>
            i < a.Count ? model.GetConstantValue(a[i].Expression).Value as string : null;

        /// <summary>The constant of argument <paramref name="i"/> as the schema writes it ("?": not a constant).</summary>
        private static string Const(SemanticModel model, SeparatedSyntaxList<ArgumentSyntax> a, int i) =>
            i < a.Count && model.GetConstantValue(a[i].Expression).Value is object o ? Format(o) : "?";

        /// <summary>A constant as the schema writes it: true/false, invariant numbers, text as is.</summary>
        private static string Format(object o) => o switch
        {
            bool b => b ? "true" : "false",
            float f => f.ToString(CultureInfo.InvariantCulture),
            double d => ((float)d).ToString(CultureInfo.InvariantCulture),
            int n => n.ToString(CultureInfo.InvariantCulture),
            string s => s,
            _ => Convert.ToString(o, CultureInfo.InvariantCulture),
        };

        /// <summary>The members of a source enum, in order.</summary>
        private static List<string> EnumMembers(List<SyntaxTree> trees, string name) =>
            trees.SelectMany(t => t.GetRoot().DescendantNodes().OfType<EnumDeclarationSyntax>()).Where(e => e.Identifier.Text == name)
                .SelectMany(e => e.Members.Select(m => m.Identifier.Text)).ToList();
    }
}
