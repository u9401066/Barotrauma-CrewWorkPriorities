using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace CwpInspect
{
    /// <summary>The texts command's index: what goes into each symbol, and where text leaves the mod.</summary>
    internal static partial class Texts
    {
        /// <summary>One build's source with its call sites and assignments indexed, and the walk over it (Texts.Visit.cs).</summary>
        private sealed partial class Flow
        {
            private readonly CSharpCompilation compilation;
            private readonly string root;
            private readonly Dictionary<SyntaxTree, SemanticModel> models = new Dictionary<SyntaxTree, SemanticModel>();
            /// <summary>What each symbol is given: assignments, initializers, and for a parameter every caller's argument.</summary>
            private readonly Dictionary<ISymbol, List<ExpressionSyntax>> into = new Dictionary<ISymbol, List<ExpressionSyntax>>(SymbolEqualityComparer.Default);
            /// <summary>The out parameters each variable is filled by.</summary>
            private readonly Dictionary<ISymbol, List<ISymbol>> outputs = new Dictionary<ISymbol, List<ISymbol>>(SymbolEqualityComparer.Default);
            /// <summary>The texts that leave the mod, with the kind of line each is in.</summary>
            private readonly List<(ExpressionSyntax Text, string Kind)> sinks = new List<(ExpressionSyntax, string)>();

            /// <summary>Every call of a method of ours, by the method (for the features' own Log(text, colour)).</summary>
            private readonly Dictionary<ISymbol, List<(IMethodSymbol Method, SyntaxNode Call, SemanticModel Model)>> calls = new Dictionary<ISymbol, List<(IMethodSymbol, SyntaxNode, SemanticModel)>>(SymbolEqualityComparer.Default);
            /// <summary>Methods that log what they are given in the colour they are given: their callers decide the level.</summary>
            private readonly Queue<(IMethodSymbol Method, string Inner)> loggers = new Queue<(IMethodSymbol, string)>();

            /// <summary>The colours of a problem line (Log.Warm).</summary>
            private static readonly string[] warm = { "Red", "OrangeRed", "Orange", "DarkOrange", "Yellow", "Gold" };
            /// <summary>The key tags (LogAreas.keyTags).</summary>
            private static readonly string[] keyTags = { "回合", "RESULT", "自檢", "相容", "模組安全", "設定", "整合", "效能" };

            public Flow(string rsp)
            {
                var arguments = CSharpCommandLineParser.Default.Parse(new[] { "@" + Path.GetFullPath(rsp) }, Path.GetDirectoryName(Path.GetFullPath(rsp)), null);
                root = Path.GetDirectoryName(arguments.SourceFiles.First(f => f.Path.EndsWith("_luacs_globalusings.cs")).Path);
                var trees = arguments.SourceFiles.Select(f => CSharpSyntaxTree.ParseText(File.ReadAllText(f.Path), arguments.ParseOptions, f.Path)).ToList();
                compilation = CSharpCompilation.Create("cwp", trees, arguments.MetadataReferences.Select(r => MetadataReference.CreateFromFile(r.Reference)), arguments.CompilationOptions);
            }

            /// <summary>Indexes the source, then follows every sink's text.</summary>
            public void Walk()
            {
                foreach (var tree in compilation.SyntaxTrees) { Index(tree); }
                Loggers();
                foreach (var (text, kind) in sinks) { Later(text, kind); }
                Follow();
            }

            private void Into(ISymbol symbol, ExpressionSyntax e)
            {
                if (symbol == null || e == null) { return; }
                symbol = symbol.OriginalDefinition;
                if (!into.TryGetValue(symbol, out var list)) { into[symbol] = list = new List<ExpressionSyntax>(); }
                list.Add(e);
            }

            private string Relative(SyntaxNode n) => Path.GetRelativePath(root, n.SyntaxTree.FilePath).Replace('\\', '/');

            /// <summary>The test harness: its lines are never a player's.</summary>
            private bool IsDev(SyntaxNode n) => Relative(n).StartsWith("Dev/", StringComparison.Ordinal);

            /// <summary>One file's call arguments, assignments and initializers by what they go into, and its sinks.</summary>
            private void Index(SyntaxTree tree)
            {
                var model = compilation.GetSemanticModel(tree);
                models[tree] = model;
                bool dev = IsDev(tree.GetRoot());
                foreach (var node in tree.GetRoot().DescendantNodes())
                {
                    switch (node)
                    {
                        case VariableDeclaratorSyntax v when v.Initializer != null: Into(model.GetDeclaredSymbol(v), v.Initializer.Value); break;
                        case PropertyDeclarationSyntax p when p.Initializer != null: Into(model.GetDeclaredSymbol(p), p.Initializer.Value); break;
                        case ParameterSyntax p when p.Default != null: Into(model.GetDeclaredSymbol(p), p.Default.Value); break;
                        case AssignmentExpressionSyntax a: Assign(model, a.Left, a.Right); break;
                        case ForEachStatementSyntax f: Into(model.GetDeclaredSymbol(f), f.Expression); break;
                        case ForEachVariableStatementSyntax f: Assign(model, f.Variable, f.Expression); break;
                        // if (Why(bot) is string why): the variable has the call's value.
                        case IsPatternExpressionSyntax i:
                            foreach (var v in i.Pattern.DescendantNodesAndSelf().OfType<SingleVariableDesignationSyntax>()) { Into(model.GetDeclaredSymbol(v), i.Expression); }
                            break;
                        case InvocationExpressionSyntax i: Arguments(model, i, i.ArgumentList, dev); break;
                        case BaseObjectCreationExpressionSyntax c when c.ArgumentList != null: Arguments(model, c, c.ArgumentList, dev); break;
                        case ConstructorInitializerSyntax c: Arguments(model, c, c.ArgumentList, dev); break;
                    }
                }
            }

            /// <summary>What a target (a name, an element, a tuple of targets) is given.</summary>
            private void Assign(SemanticModel model, ExpressionSyntax left, ExpressionSyntax right)
            {
                if (left is TupleExpressionSyntax t)
                {
                    var parts = (right as TupleExpressionSyntax)?.Arguments;
                    for (int i = 0; i < t.Arguments.Count; i++) { Assign(model, t.Arguments[i].Expression, parts != null && i < parts.Value.Count ? parts.Value[i].Expression : right); }
                    return;
                }
                if (left is DeclarationExpressionSyntax d)
                {
                    foreach (var v in d.DescendantNodes().OfType<SingleVariableDesignationSyntax>()) { Into(model.GetDeclaredSymbol(v), right); }
                    return;
                }
                if (left is ElementAccessExpressionSyntax e) { left = e.Expression; }
                Into(model.GetSymbolInfo(left).Symbol, right);
            }

            /// <summary>A call's arguments by parameter, what a builder or list is given, and the call as a sink.</summary>
            private void Arguments(SemanticModel model, SyntaxNode call, BaseArgumentListSyntax list, bool dev)
            {
                if (!(model.GetSymbolInfo(call).Symbol is IMethodSymbol method)) { return; }
                bool own = method.Locations.Any(l => l.IsInSource);
                var target = method.ReducedFrom ?? method;
                if (own && !dev)
                {
                    if (!calls.TryGetValue(target.OriginalDefinition, out var there)) { calls[target.OriginalDefinition] = there = new List<(IMethodSymbol, SyntaxNode, SemanticModel)>(); }
                    there.Add((target, call, model));
                    if (target.ContainingType?.Name == "Log" && target.Name is "Line" or "Report") { Logger(model, call, call.ToString()); }
                }
                int shift = method.ReducedFrom != null ? 1 : 0;
                for (int i = 0; i < list.Arguments.Count; i++)
                {
                    var arg = list.Arguments[i];
                    IParameterSymbol p = arg.NameColon != null ? target.Parameters.FirstOrDefault(x => x.Name == arg.NameColon.Name.Identifier.Text)
                        : i + shift < target.Parameters.Length ? target.Parameters[i + shift] : target.Parameters.LastOrDefault(x => x.IsParams);
                    if (p == null) { continue; }
                    if (own)
                    {
                        if (arg.RefKindKeyword.IsKind(SyntaxKind.None))
                        {
                            Into(p, arg.Expression);
                            // A list or builder handed to a method that fills it: what goes into the parameter is in the caller's too.
                            if (p.Type.Name is "List" or "HashSet" or "StringBuilder" or "ICollection" or "IList" && arg.Expression is IdentifierNameSyntax) { Output(model, arg.Expression, p); }
                        }
                        else { Output(model, arg.Expression, p); }
                        if (!dev) { Sink(target, p, arg.Expression, call); }
                    }
                    else if (!dev && target.Name is "SendDirectChatMessage" or "SendChatMessage" or "Speak" && p.Type.SpecialType == SpecialType.System_String)
                    {
                        if (!dev) { sinks.Add((arg.Expression, "say")); }
                    }
                }
                if (call is InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax m })
                {
                    if (own && shift == 1) { Into(target.Parameters[0], m.Expression); }
                    if (!own && (method.Name.StartsWith("Append") || method.Name is "Add" or "Insert" or "Enqueue" or "Push" or "AddRange" or "TryAdd")) { Fill(model, m.Expression, list); }
                }
            }

            /// <summary>A log call whose colour is a parameter of the method it is in: that method's callers are the log calls.</summary>
            private void Logger(SemanticModel model, SyntaxNode call, string inner)
            {
                bool given = call.DescendantNodes().OfType<IdentifierNameSyntax>().Any(n => model.GetSymbolInfo(n).Symbol is IParameterSymbol p && p.Type.ToString().Contains("Color"));
                var method = call.Ancestors().OfType<MethodDeclarationSyntax>().FirstOrDefault();
                if (given && method != null && model.GetDeclaredSymbol(method) is IMethodSymbol m) { loggers.Enqueue((m, inner)); }
            }

            /// <summary>The calls of those methods: their texts, at the level their colour (or the tag inside) gives.</summary>
            private void Loggers()
            {
                var done = new HashSet<ISymbol>(SymbolEqualityComparer.Default);
                while (loggers.Count > 0)
                {
                    var (method, inner) = loggers.Dequeue();
                    if (!done.Add(method.OriginalDefinition) || method.ContainingType?.Name == "Log" || !calls.TryGetValue(method.OriginalDefinition, out var there)) { continue; }
                    foreach (var (_, call, model) in there)
                    {
                        string kind = LogKind("Line", inner + call);
                        if (call is InvocationExpressionSyntax i && kind != "detail")
                        {
                            foreach (var a in i.ArgumentList.Arguments.Where(a => model.GetTypeInfo(a.Expression).Type?.SpecialType == SpecialType.System_String)) { sinks.Add((a.Expression, kind)); }
                        }
                        Logger(model, call, inner);
                    }
                }
            }

            /// <summary>sb.Append(x).Append(y), list.Add(x): x and y go into the builder or list.</summary>
            private void Fill(SemanticModel model, ExpressionSyntax holder, BaseArgumentListSyntax list)
            {
                while (holder is InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax inner }) { holder = inner.Expression; }
                var symbol = model.GetSymbolInfo(holder).Symbol;
                foreach (var arg in list.Arguments) { Into(symbol, arg.Expression); }
            }

            /// <summary>An out argument: what the method puts into the parameter goes into the caller's variable.</summary>
            private void Output(SemanticModel model, ExpressionSyntax arg, IParameterSymbol p)
            {
                ISymbol to = arg is DeclarationExpressionSyntax { Designation: SingleVariableDesignationSyntax v } ? model.GetDeclaredSymbol(v) : model.GetSymbolInfo(arg).Symbol;
                if (to == null) { return; }
                to = to.OriginalDefinition;
                if (!outputs.TryGetValue(to, out var list)) { outputs[to] = list = new List<ISymbol>(); }
                list.Add(p.OriginalDefinition);
            }

            /// <summary>A call whose text a player reads: its text argument, with the kind of line it is.</summary>
            private void Sink(IMethodSymbol m, IParameterSymbol p, ExpressionSyntax arg, SyntaxNode call)
            {
                switch (m.ContainingType?.Name)
                {
                    case "Speech" when m.Name is "Say" or "SayTo" or "Ack" && p.Name == "text": sinks.Add((arg, "say")); return;
                    case "Lines" when m.Name is "Get" && p.Name == "vars": sinks.Add((arg, "say")); return;
                    case "Lines" when m.Name == "Free" && p.Name == "zhTw": sinks.Add((arg, "say")); return;
                    case "Worded" when m.Name == "Line" && p.Name == "vars": sinks.Add((arg, "say")); return;
                    case "Log" when p.Name == "text" && !(m.Name is "Write" or "Print" or "Infer"): sinks.Add((arg, LogKind(m.Name, call.ToString()))); return;
                    case "Journal" when p.Name is "text" or "line":
                        if (m.Name == "Problem") { sinks.Add((arg, "problem")); }
                        else if (m.Name == "Line" || (m.Name == "Note" && call.ToString().Contains("always: true"))) { sinks.Add((arg, "key")); }
                        return;
                    case "Audit" when m.Name == "Note" && p.Name == "text": sinks.Add((arg, "problem")); return;
                }
            }

            /// <summary>The level of a Log call: by its method, or for Log.Line and Log.Report as Log.Infer reads it (colour, key tag).</summary>
            private static string LogKind(string method, string call) => method switch
            {
                "Problem" => "problem",
                // News (2.27.0) is a key line the first time and when it says something else.
                "Key" or "News" => "key",
                "Line" or "Report" => warm.Any(w => call.Contains("Color." + w)) ? "problem" : keyTags.Any(t => call.Contains("[CWP " + t + "]")) ? "key" : "detail",
                _ => "detail",
            };
        }
    }
}
