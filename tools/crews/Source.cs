using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace CwpCrews
{
    /// <summary>The mod's source as the compiler sees it: the .rsp file build.ps1 writes, parsed and bound.</summary>
    internal sealed class Source
    {
        public readonly CSharpCompilation Compilation;
        public readonly List<SyntaxTree> Trees;
        public readonly string Root;
        private readonly ConcurrentDictionary<SyntaxTree, SemanticModel> models = new ConcurrentDictionary<SyntaxTree, SemanticModel>();

        public Source(string rsp)
        {
            string dir = Path.GetDirectoryName(Path.GetFullPath(rsp));
            var arguments = CSharpCommandLineParser.Default.Parse(new[] { "@" + Path.GetFullPath(rsp) }, dir, null);
            Root = Path.GetDirectoryName(arguments.SourceFiles.First(f => f.Path.EndsWith("_luacs_globalusings.cs")).Path);
            var all = arguments.SourceFiles.AsParallel().AsOrdered().Select(f => CSharpSyntaxTree.ParseText(File.ReadAllText(f.Path), arguments.ParseOptions, f.Path)).ToList();
            Compilation = CSharpCompilation.Create("cwp", all, arguments.MetadataReferences.Select(r => MetadataReference.CreateFromFile(r.Reference)), arguments.CompilationOptions);
            Trees = all.Where(t => !t.FilePath.EndsWith("_luacs_globalusings.cs")).OrderBy(t => Path_(t), StringComparer.Ordinal).ToList();
        }

        public SemanticModel Model(SyntaxTree tree) => models.GetOrAdd(tree, t => Compilation.GetSemanticModel(t));

        /// <summary>The file, from CSharp/Shared on.</summary>
        public string Path_(SyntaxTree tree) => Path.GetRelativePath(Root, tree.FilePath).Replace('\\', '/');

        public static int Line(SyntaxNode node) => node.SyntaxTree.GetLineSpan(node.Span).StartLinePosition.Line + 1;

        public string At(SyntaxNode node) => $"{Path_(node.SyntaxTree)}:{Line(node)}";

        public bool Ours(ISymbol symbol) => symbol != null && SymbolEqualityComparer.Default.Equals(symbol.ContainingAssembly, Compilation.Assembly);

        public IEnumerable<INamedTypeSymbol> Types()
        {
            var stack = new Stack<INamespaceOrTypeSymbol>();
            stack.Push(Compilation.Assembly.GlobalNamespace);
            while (stack.Count > 0)
            {
                foreach (var member in stack.Pop().GetMembers().OfType<INamespaceOrTypeSymbol>())
                {
                    stack.Push(member);
                    if (member is INamedTypeSymbol type && type.Locations.Any(l => l.IsInSource)) { yield return type; }
                }
            }
        }

        /// <summary>The class a member belongs to, not a class nested in it.</summary>
        public static INamedTypeSymbol Outer(ISymbol symbol)
        {
            var type = symbol as INamedTypeSymbol ?? symbol.ContainingType;
            while (type?.ContainingType != null) { type = type.ContainingType; }
            return type;
        }

        /// <summary>"Boarding.Water": the class with the ones around it.</summary>
        public static string Chain(INamedTypeSymbol type) => type.ContainingType == null ? type.Name : Chain(type.ContainingType) + "." + type.Name;
    }
}
